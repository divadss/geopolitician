using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<CrewSource>))]
public enum CrewSource { Infantry, Unallocated }

[JsonConverter(typeof(JsonStringEnumConverter<ProcurementStatus>))]
public enum ProcurementStatus { Pending, Delivered, Cancelled }

public sealed record EquipmentOrder(string CountryId, string RegionId, EquipmentType Type, int Quantity, int TechPower,
    CrewSource CrewSource, long ExpectedRevision);

public sealed record EquipmentPurchase(Guid Id, EquipmentType Type, int Quantity, int TechPower, string RegionId,
    CrewSource CrewSource, int CrewPerUnit, double CostMillions, DateOnly OrderedOn,
    ProcurementStatus Status = ProcurementStatus.Pending, DateOnly? SettledOn = null, string? Reason = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FieldInventory? FieldLoss { get; init; }
}

public sealed record EquipmentOffer(EquipmentType Type, MilitaryBranch Branch, double BasePriceUsdMillions, int CrewPerUnit)
{
    public double UnitPrice(int techPower) => BasePriceUsdMillions * (0.5 + techPower / 100d);
}

public static class EquipmentMarket
{
    // Scenario prices and abstract staffing requirements.
    public static IReadOnlyList<EquipmentOffer> Offers { get; } = Array.AsReadOnly<EquipmentOffer>(
    [
        new(EquipmentType.MainBattleTanks, MilitaryBranch.Land, 2, 4),
        new(EquipmentType.LightTanks, MilitaryBranch.Land, 0.9, 3),
        new(EquipmentType.InfantryFightingVehicles, MilitaryBranch.Land, 0.8, 3),
        new(EquipmentType.ArmoredPersonnelCarriers, MilitaryBranch.Land, 0.55, 2),
        new(EquipmentType.ArmoredReconnaissanceVehicles, MilitaryBranch.Land, 0.45, 2),
        new(EquipmentType.TowedArtillery, MilitaryBranch.Land, 0.25, 4),
        new(EquipmentType.SelfPropelledArtillery, MilitaryBranch.Land, 1.1, 4),
        new(EquipmentType.RocketArtillery, MilitaryBranch.Land, 0.8, 3),
        new(EquipmentType.Bombers, MilitaryBranch.Air, 32, 12),
        new(EquipmentType.Fighters, MilitaryBranch.Air, 12, 6),
        new(EquipmentType.TransportAircraft, MilitaryBranch.Air, 8, 8),
        new(EquipmentType.LightTransport, MilitaryBranch.Air, 4, 5),
        new(EquipmentType.TacticalTransport, MilitaryBranch.Air, 18, 8),
        new(EquipmentType.HeavyTransport, MilitaryBranch.Air, 65, 12),
        new(EquipmentType.OutsizeTransport, MilitaryBranch.Air, 125, 16),
        new(EquipmentType.TankerAircraft, MilitaryBranch.Air, 60, 12),
        new(EquipmentType.EarlyWarningAircraft, MilitaryBranch.Air, 100, 18),
        new(EquipmentType.TrainerAircraft, MilitaryBranch.Air, 1.5, 3),
        new(EquipmentType.ReconnaissanceAircraft, MilitaryBranch.Air, 6, 6),
        new(EquipmentType.AttackHelicopters, MilitaryBranch.Air, 4, 5),
        new(EquipmentType.SurfaceCombatants, MilitaryBranch.Navy, 70, 90),
        new(EquipmentType.PatrolAndSupportShips, MilitaryBranch.Navy, 7, 18),
        new(EquipmentType.AircraftCarriers, MilitaryBranch.Navy, 3200, 1200),
        new(EquipmentType.Submarines, MilitaryBranch.Navy, 95, 45)
    ]);

    public static bool IsInfantry(ArmyFormation item) =>
        item is { Branch: MilitaryBranch.Land, EquipmentPurchaseId: null } && item.Mobility != GroundMobility.Mechanized;

    public static int CrewAvailable(MilitaryCompositionState composition, CrewSource source, string regionId)
    {
        if (source == CrewSource.Unallocated)
        {
            var personnel = composition.Services.FirstOrDefault(item => item.Plan.Branch == MilitaryBranch.Unallocated)?.Plan.Personnel ?? 0;
            var stationed = composition.Presence.Where(item => item.Branch == MilitaryBranch.Unallocated).Sum(item => item.Personnel);
            return Math.Max(0, personnel - stationed);
        }

        var local = ArmyFormations.For(composition).Where(item => CanReassignInfantry(item, regionId)).Sum(item => item.Personnel);
        var land = composition.Services.FirstOrDefault(item => item.Plan.Branch == MilitaryBranch.Land)?.Plan;
        return Math.Min(local, land?.Infantry ?? land?.Personnel ?? 0);
    }

    public static bool CanReassignInfantry(ArmyFormation item, string regionId) =>
        IsInfantry(item) && item.ServiceType is not ("Reserve" or "Mobilized") && item is { Movement: null, Mission: null, DetachmentOf: null } &&
        item.RegionId == regionId && item.Home == regionId;

    public static bool CanStation(MilitaryCompositionState composition, MilitaryBranch branch, string regionId) =>
        composition.Services.Any(item => item.Plan.Branch == branch && item.Plan.Personnel is not null) &&
        (branch == MilitaryBranch.Land || composition.Presence.Any(item =>
            item.Branch == branch && item.RegionId == regionId && item.Personnel > 0));

    public static double AvailableBudget(DefenseState force) => Math.Max(0,
        force.ApprovedMonthlyBudget.GetValueOrDefault() * 0.75 *
        (force.Composition?.Services.Sum(item => item.Plan.BudgetShare * item.Plan.InvestmentShare) ?? 0) -
        (force.EquipmentPurchases ?? []).Where(item => item.Status == ProcurementStatus.Pending).Sum(item => item.CostMillions));

    public static int AvailableCrew(DefenseState force, CrewSource source, string regionId)
    {
        if (force.Composition is not { } composition) return 0;
        var pending = (force.EquipmentPurchases ?? []).Where(item => item.Status == ProcurementStatus.Pending && item.CrewSource == source);
        var local = CrewAvailable(composition, source, regionId) - pending
            .Where(item => source == CrewSource.Unallocated || item.RegionId == regionId)
            .Sum(item => (long)item.Quantity * item.CrewPerUnit);
        if (source == CrewSource.Infantry)
        {
            var land = composition.Services.FirstOrDefault(item => item.Plan.Branch == MilitaryBranch.Land)?.Plan;
            local = Math.Min(local, (land?.Infantry ?? land?.Personnel ?? 0) - pending.Sum(item => (long)item.Quantity * item.CrewPerUnit));
        }
        return (int)Math.Max(0, local);
    }
}
