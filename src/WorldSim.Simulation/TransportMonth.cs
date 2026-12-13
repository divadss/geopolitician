using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct TransportFuel(double Reference, double Demand);

internal sealed record TransportProfile(RegionalTransport Network, double Mileage, double TonneKmPerMillion, double ReferenceTwh);

internal sealed class TransportMonth
{
    internal const double TwhPerLitre = 9.5e-9;
    private readonly RegionalTransport[] _network;
    private readonly RegionDefinition[] _regions;
    private readonly int[] _owners;
    private readonly double[] _rates;
    private readonly Dictionary<string, int> _index;
    private readonly WorldState _world;
    private readonly TransportProfile[] _baseline;
    private readonly double[] _riverShare;
    private readonly Dictionary<string, long> _presence;
    internal double[] FreightFactors { get; }

    internal static TransportProfile[] Opening(Scenario scenario) =>
        [.. scenario.Countries.SelectMany(c =>
        {
            var rate = scenario.Currencies.First(m => m.Id == c.CurrencyId).UnitsPerDollar;
            var haul = Math.Clamp(65 + .16 * Math.Sqrt(c.Regions.Sum(r => r.AreaKm2)), 80, 550);
            var profiles = c.Regions.Select(r =>
            {
                var income = r.MonthlyOutputMillions * 12e6 / rate / Math.Max(1, r.Population);
                var network = TransportBaseline.Estimate(c.Id, r, income);
                var mileage = 640 + 640 * Math.Min(1, network.CarsPerThousand / 500);
                var work = haul * Math.Clamp(1000 * Math.Sqrt(16000 / Math.Max(1, income)), 750, 5000);
                var tonneKm = r.MonthlyOutputMillions * .77 * r.IndustrialShare / rate * work;
                var activity = Traffic(network, r.Population * network.CarsPerThousand / 1000 * mileage,
                    tonneKm, network.River == null ? 0 : .16);
                return new TransportProfile(network, mileage, work, activity.FuelLitres * TwhPerLitre);
            }).ToArray();
            // Calibrate baseline kilometres once. Leave room for non-transport oil uses.
            var reference = profiles.Sum(p => p.ReferenceTwh);
            if (reference <= 0 || !scenario.EnergyOrigins.TryGetValue(c.Id, out var energy)) return profiles;
            var available = PowerMarket.OpeningProducts(energy);
            var factor = available > 0 ? Math.Min(1, .65 * available / reference) : 1;
            return profiles.Select(p => new TransportProfile(p.Network, p.Mileage * factor,
                p.TonneKmPerMillion * factor, p.ReferenceTwh * factor)).ToArray();
        })];

    internal TransportMonth(Scenario scenario, WorldState world, DateOnly month, RegionDefinition[] regions,
        Dictionary<string, int> index, int[] owners, int[] currencies, TransportProfile[] baseline, Dictionary<string, long> presence)
    {
        _world = world;
        _regions = regions;
        _index = index;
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
        for (var i = 0; i < regions.Length; i++)
        {
            var owner = owners[i];
            var country = world.Countries[owner].Id;
            var r = regions[i];
            var prior = world.Regions[i].Transport ?? baseline[i].Network;
            var inland = !seaports[owner];
            var (water, reason) = prior.River is { } river
                ? Navigation(month.Month, r.Latitude, weather[owner].Temperature, weather[owner].Runoff,
                    RandomEventCalendar.Sample(scenario.EventSeed, month, "water-level", river)) : (0d, null);
            _riverShare[i] = water * (inland ? .28 : .16);
            var saving = _riverShare[i] * .55;
            var weight = r.MonthlyOutputMillions * (.1 + r.IndustrialShare) / _rates[i];
            FreightFactors[owner] += weight * (1.10 - .15 * Road(prior) - .07 * Rail(prior)) * (1 - saving);
            weights[owner] += weight;
            var income = world.Regions[i].RealOutput * 12e6 / _rates[i] / Math.Max(1, Residents(i));
            var target = TransportBaseline.Cars(country, income, prior);
            _network[i] = prior with
            {
                CarsPerThousand = prior.CarsPerThousand + (target - prior.CarsPerThousand) / 72,
                Activity = new(month, 0, 0, 0, 0, 0, water, reason, saving),
                Project = prior.Project is { } project ? project with { LastSpendMillionsUsd = 0 } : null
            };
        }
        for (var i = 0; i < weights.Length; i++)
            FreightFactors[i] = weights[i] > 0 ? FreightFactors[i] / weights[i] : 1;
    }

    private long Residents(int i) => Math.Max(0, _regions[i].Population + _presence.GetValueOrDefault(_regions[i].Id));
    private static double Road(RegionalTransport n) => n.MotorwayAccess * (.4 + .006 * n.MotorwayQuality) / 100;
    private static double Rail(RegionalTransport n) => n.RailAccess * (.4 + .006 * n.RailQuality) / 100;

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
        foreach (var flow in tourism?.Flows ?? [])
            if (flow.Mode == "road" || flow.Mode == "sea" && !flow.CrossBorder)
            {
                // A domestic ferry includes a shorter road leg at each terminal.
                var km = (flow.Mode == "sea" ? 25 : 85) * (flow.OvernightTrips + flow.DayTrips) / 2.2;
                carKm[_index[flow.FromRegionId]] += km;
                carKm[_index[flow.ToRegionId]] += km;
            }
        foreach (var flow in food?.Flows ?? [])
        {
            var work = flow.Delivered * 1000 * 80;
            freight[_index[flow.FromRegionId]] += work;
            freight[_index[flow.ToRegionId]] += work;
        }
        var totals = new TransportFuel[_world.Countries.Length];
        var price = Math.Pow(Math.Clamp(_world.Power?.Prices[3] ?? 1, .4, 4), -.18);
        for (var i = 0; i < _regions.Length; i++)
        {
            var r = _regions[i];
            var old = _world.Regions[i];
            var n = _network[i];
            var opening = _baseline[i];
            var mileage = opening.Mileage;
            var income = Math.Clamp(old.PurchasingPower / 100, .25, 2);
            carKm[i] += Residents(i) * n.CarsPerThousand / 1000 * mileage * Math.Pow(income, .25) * price;
            var industry = r.MonthlyOutputMillions * .77 * r.IndustrialShare;
            var produced = old.Accounts?.Production.Industry.RealOutput ?? industry;
            var shipments = trade?[i] ?? default;
            freight[i] += (produced / _rates[i] +
                (shipments.DeliveredUsd + shipments.ExportUnits / _rates[i]) * 1.5) * opening.TonneKmPerMillion;
            var activity = Traffic(n, carKm[i], freight[i], _riverShare[i]);
            _network[i] = n with { Activity = activity };
            ref var total = ref totals[_owners[i]];
            total = new(total.Reference + opening.ReferenceTwh, total.Demand + activity.FuelLitres * TwhPerLitre);
        }
        return totals;
    }

    internal static TransportActivity Traffic(RegionalTransport network, double carKm, double tonneKm, double riverShare)
    {
        var river = tonneKm * riverShare;
        var rail = (tonneKm - river) * .55 * Rail(network);
        var road = tonneKm - river - rail;
        var litres = (carKm * .092 + road * .036) * (1.06 - .14 * Road(network)) + rail * .006 + river * .004;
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
                FuelLitres = a.FuelLitres * share
            };
            regions[i] = regions[i] with { Transport = n with { Activity = activity } };
        }
    }
}
