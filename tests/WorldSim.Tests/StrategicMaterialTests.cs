using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MineralDistrictWindsDownInStagesAndRecoversIfPricesImproveBeforeClosure()
    {
        var (months, shifts) = (0, 1d);
        for (var i = 1; i <= 24; i++)
        {
            var next = MaterialMarket.MineShifts(months, 80, 100);
            Assert.Equal(i, next.Losses);
            Assert.InRange(shifts - next.Staffed, 0, .084);
            (months, shifts) = next;
            if (i == 12) Assert.Equal(1, shifts);
            if (i == 18)
            {
                Assert.Equal(.5, shifts);
                Assert.True(MaterialMarket.MineShifts(months, 103, 100).Staffed > shifts);
            }
        }
        Assert.Equal(0, shifts);
    }

    [Fact]
    public void MineralAccountsSettlePrimaryAndSecondarySupplyWithoutDoubleCounting()
    {
        var world = February.Value;
        var current = MaterialMarket.Clear(world, Scenario);
        foreach (var (i, country) in world.Countries.Index())
        {
            Assert.Equal(27, current[i].Length);
            foreach (var (k, m) in current[i].Index())
            {
                var old = country.Progress!.Minerals[k];
                Assert.Equal(old.Inventory + m.Extracted + m.Imported, m.Used + m.Exported + m.Inventory, .001);
                Assert.Equal(old.Reserves + m.Discovery, m.Extracted + m.Reserves, .001);
                var p = m.Processing!;
                Assert.InRange(p.StrategicStock, 0, m.Inventory);
                Assert.InRange(m.Coverage, 0, 1);
                Assert.InRange(m.CivilCoverage, 0, 1);
                Assert.Equal(m.Used + p.Recycled + p.Substituted, p.ComponentOutput, .001);
                Assert.InRange(p.CriticalUsed, 0, p.CriticalDemand);
                if (!m.Deliveries.IsDefaultOrEmpty)
                {
                    Assert.Equal(m.Imported, m.Deliveries.Sum(d => d.Delivered), .000001);
                    Assert.DoesNotContain(m.Deliveries, d => d.Supplier == country.Id || d.Spot > d.Delivered);
                }
            }
        }
        foreach (var k in Enumerable.Range(0, 27))
            Assert.Equal(current.Sum(c => c[k].Exported), current.Sum(c => c[k].Imported), .001);
        var chile = current[world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CHL"))];
        Assert.Contains(chile[1].Sites, s => s.Region == "CL-AN" && s.Output > 0);
        Assert.Contains(current, c => c.Any(m => m.Processing!.Recycled > 0));
        Assert.Contains(current, c => c.Any(m => !m.Deliveries.IsDefaultOrEmpty && m.Deliveries.Any(d => d.Spot > 0)));
    }

    [Fact]
    public void MineralLegacyPlatinumSplitPreservesCombinedStocksAndOutput()
    {
        var world = February.Value;
        var producer = world.Countries.Single(c => c.Id == "ZAF");
        var index = world.Countries.IndexOf(producer);
        var original = producer.Progress!;
        var metal = original.Minerals[8] with { Processing = null, Sites = default, Deliveries = default };
        var legacy = original with { Minerals = original.Minerals.Take(12).ToImmutableArray().SetItem(8, metal) };
        var restored = MaterialMarket.Clear(world with
        {
            Countries = world.Countries.SetItem(index, producer with { Progress = legacy })
        }, Scenario)[index];
        var pair = restored.Where(m => m.Mineral is "Platinum group" or "Palladium").ToArray();
        Assert.Equal(2, pair.Length);
        Assert.All(pair, m => Assert.True(m.Reserves > 0));
        Assert.Equal(metal.Inventory, pair.Sum(m => m.Inventory + m.Used + m.Exported - m.Extracted - m.Imported), 6);
        Assert.Equal(metal.Reserves, pair.Sum(m => m.Reserves + m.Extracted - m.Discovery), 6);
    }

    [Fact]
    public void MineralOccupationAndWithdrawalMoveOneDepositAndDoNotResetIt()
    {
        var world = February.Value;
        const string region = "CL-AN";
        var prior = world.Countries.Single(c => c.Id == "CHL").Progress!.Minerals[1].Sites.Single(s => s.Region == region);
        var security = world.Security! with { Occupations = [new(region, "CHL", "BOL", "test", "test", "test", world.Date)] };
        var accounts = MaterialMarket.Clear(world with { Security = security }, Scenario);
        var locations = accounts.SelectMany(c => c[1].Sites.IsDefaultOrEmpty ? ImmutableArray<MineSite>.Empty : c[1].Sites);
        var captured = Assert.Single(locations, s => s.Region == region);
        Assert.True(captured.Occupied);
        Assert.Equal(prior.Economic, captured.Economic + captured.Output, 5);
        Assert.True(captured.Output < prior.Output);
        var occupied = world.Countries.Index().Select(pair => pair.Item with
        { Progress = pair.Item.Progress! with { Minerals = accounts[pair.Index] } }).ToImmutableArray();
        Assert.Contains(occupied.Single(c => c.Id == "BOL").Progress!.Minerals[1].Sites, s => s.Region == region);
        var returned = MaterialMarket.Clear(world with { Countries = occupied }, Scenario);
        var home = returned[world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CHL"))][1].Sites.Single(s => s.Region == region);
        Assert.False(home.Occupied);
        Assert.Equal(captured.Economic + home.Discovery, home.Economic + home.Output, 5);
    }

    [Fact]
    public void MineralBlockadeBreaksContractsButLeavesStockAndAllowsReplacement()
    {
        var world = February.Value;
        var i = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CHL"));
        var j = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "JPN"));
        var before = MaterialMarket.Clear(world, Scenario);
        var force = world.Security!.Defense.Single(d => d.CountryId == "CHL");
        var blocked = world.Security with { Defense = world.Security.Defense.Replace(force, force with { Approaches = new(world.Date, 0, 1) }) };
        var after = MaterialMarket.Clear(world with { Security = blocked }, Scenario);
        Assert.True(before[i][1].Exported > after[i][1].Exported);
        Assert.True(before[i][1].Inventory < after[i][1].Inventory);
        Assert.DoesNotContain(after[j][1].Deliveries, d => d.Supplier == "CHL" && d.Delivered > 0);
        Assert.Contains(after[j][1].Deliveries, d => d.Supplier != "CHL" && d.Delivered > 0);
        Assert.Equal(after.Sum(c => c[1].Exported), after.Sum(c => c[1].Imported), .00001);
    }

    [Fact]
    public void MineralEmergencyPrioritisesEssentialUsersAndLimitsWarProduction()
    {
        var c = February.Value.Countries.Single(c => c.Id == "USA");
        var account = c.Progress!.Minerals[1];
        var prior = account.Processing!;
        var restricted = account with
        {
            Used = 40,
            Demand = 100,
            Processing = prior with
            { Recycled = 0, Substituted = 0, CriticalDemand = 30, CriticalUsed = 30, DefenceDemand = 15, DefenceDelivered = 15 }
        };
        Assert.Equal(1, MaterialMarket.Essential(restricted));
        Assert.Equal(10d / 70, restricted.CivilCoverage, 6);
        var cut = restricted with { Used = 0, Processing = restricted.Processing with { CriticalUsed = 0, DefenceDelivered = 0 } };
        Assert.Equal(0, MaterialMarket.MilitarySupply(c with { Progress = c.Progress with { Minerals = [cut] } }));
        var affected = MaterialMarket.Chains(c, c.Progress.Minerals.SetItem(1, cut), []);
        Assert.Equal(0, affected.Single(x => x.Sector == "Electronics").MaterialCoverage);
    }
}

