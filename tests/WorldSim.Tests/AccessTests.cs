using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class AccessTests
{
    [Fact]
    public void TheKoreanEconomiesHaveIndependentScalesStocksAndMovement()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var north = scenario.Countries.Single(c => c.Id == "PRK");
        var regions = north.Regions.Select(r => r.Id).ToHashSet();
        var population = north.Regions.Sum(r => r.Population);
        var output = north.Regions.Sum(r => r.MonthlyOutputMillions) * 12;
        var rate = world.Currencies.Single(c => c.Id == north.CurrencyId).UnitsPerDollar;
        Assert.Equal(22807, output, 6);
        Assert.InRange(output * 1e6 / rate / population, 445, 452);
        Assert.InRange(north.OpeningDebtMillions / output, .63, .65);
        var ownership = north.Institutions!.Practice.Ownership.Industry;
        Assert.Equal(1, ownership.Total, 9);
        Assert.InRange(ownership.Private, 0, .05);
        Assert.Equal(3500, world.Regions.Where(r => regions.Contains(r.Id)).Sum(r => r.FoodStock), 6);
        Assert.True(north.Institutions.Practice.Axes.InternationalOpenness <
            scenario.Countries.Single(c => c.Id == "CHN").Institutions!.Practice.Axes.InternationalOpenness);
        var controls = world.Countries.Single(c => c.Id == north.Id).Access!;
        Assert.Equal(0, AccessModel.Permission(controls, null, false, -50));
        Assert.InRange(AccessModel.Permission(controls, null, false, 50), .00001, .01);
        Assert.Equal(1, AccessModel.Permission(null, null, false, 0));
        Assert.True(AccessModel.Permission(controls, controls, true, 0) > AccessModel.Permission(controls, null, false, 0));

        var deprivedMonths = 0;
        var aid = 0d;
        long visits = 0;
        for (var month = 0; month < 12; month++)
        {
            var previous = world;
            var through = world.Date.AddMonths(1);
            while (world.Date < through) world = engine.Advance(world, true);
            var nation = world.Countries.Single(c => c.Id == north.Id);
            var state = nation.Access!;
            var observation = nation.Development!.Observation;
            if (observation.Shortfall > 0) deprivedMonths++;
            Assert.InRange(state.Malnutrition, 0, 1);
            Assert.InRange(state.Fear, 0, 1);
            Assert.Equal(world.Migration!.Flows.Sum(f => (long)f.Moved),
                world.Migration.Regions.Sum(r => r.Arrivals));
            Assert.Equal(world.Migration.Regions.Sum(r => r.Departures), world.Migration.Regions.Sum(r => r.Arrivals));
            Assert.Equal(state.PoliticalExits, world.Migration.Flows
                .Where(f => f.FromCountryId == north.Id && f.Id.StartsWith("political-", StringComparison.Ordinal))
                .Sum(f => f.Moved));
            Assert.DoesNotContain(world.Migration.Flows, f => f.FromCountryId == north.Id &&
                f.Id.StartsWith("historical-net", StringComparison.Ordinal) && f.Moved > 0);
            visits += world.Tourism!.Flows.Where(f => f.CrossBorder && regions.Contains(f.FromRegionId))
                .Sum(f => f.OvernightTrips + f.DayTrips);
            static double InTransit(WorldState state) => (state.CivilTransport?.Maritime?.Afloat ?? [])
                .Where(b => b.Order.Relief && b.Order.Traffic == "food").Sum(b => b.Quantity);
            Assert.Equal(InTransit(previous) + world.Regions.Sum(r => r.Accounts!.Food!.AidSent),
                world.Regions.Sum(r => r.Accounts!.Food!.AidReceived) + InTransit(world), 6);
            foreach (var (before, after) in previous.Regions.Zip(world.Regions).Where(pair => regions.Contains(pair.First.Id)))
            {
                var food = after.Accounts!.Food!;
                aid += food.AidReceived;
                Assert.Equal(before.FoodStock + food.Harvest + food.Imports + food.AidReceived -
                    food.Exports - food.AidSent - food.Consumed - food.StorageLoss, after.FoodStock, 6);
            }
        }
        Assert.InRange(visits, 1, 15000);
        Assert.InRange(deprivedMonths, 1, 10);
        Assert.True(world.Countries.Single(c => c.Id == north.Id).Access!.Malnutrition > 0);
        Assert.True(aid > 0);

        // Identical settlement, different institutions. Reforms affect permits and
        // access to capital gradually without resetting past shortages.
        var current = world.Countries.Single(c => c.Id == north.Id);
        var institutions = current.Institutions!;
        var practice = institutions.Practice;
        var relaxed = practice.Axes with
        {
            CivilLiberties = 85,
            Competition = 80,
            MarketCoordination = 70,
            InternationalOpenness = 85
        };
        var reform = current with
        {
            Institutions = institutions with { Practice = practice with { Axes = relaxed } }
        };
        var zone = current.Access!.ZoneShare;
        var baseline = AccessModel.Close(north, current, world, zone)!;
        var opening = AccessModel.Close(north, reform, world, zone)!;
        Assert.InRange(opening.Exit, .8, baseline.Exit);
        Assert.True(opening.Exit < baseline.Exit);
        Assert.True(opening.Isolation < baseline.Isolation);
        Assert.True(opening.Planning < baseline.Planning);
        Assert.True(opening.FinancialAccess > baseline.FinancialAccess);
        Assert.Equal(baseline.Malnutrition, opening.Malnutrition);
    }
}
