using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("KWT")]
    [InlineData("IRN")]
    public void FrontAccessForAnInlandGoalRequiresAnActualBorderCrossing(string defender)
    {
        var scenario = Scenario with { EventSeed = 2000 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "IRQ", defender, null);
        DisputeState War() => WorldEngine.Pair(scenario, world.Security!, "IRQ", defender)!;
        var goal = WarStrategyCalendar.Target(War(), "IRQ");
        var owners = ArmyFormations.RegionOwners(scenario);
        var border = scenario.Security!.FormationNetwork!.Links.Where(l => !l.SeaCrossing && !l.FleetOnly)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
            .Where(l => owners[l.Item1] == "IRQ" && owners[l.Item2] == defender).Select(l => l.Item2).ToHashSet();
        Assert.NotNull(goal);
        Assert.DoesNotContain(goal, border);
        world = engine.Advance(world, true);
        var blocked = world.Security! with { BufferRegions = [.. border] };
        var day = new MovementDay(scenario, blocked, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var field = new FieldOperations(scenario, scenario.Security.FormationNetwork);
        Assert.Same(War(), field.Approach(War(), blocked, world.Date, ImmutableArray.CreateBuilder<WorldEvent>(), day));
        // An air raid can precede the first border crossing.
        for (int i = 0; i < 14 && War().Battles.All(b => b.ActiveDays == 0); i++) world = engine.Advance(world, true);
        Assert.True(War().Chronicle?.FirstContact <= world.Date);
        Assert.True(War().Chronicle?.FrontDays > 0);
        var battle = Assert.Single(War().Battles);
        Assert.Contains(battle.RegionId, border);
        Assert.Equal(goal, WarStrategyCalendar.Target(War(), "IRQ"));
        Assert.True(battle.ActiveDays > 0);
        Assert.Contains(world.Security!.Defense.Single(f => f.CountryId == "IRQ").Composition!.Formations!.Value,
            g => g.Branch == MilitaryBranch.Land && g.RegionId == battle.RegionId && g.Movement == null &&
                g.Mission?.BattleId == battle.Id && g.Mission.Lift == null);
        Assert.True(engine.CanRestore(world));
    }

    [Fact]
    public void FrontAccessAirBridgeReservesBothAirportsAndMovesExistingPersonnelWithCargo()
    {
        var world = February.Value;
        var state = world.Security!;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var calendar = new OverseasCalendar(Scenario);
        var force = state.Defense.Single(f => f.CountryId == "GBR");
        var policy = Scenario.Security!.Defense.Single(f => f.CountryId == "GBR").Logistics!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var front = new FormationFront("island", "FLK", "GBR", .2, true, true);
        var initial = ArmyFormations.For(force.Composition!).Sum(g => g.Personnel);
        DefenseState Fly(DefenseState f, MovementDay day) =>
            calendar.Move(f, [], day, policy, true, day.Date, events, [front]);
        var blocked = new MovementDay(Scenario, state with { BufferRegions = ["FLK"] }, governments, world.Date, null, null);
        Assert.Same(force, Fly(force, blocked));
        Assert.True(calendar.AirCapacity(force, world.Date) > 0);
        var flight = false;
        var awaitingFreight = false;
        for (int i = 0; i < 45; i++)
        {
            var day = new MovementDay(Scenario, state, governments, world.Date.AddDays(i), null, null);
            force = Fly(force, day);
            var groups = ArmyFormations.For(force.Composition!);
            Assert.Equal(initial, groups.Sum(g => g.Personnel));
            var air = groups.Select(g => g.Mission?.Lift).OfType<OverseasLift>()
                .Where(l => l.LandingBattle == front.BattleId).ToArray();
            Assert.NotEmpty(air);
            Assert.All(air, l =>
            {
                Assert.Equal("airport", l.Mode);
                Assert.Equal("airport-mpn", l.ReceivingTerminal);
                Assert.True(l.Cargo > 0);
            });
            if (day.Reservations.ContainsKey("airport-mpn"))
            {
                Assert.Contains(air, l => day.Reservations.ContainsKey(l.Terminal));
                Assert.All(day.Reservations.Values, entry => Assert.InRange(entry.Share, 0, .25));
                flight |= air.Any(l => !l.Arrived && l.Loaded > 0);
            }
            if (air.Any(l => l.Arrived && !l.Equipped))
            {
                var advance = groups.Where(g => g.Mission?.Lift is { Arrived: true, Equipped: false }).ToArray();
                Assert.Equal(0, FieldOperations.EquipmentShare(advance, advance.Sum(g => g.Personnel)));
                awaitingFreight = true;
            }
            if (air.Count(l => l.Equipped) < 2) continue;
            Assert.True(awaitingFreight);
            Assert.True(flight);
            var recalled = calendar.Move(force, [], day, policy, true, day.Date, events);
            Assert.DoesNotContain(ArmyFormations.For(recalled.Composition!), g => g.Mission?.Lift?.Arrived == true);
            return;
        }
        Assert.Fail("Two successive airlifts did not arrive.");
    }

    [Fact]
    public void FrontAccessOngoingOperationsUseContinuationAuthority()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "RUS");
        var caretaker = force with
        {
            Governance = force.Governance! with
            { Authority = MilitaryAuthority.Caretaker, CanAuthorize = false }
        };
        Assert.Equal(0, WarStrategyCalendar.Feasibility(caretaker, force, true, 0, 0));
        Assert.Equal(50, WarStrategyCalendar.Feasibility(caretaker, force, true, 0, 0, ongoing: true), 6);
        var collapsed = caretaker with { Governance = caretaker.Governance with { Authority = MilitaryAuthority.NoAuthority } };
        Assert.Equal(0, WarStrategyCalendar.Feasibility(collapsed, force, true, 0, 0, ongoing: true));
    }
}
