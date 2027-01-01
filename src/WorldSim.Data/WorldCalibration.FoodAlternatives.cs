using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    // Opening suppliers may later lose their crop or access to a port.
    // Preselect independent alternatives, including for coastal buyers.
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

        // A second supplier helps little if both contracts have to use
        // the same quay. Seek another cargo port on the same land mass.
        // Foreign gateways must be in a bordering country. The monthly
        // settlement checks the current operators and access on both sides.
        var borders = new HashSet<(string, string)>();
        foreach (var (a, b) in Exposure.LandCrossings(_world))
        {
            if (!_owners.TryGetValue(a, out var from) || !_owners.TryGetValue(b, out var to)) continue;
            borders.Add((from.Id, to.Id));
            borders.Add((to.Id, from.Id));
        }
        var ports = sites.Values.Where(t => t.Mode == "port" && !t.Caspian && !t.SmallLanding &&
            t.MonthlyCapacity.Food > 0 && _owners.ContainsKey(t.RegionId)).ToLookup(t => _owners[t.RegionId].Id);
        CivilTerminal? ReservePort(Nation buyer, RegionDefinition destination, CivilTerminal principal, double need)
        {
            var foreign = _owners[principal.RegionId].Id != buyer.Id;
            var usable = Math.Min(.2 * need, .15 * principal.MonthlyCapacity.Food);
            var best = 0d;
            CivilTerminal? other = null;
            foreach (var country in _nations)
            {
                if (foreign ? !borders.Contains((buyer.Id, country.Id)) || country.Id == buyer.Id : country.Id != buyer.Id) continue;
                foreach (var site in ports[country.Id])
                {
                    if (site.RegionId == principal.RegionId || Water(destination.Id, site.RegionId)) continue;
                    var km = Distance(destination.Latitude, destination.Longitude, site.Latitude, site.Longitude);
                    if (km > 1800) continue;
                    var capacity = Math.Min(.2 * need, .15 * site.MonthlyCapacity.Food);
                    if (capacity < .5 * usable) continue;
                    var score = capacity / (1 + km / 350);
                    if (foreign && _owners[principal.RegionId].Id == country.Id) score *= .5;
                    if (score <= best) continue;
                    best = score;
                    other = site;
                }
            }
            return other;
        }

        var profiles = market.Regions.ToDictionary(p => p.RegionId);
        static double Surplus(StapleRegion profile) => profile.AnnualHarvest / 12 - profile.MonthlyDemand;
        // Include places such as a small capital with little farmland.
        // An existing regular import lane covers its structural deficit only
        // up to that lane's capacity. Population still matters after a shock.
        var normal = routes.Where(l => _owners[l.FromRegionId] != _owners[l.ToRegionId])
            .GroupBy(l => l.ToRegionId).ToDictionary(g => g.Key, g => g.Sum(l => l.MonthlyCapacity));
        double ExposureToShortage(RegionDefinition r)
        {
            var profile = profiles[r.Id];
            var gap = Math.Max(0, -Surplus(profile) - normal.GetValueOrDefault(r.Id));
            return profile.MonthlyDemand + gap;
        }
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
            var selected = new HashSet<string>();
            var exposure = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var destination in country.Country.Regions.Where(r => Gateway(r.Id) != null)
                .OrderByDescending(ExposureToShortage).ThenBy(r => r.Id, StringComparer.Ordinal).Take(3))
            {
                var port = Gateway(destination.Id)!;
                var demand = profiles[destination.Id].MonthlyDemand;
                var partners = new HashSet<string>(regular, StringComparer.Ordinal) { country.Id, _owners[port.RegionId].Id };
                var reserve = ReservePort(country, destination, port, demand);
                var bids = new List<(string Seller, string Region, string Port, double Capacity, double Weight)>();
                foreach (var source in origins)
                {
                    if (partners.Contains(source.Country) || selected.Contains(source.Region) ||
                        existing.Contains((source.Region, destination.Id)) || source.Port.Id == port.Id) continue;
                    var size = Math.Min(.2 * demand, .15 * Math.Min(source.Supply, port.MonthlyCapacity.Food));
                    if (size <= 0) continue;
                    var distance = Distance(source.Port.Latitude, source.Port.Longitude, port.Latitude, port.Longitude);
                    // Several districts drawing on the same country share
                    // its harvest and export ban risk. Prefer another origin
                    // when it can supply a comparable load at a similar cost.
                    var weight = size / (1 + distance / 3500) / (1 + exposure.GetValueOrDefault(source.Country));
                    bids.Add((source.Country, source.Region, source.Port.Id, size, weight));
                }
                var seats = 2;
                foreach (var bid in bids.OrderByDescending(b => b.Weight).ThenBy(b => b.Region, StringComparer.Ordinal))
                {
                    if (!partners.Add(bid.Seller)) continue;
                    var arrival = seats == 1 && reserve != null && _owners[reserve.RegionId].Id != bid.Seller ? reserve : port;
                    selected.Add(bid.Region);
                    exposure[bid.Seller] = exposure.GetValueOrDefault(bid.Seller) + 1;
                    routes.Add(new(bid.Region, destination.Id, Math.Min(bid.Capacity, .15 * arrival.MonthlyCapacity.Food),
                        new(bid.Port, arrival.Id) { EmergencyImport = true }));
                    if (--seats == 0) break;
                }
            }
        }
    }
}
