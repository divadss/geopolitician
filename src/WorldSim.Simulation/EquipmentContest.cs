using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EquipmentContest
{
    public static IReadOnlyList<EquipmentComparison>? Compare(IReadOnlyList<BattleParticipation> a,
        IReadOnlyList<BattleParticipation> b, IReadOnlyDictionary<string, DefenseDefinition> forces,
        SecurityDefinition rules, bool includesNavalEquipment, DateOnly date)
    {
        var first = Strength(a);
        var second = Strength(b);
        if (first.Count == 0 || second.Count == 0) return null;

        var rows = first.Keys.Intersect(second.Keys).Order().Select(category => ComparePair(category, category)).ToList();
        foreach (var match in rules.EquipmentMatches ?? [])
        {
            if (first.ContainsKey(match.First) && second.ContainsKey(match.Second))
                rows.Add(ComparePair(match.First, match.Second));
            if (first.ContainsKey(match.Second) && second.ContainsKey(match.First))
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
            participants.SelectMany(member => EquipmentRoster.At(rules, forces.GetValueOrDefault(member.CountryId), date)
                    .Where(item => item is { Count: > 0, Level: not null } &&
                        (includesNavalEquipment || !EquipmentRoster.UsesFleetRegister(item.Category))),
                (member, item) => (member.CountryId, member.AllocatedShare, Item: item))
                .GroupBy(entry => entry.Item.Category)
                .ToDictionary(group => group.Key, group => group.Sum(entry =>
                    entry.Item.Count.GetValueOrDefault() * (0.25 + 0.75 * entry.Item.Level.GetValueOrDefault() / 100d) * entry.AllocatedShare) /
                    group.DistinctBy(entry => entry.CountryId).Sum(entry => entry.AllocatedShare));
    }
}
