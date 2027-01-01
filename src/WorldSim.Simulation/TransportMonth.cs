using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct TransportFuel(double Reference, double Demand);

internal sealed record TransportProfile(RegionalTransport Network, double Mileage, double TonneKmPerMillion,
    double ReferenceTwh, double MotorisationScale, double CarLitresPerKm, double VisitorMileage,
    UrbanTransitReference[]? Transit = null, double SubstitutedMileage = 0);

internal sealed class TransportMonth
{
    internal const double TwhPerLitre = 9.5e-9;
    private readonly RegionalTransport[] _network;
    private readonly RegionDefinition[] _regions;
    private readonly int[] _owners;
    private readonly double[] _rates;
    private readonly Dictionary<string, int> _index;
    private readonly Dictionary<string, int> _portRegions;
    private readonly WorldState _world;
    private readonly TransportProfile[] _baseline;
    private readonly double[] _riverShare;
    private readonly Dictionary<string, long> _presence;
    private double _gotthardLoss;
    internal double[] FreightFactors { get; }
    internal WaterwayMonth Waterways { get; }

    private static double VisitorLegKm(string mode, bool crossBorder) =>
        mode == "road" ? 85 / 2.2 : mode == "sea" && !crossBorder ? 25 / 2.2 : 0;

    // Annual traffic counts include visitors. Remove their ordinary demand from
    // the resident mileage before counting the journeys actually made each month.
    private static Dictionary<string, double> AnnualVisitorKm(Scenario scenario)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        if (scenario.Tourism is not { } tourism || scenario.History?.LandTransport?.Any(t => t.AnnualCarKm != null) != true)
            return result;
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Id))).ToDictionary();
        foreach (var link in tourism.Links)
        {
            var trips = link.AnnualOvernightDemand + link.AnnualDayDemand;
            if (link.Access is { Mode: "road" } access)
                Add(link.FromRegionId, link.DepartureRegionId!, access.Km * trips / 2.2);
            if (link.Transfer is { Mode: "road" } transfer)
                Add(link.GatewayRegionId!, link.ToRegionId, transfer.Km * trips / 2.2);
            var leg = VisitorLegKm(link.Mode, owners[link.FromRegionId] != owners[link.ToRegionId]);
            if (leg > 0) Add(link.FromRegionId, link.ToRegionId, leg * trips);
        }
        return result;

        void Add(string from, string to, double km)
        {
            result[from] = result.GetValueOrDefault(from) + km;
            result[to] = result.GetValueOrDefault(to) + km;
        }
    }

    internal static TransportProfile[] Opening(Scenario scenario)
    {
        var observations = scenario.History?.LandTransport?.SelectMany(row => row.Regions.Select(id => (id, row))).ToDictionary();
        var visitors = AnnualVisitorKm(scenario);
        return [.. scenario.Countries.SelectMany(c =>
        {
            var rate = scenario.Currencies.First(m => m.Id == c.CurrencyId).UnitsPerDollar;
            var haul = Math.Clamp(65 + .16 * Math.Sqrt(c.Regions.Sum(r => r.AreaKm2)), 80, 550);
            double Income(RegionDefinition r) => r.MonthlyOutputMillions * 12e6 / rate / Math.Max(1, r.Population);
            var networks = c.Regions.Select(r => TransportBaseline.Estimate(c.Id, r, Income(r),
                observations?.GetValueOrDefault(r.Id), scenario.History?.Terrain.GetValueOrDefault(r.Id))).ToArray();
            if (observations != null) TransportBaseline.ApplyCarStocks(c.Regions, networks, observations);
            var profiles = c.Regions.Select((r, i) =>
            {
                var income = Income(r);
                var network = networks[i];
                var model = TransportBaseline.Cars(c.Id, income, network);
                var scale = model > 0 ? network.CarsPerThousand / model : 1;
                var observation = observations?.GetValueOrDefault(r.Id);
                var mileage = 640 + 640 * Math.Min(1, network.CarsPerThousand / 500);
                var visitorMileage = 0d;
                var transit = scenario.Civil?.Transit.GetValueOrDefault(r.Id);
                var substituted = 0d;
                if (observation is { AnnualCarKm: { } annualKm, Cars: > 0 })
                {
                    mileage = annualKm / (12d * observation.Cars.Value);
                    visitorMileage = visitors.GetValueOrDefault(r.Id) / (12d * observation.Cars.Value);
                }
                else if (transit != null && network.CarsPerThousand > 0)
                {
                    // DPP counts boardings. Assume one in ten displaces a
                    // five-km passenger leg at 1.5 people per car. Do not mix
                    // city boardings with vehicle-km including suburban buses.
                    var cars = r.Population * network.CarsPerThousand / 1000;
                    substituted = Math.Min(.25 * mileage, transit[0].AnnualTrips / 12d * .1 * 5 / (1.5 * cars));
                    mileage -= substituted;
                }
                var intensity = observation?.LitresPerCarKm / RoadFuelFactor(network) ?? .092;
                var work = haul * Math.Clamp(1000 * Math.Sqrt(16000 / Math.Max(1, income)), 750, 5000);
                var tonneKm = r.MonthlyOutputMillions * .77 * r.IndustrialShare / rate * work;
                var activity = Traffic(network, r.Population * network.CarsPerThousand / 1000 * mileage,
                    tonneKm, network.River == null ? 0 : .16, intensity);
                return new TransportProfile(network, mileage, work, activity.FuelLitres * TwhPerLitre, scale,
                    intensity, visitorMileage, transit, substituted);
            }).ToArray();
            // Calibrate baseline kilometres once. Leave room for non-transport oil uses.
            var reference = profiles.Sum(p => p.ReferenceTwh);
            if (reference <= 0 || !scenario.EnergyOrigins.TryGetValue(c.Id, out var energy)) return profiles;
            var available = PowerMarket.OpeningProducts(energy);
            var factor = available > 0 ? Math.Min(1, .65 * available / reference) : 1;
            return profiles.Select(p => p with { Mileage = p.Mileage * factor,
                SubstitutedMileage = p.SubstitutedMileage * factor,
                TonneKmPerMillion = p.TonneKmPerMillion * factor, ReferenceTwh = p.ReferenceTwh * factor }).ToArray();
        })];
    }

    internal TransportMonth(Scenario scenario, WorldState world, DateOnly month, RegionDefinition[] regions,
        Dictionary<string, int> index, int[] owners, int[] currencies, TransportProfile[] baseline, Dictionary<string, long> presence)
    {
        _world = world;
        _regions = regions;
        _index = index;
        _portRegions = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && index.ContainsKey(t.RegionId))
            .ToDictionary(t => t.Id, t => index[t.RegionId]);
        _owners = owners;
        _presence = presence;
        _baseline = baseline;
        _rates = [.. currencies.Select(i => scenario.Currencies[i].UnitsPerDollar)];
        _network = new RegionalTransport[regions.Length];
        _riverShare = new double[regions.Length];
        FreightFactors = new double[world.Countries.Length];
        var weights = new double[world.Countries.Length];
        var seaports = new bool[world.Countries.Length];
        foreach (var terminal in scenario.CivilTransport?.Terminals ?? [])
            if (terminal.Mode == "port" && index.TryGetValue(terminal.RegionId, out var port))
                seaports[owners[port]] = true;
        var weather = world.Countries.Select(c => PowerMarket.Weather(scenario.EventSeed, month, c.Id,
            world.Power?.Countries.GetValueOrDefault(c.Id))).ToArray();
        Waterways = new(scenario, world, month, regions, index, owners, weather);
        for (var i = 0; i < regions.Length; i++)
        {
            var owner = owners[i];
            var country = world.Countries[owner].Id;
            var r = regions[i];
            var prior = world.Regions[i].Transport ?? baseline[i].Network;
            var inland = !seaports[owner];
            var (water, reason) = Waterways.Condition(i);
            _riverShare[i] = Waterways.Share(i, inland);
            var saving = _riverShare[i] * .55;
            var weight = r.MonthlyOutputMillions * (.1 + r.IndustrialShare) / _rates[i];
            var closures = world.Regions[i].Hazard;
            FreightFactors[owner] += weight * (1.10 - .15 * Road(prior) * (1 - (closures?.Road ?? 0))
                - .07 * Rail(prior) * (1 - (closures?.Rail ?? 0))) * (1 - saving);
            weights[owner] += weight;
            var income = world.Regions[i].RealOutput * 12e6 / _rates[i] / Math.Max(1, Residents(i));
            var target = Math.Clamp(baseline[i].MotorisationScale * TransportBaseline.Cars(country, income, prior), 0, 800);
            _network[i] = prior with
            {
                River = baseline[i].Network.River,
                CarsPerThousand = prior.CarsPerThousand + (target - prior.CarsPerThousand) / 72,
                Activity = new(month, 0, 0, 0, 0, 0, water, reason, saving),
                Project = prior.Project is { } project ? project with { LastSpendMillionsUsd = 0 } : null
            };
        }
        for (var i = 0; i < weights.Length; i++)
            FreightFactors[i] = weights[i] > 0 ? FreightFactors[i] / weights[i] : 1;
        if (index.TryGetValue("CH-UR", out var uri) && index.TryGetValue("CH-TI", out var ticino) &&
            index.TryGetValue("CH-VS", out var valais) && owners[uri] == owners[ticino] && owners[uri] == owners[valais])
        {
            // Gotthard and the alternative Lötschberg–Simplon corridor share north–south traffic.
            var damage = Math.Max(InfrastructureLedger.Transport(world.Regions[uri]), InfrastructureLedger.Transport(world.Regions[ticino]));
            var disruption = Math.Max(world.Regions[uri].Community?.Resilience?.Risk ?? 0,
                world.Regions[ticino].Community?.Resilience?.Risk ?? 0);
            _gotthardLoss = Math.Clamp(damage + .4 * disruption, 0, 1);
            FreightFactors[owners[uri]] *= 1 + _gotthardLoss * (.24 - .12 * Rail(_network[valais]));
        }
    }

    private long Residents(int i) => Math.Max(0, _regions[i].Population + _presence.GetValueOrDefault(_regions[i].Id));
    internal static double Road(RegionalTransport n) => n.MotorwayAccess * (.4 + .006 * n.MotorwayQuality) / 100;
    private static double RoadFuelFactor(RegionalTransport n) => 1.06 - .14 * Road(n);
    internal static double Rail(RegionalTransport n) => n.RailAccess * (.4 + .006 * n.RailQuality) / 100;

    internal static (double Capacity, string? Reason) Navigation(int month, double latitude,
        double temperature, double runoff, double basin)
    {
        var water = runoff + .38 * (basin - .5);
        if (water >= 1.29) return (.15, "flood");
        if (month is 12 or 1 or 2 && latitude > 43 && temperature < -2.6 && basin < .32)
            return (.08, "ice");
        if (water < .80) return (Math.Clamp((water - .42) / .38, 0, 1), "drought");
        return (1, null);
    }

    // One inland leg at each end. Food remains in the game's single unit
    // (thousand tonnes equivalent). Industrial deliveries are millions USD.
    internal TransportFuel[] Measure(IndustrialTradeSettlement[]? trade, TourismState? tourism, FoodMarketState? food)
    {
        var carKm = new double[_regions.Length];
        var freight = new double[_regions.Length];
        var riverWork = new double[_regions.Length];
        var demand = new double[_regions.Length];
        foreach (var flow in tourism?.Flows ?? [])
        {
            var trips = flow.OvernightTrips + flow.DayTrips;
            if (flow.Access is { Mode: "road" } access)
                Add(flow.FromRegionId, flow.DepartureRegionId!, access.Km * trips / 2.2);
            if (flow.Transfer is { Mode: "road" } transfer)
                Add(flow.GatewayRegionId!, flow.ToRegionId, transfer.Km * trips / 2.2);
            var leg = VisitorLegKm(flow.Mode, flow.CrossBorder);
            if (leg > 0) Add(flow.FromRegionId, flow.ToRegionId, leg * trips);
        }
        void Add(string from, string to, double km)
        {
            carKm[_index[from]] += km;
            carKm[_index[to]] += km;
        }
        foreach (var flow in food?.Flows ?? [])
        {
            if (flow.Delivered <= 0) continue;
            var source = _index[flow.FromRegionId];
            var sink = _index[flow.ToRegionId];
            var direct = flow.Shipping == null ? Waterways.Haul(source, sink, flow.Delivered * 1000) : 0;
            void Haul(string region, string? port, double km)
            {
                var tonnes = flow.Delivered * 1000;
                if (km > 0 && port != null && _portRegions.TryGetValue(port, out var dock))
                {
                    var water = Waterways.Haul(_index[region], dock, tonnes);
                    riverWork[_index[region]] += water * km / 2;
                    riverWork[dock] += water * km / 2;
                    freight[_index[region]] += (tonnes - water) * km / 2;
                    freight[dock] += (tonnes - water) * km / 2;
                }
                else
                {
                    freight[_index[region]] += (tonnes - direct) * 80;
                    riverWork[_index[region]] += direct * 80;
                }
            }
            Haul(flow.FromRegionId, flow.Shipping?.FromPort, flow.Shipping?.AccessKm ?? 0);
            Haul(flow.ToRegionId, flow.Shipping?.ToPort, flow.Shipping?.TransferKm ?? 0);
        }
        if (_gotthardLoss > 0)
        {
            var alternative = _index["CH-VS"];
            foreach (var crossing in new[] { _index["CH-UR"], _index["CH-TI"] })
            {
                var diverted = freight[crossing] * _gotthardLoss;
                freight[crossing] -= diverted;
                freight[alternative] += diverted * 1.3;
            }
        }
        var totals = new TransportFuel[_world.Countries.Length];
        var price = Math.Pow(Math.Clamp(_world.Power?.Prices[3] ?? 1, .4, 4), -.18);
        for (var i = 0; i < _regions.Length; i++)
        {
            var r = _regions[i];
            var old = _world.Regions[i];
            var n = _network[i];
            var opening = _baseline[i];
            var mileage = Math.Max(0, opening.Mileage - opening.VisitorMileage);
            if (opening is { Transit: { } schedules, SubstitutedMileage: > 0 })
            {
                var schedule = schedules[Math.Clamp(n.Activity!.Month.Year - schedules[0].Year, 0, schedules.Length - 1)];
                var stress = Math.Clamp(_world.Countries[_owners[i]].EconomyReport?.Funding?.Stress ?? 0, 0, 1);
                var service = (double)schedule.AnnualTrips / schedules[0].AnnualTrips *
                    (1 - stress * (1 - schedule.FareCoverage));
                mileage = Math.Max(0, mileage + opening.SubstitutedMileage * (1 - service));
            }
            var income = Math.Clamp(old.PurchasingPower / 100, .25, 2);
            carKm[i] += Residents(i) * n.CarsPerThousand / 1000 * mileage * Math.Pow(income, .25) * price;
            var industry = r.MonthlyOutputMillions * .77 * r.IndustrialShare;
            var produced = old.Accounts?.Production.Industry.RealOutput ?? industry;
            var shipments = trade?[i] ?? default;
            freight[i] += (produced / _rates[i] +
                (shipments.DeliveredUsd + shipments.ExportUnits / _rates[i]) * 1.5) * opening.TonneKmPerMillion;
            demand[i] = produced / _rates[i] * opening.TonneKmPerMillion * _riverShare[i];
        }
        var local = Waterways.Feed(_owners, freight, demand, [.. _network.Select(Rail)]);
        for (var i = 0; i < _regions.Length; i++)
        {
            var n = _network[i];
            var opening = _baseline[i];
            var barged = riverWork[i] + Waterways.IndustryTkm.GetValueOrDefault(i);
            var work = freight[i] + barged;
            var share = work > 0 ? Math.Clamp((barged + local[i]) / work, 0, 1) : 0;
            var activity = Traffic(n, carKm[i], work, share, opening.CarLitresPerKm,
                IndustrialRelations.FreightLoss(_world.Countries[_owners[i]])) with
            { RiverSaving = .55 * share };
            _network[i] = n with { Activity = activity };
            ref var total = ref totals[_owners[i]];
            total = new(total.Reference + opening.ReferenceTwh, total.Demand + activity.FuelLitres * TwhPerLitre);
        }
        return totals;
    }

    internal static TransportActivity Traffic(RegionalTransport network, double carKm, double tonneKm, double riverShare,
        double carLitresPerKm = .092, double railLoss = 0)
    {
        var river = tonneKm * riverShare;
        var rail = (tonneKm - river) * .55 * Rail(network) * (1 - railLoss);
        var road = tonneKm - river - rail;
        var litres = (carKm * carLitresPerKm + road * .036) * RoadFuelFactor(network) + rail * .006 + river * .004;
        var activity = network.Activity ?? new TransportActivity(default, 0, 0, 0, 0, 0, 0, null, 0);
        return activity with
        {
            CarKm = carKm,
            RoadTonneKm = road,
            RailTonneKm = rail,
            RiverTonneKm = river,
            FuelLitres = litres
        };
    }

    internal void Close(RegionState[] regions, PowerSystem? power)
    {
        for (var i = 0; i < regions.Length; i++)
        {
            var fuel = power?.Countries.GetValueOrDefault(_world.Countries[_owners[i]].Id)?.Fuels[3];
            var share = fuel is { Demand: > 0 } ? Math.Clamp(fuel.Used / fuel.Demand, 0, 1) : 1;
            var n = _network[i];
            var a = n.Activity!;
            var activity = a with
            {
                CarKm = a.CarKm * share,
                RoadTonneKm = a.RoadTonneKm * share,
                RailTonneKm = a.RailTonneKm * share,
                RiverTonneKm = a.RiverTonneKm * share,
                FuelLitres = a.FuelLitres * share,
                Waterway = Waterways.Report(i)
            };
            regions[i] = regions[i] with { Transport = n with { Activity = activity } };
        }
    }
}
