using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record DistrictAuthority(string Region, string Sovereign, string Administrator, string Treasury,
    string? Occupier, bool Contested, DateOnly? Effective)
{
    public bool Open => Sovereign == Administrator && Occupier == null && !Contested;
}

public sealed record BorderContact(string Country, bool Legal, bool Civil, bool Passage, ImmutableArray<string> Across,
    bool AtWar)
{
    // Keep the entire border visible even when only some crossings are usable.
    public ImmutableArray<string> TerritorialTargets { get; init; } = [];
}

public sealed record DistrictCrossing(string From, string To, string Country, string? Obstacle);

// Only physical links are permanent. Read the small set of changes, the state's
// own districts and their immediate neighbourhood, including detached territory.
public sealed record StateFrontier(ImmutableArray<DistrictAuthority> Districts, ImmutableArray<BorderContact> Borders)
{
    private static readonly ConditionalWeakTable<Scenario, ILookup<string, string>> Links = new();
    public ImmutableArray<DistrictCrossing>? Crossings { get; init; }

    private static ILookup<string, string> Index(Scenario scenario) =>
        (scenario.Security?.FormationNetwork?.Links ?? [])
            .Where(x => !x.SeaCrossing && !x.FleetOnly && x.BorderKm > 0)
            .SelectMany(x => new[] { (x.From, x.To), (x.To, x.From) }).Distinct()
            .ToLookup(x => x.Item1, x => x.Item2, StringComparer.Ordinal);

    public static StateFrontier Read(Scenario scenario, WorldState world, string country, bool includeCrossings = false)
    {
        var map = ScenarioIndex.For(scenario);
        var links = Links.GetValue(scenario, Index);
        var security = world.Security!;
        var titles = security.Administration?.Where(a => a.EffectiveOn <= world.Date).ToDictionary(a => a.RegionId);
        var occupations = security.Occupations?.ToDictionary(a => a.RegionId);
        var disputed = security.ContestedControl?.Select(a => a.RegionId).ToHashSet(StringComparer.Ordinal);
        var local = new HashSet<string>(StringComparer.Ordinal);
        if (map.Countries.TryGetValue(country, out var home))
            foreach (var r in home.Regions) local.Add(r.Id);
        // API callers may hold the opening map, the engine already has a
        // partitioned map. Apply only successions missing from this index.
        Dictionary<string, string>? created = null;
        foreach (var state in world.Constitution?.States ?? [])
        {
            if (map.Countries.ContainsKey(state.Id)) continue;
            foreach (var r in state.Regions)
            {
                (created ??= new(StringComparer.Ordinal))[r] = state.Id;
                if (state.Id == country) local.Add(r);
            }
        }
        foreach (var change in security.Administration ?? [])
            if (change.EffectiveOn <= world.Date && (change.Sovereign == country ||
                change.Administrator == country || change.AccountingAuthority == country))
                local.Add(change.RegionId);
        foreach (var occupation in security.Occupations ?? [])
            if (occupation.Controller == country || occupation.Sovereign == country) local.Add(occupation.RegionId);

        DistrictAuthority? ReadDistrict(string region)
        {
            var change = titles?.GetValueOrDefault(region);
            var sovereign = change?.Sovereign ?? created?.GetValueOrDefault(region) ?? map.Owners.GetValueOrDefault(region);
            if (sovereign == null) return null;
            return new(region, sovereign, change?.Administrator ?? sovereign, change?.AccountingAuthority ?? sovereign,
                occupations?.GetValueOrDefault(region)?.Controller, disputed?.Contains(region) == true, change?.EffectiveOn);
        }

        var districts = ImmutableArray.CreateBuilder<DistrictAuthority>();
        var civil = new HashSet<string>(StringComparer.Ordinal);
        var accessible = new HashSet<string>(StringComparer.Ordinal);
        var targets = new Dictionary<string, (SortedSet<string> Regions, bool AtWar)>(StringComparer.Ordinal);
        // The office map needs individual connections. Simulation decisions
        // only ask whether at least one route remains, so skip this detail.
        var crossings = includeCrossings ? ImmutableArray.CreateBuilder<DistrictCrossing>() : null;
        foreach (var region in local.Order(StringComparer.Ordinal))
        {
            var here = ReadDistrict(region);
            if (here == null || here.Sovereign != country && here.Administrator != country &&
                here.Treasury != country && here.Occupier != country) continue;
            districts.Add(here);
            foreach (var next in links[region])
            {
                var there = ReadDistrict(next);
                if (there == null) continue;
                if (here.Administrator == country && there.Administrator != country) civil.Add(there.Administrator);
                if (here.Sovereign != country || there.Sovereign == country) continue;
                if (!targets.TryGetValue(there.Sovereign, out var neighbor))
                {
                    neighbor = (new(StringComparer.Ordinal), security.Disputes.Any(w => w.Opposes(country, there.Sovereign)));
                    targets.Add(there.Sovereign, neighbor);
                }
                neighbor.Regions.Add(next);
                if (!neighbor.AtWar && here.Open && there.Open) accessible.Add(next);
                if (crossings != null)
                {
                    var obstacle = neighbor.AtWar ? "war" : here.Contested || there.Contested ? "contested" :
                        here.Occupier != null || there.Occupier != null ? "occupation" :
                        !here.Open || !there.Open ? "administration" : null;
                    crossings.Add(new(region, next, there.Sovereign, obstacle));
                }
            }
        }
        var borders = ImmutableArray.CreateBuilder<BorderContact>();
        foreach (var id in targets.Keys.Union(civil).Order(StringComparer.Ordinal))
        {
            var title = targets.TryGetValue(id, out var neighbor);
            ImmutableArray<string> allowed = title ? [.. neighbor.Regions.Where(accessible.Contains)] : [];
            borders.Add(new(id, title, civil.Contains(id), !allowed.IsEmpty, title ? [.. neighbor.Regions] : [],
                title ? neighbor.AtWar : security.Disputes.Any(w => w.Opposes(country, id)))
            { TerritorialTargets = allowed });
        }
        return new(districts.DrainToImmutable(), borders.DrainToImmutable()) { Crossings = crossings?.DrainToImmutable() };
    }

    public BorderContact? With(string id) => Borders.FirstOrDefault(b => b.Country == id);
}
