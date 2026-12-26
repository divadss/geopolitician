using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class MarchBoard
{
    // Keep only opening reservations. New orders in the serial pass must not
    // mutate the template for tomorrow. The key includes the current leg, not
    // merely the order id (an order can split, reroute or take losses).
    internal sealed class Forecast
    {
        private readonly record struct Load(ImmutableArray<string> Route, ImmutableArray<int>? Times, int Index);
        private Dictionary<Load, long> prior = [], next = [];
        private readonly Dictionary<string, double[]> slots = [];

        internal void Restore(SecurityState state, MarchBoard board)
        {
            lock (slots)
            {
                next.Clear();
                foreach (var force in state.Defense)
                    foreach (var g in force.Composition?.Formations ?? [])
                        if (g.Branch == MilitaryBranch.Land && g.Movement is { Route: { Length: > 1 } route } m &&
                            FormationTravel.HasPassage(m))
                        {
                            var key = new Load(route, m.LegArrivalDays, Math.Max(0, m.LegIndex));
                            next[key] = next.GetValueOrDefault(key) + g.Personnel;
                        }
                        else if (g.Mission?.Lift is { } lift) board.QueueTransfer(g, lift);
                foreach (var (key, old) in prior)
                    if (!next.ContainsKey(key)) Change(key, -old);
                foreach (var (key, current) in next)
                {
                    long delta = current - prior.GetValueOrDefault(key);
                    if (delta != 0) Change(key, delta);
                    else SettlementTimer.Lookup("forecast.hit");
                }
                (prior, next) = (next, prior);
                next.Clear();
                foreach (var (region, row) in slots)
                    board.bookings.Add(region, (double[])row.Clone());
            }
        }

        private void Change(Load load, long delta)
        {
            SettlementTimer.Lookup("forecast.change");
            for (int i = load.Index + 1; i < load.Route.Length; i++)
            {
                int offset = Offset(load.Route, load.Times, load.Index, i);
                if (offset > Horizon) break;
                string region = load.Route[i];
                if (!slots.TryGetValue(region, out var row)) slots[region] = row = new double[Horizon + 1];
                row[Math.Max(1, offset)] += delta;
                if (delta < 0 && !row.AsSpan().ContainsAnyExcept(0d)) slots.Remove(region);
            }
        }
    }

    private static int Offset(ImmutableArray<string> route, ImmutableArray<int>? times, int index, int i) =>
        times is { } t && t.Length == route.Length ? t[i] - t[index] : i - index;
}
