using WorldSim.Core;

namespace WorldSim.Simulation;

// Reconstructed from saved itineraries at the start of each day. Reservations
// are forecasts. Actual passage consumes a separate hard daily allowance.
internal sealed partial class MarchBoard(MovementDay day, Scenario scenario, IReadOnlyList<RegionState>? observations)
{
    internal const int Horizon = 14;
    private readonly Dictionary<string, double[]> bookings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> used = new(), capacity = new();
    private readonly ScenarioIndex geography = ScenarioIndex.For(scenario);
    internal RegionalTransport? Transport(string region) => geography.Observation(observations, region)?.Transport;

    // Separate emergency share of the same channels. Barges carry troops
    // and their equipment as a unit, or resupply depots in the rear.
    internal long BookingRevision { get; private set; }
    internal long RiverRevision { get; private set; }
    private readonly Dictionary<Waterways.Reach, double> embarked = [];
    private readonly Dictionary<string, double> handled = [];
    private readonly Dictionary<string, long> modified = [];
    internal bool ChangedSince(string from, string to, long revision) =>
        modified.GetValueOrDefault(from) > revision || modified.GetValueOrDefault(to) > revision;
    private readonly Dictionary<Waterways.Reach, double> navigable = [];
    private readonly Dictionary<(string From, string To), double> room = [];

    internal double Barge(string from, string to, double requestedTonnes, bool reserve)
    {
        if (from == to || !Waterways.Crossings.TryGetValue((from, to), out var reaches)) return 0;
        var a = Transport(from);
        var b = Transport(to);
        if (a == null || b == null) return 0;
        var days = DateTime.DaysInMonth(day.Date.Year, day.Date.Month);
        // Before the first settlement use the local landing, without
        // assuming the higher capacity of a developed port.
        double Room(string id, string neighbour, RegionalTransport network)
        {
            // The opening fallback depends on the reach as well as the dock.
            if (!room.TryGetValue((id, neighbour), out var limit))
            {
                var capacity = network.Activity?.Waterway?.CapacityTonnes ?? .9 * .24 * reaches.Max(r => r.Tonnes);
                room[(id, neighbour)] = limit = capacity * day.RiverAccess(id) / (9 * days);
            }
            return Math.Max(0, limit - handled.GetValueOrDefault(id));
        }
        var left = Math.Min(requestedTonnes, Math.Min(Room(from, to, a), Room(to, from, b)));
        if (left <= 0) return 0;
        var total = 0d;
        foreach (var edge in reaches)
        {
            if (!navigable.TryGetValue(edge, out var cap))
            {
                var water = Math.Min(a.Activity?.Navigability ?? 1, b.Activity?.Navigability ?? 1);
                // The catalogue's ice-bound reaches lie in the northern hemisphere.
                water = Math.Min(water, Waterways.Season(edge.Regime, day.Date.Month, 60));
                navigable[edge] = cap = .10 * edge.Tonnes * water * (edge.Lock ? .72 : 1) / days;
            }
            var load = Math.Min(left, Math.Max(0, cap - embarked.GetValueOrDefault(edge)));
            if (reserve) embarked[edge] = embarked.GetValueOrDefault(edge) + load;
            total += load;
            left -= load;
        }
        if (reserve)
        {
            handled[from] = handled.GetValueOrDefault(from) + total;
            handled[to] = handled.GetValueOrDefault(to) + total;
        }
        if (reserve && total > 0) modified[from] = modified[to] = ++RiverRevision;
        return total;
    }

    private static double Weight(ArmyFormation group) => group.Mobility == GroundMobility.Mechanized ? 2.4 : .35;

    internal JourneyLeg PreferRiver(ArmyFormation group, string from, string to, JourneyLeg leg)
    {
        if (group.Branch != MilitaryBranch.Land || leg.Mode is not ("Foot" or "Road" or "Rail")) return leg;
        var load = group.Personnel * Weight(group);
        var available = Barge(from, to, load, false);
        if (available <= 0) return leg;
        var time = Math.Max(.5 + leg.Km / 220, load / available);
        return time < leg.Days * 1.15 ? new(leg.Km, time, "River") : leg;
    }

    internal double Embark(ArmyFormation group, string from, string to, double people) =>
        Barge(from, to, people * Weight(group), true) / Weight(group);

