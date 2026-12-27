using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationDeployments
{
    // Keep an intact column when a split would create a patrol or a return
    // party smaller than a squad. An already small unit can still hold ground.
    internal static int OccupationDetail(int personnel, int vacancies)
    {
        if (vacancies <= 0) return 0;
        var keep = Math.Max(CampaignModel.SquadSize, vacancies);
        return personnel - keep < CampaignModel.SquadSize ? personnel : keep;
    }

    // Two wars can have fronts in the same province. Assign each local
    // defender once, in proportion to unmet needs, before routing relief.
    private sealed class SharedSector(int node, int first)
    {
        internal readonly int Node = node;
        internal readonly List<int> Fronts = [first];
        internal int Capacity;
        internal double Weight;

        internal void Divide(int people, FormationFront[] fronts, int[] demand, Dictionary<string, FrontOrder> orders,
            int[] quota)
        {
            var total = Fronts.Sum(j => (long)demand[j]);
            var left = people;
            var ranking = new (long Remainder, int Priority, int Index)[Fronts.Count];
            for (var i = 0; i < Fronts.Count; i++)
            {
                var j = Fronts[i];
                var product = total > 0 ? (long)people * demand[j] : people;
                var weight = total > 0 ? total : Fronts.Count;
                quota[j] = (int)(product / weight);
                left -= quota[j];
                ranking[i] = (-(product % weight), -orders[fronts[j].BattleId].Priority, j);
            }
            if (left == 0) return;
            Array.Sort(ranking);
            for (var i = 0; i < left; i++) quota[ranking[i].Index]++;
        }
    }

    private static (int[] Demand, Dictionary<string, SharedSector>? Shared, bool NeedsMarch) AllocateLocalDefenders(
        string country, ReadOnlySpan<(int Index, ArmyFormation Item)> available, FormationFront[] fronts,
        Dictionary<string, FrontOrder> orders, MovementDay day, Func<FormationFront, int> remaining,
        Func<FormationFront, int>? regionalRoom, double limit, int sectorNode, List<DispatchOrder> moves)
    {
        var demandByFront = new int[fronts.Length];
        var firstAt = fronts.Length > 1 ? new Dictionary<string, int>(fronts.Length, StringComparer.Ordinal) : null;
        Dictionary<string, SharedSector>? shared = null;
        foreach (var (j, f) in fronts.Index())
        {
            var order = orders[f.BattleId];
            if (order.Phase == "Withdraw" || order.Phase == "Resupply" && f.Condition is { Committed: > 0 } && f.Urgency < .42 ||
                day.Blocked(f.RegionId))
            {
                demandByFront[j] = -1;
                continue;
            }
            demandByFront[j] = remaining(f);
            if (firstAt == null || firstAt.TryAdd(f.RegionId, j)) continue;
            shared ??= new(StringComparer.Ordinal);
            if (!shared.TryGetValue(f.RegionId, out var sector))
                shared[f.RegionId] = sector = new(sectorNode + shared.Count, firstAt[f.RegionId]);
            sector.Fronts.Add(j);
        }
        var quota = shared == null ? null : new int[fronts.Length];
        var assigned = shared == null ? null : new int[available.Length];
        if (shared != null)
            foreach (var (region, sector) in shared)
            {
                var people = 0;
                foreach (var pair in available)
                    if (pair.Item.Home == region) people = checked(people + pair.Item.Personnel);
                sector.Divide(people, fronts, demandByFront, orders, quota!);
            }
        var needsMarch = false;
        foreach (var (j, f) in fronts.Index())
        {
            var demand = demandByFront[j];
            if (demand < 0) continue;
            var sector = shared?.GetValueOrDefault(f.RegionId);
            for (var i = 0; i < available.Length; i++)
            {
                var pair = available[i];
                if (pair.Item.Home != f.RegionId) continue;
                // Local defenders already participate and use no marching capacity.
                var people = pair.Item.Personnel;
                if (sector != null)
                {
                    people = Math.Min(quota![j], people - assigned![i]);
                    if (people == 0) continue;
                    quota[j] -= people;
                    assigned[i] += people;
                }
                moves.Add(new(pair.Index, f, people, new(0, [pair.Item.Home])));
                demand = Math.Max(0, demand - people);
            }
            if (demand > 0)
            {
                var room = regionalRoom?.Invoke(f) ?? int.MaxValue;
                if (sector != null) sector.Capacity = Math.Max(sector.Capacity, room);
                demand = Math.Min(demand, room);
                if (demand == 0) day.BlockDispatch(country, f.BattleId, "Regional supply limit");
                else if (limit < 1) day.BlockDispatch(country, f.BattleId, "No funded supply slots");
            }
            demandByFront[j] = demand;
            needsMarch |= demand > 0;
        }
        return (demandByFront, shared, needsMarch);
    }
}