public sealed partial class FoundingTests
{
    [Fact]
    public void MineralQuotaAndTargetedEmbargoApplyBeforeSpotTrading()
    {
        var world = Presidential.Value;
        var index = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CHL"));
        var supplier = world.Countries[index];
        var executive = world.PlayerStates!.States[0] with { Id = supplier.Id };
        world = world with { PlayerStates = new([executive]) };
        ImmutableArray<MineralAccount>[] Clear(int quota, string? target)
        {
            var rule = new MineralDirective("Copper", ExportPercent: quota, Embargo: target,
                Mandate: executive.Office!.Leader.Mandate, Term: supplier.GovernmentTerm);
            return MaterialMarket.Clear(world with
            {
                Countries = world.Countries.SetItem(index, supplier with { MineralPolicy = [rule] })
            }, Scenario);
        }
        var normal = Clear(100, null);
        var customer = normal.Index().First(x => !x.Item[1].Deliveries.IsDefaultOrEmpty &&
            x.Item[1].Deliveries.Any(d => d.Supplier == supplier.Id && d.Delivered > 0)).Index;
        var embargo = Clear(100, world.Countries[customer].Id);
        Assert.True(embargo[index][1].Exported > 0);
        var deals = embargo[customer][1].Deliveries;
        Assert.DoesNotContain(deals.IsDefaultOrEmpty ? [] : deals, d => d.Supplier == supplier.Id && d.Delivered > 0);
        var closed = Clear(0, null);
        Assert.Equal(0, closed[index][1].Exported);
        Assert.Equal(normal[index][1].Exported + normal[index][1].Inventory, closed[index][1].Inventory, 5);
        Assert.Equal(normal[index][0].Exported, closed[index][0].Exported);
    }

    [Fact]
    public void MineralInstructionsRequireTheExecutiveAndExpireWithTheMandate()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var id = world.Countries.Length - 1;
        var c = world.Countries[id];
        var report = world.Countries.First(x => x.Progress != null).Progress!;
        world = world with { Countries = world.Countries.SetItem(id, c with { Progress = report }) };
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("mineral", "Copper", Mode: "stock", Days: 366)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("mineral", "Unknown", Mode: "stock", Days: 60)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("mineral", "Copper", Mode: "quota", Amount: -1)));
        world = Direct(engine, world, new("mineral", "Copper", Mode: "stock", Days: 120));
        world = Direct(engine, world, new("mineral", "Copper", Mode: "quota", Amount: 0));
        world = Direct(engine, world, new("mineral", "Copper", Mode: "emergency", Amount: 1));
        Assert.True(MaterialMarket.Active(world.Countries[id], world, "Copper") is { TargetDays: 120, ExportPercent: 0, EmergencyMandate: true });
        var next = Dismiss(world);
        Assert.True(MaterialMarket.AfterClose(next.Countries[id], next).IsDefaultOrEmpty);
    }
}
