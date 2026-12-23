using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record ArmyOrder(string CountryId, string FormationId, long ExpectedRevision,
    string? DestinationRegionId = null, int? Personnel = null, string? MergeWith = null);

public sealed record ArmyFormation(string Id, string RegionId, MilitaryBranch Branch, int Personnel,
    FormationMovement? Movement = null, string? HomeRegionId = null, GroundMobility? Mobility = null,
    FormationMission? Mission = null, string? DetachmentOf = null, Guid? EquipmentPurchaseId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Fatigue = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? RestUntil = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Experience { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? DispersedUntil { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? SuppressedUntil { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Establishment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ServiceType { get; init; }
    public string Home => HomeRegionId ?? RegionId;
}

[JsonConverter(typeof(JsonStringEnumConverter<GroundMobility>))]
public enum GroundMobility { Infantry, Mechanized }

[JsonConverter(typeof(JsonStringEnumConverter<MarchPurpose>))]
public enum MarchPurpose { Transfer, Deployment, Return, Cruise }

public sealed record FormationMission(string BattleId, string RegionId, bool Defending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OverseasLift? Lift = null);

// An off-map assignment retains its administrative home. Load measures shared
// passenger and cargo space, not additional personnel or newly acquired equipment.
public sealed record EquipmentConvoy(string Terminal, string? ReceivingTerminal, int Loaded, int Remaining);

public sealed record ShoreTransfer(DateOnly On, int CargoPending, double Delivery, double Exposure);

public sealed record OverseasLift(string Mode, string Terminal, int Cargo, int Loaded, int Remaining,
    bool Returning = false)
{
    public string? LandingBattle { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int VoyageDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? AdvancedOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? OrderedOn { get; init; }
    // Unfinished march to the departure terminal, before any seats are booked.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Approach { get; init; }
    // One entry per surface travel day, starting at the receiving hub.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Onward { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReceivingTerminal { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EquipmentConvoy? Freight { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShoreTransfer? Landing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Unloaded { get; init; }
    [JsonIgnore] public bool Equipped => Arrived && Landing is not { CargoPending: > 0 } && (Freight == null || Freight.Remaining == 0);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SupplyDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CargoLossShare { get; init; }
    public double Sustainment { get; init; } = 1;
    [JsonIgnore] public bool Arrived => !Returning && Remaining == 0;
}

public sealed record FormationMovement(string DestinationRegionId, DateOnly ArrivesOn, string OrderId,
    MarchPurpose Purpose = MarchPurpose.Transfer, ImmutableArray<string>? Route = null, DateOnly? StartedOn = null,
    ImmutableArray<int>? LegArrivalDays = null, int LegIndex = 0, double LegProgress = 0, double DistanceKm = 0,
    string? Mode = null, string? Waiting = null, MovementCosts? Costs = null, int Reroutes = 0,
    ImmutableArray<TransitPermit>? Transit = null, int WaitingDays = 0);

public sealed record TransitPermit(string CountryId, string Basis, DateOnly? Until = null);

public sealed record MovementCosts(double Transport = 0, double Allowances = 0, double Lodging = 0,
    double Civil = 0, double Transit = 0, double Repatriation = 0)
{
    public double Total => Transport + Allowances + Lodging + Civil + Transit + Repatriation;
    public MovementCosts Scale(double ratio) => new(Transport * ratio, Allowances * ratio, Lodging * ratio, Civil * ratio, Transit * ratio, Repatriation * ratio);
    public MovementCosts Add(MovementCosts other) => new(Transport + other.Transport, Allowances + other.Allowances,
        Lodging + other.Lodging, Civil + other.Civil, Transit + other.Transit, Repatriation + other.Repatriation);
}

public sealed record MovementAccount(MovementCosts Accrued, MovementCosts LastMonth);

public sealed record FormationLink(string From, string To, bool SeaCrossing = false, bool FleetOnly = false,
    int? SeaDistanceKm = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? BorderKm { get; init; }
}

public sealed record FormationNetwork(ImmutableArray<FormationLink> Links, ImmutableArray<string>? Airfields = null,
    ImmutableArray<string>? Ports = null, double DistanceScale = 1, ImmutableArray<SeaRegion>? SeaRegions = null,
    ImmutableDictionary<string, CoastalCell>? CoastalCells = null, ImmutableArray<string>? InlandPorts = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableDictionary<string, LandingCoast>? LandingCoasts { get; init; }
    public IEnumerable<string> LandingRegions() => LandingCoasts?.Keys ?? OceanPorts().Concat(
        Links.Where(l => l.SeaCrossing && l.FleetOnly).SelectMany(l => new[] { l.From, l.To })
            .Except(InlandPorts ?? []).Where(r => !r.StartsWith("sea-", StringComparison.Ordinal)));

    // Ocean cargo corridors cannot use a berth in an isolated basin.
    public IEnumerable<string> OceanPorts() => (Ports ?? []).Except(InlandPorts ?? [], StringComparer.Ordinal);
}

public sealed record LandingCoast(double Km, double Steep, double Shoal, double Exposure);

public sealed record CoastalCell(double Longitude, double Latitude);

public sealed record SeaRegion(string Id, double Longitude, double Latitude, double West, double South, double East, double North,
    string? Basin = null, double[][]? Outline = null)
{
    public string Name => Outline != null ? Basin! : (Basin ?? "Sea") + " " + Id[4..];
    public double AreaKm2
    {
        get
        {
            const double radians = Math.PI / 180;
            const double scale = 6_371d * 6_371 * radians;
            if (Outline == null) return scale * (East - West) * (Math.Sin(North * radians) - Math.Sin(South * radians));
            // Integrate in longitude and sin(latitude), the same equal-area projection as the grid.
            var sum = 0d;
            for (var i = 1; i < Outline.Length; i++)
                sum += (Outline[i][0] - Outline[i - 1][0]) *
                    (Math.Sin(Outline[i][1] * radians) + Math.Sin(Outline[i - 1][1] * radians));
            return scale * Math.Abs(sum) / 2;
        }
    }
}

public sealed record BasingPermit(string CountryId, string RegionId, DateOnly From, DateOnly Until, string Basis);

public static class ArmyFormations
{
    public static ImmutableArray<ArmyFormation> For(MilitaryCompositionState composition) =>
        composition.Formations ?? [.. composition.Presence.Where(item => item.Personnel > 0)
            .Select(item => new ArmyFormation($"{item.Branch}-{item.RegionId}", item.RegionId, item.Branch, item.Personnel,
                Mobility: item.Mobility))];

    // The payroll roster keeps an administrative home even when a group is off map.
    public static ImmutableArray<MilitaryPresence> LocalPresence(MilitaryCompositionState composition)
    {
        if (composition.Formations is not { } roster || !roster.Any(g => g.Mission?.Lift != null))
            return composition.Presence;
        var away = roster.Where(g => g.Mission?.Lift != null).GroupBy(g => (g.RegionId, g.Branch))
            .ToDictionary(g => g.Key, g => g.Sum(f => f.Personnel));
        return [.. composition.Presence.Select(p => p with
            { Personnel = Math.Max(0, p.Personnel - away.GetValueOrDefault((p.RegionId, p.Branch))) })];
    }

    // Administrative postings are part of the unformed payroll pool. They are
    // counted in regional reports but do not create a second field formation.
    public static ImmutableArray<MilitaryPresence> RegionalPersonnel(DefenseState force) =>
        force.Composition is not { } c ? [] : LocalPresence(c).AddRange(force.RegionalStaff ?? []);

    public static MilitaryCompositionState Apply(MilitaryCompositionState composition, IEnumerable<ArmyFormation> groups, DateOnly date)
    {
        var formations = groups.ToImmutableArray();
        var presence = composition.Presence.Where(item => item.ApproximateSite)
            .ToDictionary(item => (item.Branch, item.RegionId), item => item with { Personnel = 0 });
        foreach (var group in formations.GroupBy(item => (item.Branch, item.RegionId)))
        {
            var aggregate = presence.GetValueOrDefault(group.Key) ?? new(group.Key.RegionId, group.Key.Branch, 0);
            presence[group.Key] = aggregate with { Personnel = group.Sum(item => item.Personnel) };
        }
        return composition with { Formations = formations, Presence = [.. presence.Values], LastPresenceChange = date };
    }

    public static IReadOnlyDictionary<string, string> RegionOwners(Scenario scenario) =>
        scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);

    public static Dictionary<string, string> Controllers(SecurityState security)
    {
        var controllers = (security.Administration ?? []).ToDictionary(item => item.RegionId, item => item.Administrator);
        foreach (var item in security.Occupations ?? []) controllers[item.RegionId] = item.Controller;
        return controllers;
    }

    public static HashSet<string> Stationable(Scenario scenario, IReadOnlyDictionary<string, string> owners,
        IReadOnlyDictionary<string, string> controllers, string country, DateOnly date) =>
        Stationable(scenario, owners, controllers, country, date,
            owners.Where(item => controllers.GetValueOrDefault(item.Key, item.Value) == country).Select(item => item.Key));

    public static HashSet<string> Stationable(Scenario scenario, IReadOnlyDictionary<string, string> owners,
        IReadOnlyDictionary<string, string> controllers, string country, DateOnly date, IEnumerable<string> controlled)
    {
        var regions = controlled.ToHashSet(StringComparer.Ordinal);
        foreach (var permit in scenario.Security?.BasingPermits ?? [])
            if (permit.CountryId == country && permit.From <= date && date < permit.Until &&
                controllers.GetValueOrDefault(permit.RegionId, owners[permit.RegionId]) == owners[permit.RegionId])
                regions.Add(permit.RegionId);
        return regions;
    }
}
