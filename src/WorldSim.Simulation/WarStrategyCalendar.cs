using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Only interstate wars have national mandates. Insurgencies retain their factional peace process.
internal sealed class WarStrategyCalendar(Scenario scenario)
{
    private readonly Dictionary<string, long> population = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.Sum(r => r.Population));
    private readonly Dictionary<string, long> residents = scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id, r => r.Population);
    private readonly ILookup<string, string> neighbours = Borders(scenario);
    private static ILookup<string, string> Borders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.FleetOnly && !l.SeaCrossing)
            .SelectMany(l => new[] { (owners[l.From], owners[l.To]), (owners[l.To], owners[l.From]) })
            .Where(x => x.Item1 != x.Item2).Distinct().ToLookup(x => x.Item1, x => x.Item2);
    }

    internal static bool MaritimeObjective(double fleet, double rival, bool lift, bool border, bool maritimeClaim) =>
        fleet >= 1 && (maritimeClaim || !border && lift && fleet >= Math.Max(2, rival * .35));

    private static double Points(double x) => Math.Clamp(x, 0, 100);
    private static double Strength(DefenseState? force) => (force?.ActivePersonnel ?? 0) *
        (.2 + .008 * (force?.Readiness ?? 0)) * (.35 + .65 * (force?.Stores?.Availability ?? 1));
    private static double Output(CountryState c) => c.Development?.Observation.RealOutputUsd ?? 0;
    private static double Debt(CountryState c) => c.Development?.Observation is { NominalOutputUsd: > 0 } o
        ? 100 * o.DebtUsd / (12 * o.NominalOutputUsd) : 0;
    private double Draw(string key, DateOnly on, string purpose) => RandomEventCalendar.Sample(scenario.EventSeed, on, key, purpose);

    internal static double Feasibility(DefenseState? own, DefenseState? enemy, bool reach, int allies, int opposition, bool ongoing = false)
    {
        if ((ongoing ? own?.Governance?.CanContinue : own?.Governance?.CanAuthorize) == false || Strength(own) <= 0) return 0;
        var a = Math.Sqrt(Strength(own)) * (1 + Math.Min(.6, allies * .1));
        var b = Math.Sqrt(Strength(enemy)) * (1 + Math.Min(.8, opposition * .1));
        return 100 * a / (a + b) * (reach ? 1 : .22);
    }

    private static double Quality(SecurityState state, string id, string enemy)
    {
        var service = state.Intelligence?.FirstOrDefault(s => s.CountryId == id);
        return Points((service?.Quality ?? 40) + .2 * (service?.Reports.Where(r => r.Subject == enemy)
            .Select(r => r.Confidence).DefaultIfEmpty().Max() ?? 0));
    }

    internal double Assessment(string actor, string other, bool reach, SecurityState state,
        Dictionary<string, DefenseState> forces, DateOnly date)
    {
        var allies = state.DefensePacts ?? [];
        int Backing(string id) => allies.Where(p => p.DissolvedOn == null && p.Since <= date && p.Members.Contains(id)).SelectMany(p => p.Members)
            .Where(m => m != id && m != actor && m != other).Distinct().Count();
        // Misjudgements persist through repeated weekly meetings. Limited intelligence
        // increases the range in either direction.
        var quality = Quality(state, actor, other);
        var margin = (100 - quality) * .55;
        var quarter = new DateOnly(date.Year, 1 + 3 * ((date.Month - 1) / 3), 1);
        return Points(Feasibility(forces.GetValueOrDefault(actor), forces.GetValueOrDefault(other), reach,
            0, Backing(other)) + margin * (Draw(actor + "/" + other, quarter, "war assessment") - .5));
    }

    internal DisputeState Review(DisputeState war, SecurityState state, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (war.Initiator == null || war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null || war.SideA == war.SideB) return war;
        var history = war.Chronicle ?? new(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []);
        var prior = history.Strategy;
        var surrender = war.Surrender?.SignedOn == date;
        var due = (surrender || date.Day == 1) && prior?.Reviewed != date && prior?.Accepted != true;
        var members = war.Members().ToDictionary(p => p.CountryId, p => p.Ally);
        members[war.SideA] = war.SideA;
        members[war.SideB] = war.SideB;
        if (!due && prior != null && prior.Members.Count(p => p.Left == null) == members.Count &&
            prior.Members.All(p => p.Left != null || members.GetValueOrDefault(p.Country) == p.Side)) return war;
        var mandates = ImmutableArray.CreateBuilder<WarMandate>();
        var declarations = war.Partners ?? [];
        var conflict = war.ActiveWarId ?? war.Id;
        var inCrisis = state.NuclearAffairs?.Crises.Any(c => c.DisputeId == war.Id && c.ResolvedOn == null) == true;
        var major = (forces.GetValueOrDefault(war.SideA)?.ActivePersonnel ?? 0) >= 500000 &&
            (forces.GetValueOrDefault(war.SideB)?.ActivePersonnel ?? 0) >= 500000;
        var areas = ConflictArea.ByPair[BilateralDiplomacy.Key(war.SideA, war.SideB)];
        bool Contested(BattleState b) => areas.Any(a => a.Region == b.RegionId && a.OpeningControl is > 0 and < 100);
        var main = war.Battles.FirstOrDefault(b => b.LocalParties == null && (b.Administrator != war.Initiator || Contested(b)));
        var area = areas.FirstOrDefault(a => a.Region == main?.RegionId) ?? areas.FirstOrDefault(a => a.Maritime);
        var naval = area?.Maritime == true;
        var region = main?.RegionId ?? area?.Region;
        // A counterattack opens a new battle with the occupier as administrator.
        // Compare today's control with the original holder, once per region.
        var latest = war.Battles.GroupBy(b => b.RegionId)
            .Select(g => g.Last() with { Administrator = g.First().Administrator }).ToArray();
        var territory = latest.Where(b => b.LocalParties == null).ToArray();
        double Loss(string id) => latest.Where(b => b.Administrator == id).Select(b => Control(b, id == (b.LocalParties?.SideA ?? war.SideA) ? war.SideB : war.SideA))
            .DefaultIfEmpty().Max();
        double Control(BattleState b, string side) => b.Line is { } line
            ? 100 * (side == war.SideA ? line.ControlA : line.ControlB) : Points(b.Score * (side == war.SideA ? 1 : -1));
        var old = (prior?.Members ?? []).ToDictionary(m => m.Country);
        foreach (var m in old.Values.Where(m => !members.ContainsKey(m.Country)))
            mandates.Add(m.Left == null ? m with { Left = date, Position = "Withdrawn" } : m);
        foreach (var (id, side) in members.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var enemy = side == war.SideA ? war.SideB : war.SideA;
            var govt = countries[id];
            var opponent = countries[enemy];
            var force = forces.GetValueOrDefault(id);
            var rival = forces.GetValueOrDefault(enemy);
            var attack = side == war.Initiator;
            var partner = id != side;
            var joint = declarations.Any(p => p.CountryId == id && p.JointDeclaration);
            var regime = govt.Politics?.Power?.Regime;
            var allies = members.Count(p => p.Value == side) - 1;
            var invaded = latest.Any(b => b.Administrator == id && b.ActiveDays > 0 &&
                (b.ClosedOn == null || Control(b, enemy) > 0) && (!attack || !Contested(b)));
            var danger = Loss(id);
            var exposure = Points(latest.Where(b => b.Administrator == id).Sum(b => Control(b, side == war.SideA ? war.SideB : war.SideA) *
                    residents.GetValueOrDefault(b.RegionId) * (areas.FirstOrDefault(a => a.Region == b.RegionId)?.Share ?? 1)
                    / Math.Max(1d, population.GetValueOrDefault(id))));
            var entry = old.GetValueOrDefault(id);
            if (entry == null || entry.Left != null)
            {
                var border = neighbours[id].Any(n => members.GetValueOrDefault(n) == enemy);
                var lift = OverseasCalendar.CanLift(scenario, id);
                var feasible = Assessment(id, enemy, border || main != null || naval || lift, state, forces, date);
                var existential = !attack && !partner && (Microstates.Invaded(war) ||
                    Strength(rival) > Math.Max(1, Strength(force)) * 6 && main != null);
                var grievance = war.Politics?.Cause ?? "";
                string objective = (partner && !joint, attack) switch
                {
                    (true, _) when invaded => "Defend territory",
                    (true, true) when grievance.Contains("economic", StringComparison.OrdinalIgnoreCase) => "Economic concessions",
                    (true, true) when feasible >= 55 && allies > 1 => "Regional influence",
                    (true, _) => "Protect ally",
                    (_, false) => existential ? "National survival" : "Defend territory",
                    _ when feasible < 22 => "Limited action",
                    _ when grievance.Contains("economic", StringComparison.OrdinalIgnoreCase) => "Economic concessions",
                    _ when partner && border => "Regional influence",
                    _ when (naval || partner && major && main == null) && force != null &&
                        MaritimeObjective(OverseasCalendar.Fleet(force), rival == null ? 0 : OverseasCalendar.Fleet(rival),
                            lift, border, naval) => "Maritime dominance",
                    _ when partner && main == null => lift ? "Weaken opponent" : "Limited action",
                    _ when area?.Kind == "Resources" => "Resource access",
                    _ when area?.Kind == "Community" => "Unification",
                    _ when main != null => "Territorial control",
                    _ when major => "Weaken opponent",
                    _ when war.Politics?.GoalA == CivilTransition.Change && side == war.SideA ||
                        war.Politics?.GoalB == CivilTransition.Change && side == war.SideB => "Regime change",
                    _ when feasible > 80 => "Capitulation",
                    _ when grievance.Contains("alliance", StringComparison.OrdinalIgnoreCase) => "Regional influence",
                    _ => "Limited action"
                };
                double priority = existential ? 100 : partner && !joint ? 57 :
                    objective == "Limited action" ? 36 : major ? (attack ? 85 : 94) : naval ? 54 : attack ? 68 : 82;
                var secondAim = attack ? (naval ? "Limited action" : "Reduce threat") : partner ? "Defend territory" : "Restore borders";
                entry = new(id, side, partner ? declarations.FirstOrDefault(p => p.CountryId == id)?.On ?? date : war.WarSince.Value,
                        new(force?.ActivePersonnel ?? 0, Output(govt), Strength(rival),
                    Output(opponent), opponent.Politics?.Power?.Regime, Debt(govt), allies), govt.GovernmentTerm, regime,
                    new(objective, objective is "Territorial control" or "Resource access" or "Unification" ? region : null, priority, 0),
                    new(secondAim, null, priority * .55, 0), Points(.6 * govt.GovernmentSupport + (attack ? 24 : 38)),
                    Minimum: 50 + priority * .3, PrestigeCost: priority * .15);
                mandates.Add(entry);
                continue;
            }
            if (!due) { mandates.Add(entry); continue; }


            // At scenario opening the first published output may only arrive next month.
            var start = entry.Entry with
            {
                Output = entry.Entry.Output > 0 ? entry.Entry.Output : Output(govt),
                DebtRatio = entry.Entry.Output > 0 ? entry.Entry.DebtRatio : Debt(govt),
                EnemyOutput = entry.Entry.EnemyOutput > 0 ? entry.Entry.EnemyOutput : Output(opponent),
                EnemyRegime = entry.Entry.EnemyRegime ?? opponent.Politics?.Power?.Regime
            };
            var baseStrength = Math.Max(1, start.EnemyStrength);
            var weakening = Points(100 * (1 - Strength(rival) / baseStrength));
            var enemyContraction = start.EnemyOutput <= 0 ? 0 : Points(100 * (1 - Output(opponent) / start.EnemyOutput));
            var balance = (war.Campaign?.ForMember(id).SeaBalance ?? 0) * (attack ? 1 : -1);
            var fought = history.FirstContact.HasValue;
            var navalDays = war.Campaign?.MaritimeDays ?? history.SeaContactDays;
            var alliedControl = Points(100 - Loss(side));
            var days = history.Days;
            var flank = side == war.SideA;
            double Progress(WarObjective goal)
            {
                var captured = territory.Where(b => (b.Administrator == enemy || Contested(b) && b.ActiveDays > 0) &&
                    (goal.Region == null || b.RegionId == goal.Region))
                    .Select(b => Control(b, side)).DefaultIfEmpty().Max();
                return Points(goal.Goal switch
                {
                    "National survival" => govt.Institutions?.HasState == false ? 0 : 100 - exposure,
                    "Defend territory" => 100 - .55 * danger - .45 * exposure,
                    "Restore borders" when goal.Region != null => latest.Where(b => b.RegionId == goal.Region)
                        .Select(b => Control(b, side)).DefaultIfEmpty(alliedControl).Max(),
                    "Protect ally" or "Restore borders" => alliedControl,
                    "Territorial control" or "Unification" or "Resource access" => captured,
                    "Regime change" => ChangedRegime(start.EnemyRegime, opponent.Politics?.Power?.Regime) ? 100 : weakening,
                    "Capitulation" => war.Surrender?.Country == enemy && war.Surrender.SignedOn != null ? 100 : captured * .7,
                    "Reduce threat" => weakening * 2.5,
                    "Weaken opponent" => weakening * 2 + enemyContraction * 1.5,
                    "Maritime dominance" => Math.Min(1, navalDays / 20d) * (45 + 65 * balance),
                    "Regional influence" => (start.Allies < allies ? 30 : 0) + weakening + captured * .55,
                    "Economic concessions" => (scenario.Security?.Sanctions ?? []).Any(s => s.Target == id && s.Issuer == enemy &&
                        (state.Sanctions ?? []).Any(r => r.Id == s.Id && r.ImplementedOn != null && r.EndedOn == null)) ? 0 :
                        Math.Max(0, 100 - (war.Politics?.Pressure ?? 100)),
                    _ => Math.Min(65, days * 2) + weakening * 4 + captured * .35
                });
            }

            var primary = entry.Primary;
            var secondary = entry.Secondary;
            // The defender can direct its own reserves to an invaded region.
            // A counterstroke reduces the threat without creating a claim.
            if (!attack && WarEffort.Level(war) >= .6 && secondary.Goal is "Restore borders" or "Defend territory" or "Reduce threat")
            {
                var threatened = latest.Where(b => b.Administrator == id && b.ActiveDays > 0 &&
                    (b.ClosedOn == null || Control(b, enemy) > 0))
                    .OrderByDescending(b => Control(b, enemy) * Math.Sqrt(Math.Max(1, residents.GetValueOrDefault(b.RegionId))))
                    .ThenBy(b => b.RegionId, StringComparer.Ordinal).FirstOrDefault();
                var counter = latest.FirstOrDefault(b => b.ClosedOn == null && b.Administrator != id &&
                    war.Opposes(id, b.Administrator) &&
                    (flank ? b.LocalParties?.SideA ?? war.SideA : b.LocalParties?.SideB ?? war.SideB) == id);
                if (threatened != null) secondary = new("Restore borders", threatened.RegionId, 85, 0);
                else if (counter != null) secondary = new("Reduce threat", counter.RegionId, 60, 0);
                else if (secondary.Region != null) secondary = new(partner ? "Defend territory" : "Restore borders", null, 50, 0);
            }
            var governmentChanged = entry.Term != govt.GovernmentTerm || ChangedRegime(entry.Regime, regime);
            var progress = Progress(primary);
            var gain = progress - primary.Progress;
            var stalled = fought && progress < entry.BestProgress + 3 && progress < 90 ? entry.StalledMonths + 1 : 0;
            var people = Math.Max(1, govt.Development?.Observation.Population ?? population.GetValueOrDefault(id));
            var losses = Points(1000d * (entry.Killed + .35 * entry.Wounded) / Math.Max(1, start.Personnel));
            var civilians = Points(100000d * entry.CivilDeaths / people);
            var contraction = start.Output <= 0 ? 0 : Points(400 * (1 - Output(govt) / start.Output));
            var finances = Points(3 * (Debt(govt) - start.DebtRatio) +
                100 * (govt.Budget?.PaymentArrears ?? 0) / Math.Max(1, govt.Budget?.Revenue ?? 0));
            var supply = force?.DeploymentSupply?.Regions.Where(r => r.Personnel > 0).ToArray() ?? [];
            var coverage = supply.Length == 0 ? 1 : supply.Sum(r => r.Coverage * r.Personnel) / supply.Sum(r => (double)r.Personnel);
            var shortage = Points(100 * (1 - (force?.Stores?.Availability ?? 1)) + Math.Max(0, 40 - (force?.Readiness ?? 50)));
            var instability = Points(100 - (govt.Politics?.Power?.Stability ?? govt.GovernmentSupport));
            var pressure = Strain(losses, contraction, shortage, 100 - entry.Support, danger, civilians, finances,
                100 * (1 - coverage), instability, Math.Min(100, stalled * 5));
            var tempo = history.QuietDays >= 30 ? 0 : Math.Clamp((force?.Service?.ActiveDays ?? 0) / 18d, 0, 1);
            var threat = WarDynamics.Threat(exposure, invaded, weakening: 1 - (force?.ActivePersonnel ?? 0) /
                Math.Max(1d, start.Personnel), survival: primary.Goal == "National survival", danger);
            pressure = CampaignModel.Endurance(pressure, entry.Support / 100, primary.Priority / 100d, CampaignTuning.Default);
            var fatigue = Points(entry.Exhaustion + (tempo > 0 ? (.045 + .065 * tempo) * pressure :
                history.QuietDays >= 30 ? -1.5 : .018 * pressure));
            var radical = Points(.9 * entry.Radicalization + .12 * civilians + .075 * danger + (invaded && tempo > 0 ? 2 : 0));
            var optimism = Math.Clamp(.66 * entry.Optimism + (primary.Progress > 0 ? .4 * gain : 0), -22, 22);
            var propaganda = WarDynamics.Messaging(entry, threat, tempo, govt.Politics?.Power?.Competition ?? 50);
            var support = Points(.8 * entry.Support + .2 * govt.GovernmentSupport + .08 * optimism + .035 * radical +
                (invaded ? 2 : 0) + propaganda * (2.5 - .045 * losses - .02 * civilians) - .055 * fatigue - .035 * losses - Math.Min(1.6, stalled * .07));
            var competition = Points(govt.Politics?.Power?.Competition ?? 50) / 100;
            var prestige = Math.Max(0, primary.Priority * (.23 - .1 * competition) * (1 - progress / 100));
            var lostAllies = Math.Max(0, start.Allies - allies);
            var revised = primary;
            if (invaded && (exposure >= 35 || threat >= .8) && primary.Goal != "National survival")
                revised = new("National survival", null, 100, 0);
            else if (invaded && partner && primary.Goal == "Protect ally")
                revised = new("Defend territory", null, 94, 0);
            else if (attack && primary.Goal != "National survival" && progress < 65 && primary.Priority > 45 && (fatigue >= 55 ||
                governmentChanged && support < 45 || stalled >= 12 && lostAllies > 0))
                revised = new("Limited action", null, 40, 0);
            else if (attack && primary.Goal == "Limited action" && progress >= 90 && support >= 65 && fatigue < 20 &&
                entry.Revisions == 0 && territory.Any(b => b.Administrator == enemy && Control(b, side) > 60))
                revised = new("Territorial control", territory.First(b => b.Administrator == enemy && Control(b, side) > 60).RegionId, 68, 0);
            else if (attack && side == war.Initiator && war.Politics is { } politics &&
                (flank ? politics.GoalA : politics.GoalB) == CivilTransition.Change && entry.Revisions == 0 && !major)
                revised = new("Regime change", null, 76, 0);
            if (revised != primary)
            {
                secondary = primary;
                progress = Progress(revised);
                stalled = 0;
                events.Add(new($"{date:yyyyMMdd}/mandate/{conflict}/{id}", "war_objective", date, id, revised.Region,
                    "War aims revised", revised.Goal, null, PartnerCountryId: enemy));
            }
            var quality = Quality(state, id, enemy);
            var bias = (Draw(conflict + id, entry.Joined, "campaign bias") - .5) * .32 +
                (Draw(conflict + id, date, "field reports") - .5) * .23;
            var perceived = Points(progress + (100 - quality) * bias + optimism * .55);
            var sovereign = !partner || joint;
            var attainable = Feasibility(force, rival, main != null || naval || war.Campaign != null, allies, members.Count - allies - 2, ongoing: true);
            var prospects = Math.Max(0, attainable - stalled * 2.2 + optimism + (perceived - progress));
            var stranded = attack && WarEffort.Stranded(war, date) && progress < 75 &&
                (support < 25 || fatigue >= 32 || force?.Governance?.CanAuthorize == false) &&
                (primary.Goal != "Maritime dominance" || balance <= 0);
            var repulsed = attack && history.QuietDays >= 180 && stalled >= 6 && progress < 10 &&
                primary is { Goal: "Territorial control", Region: not null } &&
                war.Campaign == null && war.Battles.All(b => b.ClosedOn != null) &&
                territory.Any(b => b.RegionId == primary.Region && b.ActiveDays > 0 &&
                    b.Score == (side == war.SideA ? -100 : 100));
            var mandateStalled = stranded || WarEffort.MandateStalled(war, force, date);
            var blocked = repulsed || mandateStalled || fought && stalled >= 6 && (prospects < 20 ||
                primary.Goal == "Maritime dominance" && navalDays >= 20 && balance <= 0 && stalled >= 12);
            var unable = surrender && war.Surrender?.Country == id || force?.Governance?.CanContinue == false || force?.ActivePersonnel == 0 || govt.Institutions?.HasState == false;
            var victory = fought && perceived >= 85 && (attack || danger < 10);
            var sustain = force?.Sustainment;
            var attrition = sustain == null ? 0 : 1 - (sustain.ShellCoverage + sustain.FuelCoverage + sustain.PartsCoverage) / 3;
            var operationalCost = 9 * attrition + 7 * (sustain?.TransportLoad ?? 0) + 4 * (1 - (sustain?.Officers ?? 1));
            var escalation = Math.Max(0, (rival?.Sustainment?.Alert ?? 0) - 1) * (attack ? 2 : 1);
            var resourcesStrained = sustain != null && (attrition >= .45 || sustain.Officers < .4);
            var pressureToSettle = operationalCost + escalation + fatigue * .72 + Math.Max(0, 50 - support) * (.28 + competition * .55) +
                (governmentChanged ? 12 : 0) + (inCrisis ? 25 : 0) + Math.Min(18, lostAllies * 6) +
                (blocked ? 8 + Math.Min(24, stalled * .8) : 0);
            // A stalled offensive still needs a reason to concede. Quiet days alone are insufficient.
            var open = resourcesStrained && stalled >= 3 && fatigue >= 32 || repulsed || !attack || !sovereign || unable || mandateStalled && (support < 45 || fatigue >= 30) || victory || fatigue >= 55 || inCrisis ||
                governmentChanged && support < 45 || blocked && (support < 20 || fatigue >= 32 || lostAllies > 0 ||
                    stalled >= 12 && support < (major ? 35 : 50)) ||
                revised.Priority <= 45 && perceived >= 60;
            if (WarDynamics.HoldOut(revised, attack && sovereign, progress, threat, fatigue, support, history, coverage)
                && !resourcesStrained && !unable && !inCrisis && !mandateStalled && !governmentChanged && !surrender) open = false;
            var demand = revised.Priority * (1 - perceived / 100) * .32 + prestige * .6 +
                .12 * radical + .14 * optimism - pressureToSettle;
            var minimum = unable ? 0 : Points(50 + demand - (victory ? 9 : 0));
            var willingness = unable ? 100 : Points(50 - demand + (victory ? 25 : 0) +
                (Progress(secondary) - 50) * .09 + (history.QuietDays >= 60 ? 10 : 0) +
                (war.MediationOfferedOn != null ? 5 : 0) + (sovereign ? 0 : 6));
            if (open && blocked && !victory)
            {
                minimum = Math.Min(50, minimum);
                willingness = Math.Max(50, willingness);
            }
            var position = surrender && war.Surrender?.Country == id ? "Capitulation" : unable ? "Unable to continue" : victory ? "Objective reached" : fatigue >= 55 ? "Exhaustion" :
                blocked ? "Stalled campaign" : governmentChanged ? "New government" : inCrisis ? "Escalation risk" :
                open && willingness >= 45 ? "Seek a settlement" : "Continue fighting";
            mandates.Add(entry with
            {
                Entry = start with { Allies = Math.Max(start.Allies, allies) },
                Term = govt.GovernmentTerm,
                Regime = regime ?? entry.Regime,
                Primary = revised with { Progress = progress },
                Secondary = secondary with { Progress = Progress(secondary) },
                Support = support,
                Threat = threat,
                Propaganda = propaganda,
                WarEconomy = WarDynamics.Conversion(entry, threat, history, coverage, finances, support),
                OfficerShortage = WarDynamics.Shortage(entry, force, history.Days),
                Exhaustion = fatigue,
                MilitaryStrain = Points(.5 * losses + .3 * shortage + 20 * (1 - coverage)),
                EconomicStrain = Points(.5 * contraction + .5 * finances),
                PoliticalStrain = Points(.5 * instability + .5 * (100 - support)),
                ContinueUntil = force?.Governance?.CanContinue == false || fatigue >= 75 || support < 35 ||
                    entry.Left != null || progress >= 95 ? null :
                    force?.Governance?.CanAuthorize != false ? date.AddDays(Math.Min(120, DateOnly.MaxValue.DayNumber - date.DayNumber)) : entry.ContinueUntil,
                Optimism = optimism,
                Radicalization = radical,
                PrestigeCost = prestige,
                StalledMonths = stalled,
                Revisions = entry.Revisions + (revised == primary ? 0 : 1),
                Perceived = perceived,
                BestProgress = revised == primary ? Math.Max(entry.BestProgress, progress) : progress,
                OpenToPeace = open,
                Willingness = willingness,
                Minimum = minimum,
                Position = position
            });
        }
        var council = (prior ?? new(date, [], [])) with { Members = mandates.ToImmutable(), Reviewed = due ? date : prior?.Reviewed ?? date };
        if (scenario.Id == "world-2000" && war.Initiator != null)
            council = council with
            {
                Scale = WarEffort.Classify(council, history.Days,
                war.Battles.Count(b => b.ClosedOn == null && b.CeasefireUntil == null),
                council.Members.Any(m => m.Left == null && m.Country == m.Side && m.Threat >= .8) ||
                war.Surrender is { TerritoryLost: > .3 } || war.Surrender is { PopulationLost: > .3 })
            };
        council = council with { Character = WarDynamics.Character(war, council, history) };
        if (due && !surrender && prior != null && history.FirstContact != null && war.Initiator != null)
            council = Bargain(war, history, council, date, events, Draw(conflict, date, "truce breach"));
        return war with { Chronicle = history with { Strategy = council } };
    }

    // Power can first be published several weeks after a scenario opens.
    // The first observation establishes the baseline for both sides.
    internal static bool ChangedRegime(string? previous, string? current) =>
        previous != null && current != null && previous != current;

    internal static double Strain(double losses, double contraction, double stores, double opposition, double territory,
        double civilians, double finances, double supply, double instability, double stalled) =>
        .20 * losses + .15 * contraction + .12 * stores + .12 * opposition + .10 * territory +
        .08 * civilians + .08 * finances + .05 * supply + .05 * instability + .05 * stalled;


    internal static WarStrategy Bargain(DisputeState war, ConflictHistory history, WarStrategy council,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, double incident = 1)
    {
        if (council.Accepted) return council;
        if (history is { ConsentA: 100, ConsentB: 100, Rounds: >= 2 } && CoalitionSettlement.Approved(war))
            return council with { Accepted = true, AcceptedOn = history.LastContact ?? date, FrozenSince = null };
        var active = council.Members.Where(m => m.Left == null).ToArray();
        var a = active.Single(p => p.Country == war.SideA);
        var b = active.Single(p => p.Country == war.SideB);
        var split = active.Average(m => Math.Abs(m.Willingness - (m.Side == war.SideA ? a : b).Willingness));
        var last = council.Bids.LastOrDefault();
        var author = last == null ? (a.Willingness >= b.Willingness ? a : b) : last.Author == a.Country ? b : a;
        // A 50/50 offer restores the status quo. Concessions are limited to funded reparations.
        var lower = Math.Max(30, a.Minimum);
        var upper = Math.Min(70, 100 - b.Minimum);
        // Only demonstrated gains can justify an indemnity. Simply retaining one's borders earns none.
        double Leverage(WarMandate m) => m.Side != war.Initiator ? 0 :
            Math.Clamp((m.Primary.Progress - 50) * .4, 0, 20);
        var overlap = lower <= upper && lower <= 50 + Leverage(a) && upper >= 50 - Leverage(b);
        var compromise = overlap ? Math.Clamp(50, lower, upper) :
            Math.Clamp(author == a ? lower : upper, 30, 70);
        var share = last != null && !overlap ? .8 * compromise + .2 * last.ShareA : compromise;
        var emergency = a.Position == "Unable to continue" || b.Position == "Unable to continue";
        if (emergency) share = 50;
        var observers = history.Grievance > 40 || war.MediationOfferedOn != null || last?.Observers == true;
        var amount = Math.Abs(share - 50) * history.CostUsd * .006;
        var payer = amount < .001 ? null : share > 50 ? war.SideB : war.SideA;
        var partners = war.Members().Where(p => p.JointPeace || p.JointDeclaration).Select(p => p.CountryId).ToHashSet();
        var accept = last != null && (emergency || overlap && a.OpenToPeace && b.OpenToPeace &&
            a.Willingness >= 45 && b.Willingness >= 45 &&
            active.Where(m => partners.Contains(m.Country)).All(m => m.OpenToPeace && m.Willingness >= 40));
        var status = accept ? "Accepted" : last == null ? "Proposal" : "Counterproposal";
        var bids = council.Bids.Add(new(date, author.Country, share, observers, payer == null ? 0 : amount, payer, status));
        var frozen = council.FrozenSince;
        var reopened = council.Reopenings;
        var breach = frozen != null && date.DayNumber - frozen.Value.DayNumber >= 90 &&
            incident < .015 + history.Grievance * .0004 && active.Any(m => m.Exhaustion < 50 && !m.OpenToPeace);
        if (frozen != null && (accept || breach || history.QuietDays < 30 ||
            a.Position == "New government" || b.Position == "New government"))
        {
            if (!accept) reopened++;
            frozen = null;
        }
        else if (!accept && frozen == null && history.QuietDays >= 180) frozen = date;
        if (last == null || accept || frozen != council.FrozenSince)
            events.Add(new($"{date:yyyyMMdd}/offer/{war.ActiveWarId ?? war.Id}", "war_talks", date, author.Country, null,
                frozen != null ? "Frozen" : !accept && reopened > council.Reopenings ? "Ceasefire broken" : status, war.Name, null, PartnerCountryId: author == a ? war.SideB : war.SideA));
        return council with
        {
            Reviewed = date,
            Accepted = accept,
            AcceptedOn = accept ? date : null,
            Disagreement = split,
            FrozenSince = frozen,
            Reopenings = reopened,
            Bids = bids.Length > 24 ? bids.RemoveAt(0) : bids
        };
    }

    // Redistribute the existing request across active offensive fronts. Never borrow
    // garrisons, divert a returning unit, or create personnel by changing a war aim.
    internal static double Commitment(DisputeState war, BattleState battle, DisputeDefinition input,
        string country, double requested, DefenseState? force, DateOnly date)
    {
        if (war.Battles.Length < 2 || battle.LocalParties != null || battle.Administrator == country ||
            Target(war, country) is not { } target || force == null ||
            !DeploymentLogistics.CanDeploy(force, target, date)) return requested;
        var side = country == war.SideA ? ConflictSide.A : ConflictSide.B;
        var eligible = war.Battles.Where(b => b.LocalParties == null && b.Administrator != country &&
            b.ClosedOn == null && b.CeasefireUntil == null && !b.Suspended &&
            b.Line?.Side(side) is not ({ Isolation: > 0 } or { Delivery: < .3 } or { Routes: 0 })).ToArray();
        if (eligible.Length < 2 || !eligible.Any(b => b.Id == battle.Id) || !eligible.Any(b => b.RegionId == target))
            return requested;
        double Share(BattleState b)
        {
            var front = FieldOperations.Front(input, b.RegionId);
            return country == war.SideA ? front.ParticipationA : front.ParticipationB;
        }
        var total = eligible.Sum(Share);
        var focused = eligible.Where(b => b.RegionId == target).Sum(Share);
        if (focused <= 0 || total <= focused) return requested;
        var shift = Math.Min(Math.Max(0, 1 - focused),
            Math.Min((total - focused) / 3, focused * (total - focused) / (total + focused)));
        return requested * (battle.RegionId == target ? 1 + shift / focused : 1 - shift / (total - focused));
    }

    internal static bool Secured(DisputeState war) => war.Initiator is { } id && Target(war, id) != null &&
        war.Chronicle!.Strategy!.Members.Any(m => m.Country == id && m.Primary.Progress >= 90);

    internal static string? OperationalTarget(DisputeState war, string id)
    {
        var member = war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == id && m.Left == null);
        return member != null && member.Side != war.Initiator ? member.Secondary.Region : Target(war, id);
    }

    internal static string? Target(DisputeState war, string id)
    {
        if (war.Initiator == null || war.Chronicle?.Strategy is not { } strategy) return null;
        var mandate = strategy.Members.FirstOrDefault(m => m.Country == id && m.Left == null);
        if (mandate == null || mandate.Side != war.Initiator) return null;
        var aim = mandate.Primary;
        if (aim.Goal == "Protect ally") aim = strategy.Members.First(m => m.Country == mandate.Side).Primary;
        return aim.Goal is "Territorial control" or "Unification" or "Resource access" ? aim.Region : null;
    }

    internal static bool Paused(DisputeState war) => war.Chronicle?.Strategy is { } strategy &&
        (strategy.FrozenSince != null || strategy.Accepted && CoalitionSettlement.Approved(war));

    internal static DisputeState Votes(DisputeState d, ConflictHistory h, WarStrategy council, CountryState a, CountryState b)
    {
        var left = council.Members.Single(m => m.Country == d.SideA);
        var right = council.Members.Single(m => m.Country == d.SideB);
        var bid = council.Bids.LastOrDefault();
        if (council.Accepted && bid?.Response != "Accepted") bid = null;
        var terms = CampaignEconomy.Terms(d, h, a, b);
        CampaignAim Aim(WarMandate m) => new(m.Primary.Goal, m.Primary.Region, m.Primary.Progress / 100, m.Willingness - 50);
        var consent = council.Accepted;
        double Vote(WarMandate m) => consent ? Math.Max(55, m.Willingness) : Math.Min(99, m.Willingness);
        return d with
        {
            Chronicle = h with
            {
                Rounds = h.Rounds + 1,
                ConsentA = Vote(left),
                ConsentB = Vote(right),
                Grievance = Points(.97 * h.Grievance + (h.QuietDays > 14 ? -1 : 1) + .015 * (left.Radicalization + right.Radicalization))
            },
            Terms = terms with
            {
                SideA = Aim(left),
                SideB = Aim(right),
                Observers = bid?.Observers ?? false,
                Payer = bid?.Payer,
                ReparationsUsd = bid?.ReparationsUsd ?? 0
            }
        };
    }

    internal static WorldState PoliticalCosts(WorldState world)
    {
        if (world.Security == null) return world;
        var costs = new Dictionary<string, double>();
        foreach (var war in world.Security.Disputes.Where(w => w.Initiator != null &&
            (w.PeaceOn == world.Date || w.Partners?.Any(p => p.LeftOn == world.Date) == true)))
        {
            if (war.Chronicle is not { FirstContact: not null, Strategy: { } council }) continue;
            foreach (var m in council.Members)
            {
                if (m.Left < world.Date || m.Joined >= world.Date) continue;
                var exit = war.Partners?.Any(p => p.CountryId == m.Country && p.LeftOn == world.Date) == true;
                if (!exit && war.PeaceOn != world.Date) continue;
                var retreat = m.Primary.Progress < 65 && (m.Side == war.Initiator || m.Primary.Priority >= 90 || exit);
                if (!retreat) continue;
                var penalty = Math.Min(8, .28 * m.PrestigeCost + m.Exhaustion * .04);
                costs[m.Country] = costs.GetValueOrDefault(m.Country) + penalty;
            }
        }
        if (costs.Count == 0) return world;
        var events = world.Events.ToBuilder();
        var countries = world.Countries.Select(c =>
        {
            if (!costs.TryGetValue(c.Id, out var cost)) return c;
            events.Add(new($"{world.Date:yyyyMMdd}/war-cost/{c.Id}", "war_prestige", world.Date, c.Id, null,
                "Loss of prestige", "Unfulfilled war aims weakened the government.", null));
            return c with { GovernmentSupport = Points(c.GovernmentSupport - cost) };
        }).ToImmutableArray();
        return world with { Countries = countries, Events = events.ToImmutable() };
    }
}
