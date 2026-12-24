using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // One planning pass. A unit can only shrink or leave the reserve.
    // The opening roster index is the stable tie breaker for every port.
    internal sealed class EmbarkationRanks(FormationRoutes? routes)
    {
        private readonly List<ArmyFormation?> units = [];
        private readonly Dictionary<string, int> slots = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Site, bool Relief), Ranking> ranks = [];
        private readonly List<int> changes = [];
        private string[]? regions;

        internal void Add(ArmyFormation unit)
        {
            slots.Add(unit.Id, units.Count);
            units.Add(unit);
        }

        internal void Update(ArmyFormation unit, ArmyFormation? remainder)
        {
            int i = slots[unit.Id];
            units[i] = remainder;
            changes.Add(i);
        }

        private sealed class Ranking(double[] km, bool relief, List<ArmyFormation?> units)
        {
            private readonly List<int> order = [];
            private readonly double[] scores = new double[km.Length];
            internal int Revision;

            private int Compare(int a, int b)
            {
                if (relief)
                {
                    var first = MilitaryAccounting.Reservist(units[b]!).CompareTo(MilitaryAccounting.Reservist(units[a]!));
                    if (first != 0) return first;
                }
                var byScore = scores[b].CompareTo(scores[a]);
                return byScore != 0 ? byScore : a.CompareTo(b);
            }

            internal void Build()
            {
                for (int i = 0; i < units.Count; i++)
                    if (units[i] != null) order.Add(i);
                km.CopyTo(scores, 0);
                NumericBatch.Rank(units.Select(g => (double)(g?.Personnel ?? 0)).ToArray(), scores);
                order.Sort(Compare);
            }

            internal IEnumerable<ArmyFormation> Read(List<int> changes)
            {
                // Remove all outdated entries before comparing against the
                // live roster. Several columns can leave between two calls.
                if (Revision != changes.Count)
                {
                    var dirty = new HashSet<int>();
                    while (Revision < changes.Count) dirty.Add(changes[Revision++]);
                    order.RemoveAll(dirty.Contains);
                    foreach (var i in dirty)
                    {
                        if (units[i] is not { } current) continue;
                        scores[i] = current.Personnel / (1 + km[i] / 250);
                        var at = order.BinarySearch(i, Comparer<int>.Create(Compare));
                        order.Insert(~at, i);
                    }
                }
                foreach (var i in order) yield return units[i]!;
            }
        }

        internal IEnumerable<ArmyFormation> Ranked(string site, bool relief)
        {
            if (units.Count == 0) return [];
            if (!ranks.TryGetValue((site, relief), out var rank))
            {
                regions ??= units.Select(g => g!.RegionId).ToArray();
                var km = new double[units.Count];
                routes?.DistancesTo(site, regions, km);
                rank = new(km, relief, units) { Revision = changes.Count };
                rank.Build();
                ranks.Add((site, relief), rank);
            }
            return rank.Read(changes);
        }
    }
}
