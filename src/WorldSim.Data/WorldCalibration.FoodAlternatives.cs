using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    // A landlocked buyer may have a usable cargo gateway but no overseas
    // supplier in the opening contracts. Preselect a few feasible alternatives.
    // These lanes neither create capacity at a port nor guarantee any volume.
    private void AlternativeFoodImports(FoodMarketDefinition market, ImmutableArray<FoodLink>.Builder routes,
        Dictionary<string, CivilTerminal> sites, Func<string, string, bool> portRoute)
    {
        var existing = routes.Select(l => (l.FromRegionId, l.ToRegionId)).ToHashSet();
        var suppliers = routes.Where(l => l.Shipping?.ToPort != null || portRoute(l.FromRegionId, l.ToRegionId))
            .Select(l => (Buyer: _owners[l.ToRegionId].Id, Seller: _owners[l.FromRegionId].Id))
            .Where(p => p.Buyer != p.Seller).Distinct().ToLookup(p => p.Buyer, p => p.Seller);

        CivilTerminal? Gateway(string region) =>
            _gateways.TryGetValue(region, out var port) && sites.TryGetValue(port.Id, out var site) &&
            !site.Caspian && !site.SmallLanding && site.MonthlyCapacity.Food > 0 ? site : null;

        var profiles = market.Regions.ToDictionary(p => p.RegionId);
        static double Surplus(StapleRegion profile) => profile.AnnualHarvest / 12 - profile.MonthlyDemand;
        var origins = new List<(string Country, string Region, CivilTerminal Port, double Supply)>();
        foreach (var country in _nations)
        {
            var net = country.Country.Regions.Sum(r => Surplus(profiles[r.Id]));
            if (net <= 0) continue;
            foreach (var r in country.Country.Regions)
            {
                var margin = Math.Min(net, Surplus(profiles[r.Id]));
                if (margin <= 0 || Gateway(r.Id) is not { } port || _owners[port.RegionId] != country) continue;
                origins.Add((country.Id, r.Id, port, Math.Min(margin, port.MonthlyCapacity.Food)));
            }
        }

        foreach (var country in _nations)
        {
            var regular = suppliers[country.Id];
            if (regular.Count() >= 2) continue;
            var selected = new HashSet<string>();
            foreach (var destination in country.Country.Regions.OrderByDescending(r => profiles[r.Id].MonthlyDemand)
                .ThenBy(r => r.Id, StringComparer.Ordinal).Take(3))
            {
                if (Gateway(destination.Id) is not { } port) continue;
                var demand = profiles[destination.Id].MonthlyDemand;
                var partners = new HashSet<string>(regular, StringComparer.Ordinal) { country.Id, _owners[port.RegionId].Id };
                var bids = new List<(string Seller, string Region, string Port, double Capacity, double Weight)>();
                foreach (var source in origins)
                {
                    if (partners.Contains(source.Country) || selected.Contains(source.Region) ||
                        existing.Contains((source.Region, destination.Id)) || source.Port.Id == port.Id) continue;
                    var size = Math.Min(.2 * demand, .15 * Math.Min(source.Supply, port.MonthlyCapacity.Food));
                    if (size <= 0) continue;
                    var distance = Distance(source.Port.Latitude, source.Port.Longitude, port.Latitude, port.Longitude);
                    bids.Add((source.Country, source.Region, source.Port.Id, size, size / (1 + distance / 3500)));
                }
                var seats = 2 - regular.Count();
                foreach (var bid in bids.OrderByDescending(b => b.Weight).ThenBy(b => b.Region, StringComparer.Ordinal))
                {
                    if (!partners.Add(bid.Seller)) continue;
                    selected.Add(bid.Region);
                    routes.Add(new(bid.Region, destination.Id, bid.Capacity,
                        new(bid.Port, port.Id) { EmergencyImport = true }));
                    if (--seats == 0) break;
                }
            }
        }
    }
}
