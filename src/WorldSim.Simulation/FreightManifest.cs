using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Only carry the part of a booking which did not clear by the end of the month.
// Rows do not refer to an array index or to the current owner of a transit port.
internal sealed class FreightManifest(DateOnly month)
{
    internal readonly record struct Balance(double Opening, double Closing)
    {
        internal double Landed(double dispatched) => Math.Max(0, dispatched + Opening - Closing);
    }

    // A previous month's array may have come from JSON. Compare its
    // contents and avoid creating a joined string for every booking.
    private readonly record struct Path(ImmutableArray<string> Via)
    {
        public bool Equals(Path other) => Via.AsSpan().SequenceEqual(other.Via.AsSpan());
        public override int GetHashCode()
        {
            var hash = new HashCode();
            foreach (var segment in Via) hash.Add(segment);
            return hash.ToHashCode();
        }
    }

    private readonly record struct Key(CargoOrder Order, DateOnly Loaded, string From, string To,
        Path Path, int Passed, bool Rerouted, bool AtBerth, CargoTurn? Turn);
    private readonly record struct Lane(string Traffic, string From, string To, string? Seller, string? Buyer,
        Path Path, bool Rerouted, bool Held, int? RebookedFrom);

    private readonly Dictionary<Key, CargoBatch> _batches = [];
    private readonly Dictionary<(string Traffic, string Buyer), Balance> _balances = [];
    internal const int IndustrialWindow = 21;
    internal int Days { get; } = DateTime.DaysInMonth(month.Year, month.Month);

    // A counterfactual inherits arrivals but publishes no batches.
    internal FreightManifest(FreightManifest source, DateOnly at) : this(at)
    {
        foreach (var (key, balance) in source._balances) _balances.Add(key, balance);
    }

    internal Balance For(string traffic, string buyer) => _balances.GetValueOrDefault((traffic, buyer));

    private void Account(CargoOrder order, double opening, double closing)
    {
        var key = (order.Relief ? "relief" : order.Traffic, order.Region ?? order.Buyer);
        var previous = _balances.GetValueOrDefault(key);
        _balances[key] = new(previous.Opening + opening, previous.Closing + closing);
    }

    internal void Open(CargoBatch batch) => Account(batch.Order, batch.Quantity, 0);

    // Regular calls are spread over a loading window. Staples have priority,
    // manufactures leave throughout the first three weeks. LNG is loaded at
    // settlement for the next regasification cycle. Work in continuous days so
    // February, leap years and partial cargoes require no per-vessel ticks.
    internal (double Share, double Elapsed) Outstanding(string traffic, double duration, double queue)
    {
        if (traffic == "lng") return (1, 0);
        var window = traffic switch { "food" => 7, "industry" => IndustrialWindow, _ => 14 };
        var first = Math.Max(0, Days - queue);
        var last = Math.Max(0, first - window);
        if (duration <= last) return (0, 0);
        var share = Math.Min(1, (duration - last) / window);
        return (share, last + share * window * .5);
    }

    // A grant occupies one booking even when its beneficiaries live in
    // different regions. Only split the undelivered balance, so that each
    // recipient keeps its entitlement across queues and saved games.
    internal sealed class ReliefDelivery(string region, IReadOnlyList<(string Region, double Share)>? recipients = null)
    {
        internal string Region => region;
        internal double Pending { get; private set; }

        internal void Stow(FreightManifest manifest, CargoBatch part)
        {
            Pending += part.Quantity;
            if (recipients is not { Count: > 0 })
            {
                manifest.Keep(part);
                return;
            }
            foreach (var (id, share) in recipients)
                manifest.Keep(part with
                {
                    Order = part.Order with { Region = id },
                    Quantity = part.Quantity * share,
                    ValueUsd = part.ValueUsd * share
                });
        }
    }

    internal void Keep(CargoBatch part, ReliefDelivery? relief = null)
    {
        if (part.Quantity <= 0) return;
        if (relief != null)
        {
            relief.Stow(this, part);
            return;
        }
        Account(part.Order, 0, part.Quantity);
        var key = new Key(part.Order, part.Loaded, part.From, part.To, new(part.Via),
            part.Passed, part.Rerouted, part.Sailed >= part.Days, part.Turn);
        if (_batches.TryGetValue(key, out var other))
        {
            var quantity = part.Quantity + other.Quantity;
            double Mean(double a, double b) => a + (b - a) * (other.Quantity / quantity);
            part = part with
            {
                Quantity = quantity,
                ValueUsd = part.ValueUsd + other.ValueUsd,
                Days = Mean(part.Days, other.Days),
                Sailed = Mean(part.Sailed, other.Sailed),
                WaitDays = Mean(part.WaitDays, other.WaitDays)
            };
        }
        _batches[key] = part;
    }

    internal ImmutableArray<CargoBatch> Close() => [.. _batches.Values];

    // Once costs and regional deliveries are settled, the port ledger needs
    // one row per commercial lane. Keep an unfilled request distinct from
    // cargo which actually left. Existing deliveries never add new slots.
    internal static ImmutableArray<SeaFreight> Report(List<SeaFreight> orders)
    {
        if (orders.Count < 2) return [.. orders];
        var index = new Dictionary<Lane, int>(orders.Count / 2);
        var rows = ImmutableArray.CreateBuilder<SeaFreight>(orders.Count);
        foreach (var s in orders)
        {
            var key = new Lane(s.Traffic, s.From, s.To, s.Seller, s.Buyer, new(s.Via), s.Rerouted, s.HeldUsd > 0, s.RebookedFrom);
            if (!index.TryGetValue(key, out var i))
            {
                index.Add(key, rows.Count);
                rows.Add(s);
                continue;
            }
            var old = rows[i];
            var sent = old.ValueUsd + s.ValueUsd;
            var arrived = (old.ArrivedUsd ?? old.ValueUsd) + (s.ArrivedUsd ?? s.ValueUsd);
            var weight = sent > 0 ? s.ValueUsd / sent : arrived > 0 ? (s.ArrivedUsd ?? 0) / arrived : 0;
            rows[i] = old with
            {
                ValueUsd = sent,
                ArrivedUsd = old.ArrivedUsd == null && s.ArrivedUsd == null ? null : arrived,
                Days = old.Days + weight * (s.Days - old.Days),
                Slots = old.Slots + s.Slots,
                FeesUsd = old.FeesUsd + s.FeesUsd,
                InsuranceUsd = old.InsuranceUsd + s.InsuranceUsd,
                HeldUsd = old.HeldUsd + s.HeldUsd,
                DivertedUsd = old.DivertedUsd + s.DivertedUsd
            };
        }
        return rows.DrainToImmutable();
    }
}
