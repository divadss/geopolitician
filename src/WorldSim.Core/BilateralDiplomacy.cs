namespace WorldSim.Core;

public readonly record struct BilateralScore(double FromFirst, double FromSecond)
{
    public BilateralScore Shift(double points) =>
        new(Math.Clamp(FromFirst + points, -100, 100), Math.Clamp(FromSecond + points, -100, 100));
}

public static class BilateralDiplomacy
{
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
