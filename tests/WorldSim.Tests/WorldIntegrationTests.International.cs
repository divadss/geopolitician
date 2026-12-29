using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState NextReview()
    {
        var world = February.Value;
        return world with { Date = world.Date.AddMonths(1), Events = [] };
    }

    [Fact]
    public void InternationalReviewIsMonthlyAndSurvivesLegacyAndCurrentSaves()
    {
        var w = February.Value;
        var review = Assert.IsType<InternationalMonth>(w.International);
        Assert.Equal(w.Date, review.Date);
        Assert.Same(w, InternationalReview.Close(Scenario, w));
        Assert.Equal(4, review.Rivers.Length);
        Assert.Equal(JsonSerializer.Serialize(review),
            JsonSerializer.Serialize(JsonSerializer.Deserialize<InternationalMonth>(JsonSerializer.Serialize(review))));
        var restored = InternationalReview.Close(Scenario, NextReview() with { International = null });
        Assert.NotNull(restored.International);
        Assert.All(restored.International.Rivers, r => Assert.InRange(r.Shortfall, 0, 1));
    }

    [Theory]
    [InlineData("TUV")]
    [InlineData("COK")]
    [InlineData("PLW")]
    [InlineData("VUT")]
    [InlineData("DMA")]
    public void InternationalReviewDoesNotTurnPoliceIntoAnArmy(string id)
    {
        var defense = February.Value.Security!.Defense.Single(d => d.CountryId == id);
        Assert.Equal(0, defense.ActivePersonnel);
        Assert.Equal(0, defense.Reserves);
        Assert.DoesNotContain(February.Value.International!.Missions, m => m.Contributor == id);
    }

    [Fact]
    public void InternationalReviewFreezesAssetsWithoutCreatingMoneyOrSellingFrozenFunds()
    {
        const string id = "CAN";
        var w = NextReview();
        var mandate = new OrganizationAction("UN", id, w.Date, "Investment sanctions");
        var restricted = InternationalReview.Close(Scenario, w with { Organizations = new([mandate], [], null, null, null) });
        var country = restricted.Countries.Single(c => c.Id == id);
        var fx = country.EconomyReport!.External;
        Assert.True(country.Exposure?.PaymentBlock > 0);
        Assert.True(fx.FrozenUsd > 0);
        Assert.Equal(w.Countries.Single(c => c.Id == id).EconomyReport!.External.ReservesUsd, fx.ReservesUsd);
        var accession = EconomicFinance.JoinCurrencyArea(fx with { ImportsUsd = .01 }, null);
        Assert.True(accession.ReservesUsd >= fx.FrozenUsd);
        Assert.Equal(fx.ReservesUsd, fx.LiquidUsd + fx.FrozenUsd!.Value, 7);
        var lifted = InternationalReview.Close(Scenario, restricted with { Date = w.Date.AddMonths(1), Organizations = null });
        var after = lifted.Countries.Single(c => c.Id == id).EconomyReport!.External;
        Assert.Null(after.FrozenUsd);
        Assert.Equal(fx.ReservesUsd, after.LiquidUsd);
        Assert.Contains(lifted.Events, e => e.Type == "assets_released" && e.CountryId == id);
    }

    [Fact]
    public void InternationalReviewDiplomacyRequiresSustainedCalmAndCanRelapse()
    {
        DiplomaticChannel? state = InternationalReview.Channel("A", "B", null, true, 0, false, false);
        Assert.Equal("severed", state!.Stage);
        for (var month = 1; month <= 12; month++)
        {
            state = InternationalReview.Channel("A", "B", state, false, -20, false, true);
            Assert.Equal(month < 6 ? "severed" : month < 12 ? "talks" : "restored", state!.Stage);
        }
        Assert.Equal("recalled", InternationalReview.Channel("A", "B", state, false, 5, true, false)!.Stage);
        Assert.Equal("severed", InternationalReview.Channel("A", "B", state, true, 5, false, true)!.Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InternationalReviewOfSharedNetworkKeepsLocalJurisdictionAndPaysForMissions(bool supplement)
    {
        var w = NextReview();
        Faction Branch(string id) => new("network", id, Scenario.Countries.Single(c => c.Id == id).Regions[0].Id,
            .80, .2, null, false);
        // The two hosts cannot fund their own international missions. Give the
        // potential contributors a discretionary balance and a civilian mandate.
        w = w with
        {
            International = w.International! with { Factions = [Branch("CAN"), Branch("USA")] },
            Countries = [.. w.Countries.Select(c => c.Budget == null ? c : c with
            {
                Budget = c.Budget with { Cash = c.Budget.StabilizationFund + (supplement ? 1_000_000 : 0) },
                GovernmentSupport = 75
            })],
            Security = w.Security! with
            {
                Defense = [.. w.Security.Defense.Select(f => f with { Readiness = 80, Governance = null, LastMonthlySpending = 1_000_000 })]
            }
        };
        var closed = InternationalReview.Close(Scenario, w);
        var review = closed.International!;
        Assert.Equal(2, review.Factions.Count(f => f.Network == "network" && f.Proclaimed));
        Assert.Equal(review.Factions.Length, review.Factions.DistinctBy(f => f.Region).Count());
        Assert.Equal(w.Constitution, closed.Constitution);
        Assert.Contains(review.Missions, m => m.Kind == "coalition");
        foreach (var group in review.Missions.GroupBy(m => m.Contributor))
        {
            var id = group.Key;
            var currency = Scenario.Countries.Single(c => c.Id == id).CurrencyId;
            var rate = w.Currencies.Single(c => c.Id == currency).UnitsPerDollar;
            var cost = group.Sum(m => m.CostUsd - m.OperationsUsd) * rate;
            Assert.InRange(group.Sum(m => m.OperationsUsd) * rate, 0, 2500.00001);
            if (!supplement) Assert.Equal(0, cost, 6);
            else Assert.True(cost > 0);
            var before = w.Countries.Single(c => c.Id == id).Budget!;
            var after = closed.Countries.Single(c => c.Id == id).Budget!;
            Assert.True(group.Sum(m => m.Personnel) <= w.Security!.Defense.Single(f => f.CountryId == id).ActivePersonnel / 100);
            Assert.Equal(before.Cash - cost, after.Cash, 5);
            Assert.Equal(before.ExternalGrantsPaid + cost, after.ExternalGrantsPaid, 5);
        }
    }

    [Fact]
    public void InternationalReviewHealthShockAffectsRealSettlementAndRecedes()
    {
        var w = NextReview();
        var inputs = w.International! with { Pandemic = new("JPN", 3, .7) };
        var shock = InternationalReview.Close(Scenario, w with { International = inputs });
        Assert.True(shock.Countries.Count(c => c.Exposure?.Illness > 0) > 160);
        Assert.True(shock.Countries.Single(c => c.Id == "JPN").Exposure?.Restrictions > 0);
        var quiet = InternationalReview.Close(Scenario, w with
        {
            International = inputs with { Pandemic = new("JPN", 30, .046) }
        });
        Assert.Null(quiet.International!.Pandemic);
        Assert.Contains(quiet.Events, e => e.Type == "pandemic_end");
        var engine = new WorldEngine(Scenario);
        WorldState Close(WorldState state)
        {
            var next = state.Date.AddMonths(1);
            while (state.Date < next) state = engine.Advance(state, true);
            return state;
        }
        var normal = Close(February.Value);
        var changed = Close(February.Value with
        {
            Countries = [.. February.Value.Countries.Select(c => c with { Exposure = new(Illness: .8, Restrictions: .7) })]
        });
        Assert.True(changed.Regions.Sum(r => r.RealOutput) < normal.Regions.Sum(r => r.RealOutput));
        Assert.True(changed.Tourism!.Flows.Sum(f => (long)f.OvernightTrips) < normal.Tourism!.Flows.Sum(f => (long)f.OvernightTrips));
        WorldHealth.Validate(changed);
    }

    [Fact]
    public void InternationalReviewChipCapacityStartsIn2000AndRespondsToInvestment()
    {
        var w = NextReview();
        var initial = w.International!.Chips!.Value;
        Assert.Equal(1, initial.Sum(p => p.Share), 8);
        Assert.Equal(.19, initial.Single(p => p.Country == "USA").Share, 8);
        Assert.Equal(.22, initial.Single(p => p.Country == "TWN").Share, 8);
        Assert.Equal(.02, initial.Single(p => p.Country == "CHN").Share, 8);
        var china = w.Countries.Single(c => c.Id == "CHN");
        ChipCapacity Close(double funding)
        {
            var nation = china with { Development = china.Development! with { InvestmentShare = funding } };
            var review = InternationalReview.Close(Scenario, w with { Countries = w.Countries.Replace(china, nation) });
            var plants = review.International!.Chips!.Value;
            Assert.Equal(1, plants.Sum(p => p.Share), 8);
            return plants.Single(p => p.Country == "CHN");
        }
        var slow = Close(.05);
        var fast = Close(.35);
        Assert.True(fast.Projects > slow.Projects);
        Assert.InRange(fast.Share - slow.Share, 1e-10, .001);
        var early = china.Development! with { Milestones = [] };
        var modern = early with { Milestones = [new("Industrial automation", w.Date), new("Mobile internet", w.Date)] };
        Assert.True(InternationalReview.DigitalDemand(early) < InternationalReview.DigitalDemand(modern));
    }

    [Fact]
    public void InternationalReviewReplacementOrdersRequireFinancingAndRespectAvailableStock()
    {
        var world = February.Value;
        var importer = world.Countries.Single(c => c.Id == "JPN");
        var engine = new WorldEngine(Scenario);
        OtherTrade Orders(double reserve)
        {
            var country = importer with
            {
                Exposure = new(TechnologyGap: .30),
                Development = importer.Development! with
                {
                    InputReserve = reserve,
                    Stocks = importer.Development.Stocks! with
                    {
                        ClosingUsd = reserve * importer.Development.Stocks.DemandUsd,
                        StrategicUsd = 0,
                        Days = reserve * 31
                    }
                }
            };
            var state = world with { Countries = world.Countries.Replace(importer, country) };
            while (state.Date < world.Date.AddMonths(1)) state = engine.Advance(state, true);
            WorldHealth.Validate(state);
            return state.Countries.Single(c => c.Id == importer.Id).EconomyReport!.External.Other!;
        }
        var depleted = Orders(0);
        var stocked = Orders(.5);
        var orders = depleted.Orders!;
        Assert.True(orders.RequestedUsd > stocked.Orders!.RequestedUsd);
        Assert.True(orders.RequestedUsd >= orders.FundedUsd && orders.FundedUsd >= orders.ApprovedUsd);
        Assert.True(orders.ApprovedUsd + 1e-6 >= orders.MatchedUsd && orders.MatchedUsd + 1e-6 >= depleted.Purchases);
        Assert.True(depleted.Inputs / depleted.Purchases > stocked.Inputs / stocked.Purchases);
    }

    [Fact]
    public void InternationalReviewEscortsReduceRiskWithoutDuplicatingCapacity()
    {
        var w = February.Value;
        SeaPassages Market(double protection) => new(w.Date, new Dictionary<string, double>(), 42,
            w.International! with { Shipping = [new("Hormuz", .8, protection)] });
        var risk = Market(0);
        var guarded = Market(1);
        var from = SeaPassages.Basin.Gulf;
        var to = SeaPassages.Basin.Indian;
        var guardedCopy = new SeaPassages(guarded);
        var a = risk.Book(from, to, 5000).Single();
        var b = guarded.Book(from, to, 5000).Single();
        Assert.True(a.Slots < b.Slots);
        Assert.True(a.Insurance / a.Slots > b.Insurance / b.Slots);
        Assert.Equal(b.Fees, guarded.Report().Sum(p => p.FeesUsd), 7);
        Assert.Equal(b.Insurance, guardedCopy.Book(from, to, 5000).Single().Insurance);
        Assert.Empty(guarded.Book(from, to, 1));
    }
}
