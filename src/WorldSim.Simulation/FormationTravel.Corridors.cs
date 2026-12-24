using System.Collections.Immutable;

using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationTravel
{
    // One bounded, disposable proof per force. A proof only covers ordinary
    // land legs through friendly stations. Dynamic access, sea, staging and
    // expired agreements always fall through to the complete check.
    private readonly Dictionary<string, CorridorIndex> indexes = [];
    internal CorridorIndex Begin(string country, MovementDay day, HashSet<string> stations)
    {
        CorridorIndex index;
        lock (indexes)
        {
            if (!indexes.Remove(country, out var saved)) saved = new();
            index = saved;
        }
        index.Refresh(day, stations);
        return index;
    }

    internal void Finish(string country, CorridorIndex? index)
    {
        if (index == null) return;
        lock (indexes) indexes[country] = index;
    }

    internal sealed class CorridorIndex
    {
        private readonly record struct Key(ImmutableArray<string> Path, GroundMobility? Mobility);
        private readonly Dictionary<Key, int> first = [];
        private readonly Dictionary<string, List<(Key Key, bool Transit)>> dependents = [];
        private int entries, passes, hits;
        private readonly HashSet<(string From, string To, GroundMobility? Mobility)> land = [];

        internal void Refresh(MovementDay day, HashSet<string> stations)
        {
            if (++passes >= 21 || entries >= 8192 || passes >= 5 && hits == 0)
            {
                first.Clear();
                land.Clear();
                dependents.Clear();
                entries = passes = hits = 0;
                return;
            }
            var timer = SettlementTimer.Detailed();
            foreach (var (region, paths) in dependents)
            {
                bool closed = day.Blocked(region);
                if (!closed && stations.Contains(region)) continue;
                foreach (var (key, transit) in paths)
                    if ((closed || transit) && first.Remove(key)) SettlementTimer.Lookup("corridor.invalid");
            }
            timer.Next("route.dependencies");
        }

        internal bool Covers(FormationRoutes routes, ArmyFormation unit, ImmutableArray<string> path,
            int index, HashSet<string> stations, MovementDay day)
        {
            var key = new Key(path, unit.Mobility);
            if (first.TryGetValue(key, out var start) && start <= index)
            {
                hits++;
                SettlementTimer.Lookup("corridor.hit");
                return true;
            }
            if (entries + path.Length - index > 8192) return false;
            for (int i = index + 1; i < path.Length; i++)
            {
                var to = path[i];
                if (day.Blocked(to) || i < path.Length - 1 && !stations.Contains(to)) return false;
                var edge = (path[i - 1], to, unit.Mobility);
                if (land.Contains(edge)) continue;
                if (routes.DatedAccess(path[i - 1], to) ||
                    routes.Leg(unit, path[i - 1], to, day.Date) is not { Mode: "Road" or "Rail" or "Foot" }) return false;
                if (land.Count < 4096) land.Add(edge);
            }
            first[key] = index;
            for (int i = index + 1; i < path.Length; i++)
            {
                if (!dependents.TryGetValue(path[i], out var list)) dependents[path[i]] = list = [];
                list.Add((key, i < path.Length - 1));
                entries++;
            }
            SettlementTimer.Lookup("corridor.build");
            return true;
        }
    }
}
