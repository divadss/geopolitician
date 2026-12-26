using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FormationTravelDetoursAroundAnExtendedQueueButNeverABuffer()
    {
        var world = February.Value;
        var owners = ArmyFormations.RegionOwners(Scenario);
        const string home = "IQ-BG", jam = "IQ-BA", bypass = "IQ-MU", goal = "KW-JA";
        var routes = new FormationRoutes(Scenario, new([new(home, jam), new(home, bypass), new(jam, goal),
            new(bypass, goal)], DistanceScale: .001));
        var travel = new FormationTravel(Scenario, routes);
        var movement = new FormationMovement(goal, world.Date.AddDays(4), "queued", MarchPurpose.Deployment,
            [home, jam, goal], Waiting: "Corridor at capacity", WaitingDays: 3);
        var group = new ArmyFormation("column", home, MilitaryBranch.Land, 50, movement);
        foreach (var closed in new[] { false, true })
        {
            var security = world.Security! with { BufferRegions = closed ? [bypass] : [] };
            var day = new MovementDay(Scenario, security, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            day.BeginMarches(null);
            day.Marches!.Passage(jam, day.Marches.Capacity(jam));
            var stations = day.Stations(owners, "IRQ");
            var transit = new TransitAccess(day, "IRQ", stations, owners, day.Controllers, [], false);
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var result = travel.Advance("IRQ", group, movement, true, stations, transit, day, world.Date,
                100, .001, events, out _);
            Assert.Equal(50, result.Personnel);
            Assert.Equal(!closed, events.Any(e => e.Type == "army_rerouted"));
            if (closed) Assert.Equal(home, result.RegionId);
            else Assert.NotEqual(jam, result.RegionId);
        }
    }

    [Fact]
    public void FrontAccessReroutesOnlyAfterLosingTheOriginalCrossing()
    {
        var world = February.Value;
        var field = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var force = world.Security!.Defense.Single(d => d.CountryId == "IRQ");
        bool CanReach(params string[] blocked)
        {
            var state = world.Security with { BufferRegions = [.. blocked] };
            return field.Reachable(force, "KW-JA", new(Scenario, state, world.Countries.ToDictionary(c => c.Id),
                world.Date, null, null));
        }
        Assert.True(CanReach());
        Assert.False(CanReach("KW-JA"));
    }

    [Fact]
    public void WarEffortUnresolvedGoalIncreasesResumeChanceOnlyAfterExpiry()
    {
        var date = Scenario.Start;
        var actor = DelegateFor("A", "A") with { OpenToPeace = false };
        var strategy = new WarStrategy(date, [actor, DelegateFor("B", "B")], []);
        var h = new ConflictHistory(date, date, "Ceasefire", 90, 85, 1, 5, 40, 40, 40, [], []) { Strategy = strategy };
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: "A", Chronicle: h);
        double Chance(WarStrategy s, int day, bool agreed = false) => WarEffort.ResumeChance(
            war with { Chronicle = h with { Strategy = s } }, date, date.AddDays(day), .6, agreed);
        Assert.Equal(0, Chance(strategy, -1));
        Assert.Equal(0, Chance(strategy with { FrozenSince = date }, 120));
        Assert.Equal(.012, Chance(strategy, 90, true));
        Assert.True(Chance(strategy, 90) > Chance(strategy, 0));
        Assert.True(Chance(strategy, 90) > Chance(strategy with { Members = [actor with { Exhaustion = 95 }] }, 90));
    }

    [Fact]
    public void MobilizationReallocatesOnlyBudgetedFundsAndPreservesHeadcount()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == "RUS");
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == "RUS");
        var payroll = MilitaryAccounting.PayrollShare(force.Composition);
        force = force with
        {
            ActiveDaysThisMonth = 28,
            StandingPayroll = 100 * payroll,
            Governance = force.Governance! with { CanAuthorize = true, Authority = MilitaryAuthority.Civilian }
        };
        DefenseState Settle(int days) => MilitaryAccounting.Settle(force, policy, world.Date, 100,
            1e9, true, campaignDays: days, effort: .85);
        var first = Settle(30);
        var late = Settle(270);
        Assert.True(late.LastCallups > first.LastCallups);
        Assert.Equal(force.ActivePersonnel + force.Reserves, late.ActivePersonnel + late.Reserves);
        var services = late.Composition!.Services;
        Assert.Equal(100, services.Sum(s => (s.Payroll + s.Investment + s.Operations)!.Value), 6);
        Assert.Equal(late.LastPayroll!.Value, services.Sum(s => s.Payroll!.Value), 6);
        Assert.True(late.LastPayroll > first.LastPayroll);
        Assert.All(services, s => Assert.True(s.Investment >= 0));
    }

    [Fact]
    public void OverseasLandingRespectsCapacitySupplyAndFloatingReserve()
    {
        Assert.Equal(700, OverseasCalendar.BeachWave(5000, 0, 1000, 1000, 0, 0, 1));
        Assert.Equal(0, OverseasCalendar.BeachWave(5000, 700, 300, 300, 6, 0, 1));
        Assert.Equal(0, OverseasCalendar.BeachWave(5000, 700, 300, 300, 7, -.5, 1));
        Assert.Equal(0, OverseasCalendar.BeachWave(5000, 700, 300, 300, 7, 0, .4));
        Assert.Equal(100, OverseasCalendar.BeachWave(5000, 700, 300, 300, 7, 0, 1));
        Assert.Equal(50, OverseasCalendar.BeachWave(750, 700, 300, 300, 7, 0, 1));
        var sailing = new ArmyFormation("ship", "home", MilitaryBranch.Land, 200,
            Mission: new("joint", "shore", false, new("port", "dock", 50, 200, 3)
            { Freight = new("dock", null, 50, 4) }));
        Assert.False(OverseasCalendar.CanSail([sailing], 1));
        Assert.True(OverseasCalendar.CanSail([sailing], 2));
        Assert.False(OverseasCalendar.CanSail([sailing with { Personnel = 201 }], 2));
    }

    [Fact]
    public void OverseasIslandReliefKeepsRealSailingTimeAndOnlyUsesDomesticDeparturePorts()
    {
        var world = February.Value;
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "GBR");
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == "GBR").Logistics!;
        var calendar = new OverseasCalendar(Scenario);
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var front = new FormationFront("island", "FLK", "GBR", .2, true, true, Opponent: "ARG");
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = calendar.Move(force, [], day, policy, true, day.Date, events, [front]);
        var groups = ArmyFormations.For(next.Composition!);
        Assert.Equal(ArmyFormations.For(force.Composition!).Sum(g => g.Personnel), groups.Sum(g => g.Personnel));
        var transport = Assert.Single(groups, g => g.Mission?.BattleId == "relief/island");
        var lift = transport.Mission!.Lift!;
        Assert.Equal("port", lift.Mode);
        Assert.False(lift.Arrived);
        Assert.True(lift.Remaining > 10);
        var terminal = Scenario.CivilTransport!.Terminals.Single(t => t.Id == lift.Terminal);
        Assert.False(PopulationScope.Separate("GBR", terminal.RegionId));
        Assert.False(PopulationScope.Separate("GBR", transport.Home));
        Assert.NotNull(lift.Freight);
    }

    [Theory]
    [InlineData("USA", "GUM", "CHN", "port-wpi-16950", "US-NY")]
    [InlineData("GBR", "FLK", "ARG", "port-felixstowe", "GB-LONDON")]
    public void ReliefReinforcementsUseTroopsAlreadyAtThePortWhenTheFirstShipIsAtSea(
        string country, string island, string opponent, string port, string inland)
    {
        var world = February.Value;
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == country);
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == country).Logistics!;
        var transport = Scenario.CivilTransport!;
        var origin = transport.Terminals.Single(t => t.Id == port).RegionId;
        var scenario = Scenario with
        {
            CivilTransport = transport with
            {
                Terminals = [.. transport.Terminals.Where(t => t.Id == port || t.RegionId == island && t.Mode == "port")]
            }
        };
        var front = new FormationFront("island", island, country, .2, true, true, Opponent: opponent);
        var roster = force.Composition!;
        var other = ArmyFormations.For(roster).Where(g => g.Branch != MilitaryBranch.Land);
        var count = ArmyFormations.For(roster).Where(g => g.Branch == MilitaryBranch.Land).Sum(g => g.Personnel);
        var first = new OverseasLift("port", port, 0, 40, 6)
        {
            LandingBattle = front.BattleId,
            VoyageDays = 18,
            OrderedOn = world.Date.AddDays(-12)
        };
        ArmyFormation sailing = new("first", origin, MilitaryBranch.Land, 40,
            Mission: new("relief/island", island, false, first), DetachmentOf: "coast");
        ArmyFormation reservists = new("reserve", inland, MilitaryBranch.Land, count - 5040) { ServiceType = "Mobilized" };
        foreach (var resting in new[] { false, true })
        {
            ArmyFormation coastal = new("coast", origin, MilitaryBranch.Land, 5000,
                RestUntil: resting ? world.Date.AddDays(1) : null);
            var before = force with { Composition = roster with { Formations = [.. other, coastal, reservists, sailing] } };
            var day = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            var next = new OverseasCalendar(scenario).Move(before, [], day, policy, true, day.Date,
                ImmutableArray.CreateBuilder<WorldEvent>(), [front]);
            var units = ArmyFormations.For(next.Composition!);
            var wave = Assert.Single(units, g => g.Id != sailing.Id && g.Mission?.Lift?.LandingBattle == front.BattleId);
            Assert.Equal(resting ? reservists.Id : coastal.Id, wave.DetachmentOf);
            Assert.Equal(resting, wave.Mission!.Lift!.Approach is { Length: > 0 });
            if (!resting) Assert.InRange(wave.Personnel, 10, coastal.Personnel / 5);
            Assert.Equal(count, units.Where(g => g.Branch == MilitaryBranch.Land).Sum(g => g.Personnel));
        }
    }

    [Fact]
    public void IslandReliefCanReplaceARecalledColumnWithinItsAllocation()
    {
        var world = February.Value;
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "GBR");
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == "GBR").Logistics!;
        var front = new FormationFront("island", "FLK", "GBR", .2, true, true, Opponent: "ARG");
        // Isolate the sea route. With the runway open a separate airlift
        // already has soldiers on the way when the ship is recalled.
        var transport = Scenario.CivilTransport!;
        var scenario = Scenario with
        {
            CivilTransport = transport with
            {
                Terminals = [.. transport.Terminals.Where(t => t.RegionId != front.RegionId || t.Mode != "airport")]
            }
        };
        var calendar = new OverseasCalendar(scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var day = new MovementDay(scenario, state, countries, world.Date, null, null);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var sent = calendar.Move(force, [], day, policy, true, day.Date, events, [front]);
        var opening = ArmyFormations.For(sent.Composition!);
        var outbound = Assert.Single(opening, g => g.Mission?.BattleId == "relief/island");
        Assert.Same(outbound, Assert.Single(opening, g => g.Mission?.Lift?.LandingBattle == front.BattleId));
        var lift = outbound.Mission!.Lift! with { Remaining = 6, Returning = true, LandingBattle = null };
        var recalled = outbound with { Mission = outbound.Mission with { Lift = lift } };
        var composition = sent.Composition! with { Formations = opening.Replace(outbound, recalled) };

        void Check(int allocation)
        {
            var tomorrow = new MovementDay(scenario, state, countries, world.Date.AddDays(1), null, null);
            var theatre = new TheatreBudget("war", "Major", 400, allocation, 0, [new("island", allocation)], 0, null);
            var unit = sent with { Composition = composition, Deployment = new(0, 0, 0, 400, [theatre]) };
            var next = calendar.Move(unit, [], tomorrow, policy, true, tomorrow.Date, events, [front]);
            var groups = ArmyFormations.For(next.Composition!);
            Assert.Equal(opening.Sum(g => g.Personnel), groups.Sum(g => g.Personnel));
            Assert.Contains(groups, g => g.Id == recalled.Id && g.Mission?.Lift is { Returning: true, Remaining: 5 });
            var assigned = groups.Where(g => g.Mission?.Lift is { Returning: false, LandingBattle: "island" }).Sum(g => g.Personnel);
            if (allocation > 0) Assert.InRange(assigned, 1, allocation);
            else
            {
                Assert.Equal(0, assigned);
                Assert.Contains(tomorrow.Blocks(force.CountryId, theatre), b => b.Reason == "National allocation");
            }
        }
        Check(0);
        Check(Math.Min(100, outbound.Personnel));
    }

    [Fact]
    public void OverseasRescueAndTransportRespondToAvailableEscorts()
    {
        var good = ConflictRecoveryCalendar.RescueAccess(90, 1, .2, 20, 1, 0);
        var bad = ConflictRecoveryCalendar.RescueAccess(35, .4, -.4, 3, 1, 2);
        Assert.True(good > bad);
        var dispersed = ConflictRecoveryCalendar.TransportCasualties(600, 1, 20, good);
        var concentrated = ConflictRecoveryCalendar.TransportCasualties(600, 1, 3, bad);
        Assert.True(dispersed.Count < concentrated.Count);
        Assert.True(dispersed.FatalShare < concentrated.FatalShare);
        Assert.Equal(0, ConflictRecoveryCalendar.TransportCasualties(600, 0, 10, bad).Count);
        Assert.InRange(ConflictRecoveryCalendar.TransportCasualties(10, 4, 8, bad).Count, 0, 10);
    }

    [Fact]
    public void FieldCareDependsOnEvacuationAndHospitalCoverage()
    {
        var force = SuppliedLine();
        var normal = ConflictRecoveryCalendar.CareAccess(force, .9);
        var isolated = ConflictRecoveryCalendar.CareAccess(force with
        { Isolation = 14, Routes = 0, Distance = 1000, Delivery = .1 }, .9);
        Assert.True(isolated < normal);
        Assert.True(ConflictRecoveryCalendar.CareAccess(force, .3) < normal);
        Assert.True(ConflictRecoveryCalendar.LateMortality(.5, normal) < ConflictRecoveryCalendar.LateMortality(.5, isolated));
        Assert.True(ConflictRecoveryCalendar.LateMortality(1, normal) > ConflictRecoveryCalendar.LateMortality(0, normal));
    }
}
