using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("SB-CT", "SB-GU")]
    [InlineData("SK-BL", "SK-NI")]
    [InlineData("CZ-42", "CZ-64")]
    [InlineData("RU-SPE", "RU-KDA")]
    public void EmergencyImportsCoverSmallerRegionsWithLittleLocalSupply(string exposed, string larger)
    {
        var owners = ArmyFormations.RegionOwners(Scenario);
        var market = Scenario.FoodMarket!;
        var buyer = owners[exposed];
        Assert.Equal(buyer, owners[larger]);
        var a = market.Regions.Single(r => r.RegionId == exposed);
        var b = market.Regions.Single(r => r.RegionId == larger);
        double Gap(StapleRegion r)
        {
            var normal = market.Links.Where(l => !l.EmergencyImport && l.ToRegionId == r.RegionId &&
                owners[l.FromRegionId] != buyer).Sum(l => l.MonthlyCapacity);
            return Math.Max(0, r.MonthlyDemand - r.AnnualHarvest / 12 - normal);
        }
        Assert.True(a.MonthlyDemand < b.MonthlyDemand);
        Assert.True(Gap(a) > Gap(b));
        var reserve = market.Links.Where(l => l.EmergencyImport && owners[l.ToRegionId] == buyer).ToArray();
        Assert.Equal(2, reserve.Count(l => l.ToRegionId == exposed));
        Assert.DoesNotContain(reserve, l => l.ToRegionId == larger);
        Assert.InRange(reserve.Length, 2, 6);
    }

    [Theory]
    [InlineData("ISL")]
    [InlineData("GNQ")]
    public void EmergencyImportsKeepIndependentAlternativesWhenRegularTradeExists(string buyer)
    {
        var owners = ArmyFormations.RegionOwners(Scenario);
        var links = Scenario.FoodMarket!.Links.Index()
            .Where(p => owners[p.Item.ToRegionId] == buyer && owners[p.Item.FromRegionId] != buyer).ToArray();
        var regular = links.Where(p => !p.Item.EmergencyImport)
            .Select(p => owners[p.Item.FromRegionId]).ToHashSet();
        Assert.True(regular.Count >= 2);
        var reserve = links.Where(p => p.Item.EmergencyImport).ToArray();
        Assert.InRange(reserve.Length, 2, 6);
        Assert.All(reserve, pair =>
        {
            Assert.DoesNotContain(owners[pair.Item.FromRegionId], regular);
            var flow = February.Value.FoodMarket!.Flows[pair.Index];
            Assert.Equal(0, flow.Capacity);
            Assert.Equal(0, flow.Delivered);
        });
    }

    [Theory]
    [InlineData("MWI", "MOZ")]
    [InlineData("UGA", "KEN")]
    public void EmergencyImportsUseRealTransitPortsAndStartClosed(string id, string host)
    {
        var world = February.Value;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var ports = Scenario.CivilTransport!.Terminals.ToDictionary(t => t.Id);
        var possible = Scenario.FoodMarket!.Links.Index()
            .Where(p => p.Item.EmergencyImport && owners[p.Item.ToRegionId] == id).ToArray();
        Assert.InRange(possible.Length, 2, 6);
        Assert.True(possible.Select(p => owners[p.Item.FromRegionId]).Distinct().Count() >= 3);
        Assert.Contains(possible.GroupBy(p => p.Item.ToRegionId),
            set => set.Select(p => p.Item.Shipping!.ToPort).Distinct().Count() == 2);
        Assert.Contains(possible, p => owners[ports[p.Item.Shipping!.ToPort!].RegionId] == host);
        foreach (var (index, link) in possible)
        {
            var origin = ports[link.Shipping!.FromPort!];
            var access = ports[link.Shipping.ToPort!];
            Assert.Equal(owners[link.FromRegionId], owners[origin.RegionId]);
            Assert.NotEqual(origin.Id, access.Id);
            Assert.True(link.Shipping.TransferKm > 0);
            Assert.True(origin.MonthlyCapacity.Food > 0 && access.MonthlyCapacity.Food > 0);
            Assert.True(world.FoodMarket!.Flows[index].Shipping!.EmergencyImport);
            Assert.Equal(0, world.FoodMarket.Flows[index].Capacity);
            Assert.Equal(0, world.FoodMarket.Flows[index].Delivered);
        }
    }

    [Theory]
    [InlineData("MWI", "MOZ")]
    [InlineData("UGA", "KEN")]
    public void EmergencyImportsShareForeignExchangeAndCannotDisplaceRegularFood(string id, string host)
    {
        var world = February.Value;
        var index = world.Regions.Index().ToDictionary(p => p.Item.Id, p => p.Index);
        var country = world.Countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
        var holders = ArmyFormations.RegionOwners(Scenario);
        var owners = world.Regions.Select(r => country[holders[r.Id]]).ToArray();
        string Region(string owner, int ordinal = 0) =>
            Scenario.Countries.Single(c => c.Id == owner).Regions[ordinal].Id;
        var seller = Region("CAN");
        var customer = Region(id);
        var second = Region(id, 1);
        var ordinary = Region("CAN", 1);
        var port = Region(host);
        var profiles = new[] { seller, customer, second, ordinary }.Select(r =>
            new StapleRegion(r, 1, 0, 3, 0) { ContinuousShare = 1 }).ToArray();
        var links = new FoodMarketDefinition(1, [.. profiles],
            [new(seller, customer, 1, new("load", "unload") { EmergencyImport = true }),
             new(seller, second, 1, new("load", "unload") { EmergencyImport = true }),
             new(ordinary, customer, 1)], null);
        var buyer = world.Countries[country[id]];
        var report = buyer.EconomyReport!;
        // At the highest market price, four percent of these reserves buys one unit.
        const double reserves = 42.25;
        var famine = new FoodAccounts(1, 0, 0, 0, 0, 0, 1, null);
        var prior = Nutrition.Step(null, famine, 1000, 1, 0, 0, 0, 0, 31)!;
        FoodSettlement Close(double frozen = 0, int months = 2, double room = 2, bool normal = false,
            bool blocked = false, double inventory = 50, bool sanctioned = false, bool recovered = false,
            bool competing = false, bool alternate = false)
        {
            var states = world.Countries.ToArray();
            states[country[id]] = buyer with
            {
                EconomyReport = report with
                {
                    Links = null,
                    External = report.External with { ExportsUsd = 0, ReservesUsd = reserves, FrozenUsd = frozen }
                }
            };
            var regions = world.Regions.ToArray();
            foreach (var r in profiles)
            {
                var j = index[r.RegionId];
                var receiving = r.RegionId == customer || r.RegionId == second;
                regions[j] = regions[j] with
                {
                    RuralLand = null,
                    FoodStock = r.RegionId == seller ? inventory : r.RegionId == ordinary && normal ? 50 : receiving && recovered ? 2 : 0,
                    Accounts = !receiving ? null : regions[j].Accounts! with
                    {
                        Food = famine with { Nutrition = prior with { Stage = 3, Months = months } }
                    }
                };
            }
            var security = world.Security!;
            if (blocked)
                security = security with
                {
                    Disputes = security.Disputes.Add(new("border", "border", host, id, "", "", -100, -100,
                        Scenario.Start, null, null, "", []))
                };
            var ports = new CivilTransportDefinition(
                [new("load", "Origin", "port", seller, 0, 0, new(0, 0, 2)),
                 new("unload", "Transit", "port", port, 0, 0, new(0, 0, room)),
                 new("backup", "Alternate", "port", Region("TZA"), 0, 0, new(0, 0, 1))], [], null);
            var extra = alternate ? links.Links[0] with { Shipping = new("load", "backup") { EmergencyImport = true } }
                : links.Links[0];
            var orders = competing || alternate ? links with { Links = links.Links.Add(extra) } : links;
            var scenario = Scenario with { FoodMarket = orders, CivilTransport = ports };
            var terminals = new CivilTransportNetwork(scenario, ports).Open(world.Date, false);
            var market = new FoodMarket(orders, index, Scenario.Start,
                profiles.ToDictionary(r => r.RegionId, _ => 100L), scenario: scenario);
            return market.Close(world with { Countries = [.. states], Regions = [.. regions], Security = security },
                world.Date, false, terminals, stapleCapacities: competing || alternate ? [1, 1, 0, 1] :
                    [sanctioned ? 0 : 1, sanctioned ? 0 : 1, normal ? 1 : 0],
                populationChanges: new Dictionary<string, long>(), owners: owners);
        }

        static double Bought(FoodSettlement sale) => sale.Market.Flows.Take(2).Sum(f => f.Delivered);
        var open = Close();
        Assert.Equal(1, Bought(open), 8);
        Assert.All(open.Market.Flows.Take(2), f => Assert.Equal(.5, f.Delivered, 8));
        Assert.Equal(1, open.Supplies[index[seller]]!.Value.Exports, 8);
        Assert.Equal(.5, open.Supplies[index[customer]]!.Value.Imports, 8);
        Assert.True(Bought(open) * open.Market.UnitPriceUsd <= .04 * reserves);
        var shared = Close(competing: true);
        Assert.Equal(1, shared.Market.Flows.Sum(f => f.Delivered), 8);
        Assert.Equal(.5, shared.Supplies[index[customer]]!.Value.Imports, 8);
        Assert.Equal(.5, shared.Supplies[index[second]]!.Value.Imports, 8);
        Assert.Equal(.5, Bought(Close(frozen: reserves / 2)), 8);
        Assert.Equal(0, Bought(Close(frozen: reserves)));
        Assert.Equal(0, Bought(Close(months: 1)));
        Assert.Equal(0, Bought(Close(recovered: true)));
        Assert.Equal(0, Bought(Close(blocked: true)));
        var diverted = Close(blocked: true, alternate: true);
        Assert.Equal(0, Bought(diverted));
        Assert.Equal(1, diverted.Market.Flows[3].Delivered, 8);
        Assert.Equal(1, diverted.Supplies[index[seller]]!.Value.Exports, 8);
        Assert.Equal(0, Bought(Close(inventory: 1)));
        Assert.Equal(0, Bought(Close(sanctioned: true)));
        var queue = Close(room: .3);
        Assert.Equal(.3, Bought(queue), 8);
        Assert.Equal(.3, queue.Supplies[index[seller]]!.Value.Exports, 8);
        var supplied = Close(normal: true);
        Assert.Equal(1, supplied.Market.Flows[2].Delivered, 8);
        Assert.Equal(0, supplied.Market.Flows[0].Delivered);
        Assert.True(supplied.Market.Flows[1].Delivered > 0);
    }
}
