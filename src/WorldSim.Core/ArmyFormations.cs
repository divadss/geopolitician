using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record ArmyOrder(string CountryId, string FormationId, long ExpectedRevision,
    string? DestinationRegionId = null, int? Personnel = null, string? MergeWith = null);

public sealed record ArmyFormation(string Id, string RegionId, MilitaryBranch Branch, int Personnel,
    FormationMovement? Movement = null, string? HomeRegionId = null, GroundMobility? Mobility = null,
    FormationMission? Mission = null, string? DetachmentOf = null, Guid? EquipmentPurchaseId = null)
{
    public string Home => HomeRegionId ?? RegionId;
}

[JsonConverter(typeof(JsonStringEnumConverter<GroundMobility>))]
public enum GroundMobility { Infantry, Mechanized }

[JsonConverter(typeof(JsonStringEnumConverter<MarchPurpose>))]
public enum MarchPurpose { Transfer, Deployment, Return }

public sealed record FormationMission(string BattleId, string RegionId, bool Defending);

public sealed record FormationMovement(string DestinationRegionId, DateOnly ArrivesOn, string OrderId,
    MarchPurpose Purpose = MarchPurpose.Transfer, ImmutableArray<string>? Route = null, DateOnly? StartedOn = null,
    ImmutableArray<int>? LegArrivalDays = null);

public sealed record FormationLink(string From, string To, bool SeaCrossing = false, bool FleetOnly = false,
    int? SeaDistanceKm = null);

public sealed record FormationNetwork(ImmutableArray<FormationLink> Links, ImmutableArray<string>? Airfields = null,
    ImmutableArray<string>? Ports = null, double DistanceScale = 1, ImmutableArray<SeaRegion>? SeaRegions = null);

public sealed record SeaRegion(string Id, double Longitude, double Latitude, double West, double South, double East, double North)
{
    public string Name => "Sea " + Id[4..];
    public double AreaKm2 => 6_371d * 6_371 * (East - West) * Math.PI / 180 *
        (Math.Sin(North * Math.PI / 180) - Math.Sin(South * Math.PI / 180));
}

public sealed record BasingPermit(string CountryId, string RegionId, DateOnly From, DateOnly Until, string Basis);

public static class ArmyFormations
{
    public static ImmutableArray<ArmyFormation> For(MilitaryCompositionState composition) =>
        composition.Formations ?? [.. composition.Presence.Where(item => item.Personnel > 0)
            .Select(item => new ArmyFormation($"{item.Branch}-{item.RegionId}", item.RegionId, item.Branch, item.Personnel,
                Mobility: item.Mobility))];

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
        IReadOnlyDictionary<string, string> controllers, string country, DateOnly date)
    {
        var regions = owners.Where(item => controllers.GetValueOrDefault(item.Key, item.Value) == country)
            .Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var permit in scenario.Security?.BasingPermits ?? [])
            if (permit.CountryId == country && permit.From <= date && date < permit.Until &&
                controllers.GetValueOrDefault(permit.RegionId, owners[permit.RegionId]) == owners[permit.RegionId])
                regions.Add(permit.RegionId);
        return regions;
    }
}
