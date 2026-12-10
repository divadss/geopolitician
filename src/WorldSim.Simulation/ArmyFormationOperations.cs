using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static WorldState Order(Scenario scenario, WorldState world, WorldCommand command)
    {
        if (scenario.Map != "fiction" || world.Security is not { } security || command.Army is not { } order)
            throw new InvalidOperationException("Army orders are available in the fictional scenario.");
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
                if (world.Date == DateOnly.MaxValue ||
                    !ArmyFormations.Destinations(scenario, security, order.CountryId, formation.RegionId, world.Date.AddDays(1))
                        .Contains(order.DestinationRegionId, StringComparer.Ordinal))
                    throw new InvalidOperationException("Choose a region where this country can station the formation.");
                groups[index] = formation with { Movement = new(order.DestinationRegionId!, world.Date.AddDays(1), eventId) };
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
                if (formation.Branch != other.Branch)
                    throw new InvalidOperationException("Merge formations from the same service branch.");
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
        if (composition?.Formations is not { } groups || groups.All(item => item.Movement?.ArrivesOn > date || item.Movement is null))
            return composition;
        var updated = groups.Select(formation =>
        {
            if (formation.Movement is not { } move || move.ArrivesOn > date) return formation;
            var arrived = ArmyFormations.Destinations(scenario, security, force.CountryId, formation.RegionId, date)
                .Contains(move.DestinationRegionId, StringComparer.Ordinal);
            var region = arrived ? move.DestinationRegionId : formation.RegionId;
            events.Add(new(move.OrderId + "-result", arrived ? "army_arrived" : "army_move_cancelled", date,
                force.CountryId, region, arrived ? "Formation arrives" : "Formation movement cancelled",
                arrived ? "The regional roster now includes the arriving formation." : "Permission to station this formation is unavailable.",
                move.OrderId));
            return formation with { RegionId = region, Movement = null };
        });
        return ArmyFormations.Apply(composition, updated, date);
    }
}
