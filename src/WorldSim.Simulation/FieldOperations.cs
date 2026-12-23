using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Geography is shared. Only contested regions allocate a line and a short history.
internal sealed partial class FieldOperations(Scenario scenario, FormationNetwork network, Func<DateOnly, CalibrationParameters>? fieldTuning = null)
{
    private readonly Dictionary<string, RegionDefinition> regions = scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id);
    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, string> hubs = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.MaxBy(r => r.Population)!.Id);
    private readonly ILookup<string, string> land = network.Links.Where(l => !l.SeaCrossing && !l.FleetOnly)
        .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).Distinct().ToLookup(l => l.Item1, l => l.Item2);
    private readonly HashSet<string> ports = network.OceanPorts().ToHashSet();
    private readonly HashSet<string> airfields = (network.Airfields ?? []).ToHashSet();
    private readonly FormationRoutes routes = new(scenario, network);

    // A replacement depot needs recruits and a short approach to the fighting.
    // The march planner still validates actual routes, access and funding.
    internal double DepotScore(RegionDefinition region, IEnumerable<string> fronts)
    {
        var distance = fronts.Where(regions.ContainsKey).Select(r => routes.Distance(region.Id, r)).DefaultIfEmpty(0).Min();
        return Math.Sqrt(region.Population) / (1 + distance / 450d);
    }

    private static double Unit(double x) => Math.Clamp(x, 0, 1);
    private double Draw(string id, DateOnly on, string key) => RandomEventCalendar.Sample(scenario.EventSeed, on, id, key);

    internal static FrontDefinition Front(DisputeDefinition input, string id) =>
        input.Fronts.FirstOrDefault(f => f.RegionId == id) ?? new(id, .12, .12, AllowCessionInPeace: false);

    // Check connected neighbours of an established foothold. Expansion is not
    // limited to the opening list of political claims. Never walk across water.
    internal DisputeState Expand(DisputeState war, SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        MovementDay day)
    {
        if (war.WarSince == null || war.PeaceOn != null || WarStrategyCalendar.Paused(war) || war.DomesticOpposition != null ||
            war.Surrender != null || war.Chronicle is { } history && ConflictEvolution.Approved(history) ||
            war.Initiator is { } actor && state.Defense.FirstOrDefault(d => d.CountryId == actor)?.Governance?.CanAuthorize == false ||
            war.Politics == null && WarEffort.Level(war) < .6 ||
            war.Politics?.GoalA == "Seek a settlement" || war.Politics?.GoalB == "Seek a settlement" || war.Battles.Any(b => b.CeasefireUntil != null || b.OpenedOn > date.AddDays(-28))) return war;
        var lead = state.Defense.FirstOrDefault(d => d.CountryId == war.Initiator);
        var limit = CampaignModel.FrontLimit(lead?.ActivePersonnel ?? 0, WarEffort.Pressure(war),
            Math.Max(2, war.Battles.SelectMany(b => land[b.RegionId]).Distinct().Count()),
            war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == war.Initiator)?.OfficerShortage ?? 0);
        // RegionalConflicts manages local occupations with their actual belligerents.
        var held = (state.Occupations ?? []).Where(o => o.DisputeId == war.Id && o.CessionOn == null &&
            o.WithdrawalOn == null && !war.Battles.Any(b => b.Id == o.BattleId && b.LocalParties != null)).ToArray();
        if (held.Length == 0)
        {
            // Extend a supplied border laterally. Only connected enemy territory
            // with independent access from home can host a parallel front.
            if (date.Day != 1 || war.Initiator is not { } attacker ||
                WarStrategyCalendar.Secured(war) || war.Battles.Count(b => b.ClosedOn == null) >= limit) return war;
            var pursuit = war.Battles.All(b => b.ClosedOn != null);
            if (pursuit ? !WarEffort.CanContinueCampaign(war, date, state.Defense.FirstOrDefault(d => d.CountryId == attacker))
                : WarEffort.Pressure(war) < .6) return war;
            var defender = attacker == war.SideA ? war.SideB : war.SideA;
            var orders = state.Defense.FirstOrDefault(d => d.CountryId == attacker)?.Operations?.Orders ?? [];
            bool CanStage(BattleState b)
            {
                if (b.LocalParties != null) return false;
                if (pursuit)
                    return WarEffort.RecoveredBorder(b, attacker, war.SideA, date) && !day.Blocked(b.RegionId) &&
                        !day.Severed(attacker).Contains(b.RegionId) && day.Controllers.GetValueOrDefault(b.RegionId, owners[b.RegionId]) == attacker &&
                        LandAccess(attacker, b.RegionId, day, []).Routes > 0;
                return b.ClosedOn == null && (b.Administrator == defender || b.Administrator == attacker) && b.ActiveDays >= 35 &&
                    b.Line is { LimitedTheatre: false, Unopposed: false } line &&
                    line.Side(attacker == war.SideA ? ConflictSide.A : ConflictSide.B) is
                    { Delivery: >= .35, Ammunition: >= .45, Isolation: 0, Rest: 0 } side &&
                    (side.Delivery >= .4 || side.Fuel >= .5 && side.Ammunition >= .6 && orders.Any(o =>
                        o.Battle == b.Id && o.Expansion != null && o.Confidence >= 50 && o.Phase == "Advance"));
            }
            var border = war.Battles.Where(CanStage)
                .Where(b => !orders.Any(o => o.Battle == b.Id && o.Phase is "Withdraw" or "Resupply" or "Cover"))
                .SelectMany(b => land[b.RegionId]).Distinct()
                .Where(r => owners.GetValueOrDefault(r) == defender && !(state.BufferRegions ?? []).Contains(r) &&
                    land[r].Any(n => owners.GetValueOrDefault(n) == attacker && !day.Blocked(n) &&
                        !day.Contested.Contains(n) && !day.Severed(attacker).Contains(n)) &&
                    !state.Disputes.Any(d => d.PeaceOn == null && d.Battles.Any(b => b.RegionId == r)) &&
                    LandAccess(attacker, r, day, []).Routes > 0)
                .OrderByDescending(r => r == WarStrategyCalendar.Target(war, attacker))
                .ThenByDescending(r => orders.Any(o => o.Expansion == r))
                .ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
            if (border == null) return war;
            var battleId = $"{war.ActiveWarId ?? war.Id}-border-{border}";
            events.Add(new(battleId + "/opening", "crisis_spreads", date, attacker, border,
                "Regional conflict joins the war", war.Name, null, PartnerCountryId: defender));
            return war with
            {
                Battles = war.Battles.Add(new(battleId, border, defender, date, 0, 0, 0, 0,
                [0], MandatedIntensity: BattleIntensity.Medium))
            };
        }
        if (war.Politics == null && WarEffort.Pressure(war) < .6) return war;
        var controllers = ArmyFormations.Controllers(state);
        var occupied = held.Select(o => o.RegionId).ToHashSet();
        var last = war.Battles.Where(b => b.LocalParties == null).ToLookup(b => b.RegionId);
        var open = war.Battles.Count(b => b.ClosedOn == null);
        // A new advance needs a connection to the rear or an existing lift
        // still delivering to this particular bridgehead.
        bool Supplied(RegionalOccupation o) => !o.Disrupted && !day.Blocked(o.RegionId) &&
            !day.Contested.Contains(o.RegionId) && !day.Severed(o.Controller).Contains(o.RegionId) &&
            (LandAccess(o.Controller, o.RegionId, day, []).Routes > 0 ||
            state.Defense.FirstOrDefault(d => d.CountryId == o.Controller)?.Composition?.Formations?.Any(g =>
                g.Branch == MilitaryBranch.Land && g.Personnel > 0 &&
                g.Mission?.Lift is { Arrived: true } lift && lift.LandingBattle == o.BattleId) == true);
        // Follow connected enemy regions toward the objective. Occupation and supply
        // remain prerequisites for every step, even on the shortest path.
        var distance = new Dictionary<string, int>();
        if (war.Initiator is { } initiator && WarStrategyCalendar.Target(war, initiator) is { } goal &&
            owners.TryGetValue(goal, out var host) && !occupied.Contains(goal))
        {
            var queue = new Queue<string>();
            distance[goal] = 0;
            queue.Enqueue(goal);
            while (queue.TryDequeue(out var here))
                foreach (var next in land[here])
                    if (owners.GetValueOrDefault(next) == host && !(state.BufferRegions ?? []).Contains(next) &&
                        controllers.GetValueOrDefault(next, host) == host && distance.TryAdd(next, distance[here] + 1))
                        queue.Enqueue(next);
        }
        var options = held.Where(o => (o.Controller != war.Initiator || !WarStrategyCalendar.Secured(war)) && Supplied(o)).SelectMany(o => land[o.RegionId].Where(regions.ContainsKey)
            .Select(r => (Origin: o, Region: r)))
            .Where(x => owners[x.Region] == x.Origin.Sovereign && !occupied.Contains(x.Region) &&
                controllers.GetValueOrDefault(x.Region, owners[x.Region]) == x.Origin.Sovereign &&
                Regrouped(last[x.Region], date, war.Chronicle?.Strategy?.Members
                    .FirstOrDefault(m => m.Country == x.Origin.Controller)?.Exhaustion ?? 0) && !day.Blocked(x.Region) && !day.Contested.Contains(x.Region) &&
                state.Defense.FirstOrDefault(d => d.CountryId == x.Origin.Controller) is { } force &&
                force.Governance?.CanAuthorize != false && DeploymentLogistics.CanDeploy(force, x.Region, date) &&
                Reachable(force, x.Region, day) && LandAccess(x.Origin.Controller, x.Region, day, []).Routes > 0)
            .OrderBy(x => x.Origin.Controller == war.Initiator ? distance.GetValueOrDefault(x.Region, int.MaxValue) : int.MaxValue)
            .ThenByDescending(x => ports.Contains(x.Region) || airfields.Contains(x.Region))
            .ThenByDescending(x => regions[x.Region].MonthlyOutputMillions)
            .ThenBy(x => x.Region, StringComparer.Ordinal).ToArray();
        if (open >= Math.Min(limit, 1 + held.Length) || (open > 0 && war.Politics?.Pressure < 60)) return war;
        var target = options.FirstOrDefault().Region;
        // A counter-offensive needs a friendly neighbouring staging region.
        if (held.Any(o => date.DayNumber - o.Since.DayNumber >= 45) && (target == null || Draw(war.Id, date, "relief") < .3))
        {
            var retake = held.FirstOrDefault(o => date.DayNumber - o.Since.DayNumber >= 45 &&
                last[o.RegionId].All(b => b.ClosedOn != null && b.ClosedOn <= date.AddDays(-42)) &&
                land[o.RegionId].Any(r => (controllers.GetValueOrDefault(r) ?? owners.GetValueOrDefault(r)) == o.Sovereign &&
                    !day.Blocked(r) && !day.Contested.Contains(r) && !day.Severed(o.Sovereign).Contains(r) &&
                    LandAccess(o.Sovereign, r, day, []).Routes > 0));
            if (retake != null) target = retake.RegionId;
        }
        if (target == null || state.Disputes.Any(d => d.Id != war.Id && d.Battles.Any(b => b.RegionId == target && b.ClosedOn == null))) return war;
        var previous = last[target].LastOrDefault();
        var id = $"{war.ActiveWarId ?? war.Id}-{target}-{date:yyyyMMdd}";
        var battle = new BattleState(id, target, controllers.GetValueOrDefault(target, owners[target]),
            date, 0, 0, 0, 0, [0], PreviousBattleId: previous?.Id, Dynamic: true);
        events.Add(new(id + "-open", "crisis_spreads", date, war.SideA, target, "Front extends into a neighbouring region",
            "A new regional battle opened along the existing front.", null, PartnerCountryId: war.SideB));
        return war with { Battles = war.Battles.Add(battle), AllQuietSince = null };
    }

    // Established border wars already have troops in contact at the start.
    // Split existing land formations only where a contiguous home staging area exists.
    internal SecurityState OpeningContact(SecurityState state, DateOnly date)
    {
        var units = state.Defense.ToBuilder();
        foreach (var war in state.Disputes.Where(w => w.WarSince <= scenario.Start && w.PeaceOn == null && w.DomesticOpposition == null && w.Initiator == null))
            foreach (var battle in war.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null))
            {
                var id = battle.Administrator == war.SideA ? war.SideB : war.SideA;
                var region = battle.RegionId;
                if (!land[region].Any(r => owners.GetValueOrDefault(r) == id)) continue;
                var force = units.FirstOrDefault(u => u.CountryId == id);
                if (force?.Composition is not { } composition) continue;
                var groups = ArmyFormations.For(composition).ToBuilder();
                if (groups.Any(g => g.Branch == MilitaryBranch.Land && g.RegionId == region)) continue;
                var origin = groups.Where(g => g.Branch == MilitaryBranch.Land && g.Personnel >= 2 && g.Mission == null &&
                    g.Movement == null && owners.GetValueOrDefault(g.RegionId) == id && g.EquipmentPurchaseId == null)
                    .MinBy(g => routes.Distance(g.RegionId, region));
                if (origin == null) continue;
                var count = Math.Min(origin.Personnel / 2, (int)Math.Max(100, Math.Sqrt(regions[region].AreaKm2) * 55));
                groups[groups.IndexOf(origin)] = origin with { Personnel = origin.Personnel - count };
                groups.Add(origin with
                {
                    Id = $"{origin.Id}/contact/{battle.Id}",
                    RegionId = region,
                    HomeRegionId = origin.Home,
                    Mission = new(battle.Id, region, false),
                    DetachmentOf = origin.Id,
                    Personnel = count
                });
                units[units.IndexOf(force)] = force with { Composition = ArmyFormations.Apply(composition, groups, date) };
            }
        return state with { Defense = units.ToImmutable() };
    }

    // Route the main column first. Only credit a fallback that can still
    // deliver if the primary corridor (including its depot) is lost.
    internal static (int Count, double Shortest) Corridors(string region, Func<string, bool> depot,
        Func<string, IEnumerable<(string Region, double Cost)>> links, List<string[]>? paths = null)
    {
        var excluded = new HashSet<string>();
        double shortest = 0;
        const int maximum = 4;
        for (int path = 0; path < maximum; path++)
        {
            var queue = new PriorityQueue<(string Region, string Parent), double>();
            var parent = new Dictionary<string, string>();
            queue.Enqueue((region, region), 0);
            var reached = false;
            while (queue.TryDequeue(out var node, out var cost))
            {
                if (!parent.TryAdd(node.Region, node.Parent)) continue;
                if (node.Region != region && depot(node.Region))
                {
                    if (path == 0) shortest = cost;
                    var corridor = new List<string>();
                    for (var r = node.Region; r != region; r = parent[r])
                    {
                        excluded.Add(r);
                        corridor.Add(r);
                    }
                    paths?.Add(corridor.ToArray());
                    reached = true;
                    break;
                }
                foreach (var edge in links(node.Region))
                    if (!excluded.Contains(edge.Region) && !parent.ContainsKey(edge.Region))
                        queue.Enqueue((edge.Region, node.Region), cost + edge.Cost);
            }
            if (!reached) return (path, shortest);
        }
        return (maximum, shortest);
    }

    private double Axis(RegionDefinition region, string id, bool reverse, string? staging = null)
    {
        if (!hubs.TryGetValue(id, out var hub)) return reverse ? 180 : 0;
        var source = staging ?? land[region.Id].FirstOrDefault(n => owners.GetValueOrDefault(n) == id) ?? hub;
        var from = regions[source];
        var lon = Math.IEEERemainder(region.Longitude - from.Longitude, 360) * Math.Cos(region.Latitude * Math.PI / 180);
        return (360 + Math.Atan2(region.Latitude - from.Latitude, lon) * 180 / Math.PI + (reverse ? 180 : 0)) % 360;
    }
}
