using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static WorldState Order(Scenario scenario, IReadOnlyDictionary<string, string> owners, FormationRoutes routes,
        WorldState world, WorldCommand command)
    {
        var order = command.Army!;
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world advanced. Review the current formation before issuing an order.");
        if (world.Security is not { } security ||
            world.Countries.FirstOrDefault(item => item.Id == order.CountryId) is not { } government ||
            government.Institutions is { HasState: false })
            throw new InvalidOperationException("The government cannot authorize this formation order.");
        var force = security.Defense.FirstOrDefault(item => item.CountryId == order.CountryId);
        if (force?.Composition is not { } composition || force.Governance?.CanAuthorize == false)
            throw new InvalidOperationException("The government cannot authorize this formation order.");
        var groups = ArmyFormations.For(composition);
        var formation = groups.FirstOrDefault(item => item.Id == order.FormationId);
        if (formation is not { Personnel: > 0, Movement: null, Mission: null })
            throw new InvalidOperationException("Choose a stationary formation without an active assignment.");

        var id = FormattableString.Invariant($"{command.Kind}-{command.Id:N}");
        var authorization = command.Kind switch
        {
            "army-split" => Split(groups, formation, order.Personnel!.Value, id),
            "army-merge" => Merge(groups, formation, order.MergeWith!),
            "army-move" or "fleet-transfer" => Transfer(),
            _ => throw new InvalidOperationException("Unknown formation order.")
        };
        var next = ArmyFormations.Apply(composition, authorization.Groups, world.Date);
        return world with
        {
            Revision = world.Revision + 1,
            Security = security with { Defense = security.Defense.Replace(force, force with { Composition = next }) },
            Events = [new(id, authorization.Type, world.Date, force.CountryId, formation.RegionId,
                authorization.Title, authorization.Explanation, null)]
        };

        FormationAuthorization Transfer()
        {
            var fleet = command.Kind == "fleet-transfer";
            if ((formation.Branch == MilitaryBranch.Navy) != fleet)
                throw new InvalidOperationException("Use the appropriate transfer for the formation's service.");
            var accessible = Accessible(scenario, security, owners, force.CountryId, world.Date, fleet);
            var route = routes.Find(formation, order.DestinationRegionId!, accessible, date: world.Date);
            if (route is not { Days: > 0 } || route.Days > DateOnly.MaxValue.DayNumber - world.Date.DayNumber)
                throw new InvalidOperationException("Choose a reachable station with access permission.");
            var movement = new FormationMovement(order.DestinationRegionId!, world.Date.AddDays(route.Days), id,
                Route: route.Regions, StartedOn: world.Date, LegArrivalDays: route.LegArrivalDays);
            return new(groups.Replace(formation, formation with { Movement = movement }),
                fleet ? "fleet_transfer_ordered" : "army_transfer_ordered",
                fleet ? "Fleet transfer authorized" : "Formation transfer authorized",
                "The formation is scheduled to relocate to its new station.");
        }
    }

    private static FormationAuthorization Split(ImmutableArray<ArmyFormation> groups, ArmyFormation formation, int personnel, string id)
    {
        if (personnel <= 0 || personnel >= formation.Personnel || formation.EquipmentPurchaseId is not null || formation.DetachmentOf is not null)
            throw new InvalidOperationException("Choose a smaller personnel count from a regular formation.");
        var remaining = formation with { Personnel = formation.Personnel - personnel };
        var separated = formation with { Id = id, Personnel = personnel };
        return new(groups.Replace(formation, remaining).Add(separated), "army_split", "Formation split",
            "The two formations serve at the same station.");
    }

    private static FormationAuthorization Merge(ImmutableArray<ArmyFormation> groups, ArmyFormation formation, string partnerId)
    {
        var partner = groups.FirstOrDefault(item => item.Id == partnerId);
        if (partner is not { Personnel: > 0, Movement: null, Mission: null, EquipmentPurchaseId: null, DetachmentOf: null } ||
            partner.Id == formation.Id || partner.RegionId != formation.RegionId || partner.Home != formation.Home ||
            partner.Branch != formation.Branch || partner.Mobility != formation.Mobility ||
            formation.EquipmentPurchaseId is not null || formation.DetachmentOf is not null ||
            groups.Any(item => item.DetachmentOf == partner.Id || item.DetachmentOf == formation.Id))
            throw new InvalidOperationException("Choose two compatible formations at the same station with no active detachments.");
        var merged = formation with { Personnel = formation.Personnel + partner.Personnel };
        return new(groups.Remove(partner).Replace(formation, merged), "army_merged", "Formations merged",
            "Both personnel rosters are recorded under one formation.");
    }

    private static HashSet<string> Accessible(Scenario scenario, SecurityState security, IReadOnlyDictionary<string, string> owners,
        string country, DateOnly date, bool fleet)
    {
        var accessible = ArmyFormations.Stationable(scenario, owners, ArmyFormations.Controllers(security), country, date);
        if (fleet) return accessible;
        accessible.ExceptWith((security.Occupations ?? []).Select(item => item.RegionId));
        accessible.ExceptWith((security.ContestedControl ?? []).Select(item => item.RegionId));
        return accessible;
    }

    private sealed record FormationAuthorization(ImmutableArray<ArmyFormation> Groups, string Type, string Title, string Explanation);

    public static MilitaryCompositionState? Arrive(Scenario scenario, SecurityState security, DefenseState force,
        MilitaryCompositionState? composition, IReadOnlyDictionary<string, string> owners, FormationRoutes? routes,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (composition?.Formations is not { } groups ||
            !groups.Any(item => item.Movement is { Purpose: MarchPurpose.Transfer } move &&
                (move.ArrivesOn <= date || move.StartedOn is { } start && start < date)))
            return composition;
        var stations = Accessible(scenario, security, owners, force.CountryId, date, fleet: false);
        var maritime = Accessible(scenario, security, owners, force.CountryId, date, fleet: true);
        var updated = groups.Select(formation =>
        {
            if (formation.Movement is not { Purpose: MarchPurpose.Transfer } move) return formation;
            var accessible = formation.Branch == MilitaryBranch.Navy ? maritime : stations;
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
