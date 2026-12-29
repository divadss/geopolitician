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
    bool AtWar);

// Only physical links are permanent. Read the small set of changes, the state's
// own districts and their immediate neighbourhood, including detached territory.
public sealed record StateFrontier(ImmutableArray<DistrictAuthority> Districts, ImmutableArray<BorderContact> Borders)
{
    private static readonly ConditionalWeakTable<Scenario, ILookup<string, string>> Links = new();

    private static ILookup<string, string> Index(Scenario scenario) =>
        (scenario.Security?.FormationNetwork?.Links ?? [])
            .Where(x => !x.SeaCrossing && !x.FleetOnly && x.BorderKm > 0)
            .SelectMany(x => new[] { (x.From, x.To), (x.To, x.From) }).Distinct()
            .ToLookup(x => x.Item1, x => x.Item2, StringComparer.Ordinal);

    public static StateFrontier Read(Scenario scenario, WorldState world, string country)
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
        var legal = new HashSet<string>(StringComparer.Ordinal);
        var civil = new HashSet<string>(StringComparer.Ordinal);
        var passage = new HashSet<string>(StringComparer.Ordinal);
        var targets = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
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
                legal.Add(there.Sovereign);
                if (!targets.TryGetValue(there.Sovereign, out var areas))
                    targets.Add(there.Sovereign, areas = new(StringComparer.Ordinal));
                areas.Add(next);
                if (here.Open && there.Open) passage.Add(there.Sovereign);
            }
        }
        var borders = ImmutableArray.CreateBuilder<BorderContact>();
        foreach (var id in legal.Union(civil).Order(StringComparer.Ordinal))
        {
            var atWar = security.Disputes.Any(w => w.Opposes(country, id));
            borders.Add(new(id, legal.Contains(id), civil.Contains(id), !atWar && passage.Contains(id),
                targets.TryGetValue(id, out var scope) ? [.. scope] : [], atWar));
        }
        return new(districts.DrainToImmutable(), borders.DrainToImmutable());
    }

    public BorderContact? With(string id) => Borders.FirstOrDefault(b => b.Country == id);
}
