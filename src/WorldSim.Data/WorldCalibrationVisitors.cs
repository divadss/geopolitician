using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    // Bound the size of the network even in countries with hundreds of districts.
    private IEnumerable<(string From, string To)> DomesticConnections() => TwoWay(
        _nations.Where(n => RegionalProfile.LargeMarket(n.Id)).SelectMany(n =>
        {
            var places = n.Country.Regions.Where(r => r.Population > 1000).ToArray();
            var hubs = places.OrderByDescending(r => r.MonthlyOutputMillions).Take(3).ToArray();
            var resorts = places.Where(r => RegionalProfile.Specialization(r.Id) == "Tourism" ||
                r.Id is "US-FL" or "US-AZ" or "US-HI").OrderByDescending(r => r.Population).Take(3).ToArray();
            return places.SelectMany(r => places.Where(p => p.Id != r.Id)
                .OrderBy(p => Distance(r, p)).Take(3).Concat(hubs).Concat(resorts)
                .Where(p => p.Id != r.Id).Select(p => (r.Id, p.Id)));
        }));

    private TourismDefinition CalibrateVisitors(TourismDefinition original, ImmutableArray<TourismDestination> capacity,
        IEnumerable<PassengerLink> estimates)
    {
        var links = original.Links.ToList();
        var reserved = links.Select(l => (l.FromRegionId, l.ToRegionId)).ToHashSet();
        links.AddRange(estimates.Where(l => _owners[l.FromRegionId] == _owners[l.ToRegionId] &&
            reserved.Add((l.FromRegionId, l.ToRegionId))));
        var destinations = capacity.ToDictionary(x => x.RegionId);
        var capacityById = new Dictionary<string, TourismDestination>(destinations);
        var neighbours = Exposure.LandCrossings(_world)
            .Where(l => _owners.ContainsKey(l.From) && _owners.ContainsKey(l.To))
            .Select(l => (_owners[l.From].Id, _owners[l.To].Id)).ToHashSet();
        var pilots = original.Destinations.Select(x => x.RegionId).ToHashSet();
        var measured = original.Links.Where(l => _owners[l.ToRegionId] != _owners[l.FromRegionId])
            .ToLookup(l => _owners[l.ToRegionId].Id);
        var originsByCountry = _nations.ToDictionary(n => n.Id,
            n => n.Country.Regions.OrderByDescending(r => r.MonthlyOutputMillions).Take(12).ToArray());
        var firstEstimate = links.Count;
        var assigned = new Dictionary<string, double>();
        foreach (var target in _nations.OrderByDescending(n => Exposure.For(n.Id).Arrivals ?? 0))
        {
            var profile = Exposure.For(target.Id);
            var visitors = profile.Arrivals ?? (target.Id switch { "COK" => 73000d, "NIU" => 2000d, _ => (double?)null })
                ?? (profile.Spending is > 0 ? profile.Spending.Value / 650 :
                target.Population * (.025 + .30 * target.Prosperity * target.Prosperity));
            var residual = visitors - measured[target.Id].Sum(l => l.AnnualOvernightDemand + l.AnnualDayDemand);
            if (residual <= 0) continue;
            // Gross up only the residual estimated routes. Observed border
            // counts are completed visits after fares and accommodation limits.
            if (profile.Arrivals > 0)
                residual *= target.Id switch
                {
                    "IRN" => 1.49,
                    "UZB" => 1.26,
                    "KAZ" => 1.36,
                    "DZA" or "AZE" or "EGY" => 1.24,
                    _ => EconomicHistory.Emerging(target.Id)?.ArrivalsFactor ?? 1
                };
            var hub = target.Hub.Id;
            var settings = destinations[hub];
            var island = IslandEconomy.For(target.Id);
            var stay = Math.Clamp(_opening.Accommodation.GetValueOrDefault(hub)?.ForeignNights ?? island?.Stay ?? 5, 1, 21);
            var spend = profile.Spending is > 0 ? Math.Clamp(profile.Spending.Value / visitors, 65, 2600)
                : 130 + target.Prosperity * 550;
            // International receipts already include local tax. The market
            // books it separately when visitors actually travel.
            if (island != null && profile.Spending > 0) spend /= 1 + target.Country.SalesTaxRate;
            if (!pilots.Contains(hub))
                destinations[hub] = settings with
                {
                    Beds = _opening.Accommodation.ContainsKey(hub) ? settings.Beds :
                        Math.Max(settings.Beds, Count(residual * stay / 190)),
                    OvernightSpendUsd = spend / stay,
                    DaySpendUsd = spend * .12,
                    VisitorServiceShare = Math.Clamp(residual * spend / 1e6 * target.Currency.UnitsPerDollar /
                        Math.Max(.001, target.Hub.MonthlyOutputMillions * 3), .05, island == null ? .72 : .94)
                };
            // Gravity model. Keep the principal distant markets alongside nearby ones.
            var origins = _nations.Where(n => n != target && !reserved.Contains((n.Hub.Id, hub))).Select(n =>
            {
                var km = Distance(n.Hub, target.Hub);
                var trips = Exposure.For(n.Id).Departures ?? n.Population * (.012 + .6 * Math.Pow(n.Prosperity, 3));
                var land = neighbours.Contains((n.Id, target.Id)) || neighbours.Contains((target.Id, n.Id));
                var income = n.MonthlyOutput / n.Currency.UnitsPerDollar;
                var restricted = (n.Id, target.Id) is ("ISR", "SYR" or "LBN") or ("SYR" or "LBN", "ISR");
                var weight = restricted ? 0 : Math.Pow(trips + 1, .54) * Math.Pow(income, .56)
                    / Math.Pow(1 + km / 1500, 1.42) * (land ? 1.65 : 1);
                return (n, km, land, weight: weight * IslandEconomy.RouteWeight(target.Id, n.Id));
            }).Where(x => x.weight > 0).OrderByDescending(x => x.weight).ToArray();
            var partners = origins.Take(12).Concat(origins.Where(x => x.land || x.km < 450).Take(5))
                .Concat(origins.Where(x => x.km > 3000).Take(4)).Distinct().ToArray();
            // Registrations at lodgings are a proxy for overnight visits. Keep that market
            // separate from same-day crossings, whose origins are predominantly nearby.
            var lodging = target.Country.Regions.Select(r => RegionalProfile.For(r.Id)?.NationalVisits)
                .FirstOrDefault(v => v > 0);
            var sameDay = lodging > 0 && profile.Arrivals > 0 ?
                Math.Clamp(1 - lodging.Value / visitors, .03, .94) : (double?)null;
            var total = partners.Sum(x => x.weight);
            double Nearby(double km, bool land) => (land ? 1 : .06) / Math.Pow(1 + km / 350, 2);
            var dayWeight = partners.Sum(x => x.weight * Nearby(x.km, x.land));
            foreach (var (n, km, land, weight) in partners)
            {
                var annual = residual * weight / total;
                var dayTrips = sameDay.HasValue && dayWeight > 0 ?
                    residual * sameDay.Value * weight * Nearby(km, land) / dayWeight : 0;
                if (sameDay.HasValue && dayWeight > 0) annual = annual * (1 - sameDay.Value) + dayTrips;
                var candidates = originsByCountry[n.Id].Where(r => !reserved.Contains((r.Id, hub)));
                if (island != null)
                {
                    // A long-haul catchment must support the outbound fares and
                    // the spending at the destination, even in the peak season.
                    var hubs = candidates.Where(r => _workServices.AirportPassengers(r.Id) is not > 0 ||
                        _workServices.AirportPassengers(r.Id) >= annual * 2).Take(4).ToArray();
                    if (hubs.Length > 0) candidates = hubs;
                }
                var source = candidates
                    .MinBy(r => (assigned.GetValueOrDefault(r.Id) + .4 * annual * (spend + 80)) /
                        Math.Max(.01, r.MonthlyOutputMillions))!;
                assigned[source.Id] = assigned.GetValueOrDefault(source.Id) + annual * (spend + 80);
                var rail = km < 1000 && RailPairs.Contains((source.Id, hub));
                var mode = rail ? "rail" : land && km < 1250 ? "road" :
                    km < 550 && n.TradePort != null && target.TradePort != null ? "sea" : "air";
                var day = sameDay.HasValue && dayWeight > 0 ? dayTrips / annual : mode == "air" ? .025 : .32;
                var connection = island != null && mode == "air" && km > 4500;
                var fare = mode == "air" ? 30 + .045 * km + (connection ? 65 : 0) : 3 + .045 * km;
                var purpose = target.Id is "ISR" or "PSX" or "VAT" or "SAU" or "IND" && km > 1800 ?
                    "Pilgrimage" : target.Id is "SGP" or "LUX" or "HKG" || km > 4000 && target.Prosperity > .8 ?
                    "Business" : mode is "road" or "rail" ? "Culture" : "Leisure";
                links.Add(new(source.Id, hub, mode, Count(annual * (connection ? .12 : .17)), annual * (1 - day), annual * day, stay, fare,
                    Purpose: purpose));
            }
        }
        var newcomers = links.Skip(firstEstimate).GroupBy(l => _owners[l.ToRegionId].Id).ToArray();
        links.RemoveRange(firstEstimate, links.Count - firstEstimate);
        foreach (var group in newcomers)
        {
            var nation = _owners[group.First().ToRegionId];
            var markets = group.ToArray();
            var places = nation.Country.Regions.Where(r => !pilots.Contains(r.Id) &&
                !markets.Any(m => reserved.Contains((m.FromRegionId, r.Id)))).ToArray();
            // Population alone is a poor proxy for accommodation (especially in small economies).
            // Leave the original gateway in place unless we have evidence beyond the national total.
            var archipelago = IslandEconomy.For(nation.Id);
            if (places.Length < 2 || nation.Id is "PLW" or "KIR" or "NRU" ||
                archipelago == null && nation.Id != "IRN" && !RegionalProfile.LargeMarket(nation.Id) && !places.Any(r => RegionalProfile.For(r.Id) != null ||
                _opening.Accommodation.ContainsKey(r.Id)))
            {
                links.AddRange(markets);
                continue;
            }
            // Allocate the residual only. Existing observed passenger links and accommodation stay intact.
            var exposure = Exposure.For(nation.Id);
            var baseline = Exposure.For(nation.Id).Arrivals ?? markets.Sum(Trips);
            var average = baseline / nation.Population;
            double Appeal(RegionDefinition r)
            {
                var info = RegionalProfile.For(r.Id);
                // Lodging output approximates the distribution of guests where state arrival counts are absent.
                if (AmericanState.For(r.Id) is { } us)
                    return Math.Max(1, .77 * us.Lodging * 1000 + .23 * r.Population * average);
                var actual = info?.Visits;
                var beds = _opening.Accommodation.GetValueOrDefault(r.Id)?.Beds ?? info?.Beds;
                var importance = r.Id is "IT-RM" or "IT-VE" or "IT-FI" or "IT-BZ" ? 5 :
                    info?.Resort == true || RegionalProfile.Specialization(r.Id) == "Tourism" ? 3.8 : r.Id == nation.Hub.Id ? 1.65 : .8;
                if (archipelago != null) return Math.Max(1, r.MonthlyOutputMillions);
                var weight = Math.Pow(r.Population / 500000d, .79) * 500000 * average * importance;
                return Math.Max(1, actual ?? (beds is > 0 ? .7 * beds.Value * 32 + .3 * weight : weight));
            }
            // Lodging arrivals and border crossings have different denominators. Only compare shares.
            var known = places.Where(r => RegionalProfile.For(r.Id)?.Visits != null).ToArray();
            var nationalCount = known.Select(r => RegionalProfile.For(r.Id)?.NationalVisits).FirstOrDefault();
            var reported = known.Sum(r => (double)RegionalProfile.For(r.Id)!.Visits!.Value);
            var unallocated = places.Where(r => RegionalProfile.For(r.Id)?.Visits == null).Sum(Appeal);
            var conversion = nationalCount > reported && unallocated > 0
                ? (nationalCount.Value - reported) / unallocated : 1;
            double Score(RegionDefinition r) => RegionalProfile.For(r.Id)?.Visits is { } reportedTrips ?
                Math.Max(1, reportedTrips) : Appeal(r) * conversion;
            var ordered = places.OrderByDescending(Score).ToArray();
            var sum = ordered.Sum(Score);
            var total = markets.Sum(Trips);
            var cursor = 0;
            var remaining = Trips(markets[0]);
            var incoming = new Dictionary<(int, string), double>();
            // Two sweeps in opposite orders retain the origins' budgets and avoid a dense all-pairs network.
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var place in pass == 0 ? ordered : ordered.Reverse())
                {
                    var requested = .5 * total * Score(place) / sum;
                    while (requested > 1e-8 && cursor < markets.Length)
                    {
                        var volume = Math.Min(remaining, requested);
                        var key = (cursor, place.Id);
                        incoming[key] = incoming.GetValueOrDefault(key) + volume;
                        remaining -= volume;
                        requested -= volume;
                        if (remaining <= 1e-8 && ++cursor < markets.Length) remaining = Trips(markets[cursor]);
                    }
                }
            }
            var unitSpend = exposure.Spending is > 0 ? Math.Clamp(exposure.Spending.Value / baseline, 65, 2600)
                : 130 + nation.Prosperity * 550;
            if ((archipelago != null || RegionalProfile.RegionalMarket(nation.Id)) && exposure.Spending > 0) unitSpend /= 1 + nation.Country.SalesTaxRate;
            var overnightShare = markets.Sum(m => m.AnnualOvernightDemand) / total;
            // Spend per inbound visit already includes the lower outlay of day visitors.
            var staySpend = exposure.Spending > 0 && nationalCount > 0
                ? unitSpend / (.12 + .88 * overnightShare) : unitSpend;
            foreach (var place in ordered)
            {
                var id = place.Id;
                var info = RegionalProfile.For(id);
                var historic = _opening.Accommodation.GetValueOrDefault(id);
                var annual = total * Score(place) / sum;
                var nights = Math.Clamp(historic?.ForeignNights ?? (int)Math.Round(info?.Stay ?? archipelago?.Stay ?? 5d), 1, 21);
                var local = destinations[id];
                var winter = id is "US-FL" or "US-AZ" or "US-HI" or "MX-ROO";
                var seasonal = info?.Resort == true || info?.Island != null || winter || id is "US-CO" or "US-UT";
                var mountain = id is "US-CO" or "US-UT" or "IT-BZ" or "IT-TN" or "AT-7" or "AT-5" or "FR-73" or "FR-74";
                double[] peak = mountain ? [1.7, 1.9, 1.3, .55, .42, .65, 1, 1.2, .72, .44, .54, 1.58] :
                    [.41, .44, .65, .95, 1.15, 1.5, 1.86, 2.1, 1.35, .8, .42, .37];
                if (winter || place.Latitude < -15) peak = [.. peak.Skip(6), .. peak.Take(6)];
                var weights = seasonal ? Normalize(local.SeasonWeights.Select((w, j) => w * peak[j]).ToArray(), 1)
                    : local.SeasonWeights.ToArray();
                if (RegionalProfile.RegionalMarket(nation.Id))
                {
                    // Monsoon coasts in the same country need not share a high season.
                    double[] season = nation.Id switch
                    {
                        "TUR" => peak,
                        "IDN" or "MYS" or "SGP" => [1, .9, .92, .91, .94, 1.06, 1.22, 1.23, 1, .91, .87, 1.17],
                        "THA" when id is "TH-84" or "TH-80" or "TH-93" => [1.15, 1.17, 1.1, 1, .9, .95, 1.2, 1.22, .89, .7, .56, 1.16],
                        "VNM" when place.Latitude is > 13 and < 19 => [.85, .92, 1.1, 1.23, 1.25, 1.2, 1.16, 1.06, .82, .72, .76, .93],
                        _ => [1.37, 1.32, 1.18, 1.01, .81, .74, .85, .9, .69, .82, 1.05, 1.4]
                    };
                    weights = Normalize(season.Select(w => 1 + (w - 1) * (info?.Resort == true ? 1 : .55)).ToArray(), 1);
                }
                destinations[id] = local with
                {
                    Beds = historic?.Beds ?? (info?.Beds is > 0 ? info.Beds.Value :
                        Math.Max(capacityById[id].Beds, Count(annual * nights / (seasonal ? 145 : 190)))),
                    OvernightSpendUsd = staySpend / nights,
                    DaySpendUsd = staySpend * .12,
                    VisitorServiceShare = Math.Clamp(annual * unitSpend / 1e6 * nation.Currency.UnitsPerDollar /
                        Math.Max(.001, place.MonthlyOutputMillions * 3), .05, archipelago == null ? .72 : .94),
                    SeasonWeights = [.. weights]
                };
            }
            foreach (var ((index, id), annual) in incoming)
            {
                var m = markets[index];
                var share = annual / Trips(m);
                var info = RegionalProfile.For(id);
                var crossing = (info?.Island != null || (archipelago != null || RegionalProfile.LargeMarket(nation.Id)) &&
                    m.Mode is "road" or "rail") && Water(m.FromRegionId, id);
                var distance = Distance(_regionById[m.FromRegionId], _regionById[id]);
                var mode = crossing ? distance < 550 ? "sea" : "air" :
                    RegionalProfile.LargeMarket(nation.Id) && distance > 1400 ? "air" : m.Mode;
                links.Add(m with
                {
                    ToRegionId = id,
                    Purpose = id is "IR-26" or "IR-30" ? "Pilgrimage" : m.Purpose,
                    Mode = mode,
                    FareUsd = crossing ? (mode == "air" ? 30 : 12) + .045 * distance : m.FareUsd,
                    MonthlyCapacity = Count(annual * Math.Max(.17, destinations[id].SeasonWeights.Max() * 1.05)),
                    AnnualOvernightDemand = m.AnnualOvernightDemand * share,
                    AnnualDayDemand = m.AnnualDayDemand * share,
                    NightsPerStay = Math.Clamp(_opening.Accommodation.GetValueOrDefault(id)?.ForeignNights ??
                        (int)Math.Round(info?.Stay ?? archipelago?.Stay ?? (double)m.NightsPerStay), 1, 21)
                });
            }
        }
        static double Trips(PassengerLink l) => l.AnnualOvernightDemand + l.AnnualDayDemand;
        return original with { Destinations = [.. capacity.Select(x => destinations[x.RegionId])], Links = [.. RoutePassengers(links)] };
    }

    private IEnumerable<PassengerLink> RoutePassengers(IEnumerable<PassengerLink> links)
    {
        var airports = (_world.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "airport").ToArray();
        var domestic = airports.ToLookup(t => _owners[t.RegionId].Id);
        var cache = new Dictionary<string, CivilTerminal?>();
        static double Km(RegionDefinition r, CivilTerminal airport) =>
            Distance(r.Latitude, r.Longitude, airport.Latitude, airport.Longitude);
        bool Crossing(string a, string b) => Water(a, b) &&
            !((a, b) is ("PW-227", "PW-224") or ("PW-224", "PW-227"));
        CivilTerminal? Airport(RegionDefinition r)
        {
            if (cache.TryGetValue(r.Id, out var existing)) return existing;
            var local = domestic[_owners[r.Id].Id];
            // Prefer a local airport, then a land connection within the country.
            // A nearby cross-border airport can serve a country without one.
            var result = local.FirstOrDefault(a => a.RegionId == r.Id)
                ?? local.Where(a => !Crossing(r.Id, a.RegionId)).MinBy(a => Km(r, a))
                ?? airports.Where(a => !Crossing(r.Id, a.RegionId) && Km(r, a) <= 300).MinBy(a => Km(r, a));
            return cache[r.Id] = result;
        }
        static string Ground(string a, string b, double km) =>
            km >= 60 && RailPairs.Contains((a, b)) ? "rail" : "road";

        static PassengerTransfer? Leg(RegionDefinition r, CivilTerminal terminal)
        {
            if (r.Id == terminal.RegionId) return null;
            var km = Math.Max(1, Math.Round(Km(r, terminal) * 1.2));
            return new(Ground(r.Id, terminal.RegionId, km), km);
        }

        CivilTerminal? FerryPort(string from, string to)
        {
            // A through trip between the main islands uses the Cook Strait
            // crossing even if a different cargo port is nearer to the city.
            if (_owners[from].Id == "NZL" && _owners[to].Id == "NZL" &&
                _portsByRegion.TryGetValue("NZ-MBH", out var picton) &&
                _portsByRegion.TryGetValue("NZ-WGN", out var wellington))
            {
                if (!Water(from, "NZ-MBH") && !Water(to, "NZ-WGN")) return picton;
                if (!Water(from, "NZ-WGN") && !Water(to, "NZ-MBH")) return wellington;
            }
            return _gateways.GetValueOrDefault(from);
        }

        foreach (var link in links)
        {
            var from = _regionById[link.FromRegionId];
            var to = _regionById[link.ToRegionId];
            var distance = Distance(from, to);
            var ground = Ground(from.Id, to.Id, distance);
            var water = Crossing(from.Id, to.Id) && ground != "rail";
            if (!water && link.Mode != "air")
            {
                yield return link with { Mode = ground };
                continue;
            }

            // Only a port reachable over land may serve a ferry passenger.
            // Never insert an unbooked sailing as an airport transfer.
            var departure = Airport(from);
            var arrival = Airport(to);
            var fly = departure != null && arrival != null && departure != arrival &&
                departure.RegionId != to.Id && arrival.RegionId != from.Id;
            if (water && (!fly || link.Mode != "air") &&
                FerryPort(from.Id, to.Id) is { } embark && FerryPort(to.Id, from.Id) is { } disembark &&
                embark != disembark && Distance(embark.Latitude, embark.Longitude, disembark.Latitude, disembark.Longitude) <= 550)
            {
                departure = embark;
                arrival = disembark;
            }
            else if (!fly)
            {
                if (!water) yield return link with { Mode = ground, FareUsd = 3 + .045 * distance };
                continue;
            }
            if (departure == null || arrival == null) continue;
            var mode = departure.Mode == "port" ? "sea" : "air";
            var fare = mode == link.Mode ? link.FareUsd : (mode == "air" ? 30 : 12) + .045 * distance;
            var access = Leg(from, departure);
            var transfer = Leg(to, arrival);
            // Keep the spending, nights and travel budget in the original regions.
            yield return link with
            {
                DepartureRegionId = access == null ? null : departure.RegionId,
                GatewayRegionId = transfer == null ? null : arrival.RegionId,
                Access = access,
                Transfer = transfer,
                Mode = mode,
                FareUsd = fare + .025 * ((access?.Km ?? 0) + (transfer?.Km ?? 0))
            };
        }
    }

    // Each group lists regions on one documented passenger service or
    // corridor in 2000. A station or a national rail total alone proves no link.
    // Sources and regional aggregation: docs/calibration/pristavy-a-spoje-2000.md.
    private static readonly HashSet<(string From, string To)> RailPairs = Corridors(
        ["DE-BE", "DE-SN", "CZ-42", "CZ-10", "CZ-63", "CZ-64", "AT-9"],
        ["CZ-10", "CZ-53", "CZ-64"],
        ["CZ-32", "CZ-31", "CZ-63", "CZ-64"],
        ["CZ-10", "CZ-71", "CZ-80"],
        ["GB-LONDON", "FR-59", "BE-BRU"],
        ["JP-13", "JP-14", "JP-23", "JP-26", "JP-27"],
        ["IN-MH", "IN-DL"],
        ["RU-MOS", "RU-YAR", "RU-KIR", "RU-PER", "RU-SVE", "RU-OMS", "RU-NVS"]);

    private static HashSet<(string, string)> Corridors(params string[][] lines) =>
        lines.SelectMany(line => line.SelectMany(a => line.Where(b => b != a).Select(b => (a, b)))).ToHashSet();
}
