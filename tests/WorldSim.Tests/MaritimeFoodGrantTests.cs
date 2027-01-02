using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class MaritimeFoodGrantTests
{
    [Fact]
    public void JapanShipsOnlyWhatRemainsNeededAfterOrdinaryOrdersAndExistingAid()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var market = scenario.FoodMarket!;
        var grant = Assert.Single(market.MaritimeGrants);
        Assert.Equal(new DateOnly(2000, 5, 1), grant.FirstMonth);
        Assert.Equal(new DateOnly(2000, 8, 1), grant.FinalMonth);
        Assert.Equal(100_000 * 10_000d * 360 / 3_500_000_000, grant.MonthlyUnits * 4, 8);
        var route = market.Links.Single(l => l.FromRegionId == grant.FromRegionId && l.ToRegionId == grant.ToRegionId);
        var crossing = Assert.IsType<FoodCrossing>(route.Shipping);
        var receiving = scenario.Countries.Single(c => c.Id == "PRK").Regions.Select(r => r.Id).ToHashSet();
        Assert.True(receiving.SetEquals(grant.RecipientRegions));
        Assert.Contains(scenario.Countries.Single(c => c.Id == "JPN").Regions, r => r.Id == grant.FromRegionId);
        Assert.Empty(AutonomousWorld.Open(scenario).FoodMarket!.MaritimeGrants);
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var state = engine.Create();
        while (state.Date < new DateOnly(2000, 6, 1)) state = engine.Advance(state, true);
        // May is inside the window but its demand is still covered.
        Assert.Equal(0, state.Regions.Single(r => r.Id == grant.FromRegionId).Accounts!.Food!.AidSent);
        // Exercise an actual shortfall independently of the trade path.
        // Leave the donor a surplus and keep both commercial orders and
        // the three-month reserve protection in the settlement.
        var demand = market.Regions.Single(r => r.RegionId == grant.FromRegionId).MonthlyDemand;
        state = state with
        {
            Regions = [.. state.Regions.Select(r => receiving.Contains(r.Id) ? r with { FoodStock = 0 } :
                r.Id == grant.FromRegionId ? r with { FoodStock = 12 * demand + grant.MonthlyUnits } : r)]
        };
        var opening = state;
        var until = state.Date.AddMonths(1);
        while (state.Date < until) state = engine.Advance(state, true);

        var transfer = state.Regions.Single(r => r.Id == grant.FromRegionId).Accounts!.Food!.AidSent;
        Assert.True(transfer > 0 && transfer <= grant.MonthlyUnits);
        // Other donors also respond to the shortfall. Replay the same
        // settlement without this programme to isolate its contribution.
        var controlEngine = new WorldEngine(scenario with
        {
            ReferenceExperiment = true, FoodMarket = market with { MaritimeGrants = [] }
        });
        var control = opening;
        while (control.Date < until) control = controlEngine.Advance(control, true);
        var received = state.Regions.Zip(control.Regions)
            .Where(pair => receiving.Contains(pair.First.Id))
            .Select(pair => (Food: pair.First.Accounts!.Food!, Other: pair.Second.Accounts!.Food!.AidReceived)).ToArray();
        Assert.Equal(transfer, received.Sum(r => r.Food.AidReceived - r.Other), 7);
        var beneficiaries = received.Where(r => r.Food.AidReceived > r.Other).ToArray();
        Assert.True(beneficiaries.Length > 1);
        Assert.All(beneficiaries, r => Assert.Equal(0, r.Food.ClosingStock, 7));
        Assert.Contains(state.Events, e => e.Type == "aid_delivered" && e.CountryId == "PRK" && e.PartnerCountryId == "JPN");
        var commercial = state.FoodMarket!.Flows;
        var paid = commercial.Single(l => l.FromRegionId == grant.FromRegionId && l.ToRegionId == grant.ToRegionId);
        Assert.True(paid.Delivered + transfer <= paid.Capacity + 1e-8);
        var cargo = state.CivilTransport!.Movements.Where(m => m.Traffic == "food" &&
            m.FromTerminalId == crossing.FromPort && m.ToTerminalId == crossing.ToPort).Sum(m => m.Delivered);
        Assert.Equal(paid.Delivered + transfer, cargo, 7);
        Assert.All(state.CivilTransport.Terminals, t => Assert.True(t.Handled.Food <= t.Available.Food + 1e-8));

        // A commercial receipt can clear a prior booking. Outstanding
        // commercial cargo is distinct from the donor's relief shipment.
        static double AtSea(WorldState world, string region) => world.CivilTransport!.Maritime!.Afloat!.Value
            .Where(b => b.Order is { Traffic: "food", Relief: false } && b.Order.Region == region).Sum(b => b.Quantity);
        var previous = opening.Regions.ToDictionary(r => r.Id);
        var sold = commercial.ToLookup(f => f.FromRegionId);
        var bought = commercial.ToLookup(f => f.ToRegionId);
        foreach (var r in state.Regions.Where(r => r.Id == grant.FromRegionId || receiving.Contains(r.Id)))
        {
            var a = r.Accounts!.Food!;
            Assert.Equal(sold[r.Id].Sum(f => f.Delivered), a.Exports, 7);
            Assert.Equal(AtSea(opening, r.Id) + bought[r.Id].Sum(f => f.Delivered),
                a.Imports + AtSea(state, r.Id), 7);
            Assert.Equal(previous[r.Id].FoodStock + a.Harvest + a.Imports - a.Exports + a.AidReceived -
                a.AidSent - a.Consumed - a.StorageLoss, r.FoodStock, 7);
        }
    }
}
