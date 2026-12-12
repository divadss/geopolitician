using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class DefenseIndustryTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void MonthlyDealsBalanceAcrossBordersWithoutIncreasingApprovedSpending()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.All(world.Security!.Defense, f => Assert.Null(f.Industry));
        for (var i = 1; i <= 3; i++)
        {
            var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
            while (world.Date < scenario.Start.AddMonths(i)) world = engine.Advance(world, true);
            var forces = world.Security!.Defense.Where(f => f.Industry != null).ToDictionary(f => f.CountryId);
            Assert.True(forces.Count > 100);
            var ledgers = forces.Values.Select(f => f.Industry!).ToArray();
            Assert.True(ledgers.Sum(b => b.Imports) > 0);
            Assert.Equal(ledgers.Sum(b => b.Imports), ledgers.Sum(b => b.Exports), 7);
            Assert.Contains(ledgers, b => b.Firms.Any(f => f.Public));
            Assert.Contains(ledgers, b => b.Firms.Any(f => !f.Public && f.Jobs > 0));
            // Equivalent sums can straddle a decimal rounding boundary in high-denomination currencies.
            Assert.All(world.Regions, r => Assert.Equal(r.Accounts!.Expenditure.Gdp, r.Accounts.Production.Gdp, 0.000005));
            foreach (var (id, force) in forces)
            {
                var b = force.Industry!;
                var def = scenario.Countries.Single(c => c.Id == id);
                var sold = b.Deals.Where(d => d.Seller == id).ToArray();
                var bought = b.Deals.Where(d => d.Buyer == id).ToArray();
                Assert.Equal(b.Month.AddMonths(1), world.Date);
                Assert.Equal(b.Budget, b.Domestic + b.Imports + b.OtherInvestment, 7);
                Assert.InRange(b.Budget * rates[def.CurrencyId], 0, (force.LastMonthlySpending ?? 0) + .00001);
                Assert.Equal(b.Imports, bought.Sum(d => d.Value), 7);
                Assert.Equal(b.Exports, sold.Sum(d => d.Value), 7);
                Assert.Equal(b.Domestic + sold.Sum(d => d.Value), b.Firms.Sum(f => f.Revenue), 7);
                Assert.InRange(b.Review.CabinetPreference, 0, 100);
                if (b.Program is { } p)
                {
                    Assert.Equal(p, forces[p.First].Industry!.Program);
                    Assert.Equal(p, forces[p.Second].Industry!.Program);
                    Assert.True(p.Since <= b.Month);
                }
                foreach (var deal in bought)
                {
                    Assert.NotEqual(id, deal.Seller);
                    Assert.Contains(deal, forces[deal.Seller].Industry!.Deals);
                    Assert.DoesNotContain(b.Restrictions, r => r.Buyer == id && r.Seller == deal.Seller);
                }
            }
            if (i == 3)
            {
                Assert.Contains(ledgers, b => b.Program != null);
                Assert.Contains(ledgers, b => b.Review.Vote is { Approved: > 0 } && b.Review.ServiceCut > 0 && b.Review.ProjectCut > 0);
                Assert.Contains(ledgers, b => b.Review.Vote is { Approved: 0 } && b.Review.ServiceCut == 0 && b.Review.ProjectCut == 0);
                Assert.Contains(ledgers, b => b.Review.Vote?.Authority == "Parliament");
                Assert.Contains(ledgers, b => b.Review.Vote?.Authority == "Executive council");
                var government = world.Countries.First(c => c.Politics?.Parties.Length >= 2 && c.Assembly != null);
                VerifyMajorities(government, ledgers[0].Review);
                var json = JsonSerializer.Serialize(ledgers);
                Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<DefenseIndustryMonth[]>(json)));
            }
        }
    }

    private static void VerifyMajorities(CountryState government, DefenseReview review)
    {
        var life = government.Politics!;
        var a = life.Parties[0];
        var b = life.Parties[1];
        var chamber = government.Assembly! with
        {
            Seats = new Dictionary<string, int> { [a.Id] = 51, [b.Id] = 49 },
            Cabinet = [a.Id]
        };
        var house = life with
        {
            Parties = [a with { Program = a.Program with { Defence = 100 } },
                b with { Program = b.Program with { Defence = 0 } }],
            Senate = new Dictionary<string, int> { [a.Id] = 50, [b.Id] = 50 }
        };
        var state = government with { Assembly = chamber, Politics = house };
        Assert.Equal(100, DefenseIndustryMarket.Preference(state));
        Assert.Equal(0, DefenseIndustryMarket.Preference(state with { Assembly = chamber with { Cabinet = [b.Id] } }));
        var tie = DefensePolitics.Decide(state, review, 42, .3, "Test");
        Assert.Equal(51, tie.Yes);
        Assert.Equal(50, tie.UpperYes);
        Assert.Equal(0, tie.Approved);
        var passed = DefensePolitics.Decide(state with { Politics = house with { Senate = null } }, review, 42, .3, "Test");
        Assert.Equal(42, passed.Approved);
    }

    [Fact]
    public void ExportBanStopsAnExistingContractBeforeItCanRenew()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);
        var security = world.Security!;
        var deal = security.Defense.SelectMany(f => f.Industry?.Deals ?? [])
            .First(d => !security.Disputes.Any(x => BilateralDiplomacy.Key(x.SideA, x.SideB) == BilateralDiplomacy.Key(d.Seller, d.Buyer)));
        var key = BilateralDiplomacy.Key(deal.Seller, deal.Buyer);
        var relations = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        world = world with { Security = security with { DiplomaticRelations = relations.SetItem(key, new(-100, -100)) } };
        while (world.Date < scenario.Start.AddMonths(2)) world = engine.Advance(world, true);
        foreach (var id in new[] { deal.Buyer, deal.Seller })
        {
            var b = world.Security!.Defense.Single(f => f.CountryId == id).Industry!;
            Assert.Contains(b.Restrictions, r => r.Buyer == deal.Buyer && r.Seller == deal.Seller);
            Assert.DoesNotContain(b.Deals, d => d.Seller == deal.Seller && d.Buyer == deal.Buyer);
        }
        Assert.Contains(world.Events, e => e.Type == "IndustryEmbargo" && e.CountryId == deal.Buyer);
    }

    [Fact]
    public void DistressRequiresRepeatedLossesAndCanTransferOwnershipOrCloseAFirm()
    {
        var weak = new DefenseFirm("a", "region", false, 1, 25, .1, .6, -.2, 3, 0, null);
        var strong = weak with { Id = "b", Equity = 1, LossMonths = 0 };
        var firms = new List<DefenseFirm> { weak, strong };
        DefenseIndustryMarket.Resolve(firms, .2);
        Assert.Equal("Merged", firms[0].Change);
        Assert.Equal(.8, firms[1].Equity, 7);
        firms = [weak];
        DefenseIndustryMarket.Resolve(firms, .8);
        Assert.True(firms[0].Public);
        Assert.Equal("Nationalised", firms[0].Change);
        firms = [weak with { LossMonths = 2 }];
        DefenseIndustryMarket.Resolve(firms, .1);
        Assert.Null(firms[0].Change);
        firms = [weak];
        DefenseIndustryMarket.Resolve(firms, .1);
        Assert.Equal("Bankrupt", firms[0].Change);
        Assert.Equal(0, firms[0].Capacity);
    }
}
