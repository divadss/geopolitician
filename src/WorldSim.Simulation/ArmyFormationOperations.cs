using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static MilitaryCompositionState? Arrive(Scenario scenario, SecurityState security, DefenseState force,
        MilitaryCompositionState? composition, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (composition?.Formations is not { } groups ||
            !groups.Any(item => item.Movement is { Purpose: MarchPurpose.Transfer } move && move.ArrivesOn <= date))
            return composition;
        var accessible = ArmyFormations.Stationable(scenario, ArmyFormations.RegionOwners(scenario),
            ArmyFormations.Controllers(security), force.CountryId, date);
        var routes = scenario.Security?.FormationNetwork is { } network ? new FormationRoutes(scenario, network) : null;
        var updated = groups.Select(formation =>
        {
            if (formation.Movement is not { Purpose: MarchPurpose.Transfer } move || move.ArrivesOn > date) return formation;
            var arrived = accessible.Contains(move.DestinationRegionId) &&
                (move.Route?.Skip(1).SkipLast(1).All(accessible.Contains) ?? true);
            var open = routes?.IsOpen(formation.Branch, move, date) != false;
            if (arrived && !open && date < DateOnly.MaxValue)
                return formation with { Movement = move with { ArrivesOn = date.AddDays(1) } };
            return Complete(force.CountryId, formation, move, arrived && open, date, events);
        });
        return ArmyFormations.Apply(composition, updated, date);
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
