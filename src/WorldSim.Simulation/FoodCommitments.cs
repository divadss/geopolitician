using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Reserve a share of the existing commercial route for an agreed minimum.
// Give every eligible regional link a proportional claim, then clear the
// unreserved capacity in the same round as all other commercial traffic.
internal static class FoodCommitments
{
    internal static double[] Allocate(ImmutableArray<CountryState> countries, int[] owners, CapacitatedLink[] routes,
        double[] offers, double[] needs, double[] imports, double[] exports)
    {
        Dictionary<(int Buyer, int Seller), double>? floors = null;
        Dictionary<string, int>? indexes = null;
        foreach (var (i, buyer) in countries.Index())
            foreach (var file in buyer.Society?.Office?.Agenda ?? [])
            {
                if (file is not { Topic: DiplomaticFlows.Food, Stage: "In force", Terms: { } terms }) continue;
                indexes ??= countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
                if (indexes.TryGetValue(file.Partner, out var seller) && seller != i)
                    (floors ??= [])[(i, seller)] = AgreementPerformance.Requested(terms, file.Offer);
            }

        if (floors == null) return CapacityAllocator.Allocate(routes, offers, needs, imports, exports);
        var total = new Dictionary<(int, int), double>();
        var candidates = new List<(int Index, double Limit, (int, int) Pair)>();
        foreach (var (i, link) in routes.Index())
        {
            if (link.Capacity <= 0 || offers[link.From] <= 0 || needs[link.To] <= 0) continue;
            var pair = (owners[link.To], owners[link.From]);
            if (pair.Item1 == pair.Item2 || !floors.ContainsKey(pair)) continue;
            var limit = Math.Min(link.Capacity, Math.Min(offers[link.From], needs[link.To]));
            candidates.Add((i, limit, pair));
            total[pair] = total.GetValueOrDefault(pair) + limit;
        }
        if (candidates.Count == 0) return CapacityAllocator.Allocate(routes, offers, needs, imports, exports);

        var priority = new CapacitatedLink[candidates.Count];
        for (var j = 0; j < priority.Length; j++)
        {
            var (i, limit, pair) = candidates[j];
            priority[j] = routes[i] with { Capacity = limit * Math.Min(1, floors[pair] / total[pair]) };
        }
        var first = CapacityAllocator.Allocate(priority, offers, needs, imports, exports);
        var rest = (CapacitatedLink[])routes.Clone();
        for (var j = 0; j < priority.Length; j++)
        {
            var i = candidates[j].Index;
            rest[i] = routes[i] with { Capacity = Math.Max(0, routes[i].Capacity - first[j]) };
        }
        var combined = CapacityAllocator.Allocate(rest, offers, needs, imports, exports);
        for (var j = 0; j < priority.Length; j++) combined[candidates[j].Index] += first[j];
        return combined;
    }
}
