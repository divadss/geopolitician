using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FormationFront(string BattleId, string RegionId, string CountryId, double Commitment,
    bool Naval, bool MayEnter);

internal sealed class FormationDeployments(Scenario scenario, FormationRoutes routes)
{
    public FormationDeployments(Scenario scenario, FormationNetwork network) : this(scenario, new FormationRoutes(scenario, network)) { }

    private readonly NavalGeography? _sea = scenario.Id == "world-2000" ? new(scenario.Security?.FormationNetwork) : null;
    private readonly FormationTravel _travel = new(scenario, routes);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);

    public DefenseState Advance(DefenseState force, SecurityState security, IEnumerable<FormationFront> requests, bool hasGovernment,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, MovementDay traffic, DeploymentLogisticsPolicy? policy)
    {
        if (force.Composition is not { } composition) return force;
        var fronts = hasGovernment ? requests.Where(item => item.Commitment > 0).DistinctBy(item => item.BattleId).ToArray() : [];
        // Stagger routine voyages by country. Derive the rotation from the game
        // calendar so a saved game does not need a separate schedule.
        var elapsed = date.DayNumber - scenario.Start.DayNumber;
        const int cycleDays = 75;
        var voyage = _sea != null && fronts.Length == 0 && hasGovernment && force.ApprovedMonthlyBudget > 0 &&
            elapsed > 0 && force.Navy != null &&
            elapsed % cycleDays == force.CountryId.Aggregate(17u, (n, ch) => unchecked(31 * n + ch)) % cycleDays;
        var needsPort = _sea != null && force.Navy != null && composition.Presence.Any(p =>
            p.Personnel > 0 && p.Branch == MilitaryBranch.Navy && !_sea.Connected(p.RegionId)) &&
            scenario.Countries.First(c => c.Id == force.CountryId).Regions.Any(r => _sea.Connected(r.Id));
        if (!voyage && !needsPort && fronts.Length == 0 && composition.Formations?.Any(item => item.Mission is not null ||
            item.Movement is not null || item.Fatigue > 0 || item.RestUntil is not null || item.RegionId != item.Home || item.DetachmentOf is not null) != true) return force;

        var controllers = traffic.Controllers;
        string Controller(string region) => controllers.GetValueOrDefault(region, _owners[region]);
        var accessible = traffic.Stations(_owners, force.CountryId);
        foreach (var permit in security.Stations?.Agreements ?? [])
            if (permit.Guest == force.CountryId && permit.Ended == null && permit.From <= date && date < permit.Until && Controller(permit.Region) == permit.Host)
                accessible.Add(permit.Region);
        var groups = ArmyFormations.For(composition).ToBuilder();
        var contested = traffic.Contested;
        accessible.ExceptWith(contested);
        TransitAccess? outbound = null, inbound = null;
        TransitAccess Access(bool returning, FormationMovement? current = null)
        {
            TransitAccess Make() => new(traffic, force.CountryId, accessible, _owners, controllers, contested, returning, current?.Transit);
            if (current?.Transit is { Length: > 0 }) return Make();
            return returning ? inbound ??= Make() : outbound ??= Make();
        }
        var moving = groups.Where(item => item.Movement is not null).Sum(item => (double)item.Personnel);
        var operations = composition.Services.Sum(item => item.Plan.BudgetShare * (1 - item.Plan.PayrollShare - item.Plan.InvestmentShare));
        var budget = Math.Max(0, force.ApprovedMonthlyBudget.GetValueOrDefault() * operations * .1 / DateTime.DaysInMonth(date.Year, date.Month));
        var unitCost = (policy?.DailyCostMillionsPerThousand ?? .0004) / 1000;
        (string Region, FormationRoute? Route) Alternate(ArmyFormation group) => accessible
            .Where(region => routes.CanStation(group.Branch, region))
            .OrderBy(region => routes.Distance(group.RegionId, region)).ThenBy(region => region, StringComparer.Ordinal)
            .Select(region => (Region: region, Route: routes.Find(group, region, accessible, date: date, transit: Access(true).Allowed)))
            .FirstOrDefault(item => item.Route is not null);
        var changed = false;
        if (needsPort)
        {
            // Older snapshots can contain idle crews assigned to an inland region.
            var port = scenario.Countries.First(c => c.Id == force.CountryId).Regions
                .Where(r => accessible.Contains(r.Id) && _sea!.Connected(r.Id))
                .OrderByDescending(r => r.Population).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
            if (port != null)
                for (int i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    if (g.Branch != MilitaryBranch.Navy || _sea!.Connected(g.Home) || g.RegionId != g.Home ||
                        g.Movement != null || g.Mission != null || g.DetachmentOf != null || g.EquipmentPurchaseId != null) continue;
                    groups[i] = g with { RegionId = port.Id, HomeRegionId = port.Id };
                    changed = true;
                }
        }
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            if (group.Mission?.Lift != null) continue;
            if (group.Mission is { } mission && (!fronts.Any(item => item.BattleId == mission.BattleId) ||
                DeploymentLogistics.IsAway(group) && !DeploymentLogistics.CanDeploy(force, mission.RegionId, date)))
            {
                group = group with
                {
                    Mission = null,
                    RestUntil = scenario.GlobalCalibration
                    ? date.AddDays(Math.Min(2, DateOnly.MaxValue.DayNumber - date.DayNumber)) : group.RestUntil
                };
                if (group.Movement is { } cancelled)
                    group = ArmyFormationOperations.Complete(force.CountryId, group, cancelled, false, date, events,
                        "The original assignment ended before arrival.");
                changed = true;
            }
            if (group.Movement is { Purpose: MarchPurpose.Return } returning && !routes.Accessible(group.Branch, returning.DestinationRegionId, accessible)
                && Alternate(group).Route is not null)
            {
                group = ArmyFormationOperations.Complete(force.CountryId, group, returning, false, date, events);
                changed = true;
            }
            if (group.Movement is { } movement)
            {
                var forward = group.Branch == MilitaryBranch.Land && group.Mission is { } active &&
                    fronts.Any(item => item.BattleId == active.BattleId && item.MayEnter && item.RegionId == movement.DestinationRegionId);
                group = _travel.Advance(force.CountryId, group, movement, forward, accessible,
                    Access(movement.Purpose == MarchPurpose.Return, movement), traffic, date, budget * group.Personnel / moving,
                    unitCost, events, out var spent);
                if (spent.Total > 0)
                {
                    var account = force.Travel ?? new MovementAccount(new(), new());
                    force = force with { Travel = account with { Accrued = account.Accrued.Add(spent) } };
                }
                changed = true;
            }
            else if (group.Fatigue > 0 || group.RestUntil <= date)
            {
                group = group with { Fatigue = Math.Max(0, group.Fatigue - 10), RestUntil = group.RestUntil > date ? group.RestUntil : null };
                changed = true;
            }
            groups[index] = group;
        }

        for (var index = groups.Count - 1; index >= 0; index--)
        {
            var detachment = groups[index];
            if (detachment.DetachmentOf is not { } parentId || detachment.Mission is not null ||
                detachment.Movement is not null || detachment.RegionId != detachment.Home) continue;
            var parent = groups.FirstOrDefault(group => group.Id == parentId);
            if (parent is null || parent.Home != detachment.Home)
            {
                groups[index] = detachment with { DetachmentOf = null };
                changed = true;
                continue;
            }
            if (parent.RegionId != detachment.RegionId || parent.Movement is not null || parent.Mission is not null ||
                parent.Branch != detachment.Branch || parent.Mobility.GetValueOrDefault() != detachment.Mobility.GetValueOrDefault())
                continue;
            groups[groups.IndexOf(parent)] = parent with
            {
                Personnel = parent.Personnel + detachment.Personnel,
                Fatigue = (parent.Fatigue * parent.Personnel + detachment.Fatigue * detachment.Personnel) / (parent.Personnel + detachment.Personnel),
                RestUntil = detachment.RestUntil > parent.RestUntil.GetValueOrDefault() ? detachment.RestUntil : parent.RestUntil
            };
            groups.RemoveAt(index);
            var id = FormattableString.Invariant($"army-rejoined-{detachment.Id}-{date:yyyy-MM-dd}");
            events.Add(new(id, "army_formations_merged", date, force.CountryId, parent.RegionId, "Detachment rejoins its formation",
                "The formation roster combines personnel at their home base.", null));
            changed = true;
        }

        if (hasGovernment)
        {
            if (voyage && moving == 0 && budget > 0)
            {
                var ready = groups.Where(g => g.Branch == MilitaryBranch.Navy && g.RegionId == g.Home &&
                    g.Movement == null && g.Mission == null && g.DetachmentOf == null && g.EquipmentPurchaseId == null &&
                    g.RestUntil == null && g.Fatigue == 0 && accessible.Contains(g.Home) && _sea!.Exits(g.Home).Count > 0 &&
                    g.Personnel * unitCost <= budget).OrderBy(g => g.Id, StringComparer.Ordinal).ToArray();
                if (ready.Length > 0)
                {
                    var rotation = (elapsed - 1) / cycleDays;
                    var group = ready[rotation % ready.Length];
                    var exits = _sea!.Exits(group.Home);
                    var destination = exits[rotation / ready.Length % exits.Count].Id;
                    var route = routes.Find(group, destination, accessible, date: date, transit: Access(false).Allowed);
                    if (route is { Days: > 0 })
                    {
                        groups[groups.IndexOf(group)] = Schedule(group with { HomeRegionId = group.Home },
                            destination, route, MarchPurpose.Cruise);
                        changed = true;
                    }
                }
            }
            // Reserve capacity for current assignments before considering any additional travel.
            var sustainable = scenario.GlobalCalibration && policy is not null
                ? Math.Floor(DeploymentLogistics.FundedCapacity(force, policy, date) / policy.MinimumCoverage)
                : double.PositiveInfinity;
            // Share the remaining daily envelope across outstanding requests. A single large
            // roster must not prevent another service from continuing an existing commitment.
            var pending = fronts.SelectMany(front => new[] { MilitaryBranch.Land, MilitaryBranch.Air, MilitaryBranch.Navy }
                .Where(branch => (branch != MilitaryBranch.Navy || front.Naval) &&
                    groups.Any(group => group.Branch == branch && group.Mission is null && group.Movement is null) &&
                    !groups.Any(group => group.Branch == branch && group.Mission?.BattleId == front.BattleId))
                .Select(branch => (front.BattleId, branch))).ToHashSet();
            var threatened = fronts.Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
            foreach (var front in fronts.OrderByDescending(item => Controller(item.RegionId) == force.CountryId)
                .ThenByDescending(item => item.Commitment).ThenBy(item => item.BattleId, StringComparer.Ordinal))
            {
                Assign(front, MilitaryBranch.Land);
                Assign(front, MilitaryBranch.Air);
                if (front.Naval) Assign(front, MilitaryBranch.Navy);
            }
            for (var index = 0; index < groups.Count; index++)
            {
                var group = groups[index];
                if (group.Movement is not null || group.Mission is not null || group.RegionId == group.Home) continue;
                var home = routes.Find(group, group.Home, accessible, date: date, transit: Access(true).Allowed);
                var destination = group.Home;
                if (home is null && !accessible.Contains(group.Home))
                {
                    var alternate = Alternate(group);
                    if (alternate.Route is not null) (destination, home) = alternate;
                }
                home ??= new(1, [group.RegionId]);
                if (home.Days == 0)
                {
                    groups[index] = group with { HomeRegionId = destination };
                    changed = true;
                    continue;
                }
                if (home.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                groups[index] = Schedule(group with { HomeRegionId = destination }, destination, home, MarchPurpose.Return);
                changed = true;
            }

            void Assign(FormationFront front, MilitaryBranch branch)
            {
                if (!pending.Remove((front.BattleId, branch))) return;
                var free = sustainable - groups.Where(DeploymentLogistics.IsAway).Sum(item => (double)item.Personnel);
                var share = Math.Floor(free / (pending.Count + 1));
                var candidates = groups.Where(group => group.Branch == branch && group.Mission is null && group.Movement is null && !group.Id.StartsWith("exchange-", StringComparison.Ordinal) &&
                    group.EquipmentPurchaseId is null && group.RegionId == group.Home && !(group.RestUntil > date) &&
                    (group.RegionId == front.RegionId || !scenario.GlobalCalibration || force.ApprovedMonthlyBudget > 0) &&
                    (group.Home == front.RegionId || DeploymentLogistics.CanDeploy(force, front.RegionId, date)) &&
                    (group.RegionId == front.RegionId || !threatened.Contains(group.RegionId)));
                var landRoutes = branch == MilitaryBranch.Land
                    ? routes.LandRoutesTo(front.RegionId, accessible, Access(false).Allowed, front.MayEnter, date) : null;
                var best = candidates.Select(group => (Group: group, Personnel: Deployable(group, front, share)))
                    .Where(item => item.Personnel > 0)
                    .Select(item => (item.Group, item.Personnel, Assignment: Assignment(item.Group, front, accessible, threatened, date, Access(false).Allowed, landRoutes)))
                    .Where(item => item.Assignment is { } assignment && assignment.Route.Days <= DateOnly.MaxValue.DayNumber - date.DayNumber)
                    .OrderBy(item => item.Assignment!.Value.SupportDistance)
                    .ThenBy(item => item.Assignment!.Value.Route.Days)
                    .ThenByDescending(item => item.Personnel).ThenBy(item => item.Group.Id, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (best.Assignment is not { } assignment) return;
                var group = best.Group with
                {
                    HomeRegionId = best.Group.Home,
                    Mission = new(front.BattleId, front.RegionId, Controller(front.RegionId) == force.CountryId)
                };
                var index = groups.IndexOf(best.Group);
                if (best.Personnel < group.Personnel)
                {
                    groups[index] = best.Group with { Personnel = group.Personnel - best.Personnel };
                    var id = FormattableString.Invariant($"{group.Id}-detachment-{date:yyyy-MM-dd}-{front.BattleId}");
                    group = group with { Id = id, DetachmentOf = best.Group.Id, Personnel = best.Personnel };
                    groups.Add(Schedule(group, assignment.Region, assignment.Route, MarchPurpose.Deployment));
                }
                else
                {
                    groups[index] = Schedule(group, assignment.Region, assignment.Route, MarchPurpose.Deployment);
                }
                changed = true;
            }

            int Deployable(ArmyFormation group, FormationFront front, double available)
            {
                if (group.RegionId == front.RegionId) return group.Personnel;
                if (group.DetachmentOf is not null) return group.Personnel <= available ? group.Personnel : 0;
                if (group.Branch != MilitaryBranch.Land)
                    return (int)Math.Max(0, Math.Min(group.Personnel, available));

                // Keep a quarter of the home formation in reserve across simultaneous assignments.
                var attached = groups.Where(item => item.DetachmentOf == group.Id).Sum(item => (long)item.Personnel);
                var reserve = (group.Personnel + attached + 3) / 4;
                var commitment = Math.Min(1, front.Commitment);
                var committed = Math.Ceiling(commitment * (force.ActivePersonnel ?? group.Personnel));
                return (int)Math.Max(0, Math.Min(available, Math.Min(committed, group.Personnel - reserve)));
            }
        }

        return changed ? force with { Composition = ArmyFormations.Apply(composition, groups, date) } : force;

        ArmyFormation Schedule(ArmyFormation group, string destination, FormationRoute route, MarchPurpose purpose)
        {
            if (route.Days == 0 || route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) return group;
            var id = FormattableString.Invariant($"army-{purpose}-{force.CountryId}-{group.Id}-{date:yyyy-MM-dd}");
            var (kind, title) = purpose switch
            {
                MarchPurpose.Cruise => ("naval_cruise", "Routine sea voyage"),
                MarchPurpose.Return => ("army_return_ordered", "Formation returning to base"),
                _ => ("army_deployment_ordered", "Formation deployed")
            };
            events.Add(new(id, kind, date, force.CountryId, group.RegionId, title,
                "The formation roster records the selected itinerary.", null));
            return group with
            {
                Movement = new(destination, date.AddDays(route.Days), id, purpose, route.Regions,
                date, route.LegArrivalDays, Mode: route.Regions.Length > 1 ? routes.Leg(group, group.RegionId, route.Regions[1], date)?.Mode : null,
                Transit: Access(purpose == MarchPurpose.Return).Used(route.Regions.Skip(1).SkipLast(1)))
            };
        }
    }

    private (string Region, FormationRoute Route, double SupportDistance)? Assignment(ArmyFormation group, FormationFront front,
        HashSet<string> accessible, HashSet<string> threatened, DateOnly date, Func<string, bool> transit,
        Func<ArmyFormation, FormationRoute?>? landRoutes)
    {
        if (landRoutes != null)
        {
            var path = landRoutes(group);
            return path is not null ? (front.RegionId, path, 0) : null;
        }
        var range = group.Branch == MilitaryBranch.Air ? 340 : 260;
        var basis = accessible.Where(region => routes.CanStation(group.Branch, region) && !threatened.Contains(region))
            .Select(region => (Region: region, Distance: routes.Distance(region, front.RegionId)))
            .Where(item => item.Distance <= range)
            .OrderBy(item => item.Distance).ThenBy(item => item.Region, StringComparer.Ordinal)
            .Select(item => (item.Region, Route: routes.Find(group, item.Region, accessible, date: date, transit: transit), item.Distance))
            .FirstOrDefault(item => item.Route is not null);
        return basis.Route is not null ? (basis.Region, basis.Route, basis.Distance) : null;
    }
}
