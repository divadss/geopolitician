using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static DisputeState Claim(string actor, string defender, string target, DateOnly date)
    {
        var mandate = DelegateFor(actor, actor) with { Primary = new("Territorial control", target, 75, 0) };
        var strategy = new WarStrategy(date, [mandate, DelegateFor(defender, defender)], []);
        var history = new ConflictHistory(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []) { Strategy = strategy };
        return new(actor + "-" + defender, "", actor, defender, "", "", 0, 0, date, null, null, "", [],
            Initiator: actor, Chronicle: history);
    }

    [Theory]
    [InlineData("MEX", "USA", "US-TX")]
    [InlineData("CAN", "USA", "US-MI")]
    [InlineData("USA", "MEX", "MX-BCN")]
    public void OpeningOrderRespectsTheMandateAndPreservesExistingCombat(string actor, string defender, string region)
    {
        var state = February.Value.Security!;
        var calendar = new OverseasCalendar(Scenario);
        var date = February.Value.Date;
        var war = Claim(actor, defender, region, date);
        var result = calendar.OpeningOrder(war, state, date.AddDays(1));
        var order = Assert.Single(result.Battles);
        Assert.Equal(region, order.RegionId);
        Assert.Equal(0, order.ActiveDays);
        Assert.Null(order.Line);
        var active = war with { Battles = [order with { RegionId = "other", ActiveDays = 1 }] };
        Assert.Same(active, calendar.OpeningOrder(active, state, date));
        var buffered = state with { BufferRegions = [region] };
        Assert.Same(war, calendar.OpeningOrder(war, buffered, date));
    }

    [Fact]
    public void IndependentClaimantsCannotBeAbsorbedByALandlockedExpedition()
    {
        var state = February.Value.Security!;
        var date = February.Value.Date;
        var calendar = new OverseasCalendar(Scenario);
        var a = Claim("AFG", "USA", "US-ME", date);
        var b = Claim("CZE", "USA", "US-ME", date);
        var c = Claim("JPN", "USA", "GUM", date);
        var wars = calendar.Link([a, b, c], state, date, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.All(wars.Take(2), w => Assert.Equal(w.Initiator, Assert.Single(w.Campaign!.Initiators)));
        Assert.Equal("GUM", Assert.Single(wars[2].Battles).RegionId);
        Assert.Empty(wars[0].Battles);
    }

    [Fact]
    public void SharedCommandUsesADeployableFleetInEitherListOrder()
    {
        var world = February.Value;
        var calendar = new OverseasCalendar(Scenario);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var campaign = new OverseasCampaign("shared", "USA", ["AFG", "JPN"], [], []);
        var inland = Claim("AFG", "USA", "GUM", world.Date) with { Campaign = campaign };
        var fleet = Claim("JPN", "USA", "GUM", world.Date) with { Campaign = campaign };
        foreach (var list in new DisputeState[][] { [inland, fleet], [fleet, inland] })
        {
            var group = Assert.Single(list.GroupBy(w => w.Campaign!.Id));
            Assert.Equal("JPN", calendar.SelectLead(group, forces).Initiator);
        }
        var assigned = fleet with { Campaign = campaign with { Theatre = new("GUM") } };
        Assert.Same(assigned, OverseasCalendar.Command([inland, assigned]));
    }

    [Fact]
    public void CompetingOrAbandonedClaimsDoNotKeepVictoryPoints()
    {
        var state = February.Value.Security!;
        var date = February.Value.Date;
        var war = Claim("JPN", "USA", "GUM", date);
        var won = new BattleState("victory", "GUM", "USA", date, 100, 5, 0, 0, [100], ClosedOn: date);
        var zone = new RegionalOccupation("GUM", "USA", "JPN", war.Id, war.Id, won.Id, date);
        war = war with { Battles = [won] };
        var held = state with { Occupations = [zone], ContestedControl = null };
        var taken = WarStrategyCalendar.RefreshControl(war, held, date.AddDays(1));
        Assert.True(WarStrategyCalendar.Secured(taken));
        var disputed = held with { ContestedControl = [new("GUM", date, [new("JPN", war.Id, war.Id), new("CHN", "second", "second")])] };
        Assert.False(WarStrategyCalendar.Secured(WarStrategyCalendar.RefreshControl(taken, disputed, date.AddDays(2))));
        var lost = WarStrategyCalendar.RefreshControl(taken, held with { Occupations = [] }, date.AddDays(2));
        Assert.Equal(0, lost.Chronicle!.Strategy!.Members[0].Primary.Progress);
        var third = held with { Occupations = [zone with { Controller = "CHN" }] };
        Assert.False(WarStrategyCalendar.Secured(WarStrategyCalendar.RefreshControl(taken, third, date.AddDays(2))));
    }

    [Fact]
    public void UnreachableObjectivesAreReviewedEvenWithZeroContactDays()
    {
        var world = February.Value;
        var state = world.Security!;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var calendar = new WarStrategyCalendar(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = Claim("CZE", "USA", "US-ME", Scenario.Start);
        var reviews = 0;
        for (var day = 1; day <= 225; day++)
        {
            var date = Scenario.Start.AddDays(day);
            war = calendar.Review(war, state, countries, forces, date, events);
            var council = war.Chronicle!.Strategy!;
            if (council.Reviewed == date) reviews++;
            var claim = council.Members.Single(m => m.Country == "CZE");
            if (reviews == 1) Assert.Equal(1, claim.StalledMonths);
            if (day == 225) Assert.Equal("Limited action", claim.Primary.Goal);
            Assert.Equal(0, war.Chronicle.Days);
            Assert.Null(war.PeaceOn);
        }
        Assert.InRange(reviews, 6, 9);
    }

    [Fact]
    public void OverseasCallupsExcludeWaitingAndPausedWavesAndCreditExistingReservists()
    {
        var wave = new TheatreBudget("expedition", "Major", 90000, 30000, 0, [], 0, null,
            Assigned: 8000, Waiting: 3000, Travelling: 2000, Front: 3000);
        var plan = new ForceBudget(100000, 50000, 0, 90000,
            [wave, wave with { War = "paused", Interruption = "Ceasefire" }]);
        Assert.Equal(3000, MilitaryAccounting.ExpeditionCallups(plan, 2000, 20000));
        Assert.Equal(0, MilitaryAccounting.ExpeditionCallups(plan, 5000, 20000));
        Assert.Equal(600, MilitaryAccounting.ExpeditionCallups(plan, 2000, 600));
        Assert.Equal(0, MilitaryAccounting.ExpeditionCallups(plan with { Theatres = [] }, 0, 20000));
    }

    [Fact]
    public void ABlockedClaimRequiresNoProgressOrDeploymentAndFleetScreensAreFinite()
    {
        var aim = new WarObjective("Territorial control", "X", 75, 0);
        Assert.True(WarStrategyCalendar.BlockedClaim(true, aim, Scenario.Start, Scenario.Start.AddDays(90), 0, false, false));
        Assert.False(WarStrategyCalendar.BlockedClaim(true, aim, Scenario.Start, Scenario.Start.AddDays(90), 0, true, false));
        Assert.False(WarStrategyCalendar.BlockedClaim(true, aim, Scenario.Start, Scenario.Start.AddDays(90), 0, false, true));
        Assert.False(WarStrategyCalendar.BlockedClaim(true, aim, Scenario.Start, Scenario.Start.AddDays(10), 0, false, false));
        Assert.Equal(0, OverseasCalendar.Patrols(0));
        Assert.Equal(1, OverseasCalendar.Patrols(1));
        Assert.Equal(4, OverseasCalendar.Patrols(20));
        var group = new ArmyFormation("home", "R", MilitaryBranch.Land, 1000);
        Assert.Equal(.4, OverseasCalendar.ExpeditionReserve(group, .4));
        Assert.Equal(.2, OverseasCalendar.ExpeditionReserve(group with { ServiceType = "Mobilized" }, .4));
    }
}
