using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    // Incremental amendments can move only the powers still available for
    // transfer. A weak parliament alone cannot give a ceremonial sovereign
    // executive authority. Changing that division requires a new charter.
    internal static int CrownAdjustment(RegimeState government, PoliticalAxes axes, PowerBalance power,
        bool sitting, double draw)
    {
        if (government.Charter is not { Crown: not null } rules || government.Suspended) return 0;
        var support = government.Influence?.Trust.Head ?? power.Legitimacy;
        var restraint = .38 * axes.ExecutiveChecks + .24 * axes.Competition +
            .22 * power.ReformPressure + .16 * government.Organization;
        var central = .45 * support + .26 * government.SecurityLoyalty + .29 * (100 - axes.ExecutiveChecks);
        // A sitting chamber can organize around checks on an already powerful
        // court, particularly during popular protests.
        if (sitting)
            restraint += .48 * Math.Max(0, rules.HeadPower - 45) + .25 * government.Protest;
        var gap = restraint - central;
        if (Math.Abs(gap) < 14) return 0;
        var transfer = gap > 0;
        if (transfer && (!sitting || rules.HeadPower <= 4)) return 0;
        if (!transfer && (axes.ExecutiveChecks >= 62 || !government.Democracy && government.Resilience > 85 ||
            rules.Confidence && rules.HeadPower <= 12 && rules.Procedure.Assent == AssentRule.Formal)) return 0;
        var available = transfer ? rules.HeadPower - 2 : 98 - rules.HeadPower;
        if (available <= 0) return 0;
        var room = Math.Min(1, available / (transfer ? 18d : 36d));
        if (draw >= Math.Min(.24, Math.Abs(gap) / 260) * room) return 0;
        var step = Math.Min(available, Math.Clamp((int)(Math.Abs(gap) / 10), 1, 4));
        return transfer ? -step : step;
    }

    private sealed partial class ReviewMonth
    {
        private void Throne(RegimeState original, bool drafting)
        {
            if (g.Charter?.Crown is not { } law || !g.Monarchy)
            {
                if (original.Monarchy && original.Charter?.Crown is { } abolished)
                {
                    var prior = original.Influence?.Trust.Head ?? power.Legitimacy;
                    g = g with
                    {
                        Crown = null,
                        Restoration = new(date, Math.Clamp(.55 * prior + .22 * g.Organization, 12, 45),
                            abolished.Rule == SuccessionLaw.ExOfficio ? SuccessionLaw.Elective : abolished.Rule)
                    };
                }
                else if (g.Restoration is { } memory && date.Month == 1)
                {
                    var target = .34 * (100 - power.Legitimacy) + .25 * g.Protest + (g.Suspended ? 12 : 0);
                    var score = Move(memory.Support, target, .07);
                    g = g with { Restoration = memory with { Support = score } };
                }
                return;
            }
            var court = new RoyalCourt(g.Influence?.Trust.Head ?? power.Legitimacy, g.ArmyLoyalty,
                g.Protest, drafting && power.CharterMonths >= 42, input.JointAccession);
            var outcome = law.SharedHouse != null && input.SharedCrown != null ? input.SharedCrown :
                CrownCalendar.Review(law, g.Crown, court, date, key => Draw("crown/" + key));
            var throne = outcome.State;
            var sovereign = g.Charter.SovereignExecutive;
            g = g with { Crown = throne, Restoration = null };
            if (outcome.Reason != null) Record(outcome.Reason, "royal_succession");
            if (outcome.Changed && throne.Regency == Regency.Minority)
                Record("Regency began", "royal_succession");
            if (g.Suspended) return;
            if (outcome.Changed || original.Suspended && throne.Acceded is { } since &&
                result.ParliamentaryOffices?.HeadOfState.InOfficeSince < since)
            {
                var royal = new ParliamentaryOfficeholder(null, throne.Acceded ?? date);
                if (result.ParliamentaryOffices is { } cabinet)
                    result = result with { ParliamentaryOffices = cabinet with { HeadOfState = royal } };
                if (sovereign && outcome.Changed)
                    result = result with { NationalOffice = royal, GovernmentTerm = result.GovernmentTerm + 1 };
            }
            if (sovereign)
            {
                var life = result.Politics!;
                var before = life.Power;
                var leader = before.Leader with
                {
                    Name = throne.Regency == Regency.None ? "Crown" : "Regency council",
                    Age = throne.Age,
                    Health = throne.Health,
                    Experience = outcome.Changed ? Clamp(12 + .64 * throne.Age) : before.Leader.Experience
                };
                var disputed = throne.Regency == Regency.Disputed;
                var government = before with
                {
                    Leader = leader,
                    Contest = null,
                    Stability = Clamp(before.Stability - (disputed ? 4 : throne.Regency == Regency.Interregnum ? 2 : 0)),
                    Legitimacy = Clamp(before.Legitimacy - (disputed ? 2 : 0) +
                        (outcome.Changed ? .08 * ((throne.CouncilSupport ?? 58) - before.Legitimacy) : 0))
                };
                result = result with { Politics = life with { Power = government } };
                if (disputed) g = g with
                {
                    Protest = Clamp(g.Protest + 2.2),
                    OfficerAmbition = Clamp(g.OfficerAmbition + 1)
                };
            }
            if (!replaced && !decision && !drafting && date.Month == 1 && g.Cooldown == 0 &&
                law.Rule != SuccessionLaw.ExOfficio && throne.Regency == Regency.None)
                CrownPowers();
        }

        private void CrownPowers()
        {
            if (country.DeploymentMandate != null) return;
            var rules = g.Charter!;
            var sitting = result.Assembly is { Constituent: false, Provisional: false } house &&
                PoliticalBallots.Occupied(house) > 0;
            var adjustment = CrownAdjustment(g, Axes, power, sitting, Draw("royal settlement"));
            if (adjustment == 0) return;
            var transfer = adjustment < 0;
            var powerAfter = rules.HeadPower + adjustment;
            var revised = rules with { HeadPower = powerAfter };
            if (transfer && rules.Executive == ExecutiveModel.Royal && powerAfter <= 30 && Axes.Competition >= 42)
            {
                revised = revised with
                {
                    Executive = ExecutiveModel.Parliamentary,
                    Articles = new(Assent: AssentRule.Formal, Dissolution: DissolutionRule.FailedConfidence)
                };
                g = g with
                {
                    Charter = revised,
                    Form = revised.Form,
                    System = revised.System,
                    Authority = "Constitutional monarchy"
                };
                if (result.ElectionCycle == null || result.NextElection == DateOnly.MaxValue) LaunchElections();
                Record("Cabinet became accountable to parliament", "constitutional_change");
            }
            else
            {
                g = g with { Charter = revised, Form = revised.Form };
                Record(transfer ? "Royal powers curtailed" : "Royal powers expanded", "constitutional_change");
            }
            Shift(0, 0, transfer ? .6 : -.6);
        }
    }
}
