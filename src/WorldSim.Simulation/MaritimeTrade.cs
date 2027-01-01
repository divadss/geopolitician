using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// One ledger per monthly close. All traffic draws from the same passage quotas.
internal sealed partial class MaritimeTrade
{
    private sealed class Port(CivilTerminal terminal, string owner, double capacity, Shipyard? yard)
    {
        public readonly CivilTerminal Site = terminal;
        public readonly string Owner = owner;
        public readonly SeaPassages.Basin Area = terminal.Caspian ? SeaPassages.Basin.Caspian :
            SeaPassages.Area(terminal.Longitude, terminal.Latitude);
        public readonly double Capacity = capacity;
        public double Used, Waiting, Reserved, FoodSpace, ReceivedFood, DeferredFood, CurrentFood;
        public int PriorCongestion;
        public double WarPremium;
        public double FreeFood => Math.Max(0, FoodSpace - ReceivedFood - CurrentFood);
        public PortReport Report(int days)
        {
            var wait = Capacity > 0 ? Math.Min(days, days * Waiting / Capacity + 2 * Math.Pow(Used / Capacity, 3))
                : Waiting > 0 ? days : 0;
            return new(Site.Id, Owner, Capacity, Used, Waiting, wait, Used * .035,
                (int)Math.Round(Capacity * 9 + Used * 14), yard)
            {
                CongestedMonths = Capacity > 0 && (Used >= .94 * Capacity || Waiting >= .05 * Capacity)
                    ? Math.Min(120, PriorCongestion + 1) : 0
            };
        }
    }

    internal static double Insurance(PortHazard? p) => p == null ? 0 :
        Math.Clamp((.11 * p.Interdiction + .045 * p.Mines + .018 * Math.Max(0, -p.SeaControl)) *
            (1 - .5 * p.Escort), 0, .12);

    internal static double PortAvailability(MaritimePressure risk, string terminal)
    {
        if (risk.Ports == null) return (1 - risk.Interdiction) * (1 - .35 * risk.Mines);
        var p = risk.Ports.Value.FirstOrDefault(x => x.Terminal == terminal);
        if (p == null) return 1;
        var shipping = p.MerchantTons <= 0 ? 1 : Math.Clamp(1 - p.Lost / p.MerchantTons, 0, 1);
        return (1 - p.Interdiction) * (1 - .35 * p.Mines) * (.65 + .35 * shipping);
    }

    private readonly Dictionary<string, Port> _ports = [];
    private readonly Dictionary<string, Port[]> _byOwner;
    private readonly Dictionary<string, Port[]> _industryPorts;
    private readonly List<SeaFreight> _shipments = [];
    private readonly SeaPassages _passages;
    private readonly DateOnly _month;
    private readonly HashSet<(string From, string To)> _belligerents = [];
    private readonly Dictionary<string, double> _risk = [];

