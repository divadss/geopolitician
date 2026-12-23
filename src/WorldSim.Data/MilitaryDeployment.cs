using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class MilitaryDeployment
{
    private sealed record Catalog(int ReferenceYear, string Source, ImmutableArray<Observation> Forces);
    private sealed record Observation(string CountryId, int ActivePersonnel, string? AirRegion, string? NavalRegion, string? Source = null,
        int? NavalPersonnel = null);

    public static SecurityDefinition Apply(Scenario scenario, SecurityDefinition security, string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, ScenarioLoader.JsonOptions);
        if (catalog is null || catalog.ReferenceYear >= scenario.Start.Year || string.IsNullOrWhiteSpace(catalog.Source) ||
            catalog.Forces.IsDefaultOrEmpty || catalog.Forces.Select(item => item.CountryId).Distinct().Count() != catalog.Forces.Length)
            throw new InvalidDataException("Invalid military personnel catalog.");
        var countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var original = security.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var fronts = security.Disputes.Where(item => item.OngoingAtOpening || item.WarSince is not null)
            .SelectMany(item => item.Fronts).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        foreach (var item in catalog.Forces)
        {
            if (!countries.TryGetValue(item.CountryId, out var country) || item.ActivePersonnel < 0 ||
                item.AirRegion is { } air && !country.Regions.Any(region => region.Id == air) ||
                item.NavalRegion is { } navy && !country.Regions.Any(region => region.Id == navy))
                throw new InvalidDataException($"Invalid military personnel observation for {item.CountryId}.");
            var prior = original.GetValueOrDefault(item.CountryId)
                ?? new DefenseDefinition(item.CountryId, item.ActivePersonnel, null, null, 50, EstimateOpeningReadiness: true);
            prior = prior with { ActivePersonnel = prior.ActivePersonnel ?? item.ActivePersonnel };
            if (prior.ActivePersonnel > 0 && prior.Composition?.Presence.Any(row => row.Personnel > 0) != true)
            {
                var source = item.Source ?? $"World Bank WDI ({catalog.ReferenceYear})";
                var provenance = $"National total: {source}. Regional stationing and service composition are scenario estimates.";
                prior = prior with { Composition = Deploy(country, item, prior, fronts, provenance) };
            }
            original[item.CountryId] = prior;
        }
        return security with { Defense = [.. original.Values] };
    }

    private static MilitaryComposition Deploy(CountryDefinition country, Observation observed, DefenseDefinition defense,
        HashSet<string> fronts, string provenance)
    {
        var total = defense.ActivePersonnel!.Value;
        var air = observed.AirRegion is null ? 0 : (int)(0.12 * total);
        var naval = observed.NavalPersonnel ?? (observed.NavalRegion is null ? 0 : (int)(0.08 * total));
        if (naval < 0 || naval > total - air - (int)(0.08 * total) || naval > 0 && observed.NavalRegion == null)
            throw new InvalidDataException($"Invalid naval allocation for {country.Id}.");
        var joint = (int)(0.08 * total);
        var land = total - air - naval - joint;
        var landCount = land switch { >= 100_000 => 4, >= 10_000 => 3, >= 1_500 => 2, _ => 1 };
        var hosts = country.Regions.OrderByDescending(region =>
            country.Id == "ERI" ? region.Id == "ER-DU" : fronts.Contains(region.Id))
            .ThenByDescending(region => region.Population).ThenBy(region => region.Id, StringComparer.Ordinal).Take(landCount).ToArray();
        var weights = hosts.Select((region, index) => (index == 0 ? 2 : 1) * Math.Sqrt(region.Population)).ToArray();
        var totalWeight = weights.Sum();
        var shares = weights.Select(weight => (int)(land * weight / totalWeight)).ToArray();
        shares[0] += land - shares.Sum();
        var presence = ImmutableArray.CreateBuilder<MilitaryPresence>();
        for (var index = 0; index < hosts.Length; index++)
            if (shares[index] > 0) presence.Add(new(hosts[index].Id, MilitaryBranch.Land, shares[index]));
        if (air > 0) presence.Add(new(observed.AirRegion!, MilitaryBranch.Air, air));
        if (naval > 0) presence.Add(new(observed.NavalRegion!, MilitaryBranch.Navy, naval));
        if (joint > 0) presence.Add(new(hosts[0].Id, MilitaryBranch.Joint, joint));

        var services = (defense.Composition?.Services ?? []).ToDictionary(item => item.Branch);
        foreach (var branch in presence.GroupBy(item => item.Branch))
        {
            var plan = services.GetValueOrDefault(branch.Key) ?? new(branch.Key, null, null, 0);
            services[branch.Key] = plan with { Personnel = branch.Sum(item => item.Personnel), PersonnelEvidence = EvidenceStatus.Estimated };
        }
        presence.AddRange((defense.Composition?.Presence ?? []).Where(site =>
            site.ApproximateSite && !presence.Any(row => row.RegionId == site.RegionId && row.Branch == site.Branch)));
        return new([.. services.Values], presence.ToImmutable(), provenance, EvidenceStatus.Estimated, defense.Composition?.Transfers);
    }
}
