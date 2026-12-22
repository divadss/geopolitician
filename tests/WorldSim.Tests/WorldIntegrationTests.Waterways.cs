using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static class RiverData
    {
        internal static readonly RegionDefinition[] Regions = [.. Scenario.Countries.SelectMany(c => c.Regions)];
        internal static readonly Dictionary<string, int> Index = Regions.Index().ToDictionary(p => p.Item.Id, p => p.Index);
    }

    private static Dictionary<string, int> RiverIndex => RiverData.Index;

    private static WaterwayMonth Navigation(WorldState world, int month = 6)
    {
        var owners = Scenario.Countries.Index().SelectMany(p => p.Item.Regions.Select(_ => p.Index)).ToArray();
        return new(Scenario, world, new(2000, month, 1), RiverData.Regions, RiverIndex, owners,
            [.. world.Countries.Select(_ => (15d, 1d))]);
    }

    [Fact]
    public void WaterwaysRespectBarriersConfluencesAndSeasons()
    {
        var world = February.Value;
        Assert.All(Waterways.Names.Keys, key => Assert.True(RiverIndex.ContainsKey(key), key));
        Assert.True(Waterways.Reaches.Select(r => r.Name).Distinct().Count() >= 100);
        // Isolate the physical network from the opening fighting in the Congo.
        var summer = Navigation(world with { Security = null });
        double Ship(string a, string b) => summer.Haul(RiverIndex[a], RiverIndex[b], 20);
        Assert.Equal(20, Ship("CZ-10", "DE-HH"));
        Assert.Equal(20, Ship("AT-9", "SK-BL"));
        Assert.Equal(20, Ship("AT-9", "NL-ZH"));
        Assert.Equal(20, Ship("RU-NIZ", "RU-AST"));
        Assert.Equal(20, Ship("CD-OR", "CD-KN"));
        Assert.Equal(0, Ship("CD-KN", "CD-BC"));
        Assert.Equal(0, Ship("LA-CH", "KH-12"));
        Assert.Equal(0, Ship("BR-PR", "AR-S"));
        Assert.Equal(0, Ship("EG-C", "SD-NO"));
        Assert.Equal(0, Navigation(world, 1).Haul(RiverIndex["RU-NIZ"], RiverIndex["RU-AST"], 20));
        Assert.True(summer.Report(RiverIndex["CZ-10"])!.Locks > 0);
    }

    [Fact]
    public void WaterwaysRequireNeutralTransitAndShareTerminalCapacityBothWays()
    {
        var world = February.Value;
        var route = Navigation(world);
        var from = RiverIndex["CZ-10"];
        var to = RiverIndex["DE-HH"];
        var room = route.Report(from)!.CapacityTonnes;
        Assert.True(room > 0);
        Assert.Equal(room, route.Haul(from, to, room * 2), 5);
        Assert.Equal(0, route.Haul(to, from, room));
        Assert.True(route.Report(RiverIndex["CZ-20"])!.ThroughTonnes > 0);
        var war = new DisputeState("test", "", "AUT", "HUN", "", "", 0, 0, Scenario.Start, null, null, "", []);
        var denied = Navigation(world with { Security = world.Security! with { Disputes = [war] } });
        Assert.True(route.Discount("AUT", "SRB") > 0);
        Assert.Equal(0, denied.Discount("AUT", "SRB"));
        Assert.Equal(0, denied.Haul(RiverIndex["AT-9"], RiverIndex["RS-00"], 100));
        Assert.Equal(100, denied.Haul(RiverIndex["AT-9"], RiverIndex["SK-BL"], 100));
        var blocked = Navigation(world with { Security = world.Security! with { BufferRegions = ["CZ-42"] } });
        Assert.Equal(0, blocked.Haul(from, to, room));
        Assert.Equal("blockade", blocked.Condition(RiverIndex["CZ-42"]).Reason);
        Assert.Null(blocked.Report(from)!.Gateway);
        Assert.True(blocked.Haul(from, RiverIndex["CZ-20"], 5) > 0);
    }

    [Fact]
    public void WaterwaysRepairAndExpansionChangeThroughputOnlyAfterSettlement()
    {
        var world = February.Value;
        var i = RiverIndex["CZ-10"];
        var opening = Navigation(world).Report(i)!;
        var state = world.Security!;
        var force = state.Defense.Single(f => f.CountryId == "CZE");
        var damaged = StrikeOperations.Disrupt(force, "CZ-10", new(2000, 6, 1), true, .5);
        var hit = world with { Security = state with { Defense = state.Defense.Replace(force, damaged) } };
        Assert.True(Navigation(hit).Report(i)!.CapacityTonnes < opening.CapacityTonnes);
        Assert.Equal(opening.CapacityTonnes, Navigation(hit, 11).Report(i)!.CapacityTonnes, 5);
        var project = new TransportConstruction(i, new("waterway", world.Date, 30, 2), 1, 0);
        var original = world.Regions[i];
        Assert.Equal(0, project.Settle(original.Transport!, 1, world.Date).WaterwayImprovement);
        var improved = project.Settle(original.Transport!, 2, world.Date);
        var updated = world with { Regions = world.Regions.SetItem(i, original with { Transport = improved }) };
        Assert.True(Navigation(updated).Report(i)!.CapacityTonnes > opening.CapacityTonnes);
    }

    [Fact]
    public void WaterwaysSplitScarceCapacityAndPreserveLandFeeders()
    {
        var world = February.Value;
        var network = Navigation(world with { Security = null });
        var demand = new double[RiverIndex.Count];
        var from = RiverIndex["CZ-10"];
        var to = RiverIndex["CZ-20"];
        demand[from] = demand[to] = 1e10;
        var allocated = network.Allocate(demand);
        Assert.InRange(allocated[from], 1, demand[from] - 1);
        Assert.InRange(allocated[to], 1, demand[to] - 1);
        foreach (var id in Waterways.Names.Keys)
        {
            var port = network.Report(RiverIndex[id])!;
            Assert.InRange(port.HandledTonnes, 0, port.CapacityTonnes + 1e-6);
        }

        var owners = Scenario.Countries.Index().SelectMany(p => p.Item.Regions.Select(_ => p.Index)).ToArray();
        var work = Enumerable.Repeat(100d, owners.Length).ToArray();
        var originalWork = work.Sum();
        var feeder = new double[owners.Length];
        network.Feed(owners, work, feeder, Enumerable.Repeat(1d, owners.Length).ToArray());
        Assert.Equal(originalWork, work.Sum(), 6);
        Assert.Contains(feeder, value => value > 0);
        Assert.All(work, amount => Assert.True(amount >= 45));
    }

    [Fact]
    public void WaterwaysMoveMechanizedUnitsAndSuppliesWithinOneDailyReserve()
    {
        var world = February.Value;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        day.BeginMarches(world.Regions);
        var board = day.Marches!;
        var formation = new ArmyFormation("column", "US-MS", MilitaryBranch.Land, 50, Mobility: GroundMobility.Mechanized);
        var leg = board.PreferRiver(formation, "US-MS", "US-LA", new(160, 4, "Road"));
        Assert.Equal("River", leg.Mode);
        var limit = board.Barge("US-MS", "US-LA", 1e9, false);
        Assert.Equal(50, board.Embark(formation, "US-MS", "US-LA", 50), 6);
        Assert.Equal(limit - 120, board.Barge("US-LA", "US-MS", 1e9, true), 6);
        Assert.Equal(0, board.Barge("US-MS", "US-LA", 1, true), 6);
        Assert.Equal(0, board.Barge("US-MS", "US-CA", 1, true));
    }
}
