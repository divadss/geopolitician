using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RecalledConvoyRetracesCompletedStagesAndDoesNotSailAnUnstartedLeg()
    {
        var lift = new OverseasLift("port", "dock", 25, 0, 18)
        {
            VoyageDays = 18,
            LandingBattle = "island",
            MarchedDays = 8,
            Approach = ["inland", "coast"]
        };
        var restored = JsonSerializer.Deserialize<OverseasLift>(JsonSerializer.Serialize(lift))!;
        var home = OverseasCalendar.Recall(restored);
        Assert.True(home.Returning);
        Assert.Null(home.Approach);
        Assert.Null(home.LandingBattle);
        Assert.Equal(8, home.Remaining);
        Assert.Equal(9, OverseasCalendar.Recall(lift with { RoadProgress = .3 }).Remaining);
        var loading = lift with { Approach = null, Loaded = 20 };
        Assert.Equal(8, OverseasCalendar.Recall(loading).Remaining);
        Assert.Equal(1, OverseasCalendar.Recall(loading with { MarchedDays = 0 }).Remaining);
        var sailing = loading with { Loaded = 125, Remaining = 15 };
        Assert.Equal(11, OverseasCalendar.Recall(sailing).Remaining);
        Assert.Equal(26, OverseasCalendar.Recall(sailing with { Remaining = 1, Unloaded = 12 }).Remaining);
        Assert.Equal(26, OverseasCalendar.Recall(sailing with { Remaining = 0 }).Remaining);
        var legacy = new OverseasLift("airport", "base", 10, 100, 0);
        Assert.DoesNotContain("MarchedDays", JsonSerializer.Serialize(legacy));
        Assert.Equal(3, OverseasCalendar.Recall(legacy).Remaining);
    }

    [Theory]
    [InlineData("GBR")]
    [InlineData("FRA")]
    public void ACancelledMarchDoesNotRestoreTheDetachmentUntilItGetsHome(string country)
    {
        var world = February.Value;
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == country);
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == country).Logistics!;
        var calendar = new OverseasCalendar(Scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var roster = ArmyFormations.For(force.Composition!);
        var group = roster.First(g => g.Branch == MilitaryBranch.Land && g.Mission == null && g.Movement == null);
        var lift = new OverseasLift("port", "dock", 10, 0, 20)
        {
            MarchedDays = 4,
            Approach = [group.Home],
            VoyageDays = 20
        };
        var away = group with { Mission = new("cancelled", group.Home, false, lift) };
        force = force with { Composition = force.Composition! with { Formations = roster.Replace(group, away) } };
        for (var n = 1; n <= 4; n++)
        {
            var day = new MovementDay(Scenario, state, countries, world.Date.AddDays(n), null, null);
            force = calendar.Move(force, [], day, policy, false, day.Date, events);
            var unit = ArmyFormations.For(force.Composition!).Single(g => g.Id == group.Id);
            Assert.Equal(group.Personnel, unit.Personnel);
            if (n < 4)
            {
                Assert.True(unit.Mission!.Lift!.Returning);
                Assert.Equal(4 - n, unit.Mission.Lift.Remaining);
            }
            else
            {
                Assert.Null(unit.Mission);
                Assert.Equal(day.Date.AddDays(2), unit.RestUntil);
            }
        }
    }

    [Fact]
    public void CampaignViabilityRequiresObservableProgressAndAllowsTimeForLoading()
    {
        var date = Scenario.Start;
        var queued = new OverseasLift("port", "port", 10, 0, 3) { OrderedOn = date };
        var unit = new ArmyFormation("u", "R", MilitaryBranch.Land, 50, Mission: new("w", "target", false, queued));
        Assert.False(CampaignViability.Advances(unit, date));
        Assert.False(CampaignViability.Stuck(queued, date.AddDays(13)));
        Assert.True(CampaignViability.Stuck(queued, date.AddDays(14)));
        var loading = queued with { Loaded = 20, AdvancedOn = date.AddDays(13) };
        var column = unit with { Mission = unit.Mission! with { Lift = loading } };
        Assert.True(CampaignViability.Advances(column, date.AddDays(13)));
        Assert.False(CampaignViability.Advances(column, date.AddDays(14)));
        Assert.False(CampaignViability.Stuck(loading, date.AddDays(40)));
        Assert.True(CampaignViability.Stuck(loading, date.AddDays(41)));
        Assert.False(CampaignViability.Stuck(loading with { Remaining = 0 }, date.AddYears(1)));
        Assert.False(CampaignViability.Stuck(loading with { Returning = true }, date.AddYears(1)));
    }

    [Fact]
    public void CampaignViabilityHighCostsAndLowSupportShortenPatience()
    {
        var weak = CampaignViability.Patience(60, 25, 80, 5, 40, 80, .5);
        var strong = CampaignViability.Patience(60, 75, 20, 45, 80, 10, .5);
        Assert.InRange(weak, 14, strong - 1);
        Assert.InRange(strong, weak + 1, 180);
        Assert.NotEqual(strong, CampaignViability.Patience(60, 75, 20, 45, 80, 10, .1));
    }

    [Theory]
    [InlineData("SVK")]
    [InlineData("BOL")]
    public void CampaignViabilityAnIdleMandateCanLapseButAnActualContactCancelsWithdrawal(string id)
    {
        var world = February.Value;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var calendar = new CampaignViability(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = Claim(id, "USA", "US-ME", world.Date);
        DisputeState Step(DisputeState w, DateOnly d) => calendar.Advance([w], world.Security!, countries, forces, d, events).Single();
        var talks = Step(war, world.Date.AddDays(120));
        Assert.NotNull(talks.Chronicle!.Operation!.Talks);
        var withdrawal = Step(talks, world.Date.AddDays(200));
        var op = withdrawal.Chronicle!.Operation!;
        Assert.NotNull(op.StandDown);
        Assert.True(CampaignViability.GroundClosed(withdrawal, id));
        Assert.False(CampaignViability.GroundClosed(withdrawal, "USA"));
        Assert.False(CampaignViability.Expired(op, op.On.AddDays(6)));
        Assert.True(CampaignViability.Expired(op, op.On.AddDays(7)));
        var active = Step(withdrawal with
        {
            Chronicle = withdrawal.Chronicle with
            { FirstContact = op.On, LastContact = op.On }
        }, op.On.AddDays(1));
        Assert.Null(active.Chronicle!.Operation!.StandDown);
        Assert.Equal(0, active.Chronicle.Operation.IdleDays);
        Assert.False(CampaignViability.GroundClosed(active, id));
        var survival = Step(withdrawal with
        {
            Chronicle = withdrawal.Chronicle with
            { Strategy = withdrawal.Chronicle.Strategy! with { Character = WarCharacter.Existential } }
        }, op.On.AddDays(7));
        Assert.Null(survival.Chronicle!.Operation!.StandDown);
    }

    [Theory]
    [InlineData("MEX", "USA", "US-TX", "MX-TAM")]
    [InlineData("IND", "PAK", "PK-PB", "IN-PB")]
    public void CampaignViabilityCounterattackKeepsBothFrontsEligible(string actor, string opponent,
        string target, string home)
    {
        var world = February.Value;
        var start = world.Date;
        var war = Claim(actor, opponent, target, start);
        var yesterday = start.AddDays(12);
        war = war with
        {
            Battles = [new("away", target, opponent, start, 0, 0, 0, 0, [0]) { ActiveDays = 10 },
                new("home", home, actor, yesterday, 0, 0, 0, 0, [0]) { ActiveDays = 1 }],
            Chronicle = war.Chronicle! with { FirstContact = start.AddDays(2), LastContact = yesterday }
        };
        var next = new CampaignViability(Scenario).Advance([war], world.Security!, world.Countries.ToDictionary(c => c.Id),
            world.Security!.Defense.ToDictionary(f => f.CountryId), yesterday.AddDays(1), ImmutableArray.CreateBuilder<WorldEvent>()).Single();
        Assert.False(CampaignViability.GroundClosed(next, actor));
        Assert.Null(next.Chronicle!.Operation!.StandDown);
    }

    [Fact]
    public void CampaignViabilityChartersRespectAircraftConservationAndReturnToProvider()
    {
        var fleet = new TransportFleet(36, 12, 4, 1, .2);
        var offered = JointLogistics.Scale(fleet, .2);
        var kept = JointLogistics.Scale(fleet, .8);
        Assert.InRange(offered.Seats + kept.Seats, fleet.Seats - 1, fleet.Seats);
        var pool = new AirliftPool(kept, [new("GBR", offered, false)], 0);
        Assert.Equal(kept.Seats + offered.Seats, pool.Room(new(0, false)));
        var registry = new JointLogistics();
        var source = February.Value.Security!.Defense.Where(f => f.CountryId is "CAN" or "GBR")
            .Select(f => f with { ReturningLift = null }).ToImmutableArray();
        registry.Book("GBR", new("airport", February.Value.Date.AddDays(10), 0, 0, "test") { AircraftSlots = 25 });
        var result = registry.Settle(source);
        Assert.Equal(25, Assert.Single(result.Single(f => f.CountryId == "GBR").ReturningLift!.Value).AircraftSlots);
        Assert.Null(result.Single(f => f.CountryId == "CAN").ReturningLift);
    }

    [Fact]
    public void CampaignViabilityPartnersRetainClaimsAndCanLeaveIndependently()
    {
        var world = February.Value;
        var countries = world.Countries.ToDictionary(c => c.Id, c => c with { GovernmentSupport = 75 });
        var state = world.Security! with { DefensePacts = [new("pact", "Pact", Scenario.Start, false, ["CAN", "GBR"], 90, [])] };
        var forces = state.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null });
        var date = world.Date.AddMonths(1);
        var first = Claim("CAN", "USA", "US-MI", world.Date);
        var second = Claim("GBR", "USA", "US-ME", world.Date);
        var calendar = new CampaignViability(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var joined = calendar.Advance([first, second], state, countries, forces, date, events);
        Assert.Equal("GBR", joined[0].Chronicle!.Operation!.Partner);
        Assert.Equal("CAN", joined[1].Chronicle!.Operation!.Partner);
        Assert.Equal("US-MI", WarStrategyCalendar.Target(joined[0], "CAN"));
        Assert.Equal("US-ME", WarStrategyCalendar.Target(joined[1], "GBR"));
        var remaining = calendar.Advance([joined[0], joined[1] with { PeaceOn = date }], state, countries, forces, date.AddDays(1), events);
        Assert.Null(remaining[0].Chronicle!.Operation!.Partner);
        Assert.Null(remaining[0].PeaceOn);
    }
}