    internal MaritimeTrade(Scenario scenario, WorldState world, DateOnly month, IReadOnlyDictionary<string, Shipyard> yards,
        Func<string, double> availability, IReadOnlyDictionary<string, double>? restrictions = null,
        IReadOnlyDictionary<string, double>? foodCapacity = null)
    {
        _month = month;
        var priorSea = world.CivilTransport?.Maritime;
        _manifest = new(month, priorSea?.Afloat?.Length ?? 0);
        foreach (var war in (world.Security?.Disputes ?? []).Where(w => w.WarSince != null &&
            w.PeaceOn == null && w.DomesticOpposition == null))
        {
            var parties = WarProduction.Participants(war).ToArray();
            foreach (var id in parties)
            {
                foreach (var other in parties.Where(other => war.Opposes(id, other))) _belligerents.Add((id, other));
                var raids = war.Chronicle?.LastSeaContact is { } last && month.DayNumber - last.DayNumber < 45;
                _risk[id] = Math.Max(_risk.GetValueOrDefault(id), WarEffort.Pressure(war) * (raids ? .035 : .009));
            }
        }
        _passages = new(month, restrictions, scenario.EventSeed, world.International, scenario, world);
        var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var regions = world.Regions.ToDictionary(r => r.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var authority = (world.Security?.Administration ?? []).ToDictionary(a => a.RegionId, a => a.AccountingAuthority);
        string Owner(string id) => authority.GetValueOrDefault(id, owners[id]);
        var income = scenario.Countries.SelectMany(c => c.Regions.Select(r =>
            (Country: Owner(r.Id), Value: regions[r.Id].NominalOutput / rates[c.CurrencyId])))
            .GroupBy(v => v.Country).ToDictionary(g => g.Key, g => g.Sum(v => v.Value));
        var sites = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && owners.ContainsKey(t.RegionId)
            && (t.MonthlyCapacity.Food > 0 || t.MonthlyCapacity.Energy > 0)).ToArray();
        var attacks = (world.Security?.Defense ?? []).Where(f => f.Approaches != null)
            .ToDictionary(f => f.CountryId, f => f.Approaches!);
        var priorPorts = (priorSea?.Ports ?? []).ToDictionary(p => p.TerminalId);
        foreach (var group in sites.GroupBy(t => Owner(t.RegionId)))
        {
            var total = group.Sum(Weight);
            // Fuel hubs need bulk handling capacity even in low-income exporters.
            var energy = scenario.EnergyOrigins.GetValueOrDefault(group.Key);
            var bulk = energy == null ? 0 : (energy.Extraction[0] + energy.Use[0]) * 17 / 120 +
                (energy.Extraction[1] + energy.Use[1]) * 11 / 240 + energy.Use[2] * 6 / 240;
            foreach (var t in group)
            {
                var cap = t.SmallLanding ? .025 : Math.Max(.25, (income.GetValueOrDefault(group.Key) * .045 + bulk) * Weight(t) / total);
                if (!t.Caspian && attacks.TryGetValue(group.Key, out var risk))
                    cap *= PortAvailability(risk, t.Id);
                var works = regions[t.RegionId].Transport?.PortImprovement ?? 0;
                var access = availability(t.Id);
                _ports.Add(t.Id, new(t, group.Key, cap * access * (1 + works / 100), yards.GetValueOrDefault(t.RegionId))
                {
                    FoodSpace = foodCapacity?.GetValueOrDefault(t.Id) ?? t.MonthlyCapacity.Food * access,
                    WarPremium = Insurance(attacks.GetValueOrDefault(group.Key)?.Ports?.FirstOrDefault(p => p.Terminal == t.Id)),
                    PriorCongestion = priorPorts.GetValueOrDefault(t.Id)?.CongestedMonths ?? 0
                });
            }
        }
        _byOwner = _ports.Values.Where(p => !p.Site.Caspian).GroupBy(p => p.Owner).ToDictionary(g => g.Key,
            g => g.OrderByDescending(p => p.Capacity).ThenBy(p => p.Site.Id, StringComparer.Ordinal).ToArray());
        _industryPorts = new(_byOwner);
        if (scenario.CivilTransport?.TransitPorts is { } transit)
            foreach (var (country, id) in transit)
                if (_ports.TryGetValue(id, out var port)) _industryPorts.TryAdd(country, [port]);

        if (priorSea is { Afloat: { } afloat } && priorSea.Month < month)
            foreach (var batch in afloat) Resume(batch);

        static double Weight(CivilTerminal t) => t.SmallLanding ? 0 : Math.Sqrt(1 + t.MonthlyCapacity.Food + t.MonthlyCapacity.Energy);
    }

    // A counterfactual starts with exactly the same handling and passage space
    // as the actual run. Its shipments never enter the published accounts.
    internal MaritimeTrade(MaritimeTrade source)
    {
        _month = source._month;
        _manifest = new(source._manifest, _month);
        _risk = source._risk;
        _belligerents = source._belligerents;
        _passages = new(source._passages);
        foreach (var (id, p) in source._ports)
            _ports.Add(id, new(p.Site, p.Owner, p.Capacity, null)
            {
                WarPremium = p.WarPremium,
                Used = p.Used,
                Reserved = p.Reserved,
                FoodSpace = p.FoodSpace,
                ReceivedFood = p.ReceivedFood,
                CurrentFood = p.CurrentFood
            });
        _byOwner = source._byOwner.ToDictionary(x => x.Key, x => x.Value.Select(p => _ports[p.Site.Id]).ToArray());
        _industryPorts = source._industryPorts.ToDictionary(x => x.Key, x => x.Value.Select(p => _ports[p.Site.Id]).ToArray());
    }

    internal bool HasPort(string id) => _byOwner.ContainsKey(id);

