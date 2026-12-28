using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static (Scenario Scenario, SecurityState State, DepotTransfer Trip, string Rear) FreightFixture(
        string owner, bool evacuation = true, double capacity = 2)
    {
        var world = February.Value;
        var date = world.Date;
        var regions = Scenario.Countries.Single(c => c.Id == owner).Regions;
        var (a, b, c) = (regions[0].Id, regions[1].Id, regions[2].Id);
        var scenario = Scenario with { Security = Scenario.Security! with { FormationNetwork = new([new(a, b), new(a, c)]) } };
        var state = world.Security!;
        var force = state.Defense.Single(f => f.CountryId == owner);
        RegionalDeploymentSupply Row(string region) => new(region, 100, 1, 0, null)
        {
            Warehouse = new(default, default, default, default, default, default, 1, 0),
            Facility = new("Field", date, date, capacity, capacity, 1, 0, 0, 0, 0)
        };
        var trip = DepotTransport.Dispatch(scenario, null, date, owner, a, b, new(1, 0, 0, 0, 0), evacuation);
        var supply = new DeploymentSupply([Row(a), Row(b), Row(c)], 0) { IssuedOn = date, Transfers = [trip] };
        return (scenario, state with
        {
            Occupations = [],
            Disputes = [],
            NuclearAffairs = null,
            DepotReports = null,
            Defense = [force with { DeploymentSupply = supply, Sustainment = WarProduction.Start(force, scenario.Security!, date) }]
        }, trip, c);
    }

    [Theory]
    [InlineData("CZE", true)]
    [InlineData("IND", false)]
    public void DepotTransportReservesOneLoadAcrossSaveWaitingAndReceipt(string country, bool evacuation)
    {
        var (scenario, state, trip, _) = FreightFixture(country, evacuation);
        var events = ImmutableArray.CreateBuilder<DepotReport>();
        var on = trip.Departed;
        var book = state.Defense[0].Sustainment;
        var day = DepotTransport.Advance(scenario, state, null, on, events);
        Assert.Equal(evacuation ? 0 : 1, events.Count);
        Assert.True(trip.DurationDays >= 2);
        Assert.Null(StrategicSituation.Read(state, on.AddDays(-1), scenario.Security)?.Logistics);
        var force = day.Defense[0];
        var saved = JsonSerializer.Serialize(force.DeploymentSupply);
        var restored = JsonSerializer.Deserialize<DeploymentSupply>(saved)!;
        Assert.Equal(trip, Assert.Single(restored.Transfers!.Value));
        day = day with { Defense = [force with { DeploymentSupply = restored }], BufferRegions = [.. restored.Regions.Select(r => r.RegionId)] };
        day = DepotTransport.Advance(scenario, day, null, on.AddDays(1), events);
        var waiting = Assert.Single(day.Defense[0].DeploymentSupply!.Transfers!.Value);
        Assert.Equal(("Waiting", trip.DurationDays), (waiting.Status, waiting.RemainingDays));
        day = day with { BufferRegions = [] };
        for (var n = 1; n <= trip.DurationDays; n++)
        {
            var date = on.AddDays(n + 1);
            day = DepotTransport.Advance(scenario, day, null, date, events);
            var active = day.Defense[0];
            var supply = active.DeploymentSupply!;
            Assert.Same(book, active.Sustainment);
            Assert.Equal(trip.Rounds, AmmunitionLedger.Reserved(supply));
            var map = StrategicSituation.Read(day, date, scenario.Security)!.Logistics!;
            var balance = AmmunitionBalance.Read(scenario.Security, active, date)!;
            Assert.Equal(balance.Stock.SmallArms - trip.Rounds.SmallArms, map.Depots.Single(r => r.Role == "National").Stock.SmallArms, 8);
            var depot = map.Depots.Single(d => d.RegionId == trip.To);
            if (n < trip.DurationDays)
            {
                var current = Assert.Single(map.Transfers);
                Assert.Equal(trip.Id, current.Id);
                Assert.Equal(n / (double)trip.DurationDays, current.Progress, 8);
                Assert.Equal(0, depot.Stock.Tons);
                Assert.Equal(trip.Rounds.Tons, depot.Incoming);
            }
            else
            {
                Assert.Empty(map.Transfers);
                Assert.Equal(0, depot.Incoming);
                Assert.Equal(trip.Rounds, depot.Stock);
                Assert.Equal(trip.Rounds, supply.At(trip.To)!.Warehouse!.Received.Rounds);
                Assert.Equal(evacuation ? "Delivered" : "Supplied", events.Last().Stage);
            }
            var replay = DepotTransport.Advance(scenario, day, null, date, events);
            Assert.Equal(trip.Rounds, AmmunitionLedger.Reserved(replay.Defense[0].DeploymentSupply));
        }
        Assert.Equal(evacuation ? 1 : 2, events.Count);
    }

    [Fact]
    public void DepotTransportReservesTheLastFreeSpaceOnceWhenTwoShipmentsDivert()
    {
        var (scenario, state, trip, rear) = FreightFixture("CZE", capacity: 1);
        var force = state.Defense[0];
        var second = trip with { Id = "second", Evacuation = false };
        var supply = force.DeploymentSupply! with { Transfers = [trip, second] };
        state = state with { Defense = [force with { DeploymentSupply = supply }], BufferRegions = [trip.To] };
        var events = ImmutableArray.CreateBuilder<DepotReport>();
        var result = DepotTransport.Advance(scenario, state, null, trip.Departed.AddDays(1), events);
        var moved = result.Defense[0].DeploymentSupply!;
        Assert.Collection(moved.Transfers!.Value,
            a => Assert.Equal((rear, "Diverted"), (a.To, a.Status)),
            b => Assert.Equal((trip.From, "Returning"), (b.To, b.Status)));
        Assert.Equal(1, moved.Incoming(rear).Tons);
        Assert.Equal(2, events.Count);
        result = DepotTransport.Advance(scenario, result with { BufferRegions = [trip.From, trip.To, rear] },
            null, trip.Departed.AddDays(2), events);
        Assert.All(result.Defense[0].DeploymentSupply!.Transfers!.Value, t => Assert.Equal("Waiting", t.Status));
        result = DepotTransport.Advance(scenario, result with { BufferRegions = [trip.To] }, null, trip.Departed.AddDays(3), events);
        Assert.Collection(result.Defense[0].DeploymentSupply!.Transfers!.Value,
            a => Assert.Equal("Diverted", a.Status), b => Assert.Equal("Returning", b.Status));
        for (var n = 4; n <= 10; n++)
            result = DepotTransport.Advance(scenario, result, null, trip.Departed.AddDays(n), events);
        var arrived = result.Defense[0].DeploymentSupply!;
        Assert.Null(arrived.Transfers);
        Assert.Equal(1, arrived.At(rear)!.Warehouse!.Stock.Rounds.Tons);
        Assert.Equal(1, arrived.At(trip.From)!.Warehouse!.Stock.Rounds.Tons);
        Assert.Equal(0, arrived.At(trip.To)!.Warehouse!.Stock.Rounds.Tons);
        Assert.Equal(1, Assert.Single(events, e => e.Stage == "Returned").Evacuated.Tons);
    }

    [Fact]
    public void DepotTransportUnloadsOnlyAvailableSpaceWhenCapacityFallsDuringTheJourney()
    {
        var (scenario, state, trip, _) = FreightFixture("CZE", capacity: .25);
        var events = ImmutableArray.CreateBuilder<DepotReport>();
        for (var n = 1; n <= trip.DurationDays; n++)
            state = DepotTransport.Advance(scenario, state, null, trip.Departed.AddDays(n), events);
        var supply = state.Defense[0].DeploymentSupply!;
        var delayed = Assert.Single(supply.Transfers!.Value);
        Assert.Equal(("Waiting", .75), (delayed.Status, delayed.Rounds.Tons));
        Assert.Equal(.25, Assert.Single(events).Evacuated.Tons);
        var target = supply.At(trip.To)!;
        var repaired = target with { Facility = target.Facility! with { CapacityTons = 1 } };
        var next = supply with { Regions = supply.Regions.Replace(target, repaired) };
        state = state with { Defense = [state.Defense[0] with { DeploymentSupply = next }] };
        state = DepotTransport.Advance(scenario, state, null, trip.Departed.AddDays(trip.DurationDays + 1), events);
        Assert.Null(state.Defense[0].DeploymentSupply!.Transfers);
        Assert.Equal(1, events.Sum(e => e.Evacuated.Tons));
        Assert.Equal(trip.Rounds, AmmunitionLedger.Reserved(state.Defense[0].DeploymentSupply));
    }

    [Fact]
    public void DepotTransportKeepsEmbarkedRoundsOutOfLandLossesAndUnloadsThemOnlyOnce()
    {
        var (scenario, state, trip, _) = FreightFixture("CZE");
        var force = state.Defense[0];
        var stores = force.DeploymentSupply!;
        var row = stores.At(trip.From)!;
        var cargo = default(FieldCargo).WithRounds(new(4, 0, 0, 0, 0));
        var warehouse = row.Warehouse! with { Stock = cargo, Aboard = .75 };
        var (damaged, destroyed) = ConflictRecoveryCalendar.RaidStores(warehouse, StrikeTarget.Depot, trip.From,
            trip.Departed, .5);
        Assert.Equal(.5, destroyed.Ammunition, 8);
        Assert.Equal(3, damaged.Embarked.Tons, 8);
        Assert.Equal(.5, damaged.OnLand.Tons, 8);
        var supply = stores with { Regions = stores.Regions.Replace(row, row with { Warehouse = damaged }), Transfers = null };
        state = state with { Defense = [force with { DeploymentSupply = supply }] };
        var view = StrategicSituation.Read(state, trip.Departed, scenario.Security)!.Logistics!;
        var mapped = view.Depots.Single(d => d.RegionId == trip.From);
        Assert.Equal(.5, mapped.Stock.Tons, 8);
        Assert.Equal(3, mapped.Carried, 8);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        DepotThreat threat = new("CZE", trip.From, "IND", "war", true, 1, 1, []);
        var next = AmmunitionLedger.EvacuateStores(scenario, state, [threat], trip.Departed, reports);
        Assert.Equal(.5, Assert.Single(reports).Destroyed.Tons, 8);
        var balance = AmmunitionBalance.Read(scenario.Security, next.Defense[0], trip.Departed)!;
        Assert.Equal(0, balance.Stocked.Tons, 8);
        Assert.Equal(3, balance.InTransit.Tons, 8);
        var landed = CampaignFreight.Land(next.Defense[0].DeploymentSupply, trip.From, trip.To, 100)!;
        Assert.Equal(3, landed.At(trip.To)!.Warehouse!.OnLand.Tons, 8);
        Assert.Equal(0, landed.At(trip.From)!.Warehouse!.Embarked.Tons, 8);
        Assert.Equal(3, AmmunitionLedger.Reserved(landed).Tons, 8);
    }

    [Fact]
    public void DepotTransportLosesCapacityToCurrentDisplacementAndDamagedTransitOnly()
    {
        var (scenario, state, trip, _) = FreightFixture("CZE");
        var date = trip.Departed;
        var countries = February.Value.Countries.ToDictionary(c => c.Id);
        var foreign = Scenario.Countries.Single(c => c.Id == "IND").Regions[0].Id;
        state = state with
        {
            Displacement = [
            new(trip.From, trip.To, DisplacedThisMonth: 500, LastActiveOn: date),
            new(trip.From, trip.To, LastMonthDisplaced: 200, LastActiveOn: date.AddDays(-35)),
            new(foreign, trip.To, DisplacedThisMonth: 900, LastActiveOn: date.AddDays(1))]
        };
        var demand = DepotTransport.CivilDemand(scenario, state, date);
        Assert.Equal("CZE", Assert.Single(demand!).Key);
        var intact = new MovementDay(scenario, state, countries, date, null, null);
        var damage = new MovementDay(scenario, state, countries, date, null, new Dictionary<string, double> { [trip.From] = .7 })
        { EvacuationDemand = demand };
        Assert.InRange(DepotTransport.FreightShare(damage, "CZE"), .65, .99999999999);
        Assert.Equal(1, DepotTransport.FreightShare(damage, "IND"));
        Assert.Equal(1, DepotTransport.FreightShare(intact, "CZE"));
        Assert.True(DepotTransport.Days(scenario, damage, trip.From, foreign) > DepotTransport.Days(scenario, intact, trip.From, foreign));
        Assert.True(DepotTransport.Days(scenario, intact, trip.From, foreign) > trip.DurationDays);
    }
}
