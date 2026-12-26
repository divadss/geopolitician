using System.Buffers;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    // Every detection in this batch has today's timestamp. Share the target
    // until a report actually makes it into a wing's contact list.
    internal sealed class Observations(string source, Memory<Observations.Sighting> buffer)
    {
        internal readonly record struct Sighting(AirContact Target, double Quality, bool FalseReport);
        internal Observations(string source, int capacity) : this(source, new Sighting[capacity]) { }
        private int count;
        internal ReadOnlySpan<Sighting> Items => buffer.Span[..count];
        internal string Source => source;
        internal double Best { get; private set; }

        internal void Add(AirContact target, double quality, bool falseReport)
        {
            Best = Math.Max(Best, quality);
            buffer.Span[count++] = new(target, quality, falseReport);
        }
    }

    private sealed class Reconnaissance(int count) : IDisposable
    {
        private readonly Dictionary<string, Observations> reports = new(count);
        private readonly List<Observations.Sighting[]> buffers = [];
        internal Observations this[string id] => reports[id];

        // A signal produces at most one report per observer. Renting hundreds
        // of equal-sized arrays can exhaust the shared pool on every day.
        // Pack whole wings into blocks, with disjoint slices for parallel scans.
        internal void Prepare(IGrouping<string?, string> side, int capacity)
        {
            const int block = 131072;
            int remaining = side.Count();
            Memory<Observations.Sighting> free = default;
            foreach (var id in side)
            {
                if (free.Length < capacity)
                {
                    int wings = Math.Min(remaining, Math.Max(1, block / capacity));
                    var buffer = ArrayPool<Observations.Sighting>.Shared.Rent(wings * capacity);
                    buffers.Add(buffer);
                    free = buffer;
                }
                reports.Add(id, new(id, free[..capacity]));
                free = free[capacity..];
                remaining--;
            }
        }

        public void Dispose()
        {
            foreach (var buffer in buffers)
                ArrayPool<Observations.Sighting>.Shared.Return(buffer, clearArray: true);
            buffers.Clear();
        }
    }

    // Keep at most 100 unique winners. The input order resolves equal scores,
    // including multiple allies reporting precisely the same moving target.
    internal sealed class ContactSelection
    {
        private const int Limit = 100;
        private readonly record struct Report(AirContact Contact, string War, double Quality, string Source, bool FalseReport);
        private sealed class Slot
        {
            internal double Score;
            internal Report Report;
        }

        private readonly List<Slot> ranking = [];
        private readonly Dictionary<(string, string, StrikeTarget, string), Slot> keys = [];
        private double threshold = double.NegativeInfinity;
        private ImmutableArray<AirContact> snapshot;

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
            if (batch.Best * multiplier <= threshold) return;
            foreach (ref readonly var item in batch.Items)
            {
                var quality = item.Quality * multiplier;
                if (quality > threshold)
                    Include(item.Target, null, quality, quality, batch.Source, item.FalseReport);
            }
        }

        private void Include(AirContact contact, string? war, double quality, double score, string source, bool falseReport)
        {
            var identity = Identity(contact);
            if (war != null) identity.War = war;
            if (keys.TryGetValue(identity, out var slot))
            {
                if (slot.Score >= score) return;
                ranking.Remove(slot);
            }
            else
            {
                if (ranking.Count == Limit)
                {
                    slot = ranking[^1];
                    var key = Identity(slot.Report.Contact);
                    key.War = slot.Report.War;
                    keys.Remove(key);
                    ranking.RemoveAt(Limit - 1);
                }
                else slot = new();
                keys.Add(identity, slot);
            }
            slot.Report = new(contact, identity.War, quality, source, falseReport);
            slot.Score = score;
            // Insert after equal scores, including when a stronger report
            // replaces an earlier one for the same target.
            int low = 0, high = ranking.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (ranking[middle].Score.CompareTo(score) >= 0) low = middle + 1;
                else high = middle;
            }
            ranking.Insert(low, slot);
            if (ranking.Count == Limit) threshold = ranking[^1].Score;
            snapshot = default;
        }

        internal void Remove(AirContact contact)
        {
            if (!keys.Remove(Identity(contact), out var slot)) return;
            ranking.Remove(slot);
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
