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
    public void ReadyAircraftNeverDisappearWhenRoundingWouldAssignMoreThanTheLocalStock()
    {
        var roster = new MilitaryCompositionState([], [
            new("c", MilitaryBranch.Air, 1), new("b", MilitaryBranch.Air, 3), new("a", MilitaryBranch.Air, 5)
        ], 0, "", EvidenceStatus.Reported);
        EquipmentInventoryEntry[] entries = [
            new(EquipmentCategory.Aircraft, 14, 65, Groups: [
                new(EquipmentType.Fighters, 5, 65, 4), new(EquipmentType.Bombers, 9, 65, 4)
            ])
        ];
        var bases = EquipmentRoster.ByRegion(entries, roster, EquipmentCategory.Aircraft);
        // Independent rounding gives c one ready fighter but no airframe.
        // The bomber allocation can use all three bases and must remain unchanged.
        foreach (var (region, fighters, ready, bombers, operational) in new[]
            { ("b", 2, 2, 3, 1), ("c", 0, 0, 1, 1), ("a", 3, 2, 5, 2), ("b", 2, 2, 3, 1) })
        {
            var groups = Assert.Single(bases(region)).Groups!;
            var fighter = groups.SingleOrDefault(g => g.Type == EquipmentType.Fighters);
            var bomber = groups.Single(g => g.Type == EquipmentType.Bombers);
            Assert.Equal((fighters, ready), (fighter?.Count ?? 0, fighter?.ReadyCount ?? 0));
            Assert.Equal((bombers, operational), (bomber.Count, bomber.ReadyCount!.Value));
        }
    }

    [Fact]
    public void WorkshopsShareOutstandingLossesAcrossEntriesWithoutBorrowingPurchasedVehicles()
    {
        var ledger = new FieldInventory(EquipmentCategory.Tanks, new(2000, 3, 5), 4, 3, 0, 0, 0, 0, 0, 0)
        {
            Workshops = [new("LightTanks", 45, Missing: 4, Light: 2, Medium: 1)]
        };
        var first = new EquipmentInventoryEntry(EquipmentCategory.Tanks, 3, 45,
            Groups: [new(EquipmentType.LightTanks, 3, 45)]);
        var premium = new EquipmentTechGroup(EquipmentType.LightTanks, 2, 60);
        var rest = new EquipmentInventoryEntry(EquipmentCategory.Tanks, 10, 45,
            Groups: [premium, new(EquipmentType.LightTanks, 8, 45, 7)]);
        var purchased = first with { Purchased = true };
        for (int round = 0; round < 2; round++)
        {
            EquipmentInventoryEntry[] stock = [first, purchased, rest];
            ledger.ApplyLots(stock);
            Assert.Empty(stock[0].Groups!);
            Assert.Equal(0, stock[0].Count);
            Assert.Equal(purchased, stock[1]);
            Assert.Equal(9, stock[2].Count);
            Assert.Equal([premium, new(EquipmentType.LightTanks, 7, 45, 3)], stock[2].Groups!);
        }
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
