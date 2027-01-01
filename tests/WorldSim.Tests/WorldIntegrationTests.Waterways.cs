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
    public void WaterwaysOnTradeInvoicesFollowTheActualCrossBorderRoute()
    {
        var world = February.Value;
        var orders = world.Countries.Single(c => c.Id == "CZE").EconomyReport!.Merchandise!.Invoices;
        var inland = orders.Where(i => i.Seller is "AUT" or "POL" or "SVK").ToArray();
        Assert.Contains(inland, i => i.Mode == "land");
        Assert.DoesNotContain(inland, i => i.Mode == "river");
        Assert.Contains(world.Countries, c => c.EconomyReport!.Merchandise!.Invoices.Any(i => i.Mode == "river"));

        var books = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
        var engine = new WorldEngine(Scenario);
        engine.OtherCommerce(world, books, (_, _, _) => { }, null, null, waterways: Navigation(world));
        var invoices = books[world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CZE"))].Merchandise!.Invoices;
        Assert.Contains(invoices, i => i.Seller == "DEU" && i.Mode == "river");
        Assert.All(invoices.Where(i => i.Mode == "river"), i => Assert.Equal("DEU", i.Seller));
    }

    [Fact]
    public void WaterwaysOnlyDiscountConnectedDirectRoutesWithinSharedCapacity()
    {
        var world = February.Value;
        var network = Navigation(world);
        var before = network.Report(RiverIndex["CZ-42"]);
        var alone = network.DirectFreightDiscounts([("CZE", "DEU", 1_000_000)]);
        var pair = network.DirectFreightDiscounts([("CZE", "DEU", 1_000_000), ("DEU", "CZE", 1_000_000),
            ("AUT", "CZE", 1), ("SVK", "CZE", 1), ("CZE", "POL", 1), ("AUT", "SRB", 1), ("DEU", "AUT", 0)]);
        Assert.Equal(2, pair.Count);
        Assert.True(pair[("CZE", "DEU")] > 0);
        Assert.Equal(alone[("CZE", "DEU")] / 2, pair[("CZE", "DEU")], 9);
        Assert.Equal(pair[("DEU", "CZE")], pair[("CZE", "DEU")], 9);
        Assert.Equal(before, network.Report(RiverIndex["CZ-42"]));
        var blocked = Navigation(world with { Security = world.Security! with { BufferRegions = ["CZ-42"] } });
        Assert.Empty(blocked.DirectFreightDiscounts([("CZE", "DEU", 1), ("DEU", "CZE", 1)]));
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

    [Fact]
    public void WaterwaysRepriceRoutesForEachLoadAndAfterReverseDirectionBookings()
    {
        var world = February.Value;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        day.BeginMarches(world.Regions);
        const string origin = "US-MS", goal = "US-LA";
        var owners = new Dictionary<string, string> { [origin] = "USA", [goal] = "USA" };
        var terrain = Scenario.History!.Terrain.ToDictionary();
        terrain[origin] = terrain[goal] = new(1, 2000, 1, 1, 0, "test");
        var scenario = Scenario with { History = Scenario.History with { Terrain = terrain } };
        var routes = new FormationRoutes(scenario, new([new(origin, goal, SeaDistanceKm: 1200)]));
        var small = new ArmyFormation("column", origin, MilitaryBranch.Land, 50, Mobility: GroundMobility.Mechanized);
        var large = small with { Personnel = 10_000_000 };
        MarchRouter Fresh() => new(routes, owners, day, goal, _ => true, true);
        var router = Fresh();
        var light = router.Route(small)!.Days;
        var heavy = Fresh().Route(large)!.Days;
        Assert.True(light < heavy);
        Assert.Equal(heavy, router.Route(large)!.Days);
        Assert.Equal(light, router.Route(small)!.Days);
        // An assault may enter the region without obtaining permission to use its quay.
        var permitted = true;
        var assault = new MarchRouter(routes, owners, day, goal, r => r != goal || permitted, true);
        Assert.Equal(light, assault.Route(small)!.Days);
        permitted = false;
        assault.Changed(goal);
        Assert.Equal(heavy, assault.Route(small)!.Days);
        permitted = true;
        assault.Changed(goal);
        Assert.Equal(light, assault.Route(small)!.Days);
        Assert.True(day.Marches!.Barge(goal, origin, 1e9, true) > 0);
        Assert.Equal(heavy, router.Route(small)!.Days);
        Assert.Equal(Fresh().Route(small)!.Days, router.Route(small)!.Days);
    }

    [Fact]
    public void DomesticSupplyChecksBothDirectionsAndRechecksAccessOnTheSharedMap()
    {
        foreach (var country in Scenario.Countries.Where(c => c.Regions.Length >= 4).Take(2))
        {
            var id = country.Id;
            var regions = country.Regions;
            var a = regions[0].Id;
            var b = regions[1].Id;
            var sea = regions[2].Id;
            var fleet = regions[3].Id;
            var map = Scenario with
            {
                Security = Scenario.Security! with
                {
                    FormationNetwork = new([new(a, b, SeaCrossing: true), new(b, a),
                        new(a, sea, SeaCrossing: true), new(fleet, a, FleetOnly: true)])
                }
            };
            MovementDay Day(int index) => new(map, new([], []), new Dictionary<string, CountryState>(),
                map.Start.AddDays(index), null, null);
            var open = Day(0);
            Assert.True(open.Connects(id, a, b));
            Assert.True(open.Connects(id, b, a));
            Assert.False(open.Connects(id, a, sea));
            Assert.False(open.Connects(id, a, fleet));
            Assert.False(open.Connects(id, b, sea));
            var closed = Day(1);
            closed.Contested.Add(b);
            Assert.False(closed.Connects(id, a, b));
            closed.Contested.Clear();
            closed.Severed(id).Add(a);
            Assert.False(closed.Connects(id, b, a));
            Assert.True(Day(2).Connects(id, a, b));
        }
    }

    [Fact]
    public void DeploymentConnectivityKeepsHostileDestinationsOutOfTransit()
    {
        var world = February.Value;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var routes = new FormationRoutes(Scenario, new([new("US-MS", "US-LA"), new("US-LA", "US-TX")]));
        var owners = new Dictionary<string, string> { ["US-MS"] = "A", ["US-LA"] = "B", ["US-TX"] = "C" };
        var unit = new ArmyFormation("unit", "US-MS", MilitaryBranch.Land, 50);
        var index = new GroundReachability(routes, owners, day, r => owners[r] != "B");
        Assert.True(index.Connects(unit, "US-LA", true));
        Assert.False(index.Connects(unit, "US-LA", false));
        Assert.False(index.Connects(unit, "US-TX", true));
        Assert.True(new GroundReachability(routes, owners, day, _ => true).Connects(unit, "US-TX", true));
    }

    [Fact]
    public void AirContactSelectionMatchesStableRankingAcrossDuplicateAlliedReports()
    {
        var day = new DateOnly(2000, 2, 1);
        var reports = new AirCampaignCalendar.ContactSelection();
        var original = new List<AirContact>();
        for (int i = 0; i < 700; i++)
        {
            var item = new AirContact("war", "enemy", StrikeTarget.Transport, "coast", $"column-{i % 156}",
                day.AddDays(-(i % 5)), (i % 11 + 1) / 12d, $"source-{i}");
            var discount = i % 2 == 0 ? .8 : 1;
            reports.Offer(item, day, discount, "joint");
            original.Add(item with { War = "joint", Quality = item.Quality * discount });
        }
        var expected = original.OrderByDescending(c => AirCapabilities.Freshness(c, day))
            .DistinctBy(c => c.Formation).Take(100).ToArray();
        var first = reports.Snapshot();
        Assert.Equal(expected, first.ToArray());
        Assert.True(first == reports.Snapshot());
        reports.Remove(first[0]);
        Assert.Equal(expected.Skip(1), reports.Snapshot());
        reports.Offer(first[0], day);
        Assert.Equal(100, reports.Snapshot().Length);
    }

    [Fact]
    public void SparseSightingsKeepTheirOriginalSignalAndIgnoreOtherWingsInTheSameBuffer()
    {
        var date = new DateOnly(2000, 3, 10);
        var signals = Enumerable.Range(0, 70).Select(i => new AirCampaignCalendar.Signal(
            new("war", "enemy", StrikeTarget.Column, "road", $"unit-{i}", date, 1, ""),
            "", null, 0, 0, 0, i)).ToList();
        var buffer = new AirCampaignCalendar.Observations.Detection[signals.Count * 2];
        var first = new AirCampaignCalendar.Observations("scout", signals, buffer.AsMemory(0, signals.Count));
        var second = new AirCampaignCalendar.Observations("patrol", signals, buffer.AsMemory(signals.Count));
        first.Add(0, .35, true, 0);
        second.Add(0, .9, false, 0);
        first.Add(68, .75, false, 68);
        Assert.Equal(2, first.Items.Length);
        Assert.Equal(1, second.Items.Length);
        Assert.Equal(new AirCampaignCalendar.Observations.Sighting(signals[0].Contact, .35, true), first.Report(first.Items[0]));
        Assert.Equal(new AirCampaignCalendar.Observations.Sighting(signals[0].Contact, .9, false), second.Report(second.Items[0]));
        Assert.Equal(68, first.Items[1].FrontRegion);
        Assert.Same(signals[68].Contact, first.Target(first.Items[1]));
    }

    [Fact]
    public void SharingTodaysSightingsKeepsTheSameWinnersAndSourcesAsIndividualReports()
    {
        var date = new DateOnly(2000, 3, 10);
        var reports = new AirCampaignCalendar.ContactSelection();
        var batches = new AirCampaignCalendar.ContactSelection();
        var targets = Enumerable.Range(0, 250).Select(i => new AirContact("war", "enemy", StrikeTarget.Column,
            "road", $"unit-{i}", date, 1, "")).ToArray();
        foreach (var target in targets.Take(60))
        {
            var old = target with { Seen = date.AddDays(-1), Source = "previous" };
            reports.Offer(old, date);
            batches.Offer(old, date);
        }
        var signals = targets.Select(t => new AirCampaignCalendar.Signal(t, "", null, 0, 0, 0, 0)).ToList();
        for (int i = 0; i < 40; i++)
        {
            var source = $"wing-{i}";
            var sightings = new AirCampaignCalendar.Observations(source, signals,
                new AirCampaignCalendar.Observations.Detection[targets.Length]);
            double discount = i % 3 == 0 ? 1 : .68;
            foreach (var (j, target) in targets.Index())
            {
                var quality = (j + i) % 4 == 0 ? Math.BitIncrement(.9) : .9;
                var mistaken = (i + j) % 7 == 0;
                sightings.Add(j, quality, mistaken, 0);
                reports.Offer(target with { Quality = quality, Source = source, FalseReport = mistaken }, date, discount);
            }
            batches.Offer(sightings, discount);
            Assert.Equal(reports.Snapshot().ToArray(), batches.Snapshot().ToArray());
            if (i == 20)
            {
                var retired = reports.Snapshot()[5];
                reports.Remove(retired);
                batches.Remove(retired);
            }
        }
    }
}
