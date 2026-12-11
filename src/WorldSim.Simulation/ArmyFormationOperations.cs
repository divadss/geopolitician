using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static WorldState OrderFleet(Scenario scenario, IReadOnlyDictionary<string, string> owners, FormationRoutes routes,
        WorldState world, WorldCommand command)
    {
        var order = command.Army!;
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world advanced. Review the current fleet before issuing a transfer.");
        if (world.Security is not { } security ||
            world.Countries.FirstOrDefault(item => item.Id == order.CountryId) is not { } government ||
            government.Institutions is { HasState: false })
            throw new InvalidOperationException("The government cannot authorize a fleet transfer.");
        var force = security.Defense.FirstOrDefault(item => item.CountryId == order.CountryId);
        if (force?.Composition is not { } composition || force.Governance?.CanAuthorize == false)
            throw new InvalidOperationException("The government cannot authorize a fleet transfer.");
        var groups = ArmyFormations.For(composition);
        var fleet = groups.FirstOrDefault(item => item.Id == order.FormationId);
        if (fleet is not { Branch: MilitaryBranch.Navy, Personnel: > 0, Movement: null, Mission: null })
            throw new InvalidOperationException("Choose a stationary fleet without an active assignment.");
        var destination = order.DestinationRegionId!;
        var accessible = ArmyFormations.Stationable(scenario, owners, ArmyFormations.Controllers(security), force.CountryId, world.Date);
        var route = routes.Find(fleet, destination, accessible, date: world.Date);
        if (route is not { Days: > 0 } || route.Days > DateOnly.MaxValue.DayNumber - world.Date.DayNumber)
            throw new InvalidOperationException("Choose a reachable sea region or a port with access permission.");
        var id = $"fleet-transfer-{command.Id:N}";
        var movement = new FormationMovement(destination, world.Date.AddDays(route.Days), id,
            Route: route.Regions, StartedOn: world.Date, LegArrivalDays: route.LegArrivalDays);
        var next = composition with { Formations = groups.Replace(fleet, fleet with { Movement = movement }) };
        return world with
        {
            Revision = world.Revision + 1,
            Security = security with { Defense = security.Defense.Replace(force, force with { Composition = next }) },
            Events = [new(id, "fleet_transfer_ordered", world.Date, force.CountryId, fleet.RegionId,
                "Fleet transfer authorized", "The formation will move through the maritime regions to its new station.", null)]
        };
    }

    public static MilitaryCompositionState? Arrive(Scenario scenario, SecurityState security, DefenseState force,
        MilitaryCompositionState? composition, IReadOnlyDictionary<string, string> owners, FormationRoutes? routes,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (composition?.Formations is not { } groups ||
            !groups.Any(item => item.Movement is { Purpose: MarchPurpose.Transfer } move &&
                (move.ArrivesOn <= date || move.StartedOn is { } start && start < date)))
            return composition;
        var accessible = ArmyFormations.Stationable(scenario, owners, ArmyFormations.Controllers(security), force.CountryId, date);
        var updated = groups.Select(formation =>
        {
            if (formation.Movement is not { Purpose: MarchPurpose.Transfer } move) return formation;
            var permitted = routes?.CanComplete(formation.Branch, move, accessible) ?? accessible.Contains(move.DestinationRegionId);
            if (date < move.ArrivesOn)
            {
                if (move.StartedOn is not { } start || move.Route is not { Length: > 2 } path || date <= start) return formation;
                if (!permitted) return Complete(force.CountryId, formation, move, false, date, events);
                var elapsed = date.DayNumber - start.DayNumber;
                var reached = move.LegArrivalDays?.TakeWhile(day => day <= elapsed).Count() ?? 1;
                var location = path[Math.Clamp(reached - 1, 0, path.Length - 2)];
                return location == formation.RegionId ? formation : formation with { RegionId = location, HomeRegionId = formation.Home };
            }
            var open = routes?.IsOpen(formation.Branch, move, date) != false;
            if (permitted && !open && date < DateOnly.MaxValue)
                return formation with { Movement = move with { ArrivesOn = date.AddDays(1) } };
            return Complete(force.CountryId, formation, move, permitted && open, date, events);
        }).ToArray();
        return updated.SequenceEqual(groups) ? composition : ArmyFormations.Apply(composition, updated, date);
    }

    public static ArmyFormation Complete(string country, ArmyFormation formation, FormationMovement movement, bool arrived,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, string cancellation = "Permission to use the route or destination changed.")
    {
        var region = arrived ? movement.DestinationRegionId : formation.RegionId;
        events.Add(new(movement.OrderId + "-result", arrived ? "army_arrived" : "army_move_cancelled", date,
            country, region, arrived ? "Formation arrives" : "Formation movement cancelled",
            arrived ? "The regional roster now includes the arriving formation." : cancellation,
            movement.OrderId));
        return formation with
        {
            RegionId = region,
            Movement = null,
            HomeRegionId = movement.Purpose == MarchPurpose.Transfer && arrived ? region : formation.HomeRegionId,
            Mission = arrived ? formation.Mission : null
        };
    }
}