    internal double Capacity(string region)
    {
        if (day.Blocked(region)) return 0;
        if (capacity.TryGetValue(region, out var value)) return value;
        var surface = scenario.History?.Terrain.GetValueOrDefault(region)?.SurfaceCapacity ?? 1;
        return capacity[region] = FieldOperations.Throughput(Transport(region),
            surface, day.SupplyCapacity(region)) * .4;
    }

    // Marches are processed before transfers from a port or airfield. Without
    // a queue an inland column can repeatedly lose its slot to new departures.
    // Rebuild the oldest request for each bottleneck from saved progress.
    internal const int QueueDays = 3;
    private Dictionary<string, (DateOnly Since, double Load)>? waiting;

    internal void QueueTransfer(ArmyFormation group, OverseasLift lift)
    {
        if (lift.Returning || (lift.AdvancedOn ?? lift.OrderedOn) is not { } last ||
            day.Date.DayNumber - last.DayNumber < QueueDays) return;
        var regrouping = StrikeOperations.RestingOrSuppressed(group, day.Date);
        if (lift.Approach is { Length: > 0 } road)
        {
            if (!regrouping) Queue(road[0], (group.Personnel + lift.Cargo) * (1 - lift.RoadProgress));
            return;
        }
        var load = lift.RequiredLoad(group.Personnel);
        if (lift.Loaded < load || lift.Onward is not { Length: > 0 } onward) return;
        if (!regrouping && lift.Remaining > 0 && lift.Remaining <= onward.Length)
            Queue(onward[^lift.Remaining], load * (1 - lift.RoadProgress));
        if (lift.Freight is { Remaining: > 0 } freight && freight.Loaded >= lift.Cargo &&
            freight.Remaining <= onward.Length)
            Queue(onward[^freight.Remaining], lift.Cargo * (1 - freight.RoadProgress));

        void Queue(string region, double pending)
        {
            if (pending <= 0 || day.Contested.Contains(region) || day.Blocked(region)) return;
            waiting ??= new(StringComparer.Ordinal);
            if (!waiting.TryGetValue(region, out var first) ||
                last < first.Since || last == first.Since && pending > first.Load)
                waiting[region] = (last, pending);
        }
    }

    internal double Available(string region, DateOnly? since = null)
    {
        var limit = Capacity(region);
        // The same half-road ceiling as a new bridge dispatch leaves room
        // for regular marches even when several large transfers are queued.
        if (waiting != null && waiting.TryGetValue(region, out var first) &&
            (since == null || since > first.Since)) limit -= Math.Min(limit * .5, first.Load);
        return Math.Max(0, limit - Occupied(region));
    }

    internal double Passage(string region, double load, DateOnly? since = null)
    {
        var volume = Math.Max(0, Math.Min(load, Available(region, since)));
        if (volume > 0 && since != null && waiting != null &&
            waiting.TryGetValue(region, out var first) && since <= first.Since) waiting.Remove(region);
        used[region] = used.GetValueOrDefault(region) + volume;
        return volume;
    }

    internal double Occupied(string region) => used.GetValueOrDefault(region);
    internal double Congestion(string region, int offset) =>
        offset is >= 1 and <= Horizon && bookings.TryGetValue(region, out var slots)
            ? slots[offset] / Math.Max(1, Capacity(region)) : 0;

    // Road validation reads these slots repeatedly. They are the live
    // reservations for this board, including bookings made after the lookup.
    internal readonly struct Schedule(double[] slots, double capacity)
    {
        internal double Congestion(int offset) => slots[offset] / capacity;
    }

    internal Schedule Traffic(string region) => new(Slots(region), Math.Max(1, Capacity(region)));

    private double[] Slots(string region)
    {
        if (!bookings.TryGetValue(region, out var slots)) bookings[region] = slots = new double[Horizon + 1];
        return slots;
    }

    internal void Book(ArmyFormation group, FormationMovement movement, Action<string>? tomorrow = null)
    {
        if (group.Branch != MilitaryBranch.Land || movement.Route is not { Length: > 1 } route ||
            !FormationTravel.HasPassage(movement)) return;
        var index = Math.Max(0, movement.LegIndex);
        var times = movement.LegArrivalDays;
        for (int i = index + 1; i < route.Length; i++)
        {
            var dayIndex = Offset(route, times, index, i);
            if (dayIndex > Horizon) break;
            var slots = Slots(route[i]);
            BookingRevision++;
            slots[Math.Max(1, dayIndex)] += group.Personnel;
            if (dayIndex <= 1 && group.Personnel != 0) tomorrow?.Invoke(route[i]);
        }
    }
}
