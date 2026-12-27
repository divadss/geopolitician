using System.Buffers;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    // Signals are complete before the parallel scan. Keep references
    // in the shared list and only store indices in the per-wing buffers.
    internal sealed class Observations(string source, List<Signal> signals, Memory<Observations.Detection> buffer)
    {
        internal readonly record struct Sighting(AirContact Target, double Quality, bool FalseReport);
        internal readonly record struct Detection(double Quality, int FrontRegion, int Reference)
        {
            // The complement also represents a false report for signal zero.
            internal bool FalseReport => Reference < 0;
            internal int Index => FalseReport ? ~Reference : Reference;
        }
        private int count;
        internal ReadOnlySpan<Signal> Available => CollectionsMarshal.AsSpan(signals);
        internal ReadOnlySpan<Detection> Items => buffer.Span[..count];
        internal string Source => source;
        internal double Best { get; private set; }

        internal AirContact Target(Detection item) => signals[item.Index].Contact;
        internal Sighting Report(Detection item) => new(Target(item), item.Quality, item.FalseReport);

        internal void Add(int index, double quality, bool falseReport, int frontRegion)
        {
            Best = Math.Max(Best, quality);
            buffer.Span[count++] = new(quality, frontRegion, falseReport ? ~index : index);
        }
    }

    private sealed class Reconnaissance(int count) : IDisposable
    {
        private readonly Dictionary<string, Observations> reports = new(count);
        private readonly List<Observations.Detection[]> buffers = [];
        internal Observations this[string id] => reports[id];

        // A signal produces at most one report per observer. Renting hundreds
        // of equal-sized arrays can exhaust the shared pool on every day.
        // Pack whole wings into blocks, with disjoint slices for parallel scans.
        internal void Prepare(IGrouping<string?, string> side, List<Signal> signals)
        {
            var capacity = signals.Count;
            const int block = 131072;
            int remaining = side.Count();
            Memory<Observations.Detection> free = default;
            foreach (var id in side)
            {
                if (free.Length < capacity)
                {
                    int wings = Math.Min(remaining, Math.Max(1, block / capacity));
                    var buffer = ArrayPool<Observations.Detection>.Shared.Rent(wings * capacity);
                    buffers.Add(buffer);
                    free = buffer;
                }
                reports.Add(id, new(id, signals, free[..capacity]));
                free = free[capacity..];
                remaining--;
            }
        }

        public void Dispose()
        {
            foreach (var buffer in buffers)
                ArrayPool<Observations.Detection>.Shared.Return(buffer);
            buffers.Clear();
        }
    }

    // A coalition vote alone does not make every theatre local to every
    // air force. Count the local parties and actual contingents separately.
    private static void FrontReports(DisputeState war, BattleAreas areas, DateOnly date, string[] actors,
        Reconnaissance observed, Dictionary<string, Wing> wings, Dictionary<string, double[]> trust)
    {
        // Index a target once per war, before all the individual detection rolls.
        // Several battles in the same region share their audience.
        var watchers = new HashSet<string>[areas.Regions.Count + 1];
        foreach (var b in war.Battles)
        {
            if (b.ClosedOn != null || b.CeasefireUntil != null) continue;
            var here = watchers[areas.Regions[b.RegionId]] ??= [];
            here.Add(b.LocalParties?.SideA ?? war.SideA);
            here.Add(b.LocalParties?.SideB ?? war.SideB);
            if (WarEffort.PlanningReport(b, date) is not { } line) continue;
            foreach (var unit in line.Left.Report?.Units ?? [])
                if (unit.Present > 0) here.Add(unit.Country);
            foreach (var unit in line.Right.Report?.Units ?? [])
                if (unit.Present > 0) here.Add(unit.Country);
        }
        // Index listeners, not reports. Copying every sighting to each ally
        // creates millions of temporary records on a crowded front.
        var audiences = new List<(ContactSelection Selection, double[] Trust)>?[watchers.Length];
        var any = false;
        for (var region = 1; region < watchers.Length; region++)
        {
            foreach (var id in watchers[region])
            {
                if (!trust.TryGetValue(id, out var factors) || wings[id].Selection is not { Full: true } selection) continue;
                (audiences[region] ??= []).Add((selection, factors));
                any = true;
            }
        }
        if (!any) return;
        // Own reports win ties, then allies in their original order.
        foreach (var id in actors)
        {
            if (wings[id].Selection is not { Full: true } selection) continue;
            var batch = observed[id];
            foreach (ref readonly var item in batch.Items)
                if (item.FrontRegion != 0 && watchers[item.FrontRegion].Contains(id))
                    selection.Prioritize(batch.Report(item), id, 1);
        }
        for (var i = 0; i < actors.Length; i++)
        {
            var source = actors[i];
            var batch = observed[source];
            foreach (ref readonly var item in batch.Items)
            {
                if (audiences[item.FrontRegion] is not { } here) continue;
                var report = batch.Report(item);
                foreach (var (selection, factors) in here)
                    if (factors[i] > 0) selection.Prioritize(report, source, factors[i]);
            }
        }
    }

    // Keep at most 100 unique winners. The input order resolves equal scores,
    // including multiple allies reporting precisely the same moving target.
    internal sealed class ContactSelection(int capacity = 0)
    {
        internal const int Limit = 100;
        internal bool Full => ranking.Count == Limit;
        private readonly record struct Report(AirContact Contact, string War, double Quality, string Source, bool FalseReport);
        private sealed class Slot
        {
            internal double Score;
            internal Report Report;
        }

        private readonly record struct ReportKey(string War, string Enemy, StrikeTarget Target, string Key)
        {
            internal ReportKey(AirContact contact, string? war = null) :
                this(war ?? contact.War, contact.Enemy, contact.Target, ContactKey(contact))
            { }

            // Most sightings in a batch concern the same war. Only hash the
            // target and site or unit, but compare all four fields for equality.
            public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal) ^ (int)Target;
        }

        private readonly List<Slot> ranking = new(capacity);
        private readonly Stack<Slot> spare = new(capacity);
        private readonly Dictionary<ReportKey, Slot> keys = new(capacity);
        private double threshold = double.NegativeInfinity;
        private ImmutableArray<AirContact> snapshot;

        internal void Reset()
        {
            foreach (var slot in ranking)
            {
                slot.Report = default;
                spare.Push(slot);
            }
            ranking.Clear();
            keys.Clear();
            threshold = double.NegativeInfinity;
            snapshot = default;
        }

        internal void Offer(AirContact contact, DateOnly date, double multiplier = 1, string? war = null)
        {
            var quality = contact.Quality * multiplier;
            var score = AirCapabilities.Freshness(contact, date, quality);
            if (score <= threshold) return;
            Include(contact, war, quality, score, contact.Source, contact.FalseReport);
        }

        internal void Offer(Observations batch, double multiplier = 1)
        {
            // Equal scores retain the earlier report. Compare the discounted
            // values directly so rounding near the cutoff cannot change a tie.
            var best = batch.Best * multiplier;
            if (best <= threshold) return;
            foreach (ref readonly var item in batch.Items)
            {
                var quality = item.Quality * multiplier;
                if (quality > threshold)
                {
                    Include(batch.Target(item), null, quality, quality, batch.Source, item.FalseReport);
                    if (best <= threshold) break;
                }
            }
        }

        // A known distant installation is easier to locate than a mobile
        // force on our own line. Counterbalance this advantage in the
        // attention budget only. Accuracy, attribution and age stay intact.
        internal void Prioritize(Observations.Sighting item, string source, double multiplier)
        {
            var quality = item.Quality * multiplier;
            var score = quality + FixedSiteAdvantage;
            if (quality >= .16 && score > threshold)
                Include(item.Target, null, quality, score, source, item.FalseReport);
        }

        private void Include(AirContact contact, string? war, double quality, double score, string source, bool falseReport)
        {
            var identity = new ReportKey(contact, war);
            ref var known = ref CollectionsMarshal.GetValueRefOrAddDefault(keys, identity, out var existing);
            Slot slot;
            if (existing)
            {
                slot = known!;
                if (slot.Score >= score) return;
                ranking.Remove(slot);
            }
            else if (ranking.Count == Limit)
            {
                slot = ranking[^1];
                var key = new ReportKey(slot.Report.Contact, slot.Report.War);
                // Assign the new key before mutating the dictionary again.
                known = slot;
                keys.Remove(key);
                ranking.RemoveAt(Limit - 1);
            }
            else known = slot = spare.TryPop(out var free) ? free : new();
            slot.Report = new(contact, identity.War, quality, source, falseReport);
            slot.Score = score;
            // Insert after equal scores, including when a stronger report
            // replaces an earlier one for the same target.
            int low = 0, high = ranking.Count;
            var items = CollectionsMarshal.AsSpan(ranking);
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (items[middle].Score.CompareTo(score) >= 0) low = middle + 1;
                else high = middle;
            }
            ranking.Insert(low, slot);
            if (ranking.Count == Limit) threshold = ranking[^1].Score;
            snapshot = default;
        }

        internal void Remove(AirContact contact)
        {
            if (!keys.Remove(new ReportKey(contact), out var slot)) return;
            ranking.Remove(slot);
            slot.Report = default;
            spare.Push(slot);
            threshold = double.NegativeInfinity;
            snapshot = default;
        }

        // All conflicts for a wing on this day have the same report age and
        // controllers. Preserve tie order across conflicts and discard a
        // confirmed target as soon as the mission has been assessed.
        internal ImmutableArray<AirContact> Snapshot()
        {
            if (!snapshot.IsDefault) return snapshot;
            var result = ImmutableArray.CreateBuilder<AirContact>(ranking.Count);
            foreach (var slot in ranking)
            {
                var report = slot.Report;
                var item = report.Contact;
                result.Add(report.War == item.War && report.Quality == item.Quality &&
                    report.Source == item.Source && report.FalseReport == item.FalseReport ? item :
                    item with { War = report.War, Quality = report.Quality, Source = report.Source, FalseReport = report.FalseReport });
            }
            return snapshot = result.MoveToImmutable();
        }
    }
}
