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

    // Older, already authorised purchases remain single-payment contracts.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Instalments { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Supplier { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Plant { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Held { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Paid { get; init; }
    [JsonIgnore]
    public double MonthlyPayment => CostMillions / Math.Max(1, Instalments);
}

public sealed record EquipmentOffer(EquipmentType Type, MilitaryBranch Branch, double BasePriceUsdMillions, int CrewPerUnit)
{
    public double UnitPrice(int techPower) => BasePriceUsdMillions * (0.5 + techPower / 100d);

    public int ProductionMonths => EquipmentRoster.CategoryOf(Type) switch
    {
        EquipmentCategory.Tanks => 5,
        EquipmentCategory.Artillery => 3,
        EquipmentCategory.ArmoredVehicles => 2,
        EquipmentCategory.AircraftCarriers => 72,
        _ => Instalments
    };

    // Standard lots can come from stock. New aircraft and ships require
    // commissioning, with investment paid as the work progresses.
    public int Instalments => Type switch
    {
        EquipmentType.AircraftCarriers => 60,
        EquipmentType.Submarines => 36,
        EquipmentType.SurfaceCombatants => 24,
        EquipmentType.PatrolAndSupportShips => 6,
        _ when Branch == MilitaryBranch.Air => BasePriceUsdMillions >= 50 ? 18 : BasePriceUsdMillions >= 10 ? 9 : 3,
        _ => 1
    };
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

    // An order may draw on domestic upgrades or a currently accessible
    // industrial partner. Budget alone does not grant frontier technology.
    public static int Grade(Scenario scenario, WorldState world, DefenseState producer, EquipmentOffer offer)
    {
        if (EquipmentRoster.CategoryOf(offer.Type) is not { } category) return 0;
        var estimate = scenario.Security?.EquipmentEstimates?.GetValueOrDefault(producer.CountryId);
        var baseline = estimate != null && estimate.EffectiveOn <= world.Date
            ? estimate.TechBaseline : Math.Max(50, (int)producer.Readiness);
        var refits = offer.Branch switch
        {
            MilitaryBranch.Air => producer.Refits?.Air,
            MilitaryBranch.Navy => producer.Refits?.Navy,
            _ => producer.Refits?.Land
        };
        var milestones = world.Countries.FirstOrDefault(c => c.Id == producer.CountryId)?.Development?.Milestones.Length ?? 0;
        return EquipmentTechnology.Opening(producer.CountryId, baseline).Grade(category) +
            (int)Math.Floor(refits ?? 0) + 2 * milestones;
    }

    public static int QualityLimit(Scenario scenario, WorldState world, DefenseState force, EquipmentOffer offer)
    {
        int Level(DefenseState producer) => Grade(scenario, world, producer, offer);
        bool Restricted(string from, string to) =>
            world.PlayerStates?.Restrictions(from, to, world.Date) is { Sanctions: true } or { Embargo: true };

        var limit = Level(force) + 5;
        if (force.Industry is { } industry && world.Security is { } security)
            foreach (var deal in industry.Deals)
            {
                if (deal.Buyer != force.CountryId || deal.Value <= 0 ||
                    industry.Restrictions.Any(r => r.Seller == deal.Seller && r.Buyer == force.CountryId) ||
                    Restricted(deal.Seller, force.CountryId) ||
                    security.Disputes.Any(w => w.Opposes(force.CountryId, deal.Seller)) ||
                    security.Defense.FirstOrDefault(f => f.CountryId == deal.Seller) is not { } producer) continue;
                limit = Math.Max(limit, Level(producer));
            }
        return Math.Clamp(limit, 0, 100);
    }

    public static double? MonthlyAuthority(DefenseState force, FiscalMandate? law) =>
        force.ApprovedMonthlyBudget is { } ceiling ? Math.Max(0, ceiling + (law?.DefenceTransfer ?? 0) / 12) : null;

    public static double AvailableBudget(DefenseState force, FiscalMandate? law = null) => Math.Max(0,
        MonthlyAuthority(force, law).GetValueOrDefault() * 0.75 *
        (force.Composition?.Services.Sum(item => item.Plan.BudgetShare * item.Plan.InvestmentShare) ?? 0) -
        (force.EquipmentPurchases ?? []).Where(item => item.Status == ProcurementStatus.Pending).Sum(item => item.MonthlyPayment));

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
