using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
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
            var rules = g.Charter!;
            var support = g.Influence?.Trust.Head ?? power.Legitimacy;
            var restraint = .38 * Axes.ExecutiveChecks + .24 * Axes.Competition +
                .22 * power.ReformPressure + .16 * g.Organization;
            var central = .45 * support + .26 * g.SecurityLoyalty + .29 * (100 - Axes.ExecutiveChecks);
            var gap = restraint - central;
            if (Math.Abs(gap) < 14 || Draw("royal settlement") > Math.Min(.28, Math.Abs(gap) / 220)) return;
            // Procedural ratification protects ceremonial monarchies from an
            // automatic drift toward executive rule after a popular accession.
            var transfer = gap > 0;
            if (!transfer && (Axes.ExecutiveChecks >= 62 || !g.Democracy && g.Resilience > 85)) return;
            if (transfer && (rules.HeadPower <= 4 || result.Assembly == null)) return;
            var step = Math.Clamp((int)(Math.Abs(gap) / 10), 1, 4);
            var powerAfter = Math.Clamp(rules.HeadPower + (transfer ? -step : step), 2, 98);
            if (powerAfter == rules.HeadPower) return;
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
