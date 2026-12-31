using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("SVK", "SK-NI")]
    public void NationalOppositionCannotCreateAStateForAnUnrelatedLocalMovement(string country, string area)
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        var date = opening.Date.AddDays(1);
        var parent = opening.Countries.Single(c => c.Id == country);
        var politics = parent.Politics!;
        var troubled = parent with { Politics = politics with { Power = politics.Power with { Stability = 12, Legitimacy = 15 } } };
        var national = new CivilConflict(country, "domestic", country, opening.Date, opening.Date, "Challenger",
            CivilTransition.Change, 15, 70, CivilTransition.CivilWar,
            [new(area, 82, 0, 60, 75, 35, 40, 35)], 2, 0);
        var government = new RegionalMovement("REG-" + area, country, area, area, .4, .4, .2, .2, .6,
            78, .05, 79, 6, "Insurgency", null, 0, 180, 0, LocalRevenueUsd: 5);
        var month = opening.International ?? new(opening.Date, null, [], [], [], [], [], [], []);
        WorldState Review(string network, RegionalMovement? prior) => engine.ReviewConstitution(opening with
        {
            Date = date,
            Countries = opening.Countries.Replace(parent, troubled),
            Security = opening.Security! with { CivilConflicts = [national] },
            International = month with { Factions = [new(network, country, area, .82, 0, null, false)] },
            Constitution = new([], [], []) { Order = TerritorialOrder.Empty with { Movements = prior == null ? [] : [prior] } }
        });

        var first = Review("civil-" + country, null);
        Assert.DoesNotContain(first.Constitution!.States, s => s.Parent == country);
        Assert.DoesNotContain(first.Constitution.Order!.Movements, m => m.Region == area && m.Control > 0);
        Assert.Contains(first.International!.Factions, f => f.Region == area && f.Control == .82);

        var local = "local-" + area;
        var recent = Review(local, null);
        Assert.DoesNotContain(recent.Constitution!.States, s => s.Parent == country);
        Assert.Contains(recent.Constitution.Order!.Movements, m => m.Region == area && m.Control >= 82);
        foreach (var unqualified in new[]
        {
            government with { Support = 20 }, government with { Years = 1 }, government with { Control = 49 },
            government with { Autonomy = .1, LocalRevenueUsd = 0, Defectors = 0 }
        })
            Assert.DoesNotContain(Review(local, unqualified).Constitution!.States, s => s.Parent == country);
        var successor = Assert.Single(Review(local, government).Constitution!.States, s => s.Parent == country);
        Assert.Equal(area, Assert.Single(successor.Regions));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void DefectionsAffectTheGarrisonInReachOfEachMovement(string country)
    {
        var force = new DefenseState(country, 10000, 0, 10, 85, Composition: new([],
            [new("north", MilitaryBranch.Land, 1000), new("south", MilitaryBranch.Land, 8500)], 500, "test", default),
            RegionalStaff: [new("north", MilitaryBranch.Joint, 500)]);
        var local = new Faction("group", country, "north", .6, .4, null, false);
        var second = local with { Region = "south", Defection = .2 };
        Assert.Equal(.06, WorldEngine.DefectionShare(force, [local]), 12);
        Assert.Equal(.23, WorldEngine.DefectionShare(force, [second, local, local]), 12);
        Assert.Equal(0, WorldEngine.DefectionShare(force, [local with { Host = "other" }]));
        Assert.Equal(0, WorldEngine.DefectionShare(force, [local with { Region = "vacated" }]));
        Assert.Equal(0, WorldEngine.DefectionShare(force with { ActivePersonnel = 0 }, [local]));
        Assert.Equal(0, WorldEngine.DefectionShare(force, []));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("THA")]
    public void RebellionPressureCountsEachExposedDistrictOnceAndExcludesFrozenClaims(string id)
    {
        var regions = RegimeCountry(id).Politics!.Regions;
        var local = new RegionalClaim(regions[0].Id, "first", .3, LocalRule.Rival);
        var signals = new PoliticalSignals(Rebellion: true, Claims: [
            local, local with { Authority = "second" },
            new(regions[1].Id, "third", .9, LocalRule.Rival, Fighting: false),
            new(regions[^1].Id, "neighbour", 1, LocalRule.Foreign)]);
        var share = Math.Max(1d, regions[0].Eligible) / regions.Sum(r => Math.Max(1d, r.Eligible));
        Assert.Equal(share, RegionalAuthority.RebellionExposure(regions, signals), 12);
        Assert.Equal(0, RegionalAuthority.RebellionExposure(regions, signals with { Rebellion = false }));
        Assert.Equal(0, RegionalAuthority.RebellionExposure(regions, signals with { Claims = [local with { Fighting = false }] }));
        Assert.Equal(1, RegionalAuthority.RebellionExposure(regions, signals with { Claims = default }));
        var national = signals with { Claims = [.. regions.Select(r => local with { Region = r.Id })] };
        Assert.Equal(1, RegionalAuthority.RebellionExposure(regions, national));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("THA")]
    public void TerritorialAuthorityWeightsARebelVictoryByPopulationAndRemovesLostClaims(string id)
    {
        var c = RegimeCountry(id);
        var regions = c.Politics!.Regions;
        var small = regions.MinBy(x => x.Eligible)!;
        var signals = new PoliticalSignals(Rebellion: true, RebelProgress: 100, RebelsWon: true, Challenger: "movement",
            Claims: [new(small.Id, "movement", 1, LocalRule.Rival)]);
        var narrow = ReviewOrder(c, signals);
        var order = narrow.Institutions!.Government!;
        Assert.NotEqual(Interim, order.Authority);
        Assert.True(order.RivalControl < 20);
        var disputed = Assert.Single(order.Districts);
        Assert.Equal(small.Id, disputed.Region);
        Assert.Equal("movement", disputed.Authority);
        Assert.True(RegimeCalendar.WorkCapacity(narrow, small.Id) < RegimeCalendar.WorkCapacity(narrow));
        Assert.Equal(RegimeCalendar.WorkCapacity(narrow), RegimeCalendar.WorkCapacity(narrow, "outside"));
        var local = RegimeCalendar.ProductionConstraints(narrow, small.Id, 0);
        Assert.Equal(1 - RegionalAuthority.Operations(disputed), local.Loss);
        Assert.Equal(local, RegimeCalendar.ProductionConstraints(narrow, small.Id, local.Loss / 2));
        Assert.Equal(.8, RegimeCalendar.ProductionConstraints(narrow, small.Id, .8).Loss);
        var strike = WithOrder(narrow, order with { StrikeMonths = 1 });
        var halted = RegimeCalendar.ProductionConstraints(strike, small.Id, .8);
        Assert.Equal(RegimeCalendar.WorkCapacity(strike), halted.Labour);
        Assert.True(halted.Labour < 1);
        Assert.Equal(.8, halted.Loss);
        var resolved = ReviewOrder(narrow, new());
        Assert.Empty(resolved.Institutions!.Government!.Districts);
        Assert.Equal(0, RegimeCalendar.ProductionConstraints(resolved, small.Id, 0).Loss);

        var broad = ReviewOrder(c, signals with
        {
            Claims = [.. regions.Select(r => new RegionalClaim(r.Id, "movement", .79, LocalRule.Rival))]
        }).Institutions!.Government!;
        Assert.Equal(Interim, broad.Authority);
        Assert.Equal("movement", broad.GoverningParty);
        Assert.Empty(broad.Districts);
    }

    [Fact]
    public void TerritorialAuthoritySettlesOnlyOneClaimAndKeepsLocalServicesWithinRevenue()
    {
        var country = RegimeCountry("CZE");
        var g = country.Institutions!.Government!;
        var region = country.Politics!.Regions[0];
        var claims = new PoliticalSignals(Claims: [
            new(region.Id, "west", .6, LocalRule.Rival),
            new(region.Id, "east", .6, LocalRule.Rival),
            new(region.Id, "south", .15, LocalRule.Rival),
            new("missing", "north", 1, LocalRule.Rival)]);
        var original = RegionalAuthority.Allocate(country, g, claims, g.Reviewed);
        var opposite = RegionalAuthority.Allocate(country, g, claims with { Claims = [.. claims.Claims.Reverse()] }, g.Reviewed);
        var one = Assert.Single(original);
        Assert.Equal("east", one.Authority);
        Assert.Equal(one, Assert.Single(opposite));
        var state = g with { Districts = original };
        var snapshot = JsonSerializer.Serialize(state, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<RegimeState>(snapshot, ScenarioLoader.JsonOptions);
        Assert.Equal(one, RegionalAuthority.Find(restored, region.Id));
        var budget = RegionalAuthority.Settle(one, 100, 25);
        Assert.Equal(60, budget.TaxBase, 10);
        Assert.Equal(15, budget.Retained, 10);
        Assert.Equal(0, budget.Unfunded);
        var scarce = RegionalAuthority.Settle(one, 12, 100);
        Assert.InRange(scarce.Retained, 0, 7.2);
        Assert.Equal(60 - scarce.Retained, scarce.Unfunded, 10);
        Assert.Equal(0, RegionalAuthority.Settle(one, -1, 200).Retained);
        Assert.Equal(0, RegionalAuthority.Settle(one, 200, -1).Retained);
        var administrations = RegionalAuthority.Allocate(country, state with { Authority = Collapse }, claims, g.Reviewed);
        Assert.Equal(country.Politics.Regions.Length, administrations.Length);
        Assert.Contains(administrations, item => item.Rule == LocalRule.Council);
        Assert.Equal(one, RegionalAuthority.Find(state, region.Id));
        Assert.True(RegionalAuthority.Operations(one with { Capacity = .3 }) <
            RegionalAuthority.Operations(one with { Capacity = .8 }));
    }

    [Fact]
    public void TerritorialAuthorityConsolidatesRealMonthlyTaxesOnceAndRestoresCentralControl()
    {
        var world = February.Value;
        var country = RegimeCountry("CZE");
        var at = world.Countries.IndexOf(country);
        var g = country.Institutions!.Government!;
        var region = country.Politics!.Regions.MaxBy(r => r.Eligible)!;
        var claims = new PoliticalSignals(Claims: [new(region.Id, "local", .8, LocalRule.Rival)]);
        var local = RegionalAuthority.Allocate(country, g, claims, world.Date);
        world = world with { Countries = world.Countries.SetItem(at, WithOrder(country, g with { Districts = local })) };
        var engine = new WorldEngine(Scenario);
        var end = world.Date.AddMonths(1);
        while (world.Date < end) world = engine.Advance(world, true);
        var budget = world.Countries[at].Budget!;
        var ledger = Assert.IsType<TerritorialAccounts>(budget.Local);
        var item = Assert.Single(ledger.Regions);
        var accounts = world.Regions.Single(r => r.Id == region.Id).Accounts!;
        Assert.True(item.Retained > 0);
        // A rival can divert centrally funded services, but municipal
        // levies already pay for local services outside the state budget.
        var localServices = accounts.Expenditure.LocalServices;
        Assert.True(localServices > 0);
        Assert.Equal(.8 * (accounts.Production.PublicServices - localServices), item.Services, 7);
        var allLocal = world.Regions.Where(r => Scenario.Countries[at].Regions.Any(d => d.Id == r.Id))
            .Sum(r => r.Accounts!.Expenditure.LocalServices);
        Assert.Equal(allLocal, world.Countries[at].PublicAccounts!.Months[^1].LocalServices, 7);
        Assert.Equal(budget.Revenue, budget.CentralRevenue + ledger.Revenue, 7);
        Assert.Equal(budget.PublicConsumption, budget.CentralConsumption + ledger.Services, 7);
        Assert.True(budget.CentralRevenue >= 0);
        Assert.True(budget.CentralConsumption >= 0);
        Assert.Empty(world.Countries[at].Institutions!.Government!.Districts);
        var initial = RegimeCountry("SOM");
        Assert.All(initial.Institutions!.Government!.Districts,
            area => Assert.NotNull(RegionalAuthority.Find(initial.Institutions.Government, area.Region)));
        Assert.NotEmpty(initial.Institutions.Government.Districts);
    }

    [Fact]
    public void TerritorialAuthorityUsesOpeningOppositionOnlyUnderTheSameIncumbentAndOrder()
    {
        var definition = Scenario.Countries.Single(c => c.Id == "AFG");
        var c = RegimeCountry(definition.Id);
        var opposition = WorldEngine.OpeningOpposition(definition, c);
        Assert.Equal("Northern Alliance", opposition?.Movement);
        Assert.Equal(opposition, WorldEngine.OpeningOpposition(definition with { Id = "other" }, c));
        Assert.Null(WorldEngine.OpeningOpposition(definition with { Authority = null }, c));
        Assert.Null(WorldEngine.OpeningOpposition(definition, WithOrder(c,
            c.Institutions!.Government! with { NewConstitution = true })));
        Assert.Null(WorldEngine.OpeningOpposition(definition, c with { NationalOffice = new(null, February.Value.Date, "Successor") }));
    }
}
