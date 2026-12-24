using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    // Keep at most 100 unique winners. The input ordinal resolves equal scores,
    // including multiple allies reporting precisely the same moving target.
    internal sealed class ContactSelection
    {
        private readonly record struct Report(AirContact Contact, string War, double Quality, int Order);
        private readonly SortedSet<(double Score, int Order)> ranking = [];
        private readonly Dictionary<int, Report> reports = [];
        private readonly Dictionary<(string, string, StrikeTarget, string), (double Score, int Order)> keys = [];
        private int sequence;
        private double threshold = double.NegativeInfinity;
        private ImmutableArray<AirContact> snapshot;

        internal void Offer(AirContact contact, DateOnly date, double multiplier = 1, string? war = null)
        {
            var quality = contact.Quality * multiplier;
            var score = AirCapabilities.Freshness(contact, date, quality);
            if (score <= threshold) return;
            var identity = Identity(contact);
            if (war != null) identity.War = war;
            if (keys.TryGetValue(identity, out var previous))
            {
                if (previous.Score >= score) return;
                ranking.Remove(previous);
                reports.Remove(previous.Order);
            }
            else if (ranking.Count == 100)
            {
                var worst = ranking.Min;
                var old = reports[worst.Order];
                var key = Identity(old.Contact);
                key.War = old.War;
                keys.Remove(key);
                reports.Remove(worst.Order);
                ranking.Remove(worst);
            }
            snapshot = default;
            var order = --sequence;
            reports.Add(order, new(contact, identity.War, quality, order));
            keys[identity] = (score, order);
            ranking.Add((score, order));
            if (ranking.Count == 100) threshold = ranking.Min.Score;
        }

        internal void Remove(AirContact contact)
        {
            if (!keys.Remove(Identity(contact), out var key)) return;
            ranking.Remove(key);
            threshold = double.NegativeInfinity;
            reports.Remove(key.Order);
            snapshot = default;
        }

        // All conflicts for a wing on this day have the same report age and
        // controllers. Preserve tie order across conflicts and discard a
        // confirmed target as soon as the mission has been assessed.
        internal ImmutableArray<AirContact> Snapshot()
        {
            if (!snapshot.IsDefault) return snapshot;
            var result = ImmutableArray.CreateBuilder<AirContact>(ranking.Count);
            result.Count = ranking.Count;
            int i = result.Count;
            foreach (var (_, index) in ranking)
            {
                var report = reports[index];
                var item = report.Contact;
                result[--i] = report.War == item.War && report.Quality == item.Quality ? item :
                    item with { War = report.War, Quality = report.Quality };
            }
            return snapshot = result.MoveToImmutable();
        }
    }
}
