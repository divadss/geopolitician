using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FictionalEquipmentContest
{
    public static IReadOnlyList<EquipmentComparison>? Compare(IReadOnlyList<BattleParticipation> a,
        IReadOnlyList<BattleParticipation> b, IReadOnlyDictionary<string, DefenseDefinition> forces,
        IReadOnlyList<NavalInventory> inventories, IReadOnlyList<GameEquipmentMatch> matches, DateOnly date)
    {
        var first = Strength(a);
        var second = Strength(b);
        if (first.Count == 0 || second.Count == 0) return null;

        var shared = first.Keys.Intersect(second.Keys).ToHashSet();
        var rows = shared.Order().Select(category => ComparePair(category, category)).ToList();
        foreach (var match in matches)
        {
            if (!shared.Contains(match.First) || !shared.Contains(match.Second)) continue;
            rows.Add(ComparePair(match.First, match.Second));
            rows.Add(ComparePair(match.Second, match.First));
        }
        return rows.Count == 0 ? null : rows;

        EquipmentComparison ComparePair(EquipmentCategory left, EquipmentCategory right)
        {
            var aStrength = first[left];
            var bStrength = second[right];
            return new(left, aStrength, bStrength, 4 * (aStrength - bStrength) / Math.Max(1, aStrength + bStrength),
                left == right ? null : right);
        }

        Dictionary<EquipmentCategory, double> Strength(IReadOnlyList<BattleParticipation> participants) =>
            participants.SelectMany(member => FictionalEquipment.At(forces.GetValueOrDefault(member.CountryId), inventories, date)
                    .Where(item => item.Count is not null), (member, item) => (member.AllocatedShare, Item: item))
                .GroupBy(entry => entry.Item.Category)
                .ToDictionary(group => group.Key, group => group.Sum(entry =>
                    entry.Item.Count.GetValueOrDefault() * (entry.Item.Level / 100d) * entry.AllocatedShare) /
                    group.Sum(entry => entry.AllocatedShare));
    }
}
