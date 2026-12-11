using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FormationFront(string BattleId, string RegionId, string CountryId, double Commitment,
    bool Naval, bool MayEnter);

internal sealed class FormationDeployments(Scenario scenario, FormationNetwork network)
{
    private readonly FormationRoutes _routes = new(scenario, network);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);

    public FormationRoutes Routes => _routes;

    public DefenseState Advance(DefenseState force, SecurityState security, IEnumerable<FormationFront> requests, bool hasGovernment,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (force.Composition is not { } composition) return force;
        var fronts = hasGovernment ? requests.Where(item => item.Commitment > 0).DistinctBy(item => item.BattleId).ToArray() : [];
        if (fronts.Length == 0 && composition.Formations?.Any(item => item.Mission is not null ||
            item.Movement is { Purpose: not MarchPurpose.Transfer } || item.RegionId != item.Home || item.DetachmentOf is not null) != true) return force;

        var controllers = ArmyFormations.Controllers(security);
        string Controller(string region) => controllers.GetValueOrDefault(region, _owners[region]);
        var accessible = ArmyFormations.Stationable(scenario, _owners, controllers, force.CountryId, date);
        var groups = ArmyFormations.For(composition).ToBuilder();
        var changed = false;
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            if (group.Mission is { } mission && (!fronts.Any(item => item.BattleId == mission.BattleId) ||
                DeploymentLogistics.IsAway(group) && !DeploymentLogistics.CanDeploy(force, mission.RegionId, date)))
            {
                group = group with { Mission = null };
                if (group.Movement is { } cancelled)
                    group = ArmyFormationOperations.Complete(force.CountryId, group, cancelled, false, date, events,
                        "The original assignment ended before arrival.");
                changed = true;
            }
            if (group.Movement is { Purpose: not MarchPurpose.Transfer } movement && movement.ArrivesOn <= date)
            {
                var forward = group.Branch == MilitaryBranch.Land && group.Mission is { } active &&
                    fronts.Any(item => item.BattleId == active.BattleId && item.MayEnter && item.RegionId == movement.DestinationRegionId);
                var permitted = forward ? _routes.IntermediateAccess(group.Branch, movement, accessible)
                    : _routes.CanComplete(group.Branch, movement, accessible);
                var open = _routes.IsOpen(group.Branch, movement, date);
                group = permitted && !open && date < DateOnly.MaxValue
                    ? group with { Movement = movement with { ArrivesOn = date.AddDays(1) } }
                    : ArmyFormationOperations.Complete(force.CountryId, group, movement, permitted && open, date, events);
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
            groups[groups.IndexOf(parent)] = parent with { Personnel = parent.Personnel + detachment.Personnel };
            groups.RemoveAt(index);
            var id = FormattableString.Invariant($"army-rejoined-{detachment.Id}-{date:yyyy-MM-dd}");
            events.Add(new(id, "army_formations_merged", date, force.CountryId, parent.RegionId, "Detachment rejoins its formation",
                "The formation roster combines personnel at their home base.", null));
            changed = true;
        }

        if (hasGovernment)
        {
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
                var home = _routes.Find(group, group.Home, accessible, date: date);
                var destination = group.Home;
                if (home is null)
                {
                    var alternate = accessible.Where(region => _routes.CanStation(group.Branch, region))
                        .OrderBy(region => _routes.Distance(group.RegionId, region)).ThenBy(region => region, StringComparer.Ordinal)
                        .Select(region => (Region: region, Route: _routes.Find(group, region, accessible, date: date)))
                        .FirstOrDefault(item => item.Route is not null);
                    if (alternate.Route is null) continue;
                    (destination, home) = alternate;
                }
                if (home.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                groups[index] = Schedule(group with { HomeRegionId = destination }, destination, home, MarchPurpose.Return);
                changed = true;
            }

            void Assign(FormationFront front, MilitaryBranch branch)
            {
                if (groups.Any(group => group.Branch == branch && group.Mission?.BattleId == front.BattleId)) return;
                var candidates = groups.Where(group => group.Branch == branch && group.Mission is null && group.Movement is null &&
                    group.EquipmentPurchaseId is null &&
                    (group.Home == front.RegionId || DeploymentLogistics.CanDeploy(force, front.RegionId, date)) &&
                    (group.RegionId == front.RegionId || !threatened.Contains(group.RegionId)));
                var best = candidates.Select(group => (Group: group, Personnel: Deployable(group, front)))
                    .Where(item => item.Personnel > 0)
                    .Select(item => (item.Group, item.Personnel, Assignment: Assignment(item.Group, front, accessible, threatened, date)))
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

            int Deployable(ArmyFormation group, FormationFront front)
            {
                if (group.Branch != MilitaryBranch.Land || group.RegionId == front.RegionId ||
                    group.RegionId != group.Home || group.DetachmentOf is not null) return group.Personnel;

                // Keep a quarter of the home formation in reserve across simultaneous assignments.
                var attached = groups.Where(item => item.DetachmentOf == group.Id).Sum(item => (long)item.Personnel);
                var reserve = (group.Personnel + attached + 3) / 4;
                var commitment = Math.Min(1, front.Commitment);
                var committed = Math.Ceiling(commitment * (force.ActivePersonnel ?? group.Personnel));
                return (int)Math.Max(0, Math.Min(committed, group.Personnel - reserve));
            }
        }

        return changed ? force with { Composition = ArmyFormations.Apply(composition, groups, date) } : force;

        ArmyFormation Schedule(ArmyFormation group, string destination, FormationRoute route, MarchPurpose purpose)
        {
            if (route.Days == 0 || route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) return group;
            var id = FormattableString.Invariant($"army-{purpose}-{force.CountryId}-{group.Id}-{date:yyyy-MM-dd}");
            events.Add(new(id, purpose == MarchPurpose.Return ? "army_return_ordered" : "army_deployment_ordered",
                date, force.CountryId, group.RegionId, purpose == MarchPurpose.Return ? "Formation returning to base" : "Formation deployed",
                "The formation roster records its destination and scheduled arrival.", null));
            return group with { Movement = new(destination, date.AddDays(route.Days), id, purpose, route.Regions) };
        }
    }

    private (string Region, FormationRoute Route, double SupportDistance)? Assignment(ArmyFormation group, FormationFront front,
        HashSet<string> accessible, HashSet<string> threatened, DateOnly date)
    {
        if (group.Branch == MilitaryBranch.Land)
        {
            var path = _routes.Find(group, front.RegionId, accessible, front.MayEnter || group.RegionId == front.RegionId, date);
            return path is not null ? (front.RegionId, path, 0) : null;
        }
        var range = group.Branch == MilitaryBranch.Air ? 340 : 260;
        var basis = accessible.Where(region => _routes.CanStation(group.Branch, region) && !threatened.Contains(region))
            .Select(region => (Region: region, Distance: _routes.Distance(region, front.RegionId)))
            .Where(item => item.Distance <= range)
            .OrderBy(item => item.Distance).ThenBy(item => item.Region, StringComparer.Ordinal)
            .Select(item => (item.Region, Route: _routes.Find(group, item.Region, accessible), item.Distance))
            .FirstOrDefault(item => item.Route is not null);
        return basis.Route is not null ? (basis.Region, basis.Route, basis.Distance) : null;
    }
}
