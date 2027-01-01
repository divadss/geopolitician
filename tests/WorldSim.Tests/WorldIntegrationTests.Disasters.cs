using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void DisasterFrontsFollowRiversAndIgnorePoliticalBoundaries()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.SeedDisaster(February.Value, "CZ-31", "flood", 1);
        var waves = world.Disasters!.Pending.Where(w => w.Incident.EndsWith("/flood/CZ-31", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["CZ-31", "CZ-10", "CZ-20", "CZ-42", "DE-SN"], waves.Take(5).Select(w => w.Region));
        Assert.Equal(waves.Length, waves.DistinctBy(w => w.Region).Count());
        Assert.True(waves[4].Date > waves[1].Date);
        Assert.True(waves[4].Strength < waves[1].Strength);
        Assert.DoesNotContain(world.Disasters.History, h => h.Incident == waves[0].Incident);
        var saved = JsonSerializer.Serialize(world.Disasters);
        Assert.Equal(saved, JsonSerializer.Serialize(JsonSerializer.Deserialize<DisasterBook>(saved)));
    }

    [Fact]
    public void DisasterTsunamiRequiresStrongCoastalOffshoreShock()
    {
        var engine = new WorldEngine(Scenario);
        bool Waves(string region, double intensity, bool sea) =>
            engine.SeedDisaster(February.Value with { Disasters = null }, region, "quake", intensity, sea)
                .Disasters!.Pending.Any(w => w.Kind == "tsunami");
        Assert.True(Waves("JP-04", .99, true));
        Assert.True(Waves("ID-AC", .99, true));
        Assert.False(Waves("JP-04", .99, false));
        Assert.False(Waves("JP-04", .55, true));
        Assert.False(Waves("CZ-10", .99, true));
        Assert.InRange(engine.RegionalHazardRisk("CZ-10"), .01, 100);
    }

    [Fact]
    public void DisasterFatalitiesAndCapitalAreBookedOnlyOnce()
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        var state = engine.SeedDisaster(opening, "HT-OU", "quake", .98);
        var hit = engine.Advance(state, true);
        var region = hit.Regions.Single(r => r.Id == "HT-OU");
        Assert.True(region.Hazard?.Deaths > 0);
        Assert.True(region.FoodStock < opening.Regions.Single(r => r.Id == region.Id).FoodStock);
        var carry = CivilProtection.Carry(region.Hazard!, opening.Date.AddMonths(1))!;
        Assert.Equal(0, carry.Damage);
        Assert.Equal(0, carry.Deaths);
        Assert.Equal(0, carry.FoodLost);
        Assert.True(carry.Homeless < region.Hazard!.Homeless);
        Assert.Null(CivilProtection.Carry(carry, carry.Until.AddDays(1)));
        var end = opening.Date.AddMonths(1);
        while (hit.Date < end) hit = engine.Advance(hit, true);
        var settled = hit.Regions.Single(r => r.Id == region.Id);
        Assert.True(settled.Accounts!.DisasterCapitalLoss > 0);
        Assert.True(settled.District!.Damage > 0);
        Assert.True(settled.Infrastructure!.TotalLoss >= settled.Accounts.DisasterCapitalLoss);
        var balances = hit.Security!.VitalBalances!.Value.Single(b => b.RegionId == region.Id);
        var before = opening.Security!.VitalBalances!.Value.Single(b => b.RegionId == region.Id);
        Assert.True(balances.TotalOrdinaryDeaths - before.TotalOrdinaryDeaths >= region.Hazard.Deaths);
    }

    [Fact]
    public void DisasterRoutesDoNotLeakIntoUnrelatedWatersheds()
    {
        var world = February.Value with { Disasters = null };
        var engine = new WorldEngine(Scenario);
        var flood = engine.SeedDisaster(world, "US-MN", "flood", 1).Disasters!.Pending;
        Assert.Contains(flood, w => w.Region == "US-LA");
        Assert.DoesNotContain(flood, w => w.Region == "US-AL");
        var upstream = engine.SeedDisaster(world, "PK-GB", "flood", 1).Disasters!.Pending;
        Assert.Contains(upstream, w => w.Region == "PK-SD");
        Assert.DoesNotContain(upstream, w => w.Region == "IN-UP");
    }

    [Theory]
    [InlineData(193)]
    [InlineData(827)]
    public void DisasterCycloneReachesNeighbouringCoastAndRespectsInlandBoundary(int seed)
    {
        var world = February.Value with { Disasters = null, Date = Scenario.Start };
        var engine = new WorldEngine(Scenario with { EventSeed = seed });
        var track = engine.SeedDisaster(world, "US-LA", "cyclone", .97).Disasters!.Pending;
        Assert.Contains(track, w => w.Region == "US-MS" && w.Kind == "cyclone" && w.Date > world.Date.AddDays(1));
        Assert.Contains(track, w => w.Region == "US-LA" && w.Kind == "surge");
        Assert.DoesNotContain(track, w => w.Region == "US-AR" && w.Kind == "surge");
    }

    [Fact]
    public void DisasterResponseHonoursTermAndSharesAvailableRescuers()
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "USA");
        var region = world.Regions.Single(r => r.Id == "US-LA") with { Hazard = null };
        var def = Scenario.Countries.Single(c => c.Id == country.Id).Regions.Single(r => r.Id == region.Id);
        var cell = new DisasterAtlas.Cell(true, false, false, true, .5, .1, .2, 1, def.Latitude, 1, false);
        var wave = new HazardWave("storm", world.Date, region.Id, "surge", .96);
        DisasterImpact Assess(string mode, int term) => CivilProtection.Assess(country with
        {
            Directives = new DomesticOrders(term) { DisasterResponse = mode }
        }, region, def, cell, wave, def.Population, 1, 2000, 240);
        var local = Assess("local", country.GovernmentTerm);
        var national = Assess("emergency", country.GovernmentTerm);
        Assert.Equal(0, local.Rescuers);
        Assert.Equal(240, national.Rescuers);
        Assert.True(national.Response > local.Response);
        Assert.True(national.Deaths <= local.Deaths);
        Assert.Equal(240, Assess("local", country.GovernmentTerm - 1).Rescuers);
    }

    [Fact]
    public void DisasterSeasonsReverseAndPreventionIsFunded()
    {
        var north = new DisasterAtlas.Cell(true, false, false, true, .5, .1, .2, 1, 21, 1, false);
        var south = north with { Latitude = -21 };
        Assert.Equal("cyclone", north.Draw(.005, 9, 1, 0));
        Assert.NotEqual("cyclone", south.Draw(.005, 9, 1, 0));
        Assert.Equal("cyclone", south.Draw(.005, 3, 1, 0));
        var reserve = CivilProtection.Settle(null, 0, 100, .25, .2, .8, 8);
        Assert.InRange(reserve.Paid, .01, 2);
        Assert.Equal(0, CivilProtection.Settle(null, 0, 100, .25, .2, .8).Paid);
    }
}
