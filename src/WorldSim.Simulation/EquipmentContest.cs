using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EquipmentContest
{
    private sealed record Contribution(string CountryId, double Share, EquipmentInventoryEntry Entry);

    public static IReadOnlyList<EquipmentComparison>? Compare(IReadOnlyList<BattleParticipation> a,
        IReadOnlyList<BattleParticipation> b, SecurityDefinition rules, IReadOnlyDictionary<string, DefenseState> forces,
        bool includesNavalEquipment, DateOnly date, IReadOnlyDictionary<string, EquipmentInventoryEntry[]>? inventory = null, MovementDay? day = null)
    {
        var naval = new Dictionary<string, NavalCapabilities>();
        var first = Inventory(a);
        var second = Inventory(b);
        var rows = new List<EquipmentComparison>();
        foreach (var category in first.Select(group => group.Key).Intersect(second.Select(group => group.Key)).Order())
        {
            if (first[category].All(HasTypes) && second[category].All(HasTypes))
            {
                var typesA = ByType(first[category]);
                var typesB = ByType(second[category]);
                foreach (var type in typesA.Keys.Union(typesB.Keys).Order())
                {
                    if (AircraftMix.SupportOnly(type)) continue;
                    var left = typesA.GetValueOrDefault(type);
                    var right = typesB.GetValueOrDefault(type);
                    var limit = type is EquipmentType.TransportAircraft or EquipmentType.ReconnaissanceAircraft
                        or EquipmentType.PatrolAndSupportShips ? 1 : 4;
                    rows.Add(new(category, left.Strength, right.Strength, Balance(left.Strength, right.Strength, limit),
                        Type: type, UnitsA: left.Units, UnitsB: right.Units));
                }
            }
            else if (RatedStrength(first[category]) is { } left && RatedStrength(second[category]) is { } right)
                rows.Add(new(category, left, right, Balance(left, right, 4)));
        }

        foreach (var match in rules.EquipmentMatches ?? [])
        {
            CompareQuantities(match.First, match.Second);
            CompareQuantities(match.Second, match.First);
        }
        return rows.Count == 0 ? null : rows;

        ILookup<EquipmentCategory, Contribution> Inventory(IReadOnlyList<BattleParticipation> participants) =>
            participants.SelectMany(member => (inventory?.GetValueOrDefault(member.CountryId) ?? EquipmentRoster.DetailedAt(rules, member.CountryId, date, forces.GetValueOrDefault(member.CountryId))
                    .Concat(EquipmentRoster.PurchasesAt(forces.GetValueOrDefault(member.CountryId), date)))
                    .Where(item => item.Count is not null &&
                        (includesNavalEquipment || !EquipmentRoster.UsesFleetRegister(item.Category))),
                (member, entry) => new Contribution(member.CountryId, member.AllocatedShare, Deployed(member.CountryId, entry)))
                .ToLookup(item => item.Entry.Category);

        EquipmentInventoryEntry Deployed(string id, EquipmentInventoryEntry entry)
        {
            if (entry.Category != EquipmentCategory.Submarines || entry.Groups == null ||
                rules.EquipmentEstimates == null || !forces.TryGetValue(id, out var force)) return entry;
            if (!naval.TryGetValue(id, out var fleet))
                naval[id] = fleet = day?.Fleet(force) ?? NavalCapabilities.Read(rules, force, date);
            var reserve = fleet.Strategic;
            // Keep the strategic reserve out of both type comparisons and cross-category matches.
            var groups = entry.Groups.Select(g =>
            {
                var active = g.ReadyCount ?? g.Count;
                var held = Math.Min(active, reserve);
                reserve -= held;
                return g with { ReadyCount = active - held };
            }).ToArray();
            naval[id] = fleet with { Strategic = reserve };
            return entry with { Groups = groups };
        }

        void CompareQuantities(EquipmentCategory category, EquipmentCategory opposing)
        {
            var left = first[category].Sum(item => ReadyUnits(item.Entry) * item.Share);
            var right = second[opposing].Sum(item => ReadyUnits(item.Entry) * item.Share);
            if (left > 0 && right > 0)
                rows.Add(new(category, left, right, Balance(left, right, 4), opposing));
        }
    }

    private static bool HasTypes(Contribution item) => item.Entry is { Count: 0 } or { Groups: not null }
        or { Type: not null, Level: not null };

    private static Dictionary<EquipmentType, (double Units, double Strength)> ByType(IEnumerable<Contribution> contributions) =>
        contributions.Where(item => item.Entry.Count > 0)
            .SelectMany(item => Groups(item.Entry), (item, group) =>
                (group.Type, Units: (group.ReadyCount ?? group.Count) * item.Share, group.TechPower))
            .Where(item => item.Units > 0)
            .GroupBy(item => AircraftMix.Transport(item.Type) ? EquipmentType.TransportAircraft : item.Type)
            .ToDictionary(group => group.Key, group => (group.Sum(item => item.Units),
                group.Sum(item => item.Units * Grade(item.TechPower))));

    private static IReadOnlyList<EquipmentTechGroup> Groups(EquipmentInventoryEntry entry) =>
        entry.Groups ?? [new(entry.Type!.Value, entry.Count!.Value, entry.Level!.Value)];

    private static int ReadyUnits(EquipmentInventoryEntry entry) =>
        entry.Groups?.Sum(group => group.ReadyCount ?? group.Count) ?? entry.Count.GetValueOrDefault();

    private static double? RatedStrength(IEnumerable<Contribution> contributions)
    {
        var rated = contributions.Where(item => item.Entry is { Count: > 0, Level: not null }).ToArray();
        return rated.Length == 0 ? null : rated.Sum(item =>
            item.Entry.Count!.Value * Grade(item.Entry.Level!.Value) * item.Share) /
            rated.DistinctBy(item => item.CountryId).Sum(item => item.Share);
    }

    private static double Grade(int techPower) => 0.25 + 0.75 * techPower / 100;

    private static double Balance(double left, double right, double limit) =>
        limit * (left - right) / Math.Max(1, left + right);
}