    // Construction needs an operating port under the project owner's control.
    // A busy quay is still a usable site, a shut or occupied one is not.
    internal bool OperatesPort(string country, string terminal) =>
        _ports.TryGetValue(terminal, out var port) && port.Owner == country &&
        !port.Site.Caspian && !port.Site.SmallLanding && port.Capacity > CapacityAllocator.QuantityTolerance;

    internal bool HasSpace(string terminal) => _ports.TryGetValue(terminal, out var port) &&
        port.Capacity - port.Used > CapacityAllocator.QuantityTolerance;

    internal bool Connects(string exporter, string importer) =>
        _byOwner.ContainsKey(exporter) && _byOwner.ContainsKey(importer);

    // Pick the least loaded quay after including the next consignment.
    // The fallback order stays stable, including in the counterfactual.
    private static IEnumerable<Port> Gateways(Port[] ports, double value)
    {
        var best = ports[0];
        var load = double.PositiveInfinity;
        foreach (var p in ports)
        {
            if (p.Capacity <= 0 || p.Site.SmallLanding || p.Area == SeaPassages.Basin.Arctic) continue;
            var ratio = (Math.Max(p.Used, p.Reserved) + value / 20) / p.Capacity;
            if (ratio < load) (best, load) = (p, ratio);
        }
        yield return best;
        foreach (var p in ports)
            if (p != best) yield return p;
    }

    internal double Fuel(string exporter, string importer, string traffic, double volume, double price, string seller, string buyer)
    {
        if (!Connects(exporter, importer) || volume <= 0 || price <= 0) return 0;
        var remaining = volume * price;
        foreach (var a in Gateways(_byOwner[exporter], remaining))
        {
            foreach (var b in Gateways(_byOwner[importer], remaining))
            {
                if (a.Used >= a.Capacity || b.Used >= b.Capacity) continue;
                remaining -= Ship(a, b, traffic, remaining, false, false, new(traffic, seller, buyer), price);
                if (remaining <= 1e-10) break;
            }
            if (remaining <= 1e-10) break;
        }
        return Math.Clamp(volume - remaining / price, 0, volume);
    }

    internal void HoldFuel(string origin, string destination, string traffic, double value, string seller, string buyer)
    {
        if (value > 1e-9 && Connects(origin, destination))
            Hold(_byOwner[origin][0], _byOwner[destination][0], traffic, value, new(traffic, seller, buyer));
    }

    internal double PriorFood(string terminal) => _ports.GetValueOrDefault(terminal)?.ReceivedFood ?? 0;
    internal double PendingFood(string terminal) => _ports.GetValueOrDefault(terminal)?.DeferredFood ?? 0;

    internal double Primary(string from, string to, string traffic, double quantity, double unitPrice, CargoOrder? order = null,
        FreightManifest.ReliefDelivery? relief = null)
    {
        if (!_ports.TryGetValue(from, out var a) || !_ports.TryGetValue(to, out var b) || quantity <= 0 || unitPrice <= 0)
            return quantity;
        var booked = Ship(a, b, traffic, quantity * unitPrice, false, true, traffic == "food" ? order : null, unitPrice, relief);
        return Math.Min(quantity, booked / unitPrice);
    }

    internal (double Delivered, double Surcharge) Industry(string exporter, string importer, double value, string? region = null,
        bool neighbors = false, double overland = 0)
    {
        if (_belligerents.Contains((exporter, importer))) return (0, 0);
        if (value <= 0 || exporter == importer || !_industryPorts.TryGetValue(exporter, out var origins) ||
            !_industryPorts.TryGetValue(importer, out var destinations) ||
            origins.Length == 1 && destinations.Contains(origins[0]) ||
            destinations.Length == 1 && origins.Contains(destinations[0])) return (value, 0);

        // A shared land border lets inland customers take deliveries directly.
        // Foreign gateways are for overseas trade, not a detour around a border.
        if (neighbors && (!_byOwner.ContainsKey(exporter) || !_byOwner.ContainsKey(importer))) return (value, 0);
        var nearby = neighbors || origins[0].Area == destinations[0].Area &&
            Math.Abs(origins[0].Site.Longitude - destinations[0].Site.Longitude) +
            Math.Abs(origins[0].Site.Latitude - destinations[0].Site.Latitude) < 12;
        // A booked overland leg replaces the sea portion only beyond the
        // normal non-maritime share. The same goods cannot use both modes.
        var remaining = Math.Min(value - overland, value * (nearby ? .20 : .80));
        var start = _shipments.Count;
        foreach (var a in Gateways(origins, remaining))
        {
            foreach (var b in Gateways(destinations, remaining))
            {
                if (remaining < 1e-9) break;
                var alternate = _shipments.Count > start;
                remaining -= Ship(a, b, "industry", remaining, alternate, false, new("industry", exporter, importer, region));
            }
            if (remaining < 1e-9) break;
        }
        var cost = 0d;
        for (var i = start; i < _shipments.Count; i++)
        {
            var leg = _shipments[i];
            cost += leg.FeesUsd + leg.InsuranceUsd + leg.ValueUsd * (.007 + .0005 * leg.Days);
        }
        if (remaining > 1e-9) Hold(origins[0], destinations[0], "industry", remaining, new("industry", exporter, importer));
        return (value - Math.Max(0, remaining), cost / value);
    }

