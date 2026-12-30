using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private Dictionary<string, double>? RegionalHarvestWeights(Nation nation)
    {
        if (_opening.FoodSupply.GetValueOrDefault(nation.Id)?.RegionalHarvest is not { } groups) return null;
        var areas = nation.Country.Regions.ToDictionary(r => r.Id, r => r.AreaKm2);
        var ids = groups.SelectMany(g => g.Regions).ToArray();
        if (ids.Length != areas.Count || !areas.Keys.ToHashSet().SetEquals(ids))
            throw new InvalidDataException($"Invalid regional food weights for {nation.Id}.");
        var weights = new Dictionary<string, double>();
        foreach (var group in groups)
        {
            var area = group.Regions.Sum(id => areas[id]);
            foreach (var id in group.Regions) weights[id] = group.Weight * areas[id] / area;
        }
        return weights;
    }

    // One national estimate per direction. Distribute it across existing
    // generated links in proportion to their original sizes. Retain any
    // explicitly authored routes and the original Prague supply pilot.
    private void RegionalFoodTrade(FoodMarketDefinition market, ImmutableArray<FoodLink>.Builder routes)
    {
        if (!_opening.FoodSupply.Values.Any(r => r.AnnualShipments != null)) return;
        var reserved = (_world.FoodMarket?.Regions ?? []).Select(p => p.RegionId).ToHashSet();
        var original = (_world.FoodMarket?.Links ?? []).Select(l => (l.FromRegionId, l.ToRegionId)).ToHashSet();
        var profiles = market.Regions.ToDictionary(r => r.RegionId);
        var byCountry = profiles.Values.Where(r => !reserved.Contains(r.RegionId)).ToLookup(r => _owners[r.RegionId].Id);
        var links = routes.Index().Where(p => p.Item.Shipping == null)
            .ToLookup(p => (_owners[p.Item.FromRegionId].Id, _owners[p.Item.ToRegionId].Id));
        foreach (var (from, source) in _opening.FoodSupply)
        {
            if (source.AnnualShipments == null) continue;
            foreach (var (to, annual) in source.AnnualShipments)
            {
                var countryLinks = links[(from, to)].ToArray();
                var modeled = countryLinks.Where(p => !original.Contains((p.Item.FromRegionId, p.Item.ToRegionId))).ToArray();
                var total = modeled.Sum(p => p.Item.MonthlyCapacity);
                var fixedVolume = countryLinks.Sum(p => p.Item.MonthlyCapacity) - total;
                var allowance = annual / 12 - fixedVolume;
                if (allowance <= 0) continue;
                if (total > 0)
                {
                    foreach (var (index, route) in modeled)
                        routes[index] = route with { MonthlyCapacity = route.MonthlyCapacity * allowance / total };
                }
                else if (countryLinks.Length == 0 &&
                    byCountry[from].MaxBy(r => r.AnnualHarvest / 12 - r.MonthlyDemand) is { } seller &&
                    byCountry[to].MaxBy(r => r.MonthlyDemand - r.AnnualHarvest / 12) is { } buyer &&
                    !Water(seller.RegionId, buyer.RegionId))
                    routes.Add(new(seller.RegionId, buyer.RegionId, allowance));
            }
        }
    }

    private IEnumerable<FoodReliefProgramme> FoodReliefProgrammes(ImmutableArray<FoodLink>.Builder routes,
        Func<string, string, bool> portRoute)
    {
        foreach (var nation in _nations)
        {
            if (_opening.FoodSupply.GetValueOrDefault(nation.Id)?.Relief is not { } relief) continue;
            if (relief.People > nation.Population) throw new InvalidDataException($"Invalid food assistance reach for {nation.Id}.");
            var incoming = routes.Index().Where(p => p.Item.Shipping == null &&
                _owners[p.Item.ToRegionId].Id == nation.Id && _owners[p.Item.FromRegionId].Id != nation.Id &&
                !Water(p.Item.FromRegionId, p.Item.ToRegionId) && !portRoute(p.Item.FromRegionId, p.Item.ToRegionId));
            yield return new(nation.Id, relief.People / (double)nation.Population, relief.MonthlyUnits,
                [.. incoming.Select(p => p.Index)]);
        }
    }

    // Keep the entire ceiling on a single existing sea leg. The receiving
    // programme distributes inland only on the same connected land mass.
    private IEnumerable<MaritimeFoodGrant> FoodGrants(IEnumerable<FoodLink> routes)
    {
        foreach (var (donor, supply) in _opening.FoodSupply)
        {
            if (supply.Grant is not { } grant) continue;
            var link = routes.Where(l => l.Shipping is { FromPort: not null, ToPort: not null } &&
                    _owners[l.FromRegionId].Id == donor && _owners[l.ToRegionId].Id == grant.Recipient)
                .MaxBy(l => l.MonthlyCapacity);
            if (link is null) continue;
            var recipients = _owners[link.ToRegionId].Country.Regions.Where(r => !Water(r.Id, link.ToRegionId));
            yield return new(link.FromRegionId, link.ToRegionId, [.. recipients.Select(r => r.Id)],
                grant.FirstMonth, grant.FinalMonth, grant.MonthlyUnits);
        }
    }

    // One import allowance per buyer, shared across documented partner countries.
    // These are estimated routes. The market still needs stocks, offers and port access.
    private void CalibrateFoodImports(FoodMarketDefinition market, ImmutableArray<FoodLink>.Builder routes,
        Dictionary<string, CivilTerminal> sites, Func<string, string?> gateway, Func<string, string, bool> portRoute)
    {
        if (!_opening.FoodSupply.Values.Any(item => item.Imports is not null)) return;
        var profiles = market.Regions.ToDictionary(r => r.RegionId);
        var original = (_world.FoodMarket?.Links ?? []).Select(l => (l.FromRegionId, l.ToRegionId)).ToHashSet();
        // A shared land mass does not imply a functioning commercial border.
        // Keep authored links and existing port traffic in both directions.
        var seaOnly = _opening.FoodSupply.Where(row => row.Value.Imports?.SeaTradeOnly == true).Select(row => row.Key).ToHashSet();
        if (seaOnly.Count > 0)
        {
            for (var index = routes.Count - 1; index >= 0; index--)
            {
                var link = routes[index];
                var from = link.FromRegionId;
                var to = link.ToRegionId;
                if (link.Shipping is null && RequiresSeaTrade(from, to) && !original.Contains((from, to)) && !portRoute(from, to))
                    routes.RemoveAt(index);
            }
        }
        var indices = routes.Index().ToDictionary(pair => (pair.Item.FromRegionId, pair.Item.ToRegionId), pair => pair.Index);
        var handling = new Dictionary<string, double>();
        foreach (var country in _nations)
        {
            if (_opening.FoodSupply.GetValueOrDefault(country.Id)?.Imports is not { } imports) continue;
            var buyers = country.Country.Regions.Select(r => profiles[r.Id]).OrderBy(r => r.RegionId, StringComparer.Ordinal).ToArray();
            var sellers = _nations.Where(n => imports.Suppliers.Contains(n.Id) && gateway(n.Hub.Id) != null)
                .SelectMany(n => n.Country.Regions.Where(r => gateway(r.Id) != null)
                    .Select(r => (n.Id, Region: r.Id, Surplus: profiles[r.Id].AnnualHarvest / 12 - profiles[r.Id].MonthlyDemand)))
                .Where(r => r.Surplus > 0).OrderBy(r => r.Region, StringComparer.Ordinal).ToArray();
            var surplus = sellers.Sum(r => r.Surplus);
            if (surplus <= 0) continue;
            var volume = buyers.Sum(r => r.MonthlyDemand) * imports.Share;

            // Match cumulative demand and surplus within each partner, keeping
            // the number of links linear instead of connecting every pair.
            foreach (var partner in sellers.GroupBy(r => r.Id))
            {
                var share = imports.Share * partner.Sum(r => r.Surplus) / surplus;
                var index = 0;
                var need = buyers[index].MonthlyDemand * share;
                foreach (var seller in partner)
                {
                    var offer = volume * seller.Surplus / surplus;
                    while (offer > 1e-9 && index < buyers.Length)
                    {
                        var capacity = Math.Min(offer, need);
                        Connect(seller.Region, buyers[index].RegionId, capacity, imports.EstimatedSuppliers);
                        offer -= capacity;
                        need -= capacity;
                        if (need <= 1e-9 && ++index < buyers.Length) need = buyers[index].MonthlyDemand * share;
                    }
                }
            }
        }

        // Contracted volume is measured at opening demand. Estimate room for
        // alternative orders and demographic growth at both ends of a crossing.
        for (int i = 0; i < routes.Count; i++)
        {
            var route = routes[i];
            var buyer = _owners[route.ToRegionId].Id;
            // A contracted import share is a normal flow. Spare orders still
            // compete for the same ships, working terminals and seller surpluses.
            if (_opening.FoodSupply.GetValueOrDefault(buyer)?.Imports is not { Share: > 0 } contract ||
                buyer == _owners[route.FromRegionId].Id || original.Contains((route.FromRegionId, route.ToRegionId))) continue;
            var profile = profiles[route.ToRegionId];
            var deficit = Math.Max(0, 1 - profile.AnnualHarvest / (12 * profile.MonthlyDemand));
            var benchmark = contract.Share;
            var margin = route.MonthlyCapacity * (.95 + Math.Max(0, deficit - benchmark) / benchmark);
            routes[i] = route with { MonthlyCapacity = route.MonthlyCapacity + margin, FlexibleImport = true };
            if (route.Shipping?.ToPort is { } port)
                handling[port] = handling.GetValueOrDefault(port) + margin;
            if (route.Shipping?.FromPort is { } origin)
                handling[origin] = handling.GetValueOrDefault(origin) + margin;
        }

        // Port-local population alone understates service to inland regions.
        // Count each route's handling once at each end. Preserve measured volumes.
        foreach (var (id, capacity) in handling)
        {
            var site = sites[id];
            if (site.Estimated && !site.SmallLanding && capacity > site.MonthlyCapacity.Food)
                sites[id] = site with { MonthlyCapacity = site.MonthlyCapacity with { Food = capacity } };
        }

        bool RequiresSeaTrade(string from, string to) => _owners[from].Id != _owners[to].Id &&
            (seaOnly.Contains(_owners[from].Id) || seaOnly.Contains(_owners[to].Id));

        void Connect(string from, string to, double capacity, bool allowLand)
        {
            if (original.Contains((from, to))) return;
            if (!Water(from, to) && !RequiresSeaTrade(from, to))
            {
                if (!allowLand) return;
                if (indices.TryGetValue((from, to), out var prior))
                {
                    var route = routes[prior];
                    routes[prior] = route with { MonthlyCapacity = Math.Max(capacity, route.MonthlyCapacity) };
                }
                else routes.Add(new(from, to, capacity));
                return;
            }
            if (gateway(from) is not { } origin || gateway(to) is not { } destination || origin == destination) return;
            if (indices.TryGetValue((from, to), out var index))
            {
                var link = routes[index];
                routes[index] = link with { MonthlyCapacity = Math.Max(capacity, link.MonthlyCapacity) };
            }
            else routes.Add(new(from, to, capacity, new(origin, destination)));
            handling[origin] = handling.GetValueOrDefault(origin) + capacity;
            handling[destination] = handling.GetValueOrDefault(destination) + capacity;
        }
    }
}
