using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WorldSim.Core;

public readonly record struct BilateralScore(double FromFirst, double FromSecond)
{
    public BilateralScore Shift(double points) =>
        new(Math.Clamp(FromFirst + points, -100, 100), Math.Clamp(FromSecond + points, -100, 100));
}

public static class BilateralDiplomacy
{
    // The opening survey is immutable. New scenario data or a reordered row
    // gets its own index. Today's treaties, opinions and disputes remain live.
    private static readonly ConditionalWeakTable<BilateralRelationship[], Dictionary<string, BilateralRelationship>> Surveys = new();

    internal static BilateralRelationship? Opening(SecurityDefinition? rules, string from, string to)
    {
        if (rules?.OpeningRelationships?.TryGetValue(from, out var rows) != true || rows.IsDefaultOrEmpty) return null;
        if (rows.Length < 16)
        {
            foreach (var row in rows)
                if (row.PartnerId == to) return row;
            return null;
        }
        // Use the immutable array's identity without copying or mutating it.
        var index = Surveys.GetValue(ImmutableCollectionsMarshal.AsArray(rows)!, static entries =>
        {
            var first = new Dictionary<string, BilateralRelationship>(entries.Length, StringComparer.Ordinal);
            foreach (var entry in entries) first.TryAdd(entry.PartnerId, entry);
            return first;
        });
        return index.GetValueOrDefault(to);
    }

    // Both views of a relationship share an entry in ordinal country ID order.
    public static string Key(string first, string second) =>
        string.CompareOrdinal(first, second) < 0 ? first + "+" + second : second + "+" + first;

    public static Dictionary<string, DisputeState> IndexDisputes(IEnumerable<DisputeState> disputes,
        IReadOnlySet<string> modeled) =>
        disputes.Where(dispute => dispute.SideA != dispute.SideB && dispute.DomesticOpposition is null)
            .OrderByDescending(dispute => dispute.WarSince is not null && dispute.PeaceOn is null)
            .ThenBy(dispute => modeled.Contains(dispute.Id))
            .ThenBy(dispute => dispute.Id, StringComparer.Ordinal)
            .DistinctBy(dispute => Key(dispute.SideA, dispute.SideB), StringComparer.Ordinal)
            .ToDictionary(dispute => Key(dispute.SideA, dispute.SideB), StringComparer.Ordinal);

    public static BilateralScore Score(string first, string second, BilateralRelationship? opening,
        DisputeState? dispute, IReadOnlyDictionary<string, BilateralScore>? settled, string? pairKey = null)
    {
        if (dispute is not null)
            return dispute.SideA == first ? new(dispute.AttitudeA, dispute.AttitudeB) : new(dispute.AttitudeB, dispute.AttitudeA);
        if (settled?.TryGetValue(pairKey ?? Key(first, second), out var current) == true)
            return string.CompareOrdinal(first, second) < 0 ? current : new(current.FromSecond, current.FromFirst);
        return opening is null ? default : new(opening.TowardPartner, opening.FromPartner);
    }
}
