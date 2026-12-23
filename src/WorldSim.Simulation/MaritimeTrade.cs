using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// One ledger per monthly close. All traffic draws from the same passage quotas.
internal sealed class MaritimeTrade
{
    private sealed class Port(CivilTerminal terminal, string owner, double capacity, Shipyard? yard)
    {
        public readonly CivilTerminal Site = terminal;
        public readonly string Owner = owner;
        public readonly SeaPassages.Basin Area = terminal.Caspian ? SeaPassages.Basin.Caspian :
            SeaPassages.Area(owner, terminal.Longitude, terminal.Latitude);
        public readonly double Capacity = capacity;
        public double Used, Waiting;
        public PortReport Report(int days)
        {
            var wait = Capacity > 0 ? Math.Min(days, days * Waiting / Capacity + 2 * Math.Pow(Used / Capacity, 3))
                : Waiting > 0 ? days : 0;
            return new(Site.Id, Owner, Capacity, Used, Waiting, wait, Used * .035,
                (int)Math.Round(Capacity * 9 + Used * 14), yard);
        }
    }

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
        Func<string, double> availability, IReadOnlyDictionary<string, double>? restrictions = null)
    {
        _month = month;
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
        _passages = new(month, restrictions, scenario.EventSeed, world.International);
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
                _ports.Add(t.Id, new(t, group.Key, cap * availability(t.Id), yards.GetValueOrDefault(t.RegionId)));
            }
        }
        _byOwner = _ports.Values.Where(p => !p.Site.Caspian).GroupBy(p => p.Owner).ToDictionary(g => g.Key,
            g => g.OrderByDescending(p => p.Capacity).ThenBy(p => p.Site.Id, StringComparer.Ordinal).ToArray());
        _industryPorts = new(_byOwner);
        if (scenario.CivilTransport?.TransitPorts is { } transit)
            foreach (var (country, id) in transit)
                if (_ports.TryGetValue(id, out var port)) _industryPorts.TryAdd(country, [port]);

        static double Weight(CivilTerminal t) => t.SmallLanding ? 0 : Math.Sqrt(1 + t.MonthlyCapacity.Food + t.MonthlyCapacity.Energy);
    }

    // A counterfactual starts with exactly the same handling and passage space
    // as the actual run. Its shipments never enter the published accounts.
    internal MaritimeTrade(MaritimeTrade source)
    {
        _month = source._month;
        _risk = source._risk;
        _belligerents = source._belligerents;
        _passages = new(source._passages);
        foreach (var (id, p) in source._ports)
            _ports.Add(id, new(p.Site, p.Owner, p.Capacity, null) { Used = p.Used });
        _byOwner = source._byOwner.ToDictionary(x => x.Key, x => x.Value.Select(p => _ports[p.Site.Id]).ToArray());
        _industryPorts = source._industryPorts.ToDictionary(x => x.Key, x => x.Value.Select(p => _ports[p.Site.Id]).ToArray());
    }

    internal bool HasPort(string id) => _byOwner.ContainsKey(id);

    internal bool HasSpace(string terminal) => _ports.TryGetValue(terminal, out var port) &&
        port.Capacity - port.Used > CapacityAllocator.QuantityTolerance;

    internal bool Connects(string exporter, string importer) =>
        _byOwner.ContainsKey(exporter) && _byOwner.ContainsKey(importer);

    internal double Fuel(string exporter, string importer, string traffic, double volume, double price)
    {
        if (!Connects(exporter, importer) || volume <= 0 || price <= 0) return 0;
        var remaining = volume * price;
        foreach (var a in _byOwner[exporter])
        {
            foreach (var b in _byOwner[importer])
            {
                if (a.Used >= a.Capacity || b.Used >= b.Capacity) continue;
                remaining -= Ship(a, b, traffic, remaining, false, false);
                if (remaining <= 1e-10) break;
            }
            if (remaining <= 1e-10) break;
        }
        return Math.Clamp(volume - remaining / price, 0, volume);
    }

    internal double Primary(string from, string to, string traffic, double quantity, double unitPrice)
    {
        if (!_ports.TryGetValue(from, out var a) || !_ports.TryGetValue(to, out var b) || quantity <= 0 || unitPrice <= 0)
            return quantity;
        var booked = Ship(a, b, traffic, quantity * unitPrice, false);
        return Math.Min(quantity, booked / unitPrice);
    }

    internal (double Delivered, double Surcharge) Industry(string exporter, string importer, double value)
    {
        if (_belligerents.Contains((exporter, importer))) return (0, 0);
        if (value <= 0 || exporter == importer || !_industryPorts.TryGetValue(exporter, out var origins) ||
            !_industryPorts.TryGetValue(importer, out var destinations) ||
            origins.Length == 1 && destinations.Contains(origins[0]) ||
            destinations.Length == 1 && origins.Contains(destinations[0])) return (value, 0);

        // Only the estimated seaborne share participates. Inland orders keep their existing transport.
        var nearby = origins[0].Area == destinations[0].Area &&
            Math.Abs(origins[0].Site.Longitude - destinations[0].Site.Longitude) +
            Math.Abs(origins[0].Site.Latitude - destinations[0].Site.Latitude) < 12;
        var remaining = value * (nearby ? .20 : .80);
        var start = _shipments.Count;
        foreach (var a in origins)
        {
            foreach (var b in destinations)
            {
                if (remaining < 1e-9) break;
                var alternate = a != origins[0] || b != destinations[0];
                remaining -= Ship(a, b, "industry", remaining, alternate, false);
            }
            if (remaining < 1e-9) break;
        }
        var cost = 0d;
        for (var i = start; i < _shipments.Count; i++)
        {
            var leg = _shipments[i];
            cost += leg.FeesUsd + leg.InsuranceUsd + leg.ValueUsd * (.007 + .0005 * leg.Days);
        }
        if (remaining > 1e-9) Hold(origins[0], destinations[0], "industry", remaining);
        return (value - Math.Max(0, remaining), cost / value);
    }

    private double Ship(Port a, Port b, string traffic, double value, bool alternate, bool recordHeld = true)
    {
        if (_belligerents.Contains((a.Owner, b.Owner)))
        {
            if (recordHeld) Hold(a, b, traffic, value);
            return 0;
        }
        var insurance = Math.Max(_risk.GetValueOrDefault(a.Owner), _risk.GetValueOrDefault(b.Owner));
        var slots = Math.Max(0, Math.Min(value / 10, Math.Min(a.Capacity - a.Used, b.Capacity - b.Used)));
        var sent = 0d;
        foreach (var booking in _passages.Book(a.Area, b.Area, slots))
        {
            a.Used += booking.Slots;
            b.Used += booking.Slots;
            sent += booking.Slots * 10;
            _shipments.Add(new(traffic, a.Site.Id, b.Site.Id, booking.Slots * 10, booking.Slots,
                booking.Via, booking.Days, booking.Fees, alternate || booking.Rerouted, 0, booking.Insurance + booking.Slots * 10 * insurance));
        }
        if (recordHeld && value - sent > 1e-9) Hold(a, b, traffic, value - sent);
        return Math.Min(value, sent);
    }

    private void Hold(Port a, Port b, string traffic, double unsent)
    {
        a.Waiting += unsent / 10;
        _shipments.Add(new(traffic, a.Site.Id, b.Site.Id, 0, 0, [], 0, 0, false, unsent));
    }

    internal MaritimeMonth Finish() => new(_month, _passages.Report(),
        [.. _ports.Values.Select(p => p.Report(DateTime.DaysInMonth(_month.Year, _month.Month)))], [.. _shipments]);
}
