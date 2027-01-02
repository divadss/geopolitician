using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Only interstate wars have national mandates. Insurgencies retain their factional peace process.
internal sealed class WarStrategyCalendar(Scenario scenario)
{
    private readonly Dictionary<string, long> population = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.Sum(r => r.Population));
    private readonly Dictionary<string, long> residents = scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id, r => r.Population);
    private readonly Dictionary<string, double> outputShares = scenario.Countries.SelectMany(c =>
    {
        var total = Math.Max(.001, c.Regions.Sum(r => r.MonthlyOutputMillions));
        return c.Regions.Select(r => (r.Id, Share: r.MonthlyOutputMillions / total));
    }).ToDictionary(x => x.Id, x => x.Share);
    private readonly HashSet<string> capitals = (scenario.CapitalRegions ?? []).ToHashSet();

    private readonly HashSet<string> islandHubs = IslandDefence.Hubs(scenario).Select(x => x.Region).ToHashSet();

    internal static double DefenceProgress(double danger, double exposure, double hubLoss) =>
        Points(100 - .55 * danger - .45 * exposure - .22 * hubLoss);

    internal static bool LostMandate(bool attack, bool survival, int months, double threat, double progress,
        int stalled, double fatigue) =>
        attack && !survival && months >= 2 && threat < .45 && progress < 75 && (stalled >= 3 || fatigue >= 30);

    internal static double Importance(double people, double output, double bases, bool capital, bool overseas) =>
        Math.Clamp((.45 * people + .35 * output + .2 * bases) * (overseas && !capital ? .65 : 1) +
            (capital ? .23 : 0), 0, 1);

    // Local control is a battlefield observation. Occupation requires dislodging
    // the defending formation and holding the ground after the engagement.
    internal static bool ContestedObjective(DisputeState war, string? region) =>
        region != null && war.Battles.Any(b => b.RegionId == region && b.ClosedOn == null &&
            b.Line is { LimitedTheatre: false, Unopposed: false, Left.Engaged: > 0, Right.Engaged: > 0 });

    internal static bool DefendingClaim(DisputeState war, string defender, double support, double exhaustion,
        double militaryStrain, double economy, int stalled)
    {
        if (war.Initiator == null || defender == war.Initiator || support < 25 || exhaustion >= 48 ||
            militaryStrain >= 65 || economy >= 65 || stalled >= 9) return false;
        var target = Target(war, war.Initiator);
        var b = war.Battles.LastOrDefault(b => b.RegionId == target);
        return target != null && b != null && b.Administrator == defender &&
            b.ActiveDays > 0 && b.Line is { LimitedTheatre: false, Sectors.Length: > 0 } line &&
            (defender == war.SideA ? line.ControlB : line.ControlA) >= .15;
    }

    internal static double CurrentControl(BattleState battle, DisputeState war, SecurityState state,
        DateOnly date, string side, string originalSide)
    {
        // A battle is a snapshot. Once adjudicated, the current holder
        // takes precedence, including withdrawal and third-party occupation.
        if (battle.ClosedOn < date && Math.Abs(battle.Score) == 100)
        {
            var holder = state.Occupations?.FirstOrDefault(o => o.RegionId == battle.RegionId)?.Controller ??
                state.Administration?.FirstOrDefault(a => a.RegionId == battle.RegionId)?.Administrator;
            var holdingSide = holder == null ? originalSide :
                war.Members().FirstOrDefault(m => m.CountryId == holder)?.Ally ?? holder;
            if (state.ContestedControl?.Any(r => r.RegionId == battle.RegionId) == true)
                return holdingSide == side ? 80 : 0;
            return holdingSide == side ? 100 : 0;
        }
        return battle.Line is { } line
            ? 100 * (side == war.SideA ? line.ControlA : line.ControlB)
            : Points(battle.Score * (side == war.SideA ? 1 : -1));
    }

    // Refresh the map-dependent part of the mandate after adjudication.
    // Political votes, fatigue and support keep their ordinary review cadence.
    internal static DisputeState RefreshControl(DisputeState war, SecurityState state, DateOnly date)
    {
        if (war.PeaceOn != null || war.Initiator == null || war.Chronicle?.Strategy is not { } council) return war;
        var members = council.Members;
        foreach (var (index, member) in council.Members.Index())
        {
            if (member.Left == null && member.Country == war.Initiator && member.Primary.Targets != null)
            {
                var updated = CampaignAims.Evaluate(war, state, member.Primary);
                if (updated != member.Primary) members = members.SetItem(index, member with { Primary = updated });
                continue;
            }
            if (member.Left != null || member.Side != war.Initiator ||
                member.Primary is not { Goal: "Territorial control" or "Control passage" or "Unification" or "Resource access", Region: { } target } aim)
                continue;
            var last = war.Battles.LastOrDefault(b => b.RegionId == target && (b.LocalParties == null
                ? member.Country == member.Side
                : member.Country == (member.Side == war.SideA ? b.LocalParties.SideA : b.LocalParties.SideB)));
            if (last == null || last.ClosedOn == null && aim.Progress < 90 &&
                (last.Line != null || last.ActiveDays == 0)) continue;
            var original = war.Battles.First(b => b.RegionId == target).Administrator;
            var initialSide = war.Members().FirstOrDefault(m => m.CountryId == original)?.Ally ?? original;
            var control = CurrentControl(last, war, state, date, member.Side, initialSide);
            if (last.ClosedOn == null || last.ClosedOn >= date || ContestedObjective(war, target))
                control = Math.Min(80, control);
            if (control != aim.Progress)
                members = members.SetItem(index, member with { Primary = aim with { Progress = control } });
        }
        return members == council.Members ? war :
            war with { Chronicle = war.Chronicle with { Strategy = council with { Members = members } } };
    }

    internal static bool BlockedClaim(bool attacking, WarObjective aim, DateOnly joined, DateOnly date, double progress,
        bool deploying, bool activeFront) =>
        attacking && aim is { Goal: "Territorial control" or "Control passage", Region: not null } &&
        date.DayNumber - joined.DayNumber >= 30 && progress < 5 && !deploying && !activeFront;

    internal static double LimitedProgress(int contact, double weakening, double captured, WarObjective goal) =>
        Points(Math.Min(65, Math.Max(0, contact - goal.StartDays) * 2d) +
            Math.Max(0, weakening - goal.StartWeakening) * 4 + Math.Max(0, captured - goal.StartControl) * .35);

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

    internal static double Feasibility(DefenseState? own, DefenseState? enemy, bool reach, int allies, int opposition,
        bool ongoing = false, CountryAssessment? report = null, long? population = null)
    {
        if ((ongoing ? own?.Governance?.CanContinue : own?.Governance?.CanAuthorize) == false || Strength(own) <= 0) return 0;
        var a = Math.Sqrt(Strength(own)) * (1 + Math.Min(.6, allies * .1));
        var (strength, readiness) = IntelligenceCalendar.PlanningEstimate(report, population, own?.ActivePersonnel);
        // Missing economic evidence is no reason to assume shortages. Only a
        // reported strain can reduce the opponent's estimated sustainment.
        var support = report?.Stability is { } stability ? .75 + .25 * stability / 100 : 1;
        var estimate = report == null && population == null ? Strength(enemy) :
            strength * (.2 + .008 * readiness) * support;
        var b = Math.Sqrt(estimate) * (1 + Math.Min(.8, opposition * .1));
        return 100 * a / (a + b) * (reach ? 1 : .22);
    }

    private static double Evidence(CountryAssessment? report, DateOnly date) =>
        report is not { Personnel: not null, Readiness: not null } ? 0 :
        date.DayNumber - report.On.DayNumber > 45 ? report.ConfidenceAt(date) : report.Confidence;

    private static double Quality(SecurityState state, string id, string enemy, CountryAssessment? report, DateOnly date)
    {
        var service = IntelligenceCalendar.Service(state, id);
        // A single report anchors the cabinet's view through the monthly
        // cycle. An older file and contradictory findings widen its error.
        var evidence = Evidence(report, date);
        return Points(.65 * (service?.Quality ?? 40) + .35 * evidence + .2 * (service?.Reports.Where(r => r.Subject == enemy)
            .Select(r => r.Confidence).DefaultIfEmpty().Max() ?? 0));
    }

    internal double OpeningCase(string actor, string other, DisputeDefinition? dispute, CountryState government,
        SecurityState state, Dictionary<string, DefenseState> forces, DateOnly date, bool verifiedReach = false)
    {
        if (!forces.TryGetValue(actor, out var own) || own.Governance?.CanAuthorize == false) return 0;
        var land = scenario.Countries.First(c => c.Id == actor).Regions.Select(r => r.Id).ToHashSet();
        var foreign = scenario.Countries.First(c => c.Id == other).Regions.Select(r => r.Id).ToHashSet();
        var shared = scenario.Security?.FormationNetwork?.Links.Any(l => !l.FleetOnly && !l.SeaCrossing &&
            (land.Contains(l.From) && foreign.Contains(l.To) || land.Contains(l.To) && foreign.Contains(l.From))) == true;
        var stationed = state.Stations?.Agreements.Any(a => a.Guest == actor &&
            dispute?.Fronts.Any(f => f.RegionId == a.Region) == true &&
            a.Usable(MilitaryBranch.Land, date, state, ArmyFormations.Controllers(state))) == true;
        var reach = verifiedReach || shared || stationed ||
            OverseasCalendar.Fleet(own, date) > 0 && OverseasCalendar.CanLift(scenario, actor);
        var backing = (state.DefensePacts ?? []).Where(p => p.DissolvedOn == null && p.Since <= date &&
            p.Members.Contains(actor) && !p.Members.Contains(other)).SelectMany(p => p.Members)
            .Where(id => id != actor && forces.GetValueOrDefault(id)?.Governance?.CanAuthorize == true).Distinct().Count();
        var probability = Feasibility(own, null, reach, backing, 0,
            report: IntelligenceCalendar.Service(state, actor)?.Assessment(other, date),
            population: population.GetValueOrDefault(other)) / 100;
        var supply = Math.Min(own.Stores?.Availability ?? 1, own.Sustainment?.FuelCoverage ?? 1);
        var benefit = probability * (shared ? 15 : 10) + Math.Min(6, backing * 1.5);
        var cost = (reach ? shared ? 2 : 5 : 8) + (1 - supply) * 12 + Math.Min(8, Debt(government) / 20);
        var resolve = (government.GovernmentSupport - 50) * .08 +
            (50 - (government.Politics?.Power?.Competition ?? 50)) * .05;
        return Points(Assessment(actor, other, reach, state, forces, date, government) + benefit - cost + resolve);
    }

    internal double Assessment(string actor, string other, bool reach, SecurityState state,
        Dictionary<string, DefenseState> forces, DateOnly date, CountryState? government = null)
    {
        var allies = state.DefensePacts ?? [];
        int Backing(string id) => allies.Where(p => p.DissolvedOn == null && p.Since <= date && p.Members.Contains(id)).SelectMany(p => p.Members)
            .Where(m => m != id && m != actor && m != other).Distinct().Count();
        // Misjudgements persist through repeated weekly meetings. Limited intelligence
        // increases the range in either direction.
        var report = IntelligenceCalendar.Service(state, actor)?.Assessment(other, date);
        var quality = Quality(state, actor, other, report, date);
        if (government != null) quality = DeploymentAuthorization.ReportQuality(quality, government);
        // Observations already include sampling error. Allow residual cabinet
        // bias, particularly when reports conflict or have grown stale.
        var margin = (100 - quality) * (report == null ? .55 : report.Conflicting ? .48 : .38);
        // Under uncertainty, keep part of the force available for unexpected
        // opposition instead of committing it to the most ambitious objective.
        var reserve = (100 - Evidence(report, date)) * .1;
        var quarter = new DateOnly(date.Year, 1 + 3 * ((date.Month - 1) / 3), 1);
        return Points(Feasibility(forces.GetValueOrDefault(actor), null, reach,
            0, Backing(other), report: report, population: population.GetValueOrDefault(other)) +
            margin * (Draw(actor + "/" + other, quarter, "war assessment") - .5) - reserve);
    }

    internal DisputeState Review(DisputeState war, SecurityState state, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        WarObjective? requested = null)
    {
        if (war.Initiator == null || war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null || war.SideA == war.SideB) return war;
        var history = war.Chronicle ?? new(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []);
        var prior = history.Strategy;
        var surrender = war.Surrender?.SignedOn == date;
        // Recheck possession and executive authority before any vote, including a
        // vote between monthly strategy reviews. Never speed up attrition or support ticks.
        var expedite = false;
        if (prior is { Accepted: false } && Mandate(prior, war.Initiator, active: true) is { } signer &&
            (signer.PeaceMode != null || signer.Limits != null))
        {
            var current = WarTermination.Resolve(signer, war, state, countries[signer.Country], forces.GetValueOrDefault(signer.Country));
            if (current != signer)
            {
                prior = prior with { Members = prior.Members.Replace(signer, current) };
                history = history with { Strategy = prior };
                war = war with { Chronicle = history };
            }
            expedite = (current.PeaceMode != null || current.Review?.Current.Action == "talks") && current.OpenToPeace;
        }
        // A recorded unanimous vote can arrive between two strategy reviews.
        // Lock it in before the next monthly negotiation overwrites the vote.
        if (!surrender && prior is { Accepted: false } && Unanimous(war, history, prior) && PermittedSettlement(prior, countries))
        {
            var signed = Sign(prior, date);
            return war with { Chronicle = history with { Strategy = signed } };
        }
        // Territorial campaigns convene their own councils. Keep a reproducible
        // cadence across saves and catch up if a review was missed during a pause.
        var routine = date.Day == 1;
        if (prior != null && prior.Members.Any(m => m.Left == null &&
            (m.Primary.Goal is "Territorial control" or "Control passage" || m.Revisions > 0)))
        {
            var interval = (prior.Reviewed <= war.WarSince.Value ? 30 : 24) +
                (int)(13 * Draw(war.ActiveWarId ?? war.Id, prior.Reviewed, "mandate interval"));
            routine = date.DayNumber - prior.Reviewed.DayNumber >= interval;
        }
        var due = (surrender || routine) && prior?.Reviewed != date && prior?.Accepted != true;
        if (expedite && !due && !surrender && prior != null && date > war.WarSince &&
            (prior.Bids.IsEmpty || date.DayNumber - prior.Bids[^1].On.DayNumber >= 7))
        {
            var defender = countries[war.Initiator == war.SideA ? war.SideB : war.SideA];
            var reply = WarTermination.Reply(war, state, prior, defender, date);
            var offer = Bargain(war, history, reply, date, events, governments: countries);
            prior = offer with { Reviewed = prior.Reviewed, Members = offer.Accepted ? offer.Members : prior.Members };
            history = history with { Strategy = prior };
            war = war with { Chronicle = history };
            if (prior.Accepted) return war;
        }
        var members = war.Members().ToDictionary(p => p.CountryId, p => p.Ally);
        members[war.SideA] = war.SideA;
        members[war.SideB] = war.SideB;
        if (!due && prior != null && prior.Members.Count(p => p.Left == null) == members.Count &&
            prior.Members.All(p => p.Left != null || members.GetValueOrDefault(p.Country) == p.Side &&
                !DeploymentAuthorization.Due(countries[p.Country], p.Consent, date))) return war;
        var mandates = ImmutableArray.CreateBuilder<WarMandate>();
        var declarations = war.Partners ?? [];
        var conflict = war.ActiveWarId ?? war.Id;
        var crisis = state.NuclearAffairs?.Crises.FirstOrDefault(c => c.DisputeId == war.Id && c.ResolvedOn == null);
        // A live emergency can overtake a routine consultation before it is formally closed.
        var routineTalks = crisis?.Response is "Mediation after a diplomatic dispute" or "Talks over a treaty compliance allegation" &&
            state.NuclearAffairs?.Councils?.Any(c => c.DisputeId == war.Id && c.WarSince == war.WarSince && c.Level >= 2 && !c.Decided) != true &&
            state.NuclearAffairs?.Reports?.Any(r => r.DisputeId == war.Id && r.WarSince == war.WarSince && r.Action != null) != true;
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
        var lossesByCountry = new Dictionary<string, double>();
        double Loss(string id)
        {
            if (lossesByCountry.TryGetValue(id, out var result)) return result;
            var bases = (state.Stations?.Sites ?? []).Where(s => s.Country == id && s.Host == id).ToArray();
            var capacity = bases.Sum(s => (double)s.Capacity);
            foreach (var b in latest.Where(b => b.Administrator == id))
            {
                var place = b.RegionId;
                var share = Importance(residents.GetValueOrDefault(place) / Math.Max(1d, population.GetValueOrDefault(id)),
                    outputShares.GetValueOrDefault(place), bases.Where(s => s.Region == place).Sum(s => (double)s.Capacity) /
                        Math.Max(1, capacity), capitals.Contains(place), PopulationScope.Separate(id, place));
                var side = members.GetValueOrDefault(id, id);
                result += share * Control(b, side == war.SideA ? war.SideB : war.SideA);
            }
            return lossesByCountry[id] = Points(result);
        }
        double Control(BattleState b, string side) => CurrentControl(b, war, state, date, side,
            members.GetValueOrDefault(b.Administrator, b.Administrator));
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
            var mission = attack ? DeploymentMission.Expedition :
                partner ? DeploymentMission.CollectiveDefence : DeploymentMission.Defence;
            ConstitutionalRules? OpeningLaw() => govt.Institutions?.Government == null ?
                scenario.Countries.FirstOrDefault(c => c.Id == id)?.Charter : null;
            var regime = govt.Politics?.Power?.Regime;
            var allies = members.Count(p => p.Value == side) - 1;
            var invaded = latest.Any(b => b.Administrator == id && b.ActiveDays > 0 &&
                (b.ClosedOn == null || Control(b, enemy) > 0) && (!attack || !Contested(b)));
            var danger = Loss(id);
            var exposure = Points(latest.Where(b => b.Administrator == id).Sum(b => Control(b, side == war.SideA ? war.SideB : war.SideA) *
                    residents.GetValueOrDefault(b.RegionId) * (areas.FirstOrDefault(a => a.Region == b.RegionId)?.Share ?? 1)
                    / Math.Max(1d, population.GetValueOrDefault(id))));
            // Strategic loss is local to the defence objective. It must not
            // turn a distant island into an existential threat to the homeland.
            var hubLoss = latest.Where(b => b.Administrator == id && islandHubs.Contains(b.RegionId))
                .Select(b => Control(b, enemy)).DefaultIfEmpty().Max();
            var entry = old.GetValueOrDefault(id);
            if (entry == null || entry.Left != null)
            {
                var border = neighbours[id].Any(n => members.GetValueOrDefault(n) == enemy);
                var lift = OverseasCalendar.CanLift(scenario, id);
                var feasible = Assessment(id, enemy, border || main != null || naval || lift, state, forces, date, govt);
                var existential = !attack && !partner && (CampaignAims.Existential(requested?.Goal ?? CampaignAims.Active(war)?.Goal) || Microstates.Invaded(war) ||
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
                    _ when !partner && main != null && state.NavalGates?.Values.Any(g =>
                        (g.Loss > .6 || g.Denied.Contains(id)) && SeaPassages.Channels.TryGetValue(g.Id, out var gate) &&
                        gate.Banks.Contains(main.RegionId)) == true => "Control passage",
                    _ when !partner && MaterialMarket.ResourceObjective(govt, opponent, region) => "Resource access",
                    _ when grievance.Contains("economic", StringComparison.OrdinalIgnoreCase) => "Economic concessions",
                    _ when partner && border => "Regional influence",
                    _ when (naval || partner && major && main == null) && force != null &&
                        MaritimeObjective(NavalCapabilities.Read(scenario.Security!, force, date).Control(false),
                            rival == null ? 0 : NavalCapabilities.Read(scenario.Security!, rival, date).Control(true),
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
                var goalRegion = objective is "Territorial control" or "Control passage" or "Resource access" or "Unification" ? region : null;
                if (requested != null && id == war.Initiator)
                {
                    objective = requested.Goal;
                    priority = requested.Priority;
                    goalRegion = requested.Region;
                }
                var secondAim = attack ? (naval ? "Limited action" : "Reduce threat") : partner ? "Defend territory" : "Restore borders";
                entry = new(id, side, partner ? declarations.FirstOrDefault(p => p.CountryId == id)?.On ?? date : war.WarSince.Value,
                        new(force?.ActivePersonnel ?? 0, Output(govt), Strength(rival),
                    Output(opponent), opponent.Politics?.Power?.Regime, Debt(govt), allies), govt.GovernmentTerm, regime,
                    new WarObjective(objective, goalRegion, priority, 0)
                    {
                        StartDays = history.Days,
                        StartSeaDays = history.SeaContactDays,
                        Targets = id == war.Initiator ? requested?.Targets : null
                    },
                    new(secondAim, null, priority * .55, 0), Points(.6 * govt.GovernmentSupport + (attack ? 24 : 38)),
                    Minimum: 50 + priority * .3, PrestigeCost: priority * .15)
                {
                    OrderedByTerm = requested != null && id == war.Initiator && govt.DeploymentMandate != null
                        ? govt.GovernmentTerm : null,
                    GroundDays = history.Days == 0 ? 0 : null,
                    Consent = id == war.Initiator && war.OpeningConsent is { Permitted: true } authorization
                        ? authorization : DeploymentAuthorization.Decide(govt, OpeningLaw(), date, mission)
                };
                mandates.Add(entry);
                continue;
            }
            var consent = entry.Consent;
            if (DeploymentAuthorization.Due(govt, consent, date))
            {
                consent = DeploymentAuthorization.Decide(govt, OpeningLaw(), date, mission,
                    consent, entry.Support, entry.Exhaustion, entry.Primary.Progress);
                if (consent != null && (consent.Status != entry.Consent?.Status || consent.Basis != entry.Consent?.Basis))
                    events.Add(new($"{date:yyyyMMdd}/authorization/{conflict}/{id}", "war_consent", date, id,
                        null, consent.Permitted ? "Deployment authorized" : "Deployment authorization withdrawn",
                        consent.Basis.ToString(), null, PartnerCountryId: enemy));
                entry = consent is { Permitted: false }
                    ? entry with { Consent = consent, OpenToPeace = true, Position = "Mandate lost", ContinueUntil = null }
                    : entry with { Consent = consent };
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
                if (goal.Targets != null) return CampaignAims.Evaluate(war, state, goal).Progress;
                var captured = latest.Where(b => (b.LocalParties == null ? !partner :
                    id == (side == war.SideA ? b.LocalParties.SideA : b.LocalParties.SideB)) &&
                    (war.Opposes(id, b.Administrator) || Contested(b) && b.ActiveDays > 0) &&
                    (goal.Region == null || b.RegionId == goal.Region))
                    .Select(b => Control(b, side)).DefaultIfEmpty().Max();
                return Points(goal.Goal switch
                {
                    "National survival" => govt.Institutions?.HasState == false ? 0 : 100 - exposure,
                    "Defend territory" => DefenceProgress(danger, exposure, hubLoss),
                    "Restore borders" when goal.Region != null => latest.Where(b => b.RegionId == goal.Region)
                        .Select(b => Control(b, side)).DefaultIfEmpty(alliedControl).Max(),
                    "Protect ally" or "Restore borders" => alliedControl,
                    "Territorial control" or "Control passage" or "Unification" or "Resource access" =>
                        ContestedObjective(war, goal.Region) ? Math.Min(80, captured) : captured,
                    "Regime change" => ChangedRegime(start.EnemyRegime, opponent.Politics?.Power?.Regime) ? 100 : weakening,
                    "Capitulation" => war.Surrender?.Country == enemy && war.Surrender.SignedOn != null ? 100 : captured * .7,
                    "Reduce threat" => weakening * 2.5,
                    "Weaken opponent" => weakening * 2 + enemyContraction * 1.5,
                    "Maritime dominance" => Math.Clamp((navalDays - goal.StartSeaDays) / 20d, 0, 1) * (45 + 65 * balance),
                    "Regional influence" => (start.Allies < allies ? 30 : 0) + weakening + captured * .55,
                    "Economic concessions" => (scenario.Security?.Sanctions ?? []).Any(s => s.Target == id && s.Issuer == enemy &&
                        (state.Sanctions ?? []).Any(r => r.Id == s.Id && r.ImplementedOn != null && r.EndedOn == null)) ? 0 :
                        Math.Max(0, 100 - (war.Politics?.Pressure ?? 100)),
                    _ => LimitedProgress(days, weakening, captured, goal)
                });
            }

            var primary = CampaignAims.Evaluate(war, state, entry.Primary);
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
            // History.Days counts contact days. A failed mobilization can
            // remain at zero indefinitely, even across many monthly reviews.
            var inaccessible = BlockedClaim(attack, primary, entry.Joined, date, progress,
                FieldOperations.EnRoute(war, force, includePresent: true),
                war.Battles.Any(b => b.ClosedOn == null && !b.Suspended && b.ActiveDays > 0));
            var stalled = (fought || inaccessible) && progress < entry.BestProgress + 3 && progress < 90 ? entry.StalledMonths + 1 : 0;
            var people = Math.Max(1, govt.Development?.Observation.Population ?? population.GetValueOrDefault(id));
            var losses = Points(1000d * ((entry.Briefing?.Reported ?? entry.Killed) + .35 * entry.Wounded) / Math.Max(1, start.Personnel));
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
            if (!attack && !partner && CampaignAims.Existential(requested?.Goal ?? CampaignAims.Active(war)?.Goal))
                threat = Math.Max(threat, .75);
            pressure = CampaignModel.Endurance(pressure, entry.Support / 100, primary.Priority / 100d, CampaignTuning.Default);
            var fatigue = Points(entry.Exhaustion + (tempo > 0 ? (.045 + .065 * tempo) * pressure :
                history.QuietDays >= 30 ? -1.5 : .018 * pressure));
            var radical = Points(.9 * entry.Radicalization + .12 * civilians + .075 * danger + (invaded && tempo > 0 ? 2 : 0));
            var optimism = Math.Clamp(.66 * entry.Optimism + (primary.Progress > 0 ? .4 * gain : 0), -22, 22);
            var instruction = govt.Directives?.Term == govt.GovernmentTerm ? govt.Directives : null;
            var propaganda = WarDynamics.Messaging(entry, threat, tempo, govt.Politics?.Power?.Competition ?? 50,
                instruction?.Messaging);
            var capacity = force?.Sustainment?.Capacity;
            var socialCost = Math.Clamp((force?.Burden?.Trauma ?? 0) / 100, 0, 1);
            var tolerance = Math.Clamp(.35 + (invaded ? .12 : attack ? -.07 : 0) - .12 * socialCost + .4 * threat + .25 * govt.GovernmentSupport / 100 - .2 * fatigue / 100, .15, 1);
            var divergence = partner && !invaded ? (1 - threat) * (1 - progress / 100) * (1 + stalled / 12d) : 0;
            var dependency = (capacity?.AidShare ?? 0) * (1 - (force?.Sustainment?.ShellCoverage ?? 1));
            var politicalCost = DeploymentAuthorization.CasualtyPressure(govt, threat, fatigue);
            var support = Points(.8 * entry.Support + .2 * govt.GovernmentSupport + .08 * optimism + .035 * radical +
                (invaded ? 2 : 0) + propaganda * (2.5 - .045 * losses - .02 * civilians) - .055 * fatigue - .035 * losses * (1.55 - tolerance) * politicalCost
                - Math.Min(1.6, stalled * .07) - Math.Min(2, divergence) - 3 * dependency - 2 * (capacity?.Friction ?? 0));
            var operation = id == war.Initiator ? history.Operation : null;
            if (operation is { IdleDays: >= 14 } && !invaded)
                support = Points(support - Math.Min(9, operation.IdleDays / 24d +
                    (force?.MobilizedPersonnel ?? 0) * 25d / Math.Max(1, force?.ActivePersonnel ?? 0)));
            var competition = Points(govt.Politics?.Power?.Competition ?? 50) / 100;
            var prestige = Math.Max(0, primary.Priority * (.23 - .1 * competition) * (1 - progress / 100));
            var lostAllies = Math.Max(0, start.Allies - allies);
            // Revision starts a fresh progress clock. Preserve the political
            // consequence of a failed offensive before resetting its counters.
            var repulsed = attack && history.QuietDays >= 180 && stalled >= 6 && progress < 10 &&
                primary is { Goal: "Territorial control" or "Control passage", Region: not null } &&
                war.Campaign == null && war.Battles.All(b => b.ClosedOn != null) &&
                territory.Any(b => b.RegionId == primary.Region && b.ActiveDays > 0 &&
                    b.Score == (side == war.SideA ? -100 : 100));
            var revised = primary;
            if (invaded && (exposure >= 35 || threat >= .8) && primary.Goal != "National survival")
                revised = new("National survival", null, 100, 0);
            else if (invaded && partner && primary.Goal == "Protect ally")
                revised = new("Defend territory", null, 94, 0);
            else if (!invaded && primary.Goal is "Territorial control" or "Control passage" && progress < 5 &&
                operation is { RivalClaim: true, Role: "Supply", IdleDays: >= 30 } && support < 65)
                revised = new("Limited action", null, 40, 0);
            else if (attack && primary.Goal != "National survival" && progress < 65 && primary.Priority > 45 && (fatigue >= 55 ||
                governmentChanged && support < 45 || stalled >= 12 && lostAllies > 0 ||
                inaccessible && stalled >= (war.Campaign?.Theatre != null ? 8 :
                    support >= 65 && fatigue < 20 ? 6 : support >= 50 ? 5 : 4) ||
                losses > 40 + 45 * tolerance && support < 55 && stalled >= 2))
                revised = new("Limited action", null, 40, 0);
            else if (attack && primary.Goal == "Limited action" && progress >= 90 && support >= 65 && fatigue < 20 &&
                entry.Revisions == 0 && territory.Any(b => b.Administrator == enemy && Control(b, side) > 60))
                revised = new("Territorial control", territory.First(b => b.Administrator == enemy && Control(b, side) > 60).RegionId, 68, 0);
            else if (attack && side == war.Initiator && war.Politics is { } politics &&
                (flank ? politics.GoalA : politics.GoalB) == CivilTransition.Change && entry.Revisions == 0 && !major)
                revised = new("Regime change", null, 76, 0);
            var directed = entry.OrderedByTerm == govt.GovernmentTerm && govt.DeploymentMandate != null &&
                consent?.Permitted != false;
            if (directed && !repulsed) revised = primary;
            // A cabinet can renounce a claim. A new demand still requires a mandate.
            if (directed && !invaded && !repulsed && id == war.Initiator)
                revised = entry.Limits?.Directive?.Aim switch
                {
                    "limit" when primary.Goal != "Limited action" => new("Limited action", null, 40, 0),
                    "defence" when primary.Goal != "Defend territory" => new("Defend territory", null, 65, 0),
                    _ => revised
                };
            if (revised != primary)
            {
                secondary = primary;
                var abandoned = Math.Max(0, primary.Priority - revised.Priority) * (1 - progress / 100);
                prestige += abandoned * .22;
                support = Points(support - abandoned * (.06 + .08 * competition));
                revised = revised with
                {
                    StartDays = days,
                    StartSeaDays = navalDays,
                    StartWeakening = weakening,
                    StartControl = latest.Where(b => war.Opposes(id, b.Administrator))
                        .Select(b => Control(b, side)).DefaultIfEmpty().Max()
                };
                progress = Progress(revised);
                stalled = 0;
                events.Add(new($"{date:yyyyMMdd}/mandate/{conflict}/{id}", "war_objective", date, id, revised.Region,
                    "War aims revised", revised.Goal, null, PartnerCountryId: enemy));
            }
            var report = IntelligenceCalendar.Service(state, id)?.Assessment(enemy, date);
            var quality = DeploymentAuthorization.ReportQuality(Quality(state, id, enemy, report, date), govt);
            var bias = (Draw(conflict + id, entry.Joined, "campaign bias") - .5) * .32 +
                (Draw(conflict + id, date, "field reports") - .5) * .23;
            var perceived = Points(progress + (100 - quality) * bias + optimism * .55);
            var sovereign = !partner || joint;
            var attainable = Feasibility(force, null, main != null || naval || war.Campaign != null, allies,
                members.Count - allies - 2, ongoing: true, report: report,
                population: opponent.Development?.Observation.Population ?? population.GetValueOrDefault(enemy));
            var mainOutlook = CampaignCommand.Outlook(revised, attainable, operation, force, invaded);
            var fallback = CampaignCommand.Outlook(entry.Secondary, attainable, operation, force, invaded);
            var flexibility = Math.Min(.25, stalled / 24d);
            var prospects = Math.Max(0, mainOutlook + flexibility * (fallback - mainOutlook) - stalled * 2.2 + optimism + (perceived - progress));
            var stranded = attack && WarEffort.Stranded(war, date) && progress < 75 &&
                (support < 25 || fatigue >= 32 || force?.Governance?.CanAuthorize == false) &&
                (primary.Goal != "Maritime dominance" || balance <= 0);
            var lowSupport = support < 20 ? entry.LowSupportMonths + 1 : 0;
            var lostMandate = consent is { Permitted: false } && !invaded ||
                LostMandate(attack, revised.Goal == "National survival", lowSupport,
                threat, progress, stalled, fatigue);
            // Co-belligerents review their own objectives when their sponsor
            // can no longer sustain an offensive. Formal joint peace still
            // needs the agreed votes, and a threatened partner may hold out.
            var sponsorLeaving = attack && partner && old.TryGetValue(side, out var sponsor) &&
                sponsor is { LowSupportMonths: >= 2, OpenToPeace: true } && !invaded &&
                threat < .35 && (stalled >= 3 || fatigue >= 25 || progress >= 60) &&
                revised.Goal != "National survival";
            var mandateStalled = lostMandate || sponsorLeaving || stranded || WarEffort.MandateStalled(war, force, date);
            var blocked = repulsed || mandateStalled || fought && stalled >= 6 && (prospects < 20 ||
                primary.Goal == "Maritime dominance" && navalDays >= 20 && balance <= 0 && stalled >= 12);
            var unable = surrender && war.Surrender?.Country == id || force?.Governance?.CanContinue == false || force?.ActivePersonnel == 0 || govt.Institutions?.HasState == false;
            var contested = ContestedObjective(war, revised.Region) ||
                state.ContestedControl?.Any(r => r.RegionId == revised.Region) == true;
            var strain = Points(.5 * losses + .3 * shortage + 20 * (1 - coverage));
            var resist = !attack && DefendingClaim(war, id, support, fatigue, strain, entry.EconomicStrain, stalled);
            var victory = fought && perceived >= 85 && !contested && !resist &&
                (attack ? revised.Region == null && revised.Targets == null || progress >= 90 : danger < 10 && !invaded);
            var sustain = force?.Sustainment;
            var attrition = sustain == null ? 0 : 1 - (sustain.ShellCoverage + sustain.FuelCoverage + sustain.PartsCoverage) / 3;
            var operationalCost = 9 * attrition + 7 * (sustain?.TransportLoad ?? 0) + 4 * (1 - (sustain?.Officers ?? 1));
            var escalation = Math.Max(0, (rival?.Sustainment?.Alert ?? 0) - 1) * (attack ? 2 : 1);
            var resourcesStrained = sustain != null && (attrition >= .45 || sustain.Officers < .4);
            var parallel = RegionalConferences.Pressure(state.Network, war, id, coverage);
            // Mediation adds bargaining pressure, but cannot by itself override a standing order.
            var inCrisis = crisis != null && !(directed && routineTalks);
            var pressureToSettle = parallel + operationalCost + escalation + fatigue * .72 + Math.Max(0, 50 - support) * (.28 + competition * .55) +
                (governmentChanged ? 12 : 0) + (inCrisis ? 25 : crisis != null ? 6 : 0) + Math.Min(18, lostAllies * 6) +
                (blocked ? 8 + Math.Min(24, stalled * .8) : 0);
            // A stalled offensive still needs a reason to concede. Quiet days alone are insufficient.
            var open = lostMandate || sponsorLeaving || resourcesStrained && stalled >= 3 && fatigue >= 32 || repulsed || !attack || !sovereign || unable || mandateStalled && (support < 45 || fatigue >= 30) || victory || fatigue >= 55 || inCrisis ||
                governmentChanged && support < 45 || blocked && (support < 20 || fatigue >= 32 || lostAllies > 0 ||
                    stalled >= 12 && support < (major ? 35 : 50)) ||
                revised.Priority <= 45 && perceived >= 60;
            if (WarDynamics.HoldOut(revised, attack && sovereign, progress, threat, fatigue, support, history, coverage)
                && !resourcesStrained && !unable && !inCrisis && !mandateStalled && !governmentChanged && !surrender) open = false;
            if ((resist || attack && contested && !blocked && fatigue < 48 && support >= 35) &&
                !unable && !resourcesStrained && !inCrisis && !surrender && !lostMandate) open = false;
            if (history.Operation?.Talks != null && history.FirstContact == null && !invaded) open = true;
            var demand = revised.Priority * (1 - perceived / 100) * .32 + prestige * .6 +
                .12 * radical + .14 * optimism - pressureToSettle;
            if (operation?.Talks != null) demand -= Math.Min(35, operation.IdleDays * .3);
            // Civil mediators can narrow a bargaining gap once both sides have a channel.
            // They cannot lift a military veto, surrender rule or standing player order.
            if (open && (war.MediationOfferedOn != null || history.QuietDays >= 30) &&
                govt.Faith is { Relations: >= 50, Freedom: >= 45 } home &&
                opponent.Faith is { Relations: >= 50, Freedom: >= 45 } foreign)
            {
                var trust = Math.Min(home.Relations, foreign.Relations);
                demand -= Math.Min(4, trust * Math.Min(home.Services, foreign.Services) / 950);
                if (id == war.SideA && date.Month is 1 or 7)
                    events.Add(new($"{date:yyyyMMdd}/interfaith/{conflict}", "interfaith_mediation", date,
                        id, null, "Mezináboženské mírové jednání", "Zástupci komunit jednají o podmínkách příměří.", null, PartnerCountryId: enemy));
            }
            var minimum = unable ? 0 : Points(50 + demand - (victory ? 9 : 0));
            var willingness = unable ? 100 : Points(50 - demand + (victory ? 25 : 0) +
                (Progress(secondary) - 50) * .09 + (history.QuietDays >= 60 ? 10 : 0) +
                (war.MediationOfferedOn != null ? 5 : 0) + (sovereign ? 0 : 6));
            if (open && blocked && !victory)
            {
                minimum = Math.Min(50, minimum);
                willingness = Math.Max(50, willingness);
            }
            if (lostMandate || sponsorLeaving)
            {
                minimum = Math.Min(50, minimum);
                willingness = Math.Max(55, willingness);
            }
            var position = surrender && war.Surrender?.Country == id ? "Capitulation" : unable ? "Unable to continue" : victory ? "Objective reached" : lostMandate ? "Mandate lost" : fatigue >= 55 ? "Exhaustion" :
                blocked ? "Stalled campaign" : governmentChanged ? "New government" : inCrisis ? "Escalation risk" :
                open && willingness >= 45 ? "Seek a settlement" : "Continue fighting";
            var reviewed = entry with
            {
                Entry = start with { Allies = Math.Max(start.Allies, allies) },
                Limits = entry.Term == govt.GovernmentTerm ? entry.Limits : null,
                Term = govt.GovernmentTerm,
                Regime = regime ?? entry.Regime,
                Primary = revised with { Progress = progress },
                OrderedByTerm = revised == primary && govt.DeploymentMandate != null &&
                    entry.OrderedByTerm == govt.GovernmentTerm ? entry.OrderedByTerm : null,
                Secondary = secondary with { Progress = Progress(secondary) },
                Support = support,
                LowSupportMonths = lowSupport,
                Threat = threat,
                Propaganda = propaganda,
                WarEconomy = WarDynamics.Conversion(entry, threat, history, coverage, finances, support, instruction?.Conversion),
                OfficerShortage = WarDynamics.Shortage(entry, force, history.Days),
                Exhaustion = fatigue,
                MilitaryStrain = strain,
                EconomicStrain = Points(.5 * contraction + .5 * finances),
                PoliticalStrain = Points(.5 * instability + .5 * (100 - support)),
                ContinueUntil = consent is { Permitted: false } || force?.Governance?.CanContinue == false || fatigue >= 75 || support < 35 ||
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
            };
            mandates.Add(WarTermination.Resolve(reviewed, war, state, govt, force));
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
        if (due && !surrender && prior != null && (history.FirstContact != null || history.Operation?.Talks != null || expedite) && war.Initiator != null)
            council = Bargain(war, history, council, date, events, Draw(conflict, date, "truce breach"), countries);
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


    private static bool Unanimous(DisputeState war, ConflictHistory history, WarStrategy council) =>
        history is { ConsentA: 100, ConsentB: 100, Rounds: >= 2 } &&
        council.Members.Any(m => m.Country == war.SideA && m.Left == null && m.OpenToPeace) &&
        council.Members.Any(m => m.Country == war.SideB && m.Left == null && m.OpenToPeace) &&
        history.Factions.All(f => f.Support < 15 || f.Consent >= 40) && CoalitionSettlement.Approved(war) &&
        JointConsent(war, council, recordedVote: true);

    // Both paths need the current joint signatories. A recorded vote gives
    // their actual consent. For a new bid the council estimates willingness.
    private static bool JointConsent(DisputeState war, WarStrategy council, bool recordedVote)
    {
        HashSet<string>? required = null;
        foreach (var partner in war.Members())
        {
            if (!partner.JointPeace && !partner.JointDeclaration) continue;
            if (recordedVote && partner.Consent < 50) return false;
            (required ??= []).Add(partner.CountryId);
        }
        if (required == null) return true;
        foreach (var member in council.Members)
            if (member.Left == null && member.OpenToPeace && (recordedVote || member.Willingness >= 40))
                required.Remove(member.Country);
        return required.Count == 0;
    }

    private static WarStrategy Sign(WarStrategy council, DateOnly date) =>
        council with { Accepted = true, AcceptedOn = date, FrozenSince = null };

    private static SettlementLimits? Terms(IReadOnlyDictionary<string, CountryState>? governments, WarMandate member)
    {
        if (governments?.GetValueOrDefault(member.Country) is not { DeploymentMandate: not null } country) return null;
        var limits = country.Directives is { } orders && orders.Term == country.GovernmentTerm ? orders.Settlement : null;
        if (member.Term != country.GovernmentTerm || member.Limits?.Directive is not { } d) return limits;
        return new(Math.Min(d.Reparations, limits?.Reparations ?? 100),
            d.Observers || d.Settlement == "supervised" || limits?.Observers == true);
    }

    internal static bool PermittedSettlement(WarStrategy council, IReadOnlyDictionary<string, CountryState>? governments)
    {
        if (governments == null) return true;
        var last = council.Bids.LastOrDefault();
        foreach (var member in council.Members)
        {
            if (member.Left != null || Terms(governments, member) is not { } terms) continue;
            if (member.Limits?.Directive?.Settlement == "borders" && last is { ShareA: not 50 }) return false;
            if (terms.Observers && last?.Observers != true || last?.Payer == member.Country &&
                last.ReparationsUsd > Math.Max(0, member.Entry.Output) * terms.Reparations / 100) return false;
        }
        return true;
    }

    internal static WarStrategy Bargain(DisputeState war, ConflictHistory history, WarStrategy council,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, double incident = 1,
        IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        if (council.Accepted) return council;
        if (Unanimous(war, history, council) && PermittedSettlement(council, governments)) return Sign(council, date);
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
        if (emergency || active.Any(m => m.Limits?.Directive?.Settlement == "borders")) share = 50;
        var observers = history.Grievance > 40 || war.MediationOfferedOn != null || last?.Observers == true ||
            WarAccountability.Severe(war) && history.FrontDays >= 30;
        var limited = council.Scale == "Limited war" || council.Character.HasFlag(WarCharacter.Border);
        var amount = history.FirstContact == null ? 0 : Math.Abs(share - 50) * history.CostUsd *
            (limited ? .003 : council.Scale == "Total war" ? .008 : .006);
        var payer = amount < .001 ? null : share > 50 ? war.SideB : war.SideA;
        if (WarAccountability.Severe(war) && history.FirstContact != null && !emergency)
        {
            var attacker = a.Country == war.Initiator ? a : b;
            var defender = attacker == a ? b : a;
            // A failed territorial campaign may leave a reconstruction claim even at a 50/50 settlement.
            var compensation = WarAccountability.Compensation(war, history, attacker, defender);
            if (compensation > 0)
            {
                amount = payer == attacker.Country ? Math.Max(amount, compensation) : compensation;
                payer = attacker.Country;
            }
        }
        var accept = last != null && (emergency || overlap && a.OpenToPeace && b.OpenToPeace &&
            a.Willingness >= 45 && b.Willingness >= 45 && JointConsent(war, council, recordedVote: false));
        if (governments != null && !emergency)
        {
            foreach (var member in active)
            {
                if (Terms(governments, member) is not { } terms) continue;
                if (terms.Observers && !observers)
                {
                    observers = true;
                    accept = false; // The changed text needs a fresh round.
                }
                if (payer == member.Country && amount > Math.Max(0, member.Entry.Output) * terms.Reparations / 100)
                    accept = false;
            }
        }
        var status = accept ? "Accepted" : last == null ? "Proposal" : "Counterproposal";
        var bids = council.Bids.Add(new(date, author.Country, share, observers, payer == null ? 0 : amount, payer, status));
        // A mandate without a single hostile action has no ceasefire to
        // freeze. Keep the cabinet's inactivity review alive, including on
        // older saves that entered this state before the first deployment.
        var expedition = history.FirstContact == null && history.Operation != null &&
            history.ServiceDeaths == 0 && history.CivilDeaths == 0 && !war.Battles.Any(b => b.ActiveDays > 0);
        var frozen = expedition ? null : council.FrozenSince;
        var reopened = council.Reopenings;
        var breach = frozen != null && date.DayNumber - frozen.Value.DayNumber >= 90 &&
            incident < .015 + history.Grievance * .0004 && active.Any(m => m.Exhaustion < 50 && !m.OpenToPeace);
        if (frozen != null && (accept || breach || history.QuietDays < 30 ||
            a.Position == "New government" || b.Position == "New government"))
        {
            if (!accept) reopened++;
            frozen = null;
        }
        else if (!expedition && !accept && frozen == null && history.QuietDays >= 180) frozen = date;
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
            var front = FieldOperations.Front(input, b);
            return country == war.SideA ? front.ParticipationA : front.ParticipationB;
        }
        var total = eligible.Sum(Share);
        var focused = eligible.Where(b => b.RegionId == target).Sum(Share);
        if (focused <= 0 || total <= focused) return requested;
        var shift = Math.Min(Math.Max(0, 1 - focused),
            Math.Min((total - focused) / 3, focused * (total - focused) / (total + focused)));
        return requested * (battle.RegionId == target ? 1 + shift / focused : 1 - shift / (total - focused));
    }

    internal static bool Secured(DisputeState war) => CampaignAims.Active(war) is { Targets: not null } campaign ?
        campaign.Progress == 100 : war.Initiator is { } id && Target(war, id) is { } target && !ContestedObjective(war, target) &&
        war.Chronicle!.Strategy!.Members.Any(m => m.Country == id && m.Primary.Progress >= 90);

    // Historical accounts ask for the first mandate. Target selection asks
    // for the first one still active, which can differ after a re-entry.
    private static readonly ConditionalWeakTable<WarStrategy, Dictionary<string, (WarMandate First, WarMandate? Active)>>
        Mandates = new();

    internal static WarMandate? Mandate(WarStrategy? strategy, string id, bool active = false)
    {
        if (strategy == null) return null;
        if (strategy.Members.Length < 16)
        {
            foreach (var m in strategy.Members)
                if (m.Country == id && (!active || m.Left == null)) return m;
            return null;
        }
        var index = Mandates.GetValue(strategy, static s =>
        {
            var members = new Dictionary<string, (WarMandate First, WarMandate? Active)>(s.Members.Length);
            foreach (var m in s.Members)
            {
                var previous = members.GetValueOrDefault(m.Country);
                members[m.Country] = (previous.First ?? m, previous.Active ?? (m.Left == null ? m : null));
            }
            return members;
        });
        if (!index.TryGetValue(id, out var item)) return null;
        return active ? item.Active : item.First;
    }

    internal static DisputeState SetObjective(DisputeState war, CountryState government, SecurityState security,
        string goal, string? region, DateOnly date)
    {
        var history = war.Chronicle!;
        var strategy = history.Strategy!;
        var member = Mandate(strategy, government.Id, active: true)!;
        var enemy = member.Side == war.SideA ? war.SideB : war.SideA;
        var priority = goal switch
        {
            "National survival" => 100,
            "Defend territory" => 94,
            "Restore borders" => 85,
            "Capitulation" => 82,
            "Regime change" => 76,
            "Territorial control" or "Control passage" => 74,
            "Limited action" => 36,
            _ => 55
        };
        var target = new WarObjective(goal, region, priority, 0)
        {
            StartDays = history.Days,
            StartSeaDays = war.Campaign?.MaritimeDays ?? history.SeaContactDays,
            StartWeakening = Points(100 * (1 - Strength(security.Defense.FirstOrDefault(d => d.CountryId == enemy)) /
                Math.Max(1, member.Entry.EnemyStrength))),
            StartControl = war.Battles.Where(b => b.Administrator == enemy)
                .Select(b => CurrentControl(b, war, security, date, member.Side, enemy)).DefaultIfEmpty().Max()
        };
        var next = goal == "automatic" ? member with { OrderedByTerm = null } :
            member with
            {
                OrderedByTerm = government.GovernmentTerm,
                Primary = target,
                Secondary = member.Primary,
                Revisions = member.Revisions + 1,
                BestProgress = 0,
                StalledMonths = 0,
                PrestigeCost = member.PrestigeCost + Math.Max(0, member.Primary.Priority - priority) *
                    (1 - member.Primary.Progress / 100) * .22
            };
        return war with { Chronicle = history with { Strategy = strategy with { Members = strategy.Members.Replace(member, next) } } };
    }

    internal static string? OperationalTarget(DisputeState war, string id)
    {
        var member = Mandate(war.Chronicle?.Strategy, id, active: true);
        if (member == null) return null;
        if (member.OrderedByTerm != null && member.Primary.Region != null) return member.Primary.Region;
        return member.Side != war.Initiator ? member.Secondary.Region : Target(war, member);
    }

    internal static string? Target(DisputeState war, string id)
    {
        var mandate = Mandate(war.Chronicle?.Strategy, id, active: true);
        if (mandate == null || mandate.Side != war.Initiator) return null;
        return Target(war, mandate);
    }

    private static string? Target(DisputeState war, WarMandate mandate)
    {
        if (war.Initiator == null || war.Chronicle?.Strategy is not { } strategy) return null;
        var aim = mandate.Primary;
        if (aim.Goal == "Protect ally") aim = strategy.Members.First(m => m.Country == mandate.Side).Primary;
        return aim.Targets != null || aim.Goal is "Territorial control" or "Control passage" or "Unification" or "Resource access" ? aim.Region : null;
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
        var settled = consent ? Math.Min(20, h.QuietDays * .08 + h.Rounds) : 0;
        double Vote(WarMandate m) => consent ? Math.Clamp(m.Willingness + settled, 55, 100) : Math.Min(99, m.Willingness);
        var relations = consent ? council.Members.Where(m => m.Left == null).Sum(m =>
            m.Limits?.Directive?.Relations switch { "dialogue" => -3, "guard" => 2, _ => 0 }) : 0;
        return d with
        {
            Chronicle = h with
            {
                Rounds = h.Rounds + 1,
                ConsentA = Vote(left),
                ConsentB = Vote(right),
                Grievance = Points(relations + .97 * h.Grievance + (h.QuietDays > 14 ? -1 : 1) + .015 * (left.Radicalization + right.Radicalization))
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
            if (war.Chronicle is not { Strategy: { } council } history) continue;
            if (history.FirstContact == null)
            {
                if (history.Operation is { IdleDays: >= 14 } idle && war.PeaceOn == world.Date && war.Initiator is { } sponsor)
                    costs[sponsor] = costs.GetValueOrDefault(sponsor) + Math.Min(3, idle.IdleDays / 75d);
                continue;
            }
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
            return c with
            {
                GovernmentSupport = Points(c.GovernmentSupport - cost),
                CrisisInvestmentRisk = Math.Min(1, c.CrisisInvestmentRisk + Math.Min(.08, cost * .004))
            };
        }).ToImmutableArray();
        return world with { Countries = countries, Events = events.ToImmutable() };
    }
}
