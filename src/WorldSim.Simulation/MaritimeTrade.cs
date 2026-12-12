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
        public readonly SeaPassages.Basin Area = SeaPassages.Area(owner, terminal.Longitude, terminal.Latitude);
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

    private readonly Dictionary<string, Port> _ports = [];
    private readonly Dictionary<string, Port[]> _byOwner;
    private readonly List<SeaFreight> _shipments = [];
    private readonly SeaPassages _passages;
    private readonly DateOnly _month;

    internal MaritimeTrade(Scenario scenario, WorldState world, DateOnly month, IReadOnlyDictionary<string, Shipyard> yards,
        Func<string, double> availability, IReadOnlyDictionary<string, double>? restrictions = null)
    {
        _month = month;
        _passages = new(month, restrictions, scenario.EventSeed);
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
        foreach (var group in sites.GroupBy(t => Owner(t.RegionId)))
        {
            var total = group.Sum(Weight);
            foreach (var t in group)
            {
                var cap = Math.Max(.25, income.GetValueOrDefault(group.Key) * .045 * Weight(t) / total);
                _ports.Add(t.Id, new(t, group.Key, cap * availability(t.Id), yards.GetValueOrDefault(t.RegionId)));
            }
        }
        _byOwner = _ports.Values.GroupBy(p => p.Owner).ToDictionary(g => g.Key,
            g => g.OrderByDescending(p => p.Capacity).ThenBy(p => p.Site.Id, StringComparer.Ordinal).ToArray());

        static double Weight(CivilTerminal t) => Math.Sqrt(1 + t.MonthlyCapacity.Food + t.MonthlyCapacity.Energy);
    }

    internal double LiquefiedGas(string exporter, string importer, double volume, double price)
    {
        if (!_byOwner.TryGetValue(exporter, out var a) || !_byOwner.TryGetValue(importer, out var b)) return 0;
        return Math.Min(volume, Ship(a[0], b[0], "lng", volume * price, false) / price);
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
        if (value <= 0 || exporter == importer || !_byOwner.TryGetValue(exporter, out var origins) ||
            !_byOwner.TryGetValue(importer, out var destinations)) return (value, 0);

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
            cost += leg.FeesUsd + leg.ValueUsd * (.007 + .0005 * leg.Days);
        }
        if (remaining > 1e-9) Hold(origins[0], destinations[0], "industry", remaining);
        return (value - Math.Max(0, remaining), cost / value);
    }

    private double Ship(Port a, Port b, string traffic, double value, bool alternate, bool recordHeld = true)
    {
        var slots = Math.Max(0, Math.Min(value / 10, Math.Min(a.Capacity - a.Used, b.Capacity - b.Used)));
        var sent = 0d;
        foreach (var booking in _passages.Book(a.Area, b.Area, slots))
        {
            a.Used += booking.Slots;
            b.Used += booking.Slots;
            sent += booking.Slots * 10;
            _shipments.Add(new(traffic, a.Site.Id, b.Site.Id, booking.Slots * 10, booking.Slots,
                booking.Via, booking.Days, booking.Fees, alternate || booking.Rerouted, 0));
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
