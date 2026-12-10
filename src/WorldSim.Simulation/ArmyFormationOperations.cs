using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static WorldState Order(Scenario scenario, WorldState world, WorldCommand command)
    {
        if (world.Security is not { } security || command.Army is not { } order)
            throw new InvalidOperationException("No military roster is available for this world.");
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The army has changed. Refresh its orders and try again.");
        if (world.Countries.FirstOrDefault(item => item.Id == order.CountryId)?.Institutions is { HasState: false })
            throw new InvalidOperationException("There is no government able to issue the order.");

        var defense = security.Defense.ToBuilder();
        var force = defense.FirstOrDefault(item => item.CountryId == order.CountryId);
        if (force?.Composition is not { } composition)
            throw new InvalidOperationException("The country has no regional formations.");
        var groups = ArmyFormations.For(composition).ToBuilder();
        var formation = groups.FirstOrDefault(item => item.Id == order.FormationId);
        if (formation is null || formation.Movement is not null)
            throw new InvalidOperationException("Choose a stationary formation.");
        var index = groups.IndexOf(formation);
        var eventId = $"army-order-{command.Id:N}";
        string title;
        switch (command.Kind)
        {
            case "army-move":
                var destination = order.DestinationRegionId!;
                var route = scenario.Security?.FormationNetwork is { } network
                    ? new FormationRoutes(scenario, network).Transfer(formation, destination, security, order.CountryId, world.Date)
                    : world.Date < DateOnly.MaxValue &&
                        ArmyFormations.Destinations(scenario, security, order.CountryId, formation.RegionId, world.Date.AddDays(1))
                            .Contains(destination, StringComparer.Ordinal) ? new FormationRoute(1, [formation.RegionId, destination]) : null;
                if (route is null)
                    throw new InvalidOperationException("Choose a reachable region where this formation can be stationed.");
                groups[index] = formation with
                {
                    Movement = new(destination, world.Date.AddDays(route.Days), eventId, Route: route.Regions),
                    Mission = null
                };
                title = "Formation movement ordered";
                break;
            case "army-split":
                if (order.Personnel is not { } count || count <= 0 || count >= formation.Personnel)
                    throw new InvalidOperationException("A split must leave personnel in both formations.");
                groups[index] = formation with { Personnel = formation.Personnel - count };
                groups.Add(formation with { Id = command.Id.ToString("N"), Personnel = count });
                title = "Formation split";
                break;
            case "army-merge":
                var other = groups.FirstOrDefault(item => item.Id == order.MergeWith && item.Id != formation.Id);
                if (other is null || other.Movement is not null || formation.RegionId != other.RegionId)
                    throw new InvalidOperationException("Only stationary formations in the same region can merge.");
                if (formation.Branch != other.Branch || formation.Mobility.GetValueOrDefault() != other.Mobility.GetValueOrDefault() ||
                    formation.Mission != other.Mission)
                    throw new InvalidOperationException("Merge formations with the same service branch, mobility and assignment.");
                groups[index] = formation with { Personnel = formation.Personnel + other.Personnel };
                groups.Remove(other);
                title = "Formations merged";
                break;
            default:
                throw new InvalidOperationException("Unknown formation order.");
        }

        defense[defense.IndexOf(force)] = force with { Composition = ArmyFormations.Apply(composition, groups, world.Date) };
        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with { Defense = defense.ToImmutable() },
            Events = [new(eventId, command.Kind, world.Date, order.CountryId, formation.RegionId, title,
                "The formation roster records the order.", null)]
        };
    }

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
            RegionId = region, Movement = null,
            HomeRegionId = movement.Purpose == MarchPurpose.Transfer && arrived ? region : formation.HomeRegionId,
            Mission = arrived ? formation.Mission : null
        };
    }
}
