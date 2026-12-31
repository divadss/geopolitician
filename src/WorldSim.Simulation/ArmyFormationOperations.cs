using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ArmyFormationOperations
{
    public static WorldState Order(WorldState world, WorldCommand command)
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
    }

    private static FormationAuthorization Split(ImmutableArray<ArmyFormation> groups, ArmyFormation formation, int personnel, string id)
    {
        if (personnel <= 0 || personnel >= formation.Personnel || formation.EquipmentPurchaseId is not null || formation.DetachmentOf is not null)
            throw new InvalidOperationException("Choose a smaller personnel count from a regular formation.");
        var establishment = CampaignModel.Establishment(formation, personnel);
        var remaining = formation with
        {
            Personnel = formation.Personnel - personnel,
            Establishment = formation.Establishment - establishment
        };
        var separated = formation with { Id = id, Personnel = personnel, Establishment = establishment };
        return new(groups.Replace(formation, remaining).Add(separated), "army_split", "Formation split",
            "The two formations serve at the same station.");
    }

    private static FormationAuthorization Merge(ImmutableArray<ArmyFormation> groups, ArmyFormation formation, string partnerId)
    {
        var partner = groups.FirstOrDefault(item => item.Id == partnerId);
        if (partner is not { Personnel: > 0, Movement: null, Mission: null, EquipmentPurchaseId: null, DetachmentOf: null } ||
            partner.Id == formation.Id || partner.RegionId != formation.RegionId || !Compatible(partner, formation) ||
            formation.EquipmentPurchaseId is not null || formation.DetachmentOf is not null ||
            groups.Any(item => item.DetachmentOf == partner.Id || item.DetachmentOf == formation.Id))
            throw new InvalidOperationException("Choose two compatible formations at the same station with no active detachments.");
        var merged = Combine(formation, partner);
        return new(groups.Remove(partner).Replace(formation, merged), "army_merged", "Formations merged",
            "Both personnel rosters are recorded under one formation.");
    }

    // Combining two rosters keeps the first one's classification. In particular,
    // an unspecified standing unit uses national training, not professional quality.
    internal static bool Compatible(ArmyFormation first, ArmyFormation second) =>
        first.Home == second.Home && first.Branch == second.Branch && first.Mobility == second.Mobility &&
        first.ServiceType == second.ServiceType && first.EquipmentPurchaseId == second.EquipmentPurchaseId;

    internal static DateOnly RecoveryUntil(ArmyFormation group, DateOnly date)
    {
        var rest = date.AddDays(Math.Min(2, DateOnly.MaxValue.DayNumber - date.DayNumber));
        return group.RestUntil is { } ordered && ordered > rest ? ordered : rest;
    }

    internal static ArmyFormation Combine(ArmyFormation first, ArmyFormation second)
    {
        // Zero is the legacy representation of a fully staffed formation.
        static int Posts(ArmyFormation g) => g.Establishment == 0 ? g.Personnel : g.Establishment;
        var establishment = first.Establishment == 0 && second.Establishment == 0 ? 0 : checked(Posts(first) + Posts(second));
        return Join(first, second, second.Personnel, establishment);
    }

    // Replacements occupy vacant posts in the receiving unit. Their arrival
    // does not expand that unit's establishment as a merger would.
    internal static ArmyFormation Reinforce(ArmyFormation unit, ArmyFormation column, int count) =>
        Join(unit, column, count, unit.Establishment);

    private static ArmyFormation Join(ArmyFormation first, ArmyFormation second, int count, int establishment)
    {
        var total = checked(first.Personnel + count);
        double Average(double a, double b) => a == b || total == 0 ? a : (a * first.Personnel + b * count) / total;
        static DateOnly? Later(DateOnly? a, DateOnly? b) => a == null || b > a ? b : a;
        return first with
        {
            Personnel = total,
            Establishment = establishment,
            Experience = Average(first.Experience, second.Experience),
            JointDays = Average(first.JointDays, second.JointDays),
            CrewPractice = Average(first.CrewPractice, second.CrewPractice),
            StaffPractice = Average(first.StaffPractice, second.StaffPractice),
            Fatigue = Average(first.Fatigue, second.Fatigue),
            RestUntil = Later(first.RestUntil, second.RestUntil),
            DispersedUntil = Later(first.DispersedUntil, second.DispersedUntil),
            SuppressedUntil = Later(first.SuppressedUntil, second.SuppressedUntil)
        };
    }

    private sealed record FormationAuthorization(ImmutableArray<ArmyFormation> Groups, string Type, string Title, string Explanation);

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
