using WorldSim.Core;

namespace WorldSim.Simulation;

// Reconstructed from saved itineraries at the start of each day. Reservations
// are forecasts. Actual passage consumes a separate hard daily allowance.
internal sealed class MarchBoard(MovementDay day, Scenario scenario, IReadOnlyList<RegionState>? observations)
{
    internal const int Horizon = 14;
    private readonly Dictionary<(string Region, int Day), double> bookings = new();
    private readonly Dictionary<string, double> used = new(), capacity = new();
    private ILookup<string, RegionState>? byRegion;

    internal double Capacity(string region)
    {
        if (day.Blocked(region)) return 0;
        if (capacity.TryGetValue(region, out var value)) return value;
        byRegion ??= (observations ?? []).ToLookup(r => r.Id);
        var surface = scenario.History?.Terrain.GetValueOrDefault(region)?.SurfaceCapacity ?? 1;
        return capacity[region] = FieldOperations.Throughput(byRegion[region].FirstOrDefault()?.Transport,
            surface, day.SupplyCapacity(region)) * .4;
    }

    internal double Passage(string region, double load)
    {
        var volume = Math.Max(0, Math.Min(load, Capacity(region) - used.GetValueOrDefault(region)));
        used[region] = used.GetValueOrDefault(region) + volume;
        return volume;
    }

    internal double Occupied(string region) => used.GetValueOrDefault(region);
    internal double Congestion(string region, int offset) =>
        bookings.GetValueOrDefault((region, offset)) / Math.Max(1, Capacity(region));

    internal void Book(ArmyFormation group, FormationMovement movement)
    {
        if (group.Branch != MilitaryBranch.Land || movement.Route is not { Length: > 1 } route) return;
        var index = Math.Max(0, movement.LegIndex);
        var times = movement.LegArrivalDays;
        for (int i = index + 1; i < route.Length; i++)
        {
            var dayIndex = times is { } t && t.Length == route.Length ? t[i] - t[index] : i - index;
            if (dayIndex > Horizon) break;
            var key = (route[i], Math.Max(1, dayIndex));
            bookings[key] = bookings.GetValueOrDefault(key) + group.Personnel;
        }
    }
}
