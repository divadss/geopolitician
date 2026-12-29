using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void PensionSharesDistinguishOlderAndYoungerDistrictsWithIdenticalPopulation()
    {
        var ages = new AgeStructure(1200, 4000, 2000, .56, .28, .16, 0, 0, [.. Enumerable.Repeat(400d, 18)])
        {
            YearCohorts = [.. Enumerable.Repeat(400d / 6, 102)]
        };
        var closed = new PensionAccounts(157, 2413);
        PensionAllocation Share(double births, double deaths, double insured) =>
            PensionAllocation.Divide(ages, 3600, births, deaths, closed, 62, insured, .74, .11, .13);
        var young = Share(1.25, .75, .8);
        var old = Share(.75, 1.25, .8);
        var shorter = Share(.75, 1.25, .44);
        Assert.True(old.Rights!.Recipients > young.Rights!.Recipients);
        Assert.True(old.Transferred.Seniors > young.Transferred.Seniors);
        Assert.Equal(old.Rights.Recipients, shorter.Rights!.Recipients);
        Assert.True(old.Rights.Monthly > shorter.Rights.Monthly);
        Assert.True(old.Rights.Cohorts.Sum(g => g.LongService) > shorter.Rights.Cohorts.Sum(g => g.LongService));
        foreach (var result in new[] { young, old, shorter })
        {
            Assert.Equal(closed.Beneficiaries, result.Rights!.Recipients + result.Rights.Retained);
            Assert.Equal(closed.Payments, result.Rights.Monthly + result.Rights.RetainedMonthly, 7);
            Assert.Equal(3600, result.Transferred.Seniors + result.Transferred.WorkingAge + result.Transferred.Children);
            Assert.Equal(ages.Seniors, result.Transferred.Seniors + result.Remaining.Seniors);
            Assert.Equal(ages.Children, result.Transferred.Children + result.Remaining.Children);
            Assert.Equal(ages.WorkingAge, result.Transferred.WorkingAge + result.Remaining.WorkingAge);
            for (int i = 0; i < 18; i++)
            {
                var incoming = result.Transferred.Bands!.Value[i];
                Assert.Equal(400, incoming + result.Remaining.Bands!.Value[i], 7);
                if (i < 17) Assert.Equal(incoming, result.Transferred.YearCohorts!.Value.Skip(6 * i).Take(6).Sum(), 7);
            }
        }
        Assert.Null(PensionAllocation.Divide(ages, 1, 1, 1, null, 65, .6, .6, 0, 0).Rights);
    }

    [Fact]
    public void PensionReimbursementPreservesCashAndCannotReplayAClosedMonth()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario.At(world));
        var player = world.PlayerStates!.States[0];
        var division = player.Partition!.Pensions! with { Incoming = 3, Outgoing = 1 };
        var original = world.Countries.First(c => c.Id == player.Parent);
        var parent = original with
        {
            Budget = original.Budget! with { Cash = 31, StabilizationFund = 30, Pensions = new(division.RetainedMonthly, division.Retained) }
        };
        var child = world.Countries[^1] with
        {
            Budget = new(0, 0, 0, 0, 0, 0, 50, Pensions: new(division.Monthly, division.Recipients))
        };
        var updated = player with { Partition = player.Partition with { Pensions = division } };
        world = world with
        {
            PlayerStates = new([updated]),
            Countries = world.Countries.Replace(original, parent).SetItem(world.Countries.Length - 1, child),
            Security = world.Security! with { Disputes = [] }
        };
        Assert.Same(world, engine.SettlePensionRights(world, updated));
        var day = world with { Date = world.Date.AddMonths(1) };
        var settled = engine.SettlePensionRights(day, updated);
        var payee = settled.PlayerStates!.States[0];
        Assert.Equal(1, payee.PensionSettlement!.Transfer, 7);
        Assert.True(payee.PensionSettlement.Balance > 0);
        Assert.Equal(51, settled.Countries[^1].Budget!.Cash, 7);
        Assert.Equal(30, settled.Countries.Single(c => c.Id == parent.Id).Budget!.Cash, 7);
        Assert.Equal(child.Budget.Pensions, settled.Countries[^1].Budget!.Pensions);
        var restored = JsonSerializer.Deserialize<FoundingLedger>(JsonSerializer.Serialize(settled.PlayerStates));
        var reloaded = settled with { PlayerStates = restored };
        Assert.Same(reloaded, engine.SettlePensionRights(reloaded, restored!.States[0]));
    }

    [Fact]
    public void PensionSplitsOnTheSameDayNeverAllocateTheFullRollAgain()
    {
        var world = NeighbouringStates.Value;
        var reports = world.PlayerStates!.States.Select(p => p.Partition!.Pensions!).ToArray();
        var original = February.Value.Countries.Single(c => c.Id == Prague.Parent).Budget!.Pensions!;
        Assert.Equal(original.Beneficiaries, reports.Sum(x => x.Recipients) + reports[^1].Retained);
        Assert.Equal(original.Payments, reports.Sum(x => x.Monthly) + reports[^1].RetainedMonthly, 7);
    }
}
