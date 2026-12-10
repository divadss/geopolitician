using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record ArmyOrder(string CountryId, string FormationId, long ExpectedRevision,
    string? DestinationRegionId = null, int? Personnel = null, string? MergeWith = null);

public sealed record ArmyFormation(string Id, string RegionId, MilitaryBranch Branch, int Personnel,
    FormationMovement? Movement = null);

public sealed record FormationMovement(string DestinationRegionId, DateOnly ArrivesOn, string OrderId);

public sealed record BasingPermit(string CountryId, string RegionId, DateOnly From, DateOnly Until, string Basis);

public static class ArmyFormations
{
    public static ImmutableArray<ArmyFormation> For(MilitaryCompositionState composition) =>
        composition.Formations ?? [.. composition.Presence.Where(item => item.Personnel > 0)
            .Select(item => new ArmyFormation($"{item.Branch}-{item.RegionId}", item.RegionId, item.Branch, item.Personnel))];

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

    public static string[] Destinations(Scenario scenario, SecurityState security, string country, string origin, DateOnly date)
    {
        var original = RegionOwners(scenario);
        var controllers = (security.Administration ?? []).ToDictionary(item => item.RegionId, item => item.Administrator);
        foreach (var item in security.Occupations ?? []) controllers[item.RegionId] = item.Controller;
        var permits = (scenario.Security?.BasingPermits ?? []).Where(item => item.CountryId == country &&
            item.From <= date && date < item.Until && controllers.GetValueOrDefault(item.RegionId, original[item.RegionId]) == original[item.RegionId])
            .Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        return [.. original.Where(item => item.Key != origin &&
            (controllers.GetValueOrDefault(item.Key, item.Value) == country || permits.Contains(item.Key))).Select(item => item.Key)];
    }
}
