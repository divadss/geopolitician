using WorldSim.Core;

namespace WorldSim.Tests;

public sealed class EquipmentRosterOptimizationTests
{
    [Fact]
    public void AircraftAllocationUsesOneRemainderRankingForEveryBase()
    {
        var force = new MilitaryCompositionState([], [
            new("b", MilitaryBranch.Air, 2), new("a", MilitaryBranch.Air, 1),
            new("a", MilitaryBranch.Air, 1), new("c", MilitaryBranch.Air, 2),
            new("a", MilitaryBranch.Land, 50)
        ], 0, "", EvidenceStatus.Reported);
        EquipmentInventoryEntry[] entries = [
            new(EquipmentCategory.Aircraft, 5, 65, Groups: [new(EquipmentType.Fighters, 5, 65, 4)]),
            new(EquipmentCategory.Tanks, 4, 70)
        ];
        var bases = EquipmentRoster.ByRegion(entries, force, EquipmentCategory.Aircraft);
        foreach (var (region, count, ready) in new[] { ("c", 1, 1), ("b", 2, 1), ("a", 2, 2), ("c", 1, 1) })
        {
            var group = Assert.Single(Assert.Single(bases(region)).Groups!);
            Assert.Equal(count, group.Count);
            Assert.Equal(ready, group.ReadyCount);
        }
        Assert.Empty(bases("d"));
    }

    [Fact]
    public void EquipmentRemaindersIncludeUnassignedCrewsAndUseOrdinalTiesAcrossDetachments()
    {
        var roster = new MilitaryCompositionState([new(new(MilitaryBranch.Land, 8, 0, 1), 0)], [
            new("b", MilitaryBranch.Land, 1), new("A", MilitaryBranch.Land, 2),
            new("b", MilitaryBranch.Land, 1), new("c", MilitaryBranch.Land, 2),
            new("c", MilitaryBranch.Air, 20)
        ], 2, "", EvidenceStatus.Reported);
        EquipmentInventoryEntry[] entries = [
            new(EquipmentCategory.Tanks, 7, 45),
            new(EquipmentCategory.ArmoredVehicles, 6, 65),
            new(EquipmentCategory.Artillery, 9, 45)
        ];
        var bases = EquipmentRoster.ByRegion(entries, roster, null);
        int[] Counts(string region) => bases(region).Where(e => e.Category != EquipmentCategory.Aircraft)
            .Select(e => e.Count!.Value).ToArray();
        Assert.Equal([2, 1, 2], Counts("c"));
        Assert.Equal([2, 2, 3], Counts("A"));
        Assert.Equal([2, 2, 2], Counts("b"));
        Assert.Empty(Counts("a"));
        Assert.Equal([2, 1, 2], Counts("c"));
    }

    [Fact]
    public void EquipmentRosterCanCrossRegisterDatesInBothDirections()
    {
        var day = new DateOnly(2000, 1, 1);
        var rules = new SecurityDefinition([new("A", 500, 0, null, 70)], [], EquipmentModelInventories:
        [
            new("A", EquipmentCategory.Aircraft, "Test", day, 3, 70, EvidenceStatus.Reported, ""),
            new("A", EquipmentCategory.Aircraft, "Test", day.AddDays(1), 5, 70, EvidenceStatus.Reported, "")
        ]);
        foreach (var (offset, expected) in new[] { (0, 3), (1, 5), (10, 5), (0, 3) })
        {
            var entries = EquipmentRoster.DetailedAt(rules, "A", day.AddDays(offset));
            Assert.Equal(expected, Assert.Single(entries).Count);
        }
        Assert.Empty(EquipmentRoster.DetailedAt(rules, "A", day.AddDays(-1)));
        Assert.Empty(EquipmentRoster.DetailedAt(rules with { EquipmentModelInventories = [] }, "A", day));
    }
}