    private double Ship(Port a, Port b, string traffic, double value, bool alternate, bool recordHeld = true,
        CargoOrder? order = null, double price = 1, FreightManifest.ReliefDelivery? relief = null)
    {
        if (_belligerents.Contains((a.Owner, b.Owner)))
        {
            if (recordHeld) Hold(a, b, traffic, value, order);
            return 0;
        }
        var insurance = Math.Max(_risk.GetValueOrDefault(a.Owner), _risk.GetValueOrDefault(b.Owner)) + Math.Max(a.WarPremium, b.WarPremium);
        var slots = Math.Max(0, Math.Min(value / 10, Math.Min(a.Capacity - a.Used, b.Capacity - Math.Max(b.Used, b.Reserved))));
        if (order is { Traffic: "food" }) slots = Math.Min(slots, a.FreeFood * price / 10);
        if (a == b) slots = Math.Min(slots, .5 * (a.Capacity - a.Used));
        var sent = 0d;
        SeaPassages.Voyage? trip = order == null ? null : new(Point(a), Point(b), traffic, price);
        foreach (var booking in _passages.Book(a.Area, b.Area, slots, trip, order?.Seller ?? a.Owner, order?.Buyer ?? b.Owner))
        {
            a.Used += booking.Slots;
            b.Reserved += booking.Slots;
            sent += booking.Slots * 10;
            var rerouted = alternate || booking.Rerouted;
            var days = booking.Days;
            double? arrived = null;
            if (order is { } cargo)
            {
                var landed = Dispatch(cargo, price, a, b, booking, rerouted, days, relief);
                if (landed < booking.Slots * 10) arrived = landed;
            }
            else b.Used += booking.Slots;
            _shipments.Add(new(traffic, a.Site.Id, b.Site.Id, booking.Slots * 10, booking.Slots,
                booking.Via, days, booking.Fees, rerouted, 0, booking.Insurance + booking.Slots * 10 * insurance)
            {
                BookedTonnes = booking.Tonnes,
                ArrivedUsd = arrived,
                Seller = order?.Seller != a.Owner ? order?.Seller : null,
                Buyer = order?.Buyer != b.Owner ? order?.Buyer : null
            });
        }
        if (recordHeld && value - sent > 1e-9) Hold(a, b, traffic, value - sent, order);
        return Math.Min(value, sent);
    }

    private void Hold(Port a, Port b, string traffic, double unsent, CargoOrder? order)
    {
        var via = SeaPassages.Corridor(a.Area, b.Area,
            order == null ? null : new(Point(a), Point(b), traffic));
        // Keep a request stranded by a passage closure off the construction
        // backlog of a port which still has free berths.
        if (a.Used >= a.Capacity - 1e-9) a.Waiting += unsent / 10;
        else if (Math.Max(b.Reserved, b.Used) >= b.Capacity - 1e-9) b.Waiting += unsent / 10;
        else if (traffic == "food" && a.FreeFood <= 1e-9) a.Waiting += unsent / 10;
        _shipments.Add(new(traffic, a.Site.Id, b.Site.Id, 0, 0, via, 0, 0, false, unsent)
        {
            Seller = order?.Seller != a.Owner ? order?.Seller : null,
            Buyer = order?.Buyer != b.Owner ? order?.Buyer : null
        });
    }

    internal MaritimeMonth Finish() => new(_month, _passages.Report(),
        [.. _ports.Values.Select(p => p.Report(DateTime.DaysInMonth(_month.Year, _month.Month)))], FreightManifest.Report(_shipments))
    { Afloat = _manifest.Close() };
}
