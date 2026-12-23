using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CampaignReviewCountsTheGuardAtItsLandingAndNeverAtBothEnds()
    {
        var lift = new OverseasLift("airport", "departure", 0, 100, 0) { LandingBattle = "watch" };
        var unit = new ArmyFormation("guard", "US-GA", MilitaryBranch.Land, 100,
            Mission: new("transport", "GUM", true, lift));
        Assert.Equal("GUM", OverseasCalendar.DefendedRegion(unit));
        Assert.Null(OverseasCalendar.DefendedRegion(unit with
        { Mission = unit.Mission! with { Lift = lift with { Remaining = 2 } } }));
        Assert.Null(OverseasCalendar.DefendedRegion(unit with
        { Mission = unit.Mission! with { Lift = lift with { Returning = true } } }));
        Assert.Equal("US-GA", OverseasCalendar.DefendedRegion(unit with { Mission = null }));
    }

    [Fact]
    public void CampaignReviewCorridorIsBoundToOneLiveFrontAndEndsOnWithdrawal()
    {
        var world = February.Value;
        var date = world.Date;
        var guest = new WarPartner("IND", "RUS", "RUS", date, "Joint declaration", true);
        var host = new WarPartner("BRA", "RUS", "RUS", date, "Joint declaration", true);
        var battle = new BattleState("sector", "FR-GF", "FRA", date, 0, 0, 0, 0, [0],
            LocalParties: new("BRA", "FRA"));
        var war = new DisputeState("war", "", "RUS", "FRA", "", "", 0, 0, date, null, null, "",
            [battle], Initiator: "RUS", Partners: [guest, host]);
        MovementDay Day(DisputeState w, int score = 0)
        {
            var state = world.Security! with
            {
                Disputes = [w],
                DefensePacts = [],
                DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                    .Add(BilateralDiplomacy.Key("IND", "BRA"), new(score, score))
            };
            return new(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        }
        var today = Day(war);
        Assert.True(today.CanReinforce("IND", "BRA", battle.Id));
        Assert.Null(today.Permission("IND", "BRA", false, null));
        Assert.Null(today.Permission("IND", "BRA", false, null, "other"));
        Assert.Null(today.Permission("IND", "BRA", true, null, battle.Id));
        Assert.False(today.CanReinforce("IND", "BRA", "other"));
        Assert.True(today.CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war, -30).CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war with { Partners = [guest, host with { LeftOn = date }] }).CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war with { Battles = [battle with { CeasefireUntil = date.AddDays(1) }] })
            .CanReinforce("IND", "BRA", battle.Id));
        Assert.False(MovementDay.JointCorridor(war, "IND", "FRA", date));
        Assert.False(MovementDay.JointCorridor(war, "IND", "BRA", date.AddDays(-1)));
    }

    [Fact]
    public void CampaignReviewMaintainsIslandWatchThroughGapsInIntelligence()
    {
        var world = February.Value;
        var state = world.Security!;
        var date = world.Date;
        var h = new ConflictHistory(date.AddDays(-10), date, "Fighting", 8, 0, 1, 0, 20, 20, 30, [], [],
            SeaContactDays: 4, LastSeaContact: date);
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, date.AddDays(-10),
            null, null, "", [], Campaign: new("war", "USA", ["RUS"], [], []), Initiator: "RUS", Chronicle: h);
        var force = state.Defense.Single(f => f.CountryId == "USA") with { AirCampaign = null, Governance = null };
        var calendar = new OverseasCalendar(Scenario);
        FormationFront[] Watch(DisputeState w)
        {
            var day = new MovementDay(Scenario, state with { Disputes = [w] }, world.Countries.ToDictionary(c => c.Id),
                date, null, null);
            return calendar.IslandAlerts(force, [w], day).ToArray();
        }
        var guard = Watch(war);
        Assert.Contains(guard, f => f.RegionId == "GUM");
        Assert.InRange(guard.Sum(f => f.Commitment), 0, .008001);
        Assert.Empty(Watch(war with { Chronicle = h with { LastSeaContact = date.AddDays(-46) } }));
        Assert.Empty(Watch(war with { PeaceOn = date }));
        Assert.Contains(IslandDefence.Hubs(Scenario), h => h.Country != "USA");
        Assert.True(WarStrategyCalendar.DefenceProgress(.1, .1, 100) < 80);
        Assert.True(WarStrategyCalendar.DefenceProgress(.1, .1, 0) > 99);
    }

    [Fact]
    public void CampaignReviewValuesAnOccupiedHubUntilControlIsRestored()
    {
        var world = February.Value;
        var state = world.Security!;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var strategy = new WarStrategyCalendar(Scenario);
        var start = Scenario.Start;
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, start, null, null, "",
            [], Initiator: "RUS");
        DisputeState Review(DisputeState current, DateOnly on, ImmutableArray<RegionalOccupation> zones) =>
            strategy.Review(current, state with { Disputes = [current], Occupations = zones }, countries,
                forces, on, ImmutableArray.CreateBuilder<WorldEvent>());
        var opened = Review(war, start, []);
        var landing = new BattleState("sector", "GUM", "USA", start.AddDays(1), 100, 20, 10, 10, [0],
            ClosedOn: start.AddDays(21));
        var zone = new RegionalOccupation("GUM", "USA", "RUS", war.Id, war.Id, landing.Id, start.AddDays(22));
        var occupied = Review(opened with { Battles = [landing] }, start.AddMonths(1), [zone]);
        var restored = Review(occupied, start.AddMonths(2), []);
        static WarObjective Goal(DisputeState w) =>
            w.Chronicle!.Strategy!.Members.Single(m => m.Country == "USA").Primary;
        Assert.Equal("Defend territory", Goal(occupied).Goal);
        Assert.InRange(Goal(occupied).Progress, 70, 79);
        Assert.Equal("Defend territory", Goal(restored).Goal);
        Assert.True(Goal(restored).Progress > 99);
    }

    [Fact]
    public void CampaignReviewLowSupportRequiresSustainedFailureAndNoSurvivalThreat()
    {
        Assert.True(WarStrategyCalendar.LostMandate(true, false, 2, .1, 20, 4, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, false, 1, .1, 20, 4, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, false, 2, .1, 20, 1, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, true, 4, .9, 20, 4, 50));
        Assert.False(WarStrategyCalendar.LostMandate(false, false, 2, .1, 20, 4, 20));
    }

    [Fact]
    public void CampaignReviewReservesCanReopenOnlyAfterRecovery()
    {
        var date = Scenario.Start.AddYears(1);
        var previous = CampaignAfterBattle(date, false, 40).Battles.Single();
        Assert.True(FieldOperations.Regrouped([previous], date, 10, 1));
        Assert.False(FieldOperations.Regrouped([previous], date, 10, 0));
        Assert.False(FieldOperations.Regrouped([previous], date, 60, 1));
        Assert.False(FieldOperations.Regrouped([previous with { ClosedOn = null }], date, 0, 1));
    }
}
