using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("FRA")]
    public void DepotFacilitiesRequirePaidWorksToRepairAndExpand(string owner)
    {
        var world = February.Value;
        var date = world.Date;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var region = Scenario.Countries.Single(c => c.Id == owner).Regions[0].Id;
        var rounds = default(FieldCargo).WithRounds(new(3, 0, 0, 0, 0));
        var store = CampaignModel.Consume(rounds, default, default, default, default, default, 0);
        var previous = new RegionalDeploymentSupply(region, 500, 1, 0, null)
        {
            Warehouse = store,
            Depot = .24,
            Facility = new("Field", date.AddDays(-40), date.AddDays(-1), 2, 3, .5, 59, 0, 0, 4)
        };
        var row = previous with
        {
            Depot = .252,
            Warehouse = CampaignModel.Consume(rounds, rounds, default, rounds, default, default, 0)
        };
        double budget = 100;
        var maintained = DepotFacilities.Advance(row, previous, day, owner, false, .01, ref budget).Facility!;
        Assert.Equal("Regional", maintained.Role);
        Assert.True(maintained.Maintenance > 0 && maintained.Investment > 0);
        Assert.Equal((100 - budget) * .01, maintained.Maintenance + maintained.Investment, 9);
        Assert.True(maintained.BuiltTons > 3 && maintained.Condition > .5);
        Assert.InRange(maintained.CapacityTons, 0, maintained.BuiltTons);
        Assert.Equal(30, maintained.AgeDays);
        Assert.Equal(2, maintained.ShortageDays);
        Assert.Equal(maintained, JsonSerializer.Deserialize<DepotFacility>(JsonSerializer.Serialize(maintained)));
        budget = 0;
        var unfunded = DepotFacilities.Advance(row, previous, day, owner, false, .01, ref budget).Facility!;
        Assert.Equal("Field", unfunded.Role);
        Assert.Equal(0, unfunded.Maintenance + unfunded.Investment);
        Assert.Equal(3, unfunded.BuiltTons);
        Assert.True(unfunded.Condition < .5);
    }

    [Fact]
    public void DepotFacilitiesAgeOnlyStoredAmmunitionAndRetireItOnceAfterSettlement()
    {
        var world = February.Value;
        var date = world.Date;
        var force = world.Security!.Defense.Single(f => f.CountryId == "CZE");
        var book = WarProduction.Start(force, Scenario.Security!, date.AddDays(1));
        var goods = default(FieldCargo).WithRounds(new(3, 1, 0, 0, 0));
        var depot = CampaignModel.Consume(goods, default, default, default, default, default, 0,
            [new(date.AddDays(1), goods)]);
        var row = new RegionalDeploymentSupply("area", 0, 1, 0, null)
        {
            Warehouse = depot,
            Facility = new("Regional", date.AddDays(-120), date, 5, 8, .5, 5000, 0, 0, 0)
        };
        var state = world.Security with { Defense = [force with { Sustainment = book, DeploymentSupply = new([row], 0) }] };
        var result = DepotFacilities.Retire(state, date);
        var after = result.Defense[0].DeploymentSupply!.At("area")!;
        var loss = after.Facility!.ExpiredToday;
        Assert.InRange(loss.Tons, .0001, goods.Ammunition * .01);
        Assert.Equal(goods.Rounds, after.Warehouse!.Stock.Rounds.Add(loss));
        Assert.Equal(goods, Assert.Single(after.Warehouse.OnRoute).Cargo);
        Assert.Same(result, DepotFacilities.Retire(result, date));
        var tomorrow = new MovementDay(Scenario, result, world.Countries.ToDictionary(c => c.Id), date.AddDays(1), null, null);
        double remaining = 100;
        var paused = DepotFacilities.Advance(after, after, tomorrow, "CZE", true, 1, ref remaining);
        Assert.Equal(default, paused.Facility!.ExpiredToday);
        Assert.Equal(5001, paused.Facility.AgeDays);
        Assert.Equal(100, remaining);
    }

    [Fact]
    public void DepotFacilitiesRespectInboundReservationsAndNeverDiscardAnOverfullMagazine()
    {
        var world = February.Value;
        var date = world.Date;
        var state = world.Security!;
        var force = state.Defense.Single(f => f.CountryId == "CZE");
        var region = Scenario.Countries.Single(c => c.Id == "CZE").Regions[0].Id;
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var stock = default(FieldCargo).WithRounds(new(.5, 0, 0, 0, 0));
        var store = CampaignModel.Consume(stock, default, default, default, default, default, 0);
        var transit = DepotTransport.Dispatch(day, "CZE", "rear", region, stock.Rounds);
        RegionalWarehouse Serve(double capacity, bool arriving = false)
        {
            var row = new RegionalDeploymentSupply(region, 1000, 1, 0, null)
            {
                Warehouse = arriving ? store with { OnRoute = [new(date, stock)] } : store,
                Facility = new("Field", date.AddDays(-1), date.AddDays(-1), capacity, 2, 1, 0, 0, 0, 0)
            };
            var active = force with
            {
                Sustainment = WarProduction.Start(force, Scenario.Security!, date),
                DeploymentSupply = new([row], 0) { Transfers = [transit] }
            };
            return CampaignFreight.Supply(active, new() { [region] = 1000 },
                Array.Empty<ArmyFormation>().ToLookup(g => g.Mission!.RegionId), new() { [region] = row }, [], day,
                100000, _ => 1, out _)[region];
        }
        var overfull = Serve(.25);
        Assert.Equal(0, overfull.Incoming.Ammunition);
        Assert.Equal(stock.Rounds, overfull.Stock.Rounds.Add(overfull.Used.Rounds));
        Assert.Equal(.1, Serve(1.1).Incoming.Ammunition, 8);
        var partial = Serve(1.1, true);
        Assert.Equal(.1, partial.Incoming.Ammunition, 8);
        Assert.Equal(.4, Assert.Single(partial.OnRoute).Cargo.Ammunition, 8);
        Assert.Equal(1, partial.Stock.Ammunition + partial.Used.Ammunition + partial.OnRoute[0].Cargo.Ammunition, 8);
    }

    [Fact]
    public void DepotFreightExhaustingCapacityAtOneDonorCannotUnclassifyTheNextDonorsStock()
    {
        var world = February.Value;
        const string owner = "CZE";
        var areas = Scenario.Countries.Single(c => c.Id == owner).Regions.Select(r => r.Id)
            .Order(StringComparer.Ordinal).Take(3).ToArray();
        var to = areas[2];
        var scenario = Scenario with
        {
            Security = Scenario.Security! with { FormationNetwork = new([new(areas[0], to), new(areas[1], to)]) }
        };
        var state = world.Security!;
        var day = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var force = state.Defense.Single(f => f.CountryId == owner);
        var stock = default(FieldCargo).WithRounds(new(7, 0, 0, 0, 0));
        var prior = areas.Take(2).ToDictionary(id => id, id => new RegionalDeploymentSupply(id, 0, 1, 0, null)
        {
            Warehouse = CampaignModel.Consume(stock, default, default, default, default, default, 0)
        });
        var active = force with
        {
            Sustainment = WarProduction.Start(force, scenario.Security!, world.Date),
            DeploymentSupply = new([.. prior.Values], 0)
        };
        // The surface factor leaves 0.03 t. In double precision 7 * (0.03 / 7) slightly exceeds it.
        var transfers = ImmutableArray.CreateBuilder<DepotTransfer>();
        var result = CampaignFreight.Supply(active, new() { [to] = 100000 },
            Array.Empty<ArmyFormation>().ToLookup(g => g.Mission!.RegionId), prior, [], day,
            1, _ => 2, out var spent, transfers, freightLimit: .0375);
        var batch = Assert.Single(transfers);
        Assert.Equal(areas[0], batch.From);
        Assert.Equal(.03, batch.Rounds.SmallArms, 12);
        Assert.Equal(.03, spent * CampaignFreight.StandardLoad, 12);
        Assert.Equal(default, result[areas[1]].Forwarded);
        Assert.Equal(stock, result[areas[1]].Stock);
        Assert.Equal(default, result[to].Received);
    }

    [Fact]
    public void DepotFacilitiesDispatchToANeighbourWithoutCreditingItAtDeparture()
    {
        var world = February.Value;
        var date = world.Date;
        const string owner = "CZE";
        var areas = Scenario.Countries.Single(c => c.Id == owner).Regions;
        var from = areas[0].Id;
        var to = areas[1].Id;
        var scenario = Scenario with { Security = Scenario.Security! with { FormationNetwork = new([new(from, to)]) } };
        var state = world.Security!;
        var day = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var force = state.Defense.Single(f => f.CountryId == owner);
        var rounds = default(FieldCargo).WithRounds(new(5, 0, 0, 0, 0));
        var row = new RegionalDeploymentSupply(from, 0, 1, 0, null)
        {
            Depot = .5,
            Warehouse = CampaignModel.Consume(rounds, default, default, default, default, default, 0),
            Facility = new("Regional", date.AddDays(-70), date.AddDays(-1), 10, 10, 1, 45, 0, 0, 0)
        };
        var unit = new ArmyFormation("deployed", from, MilitaryBranch.Land, 1000, Mission: new("fight", to, true));
        var deployed = force with
        {
            ApprovedMonthlyBudget = 1000000,
            Deployment = new(0, 0, 0, 0, []),
            Composition = force.Composition! with { Formations = [unit] },
            Sustainment = WarProduction.Start(force, scenario.Security!, date),
            DeploymentSupply = new([row], 0)
        };
        var policy = scenario.Security!.Defense.Single(f => f.CountryId == owner).Logistics!;
        var moved = DeploymentLogistics.Advance(deployed, policy, null, date,
            ImmutableArray.CreateBuilder<WorldEvent>(), traffic: day).DeploymentSupply!;
        var batch = Assert.Single(moved.Transfers!.Value);
        Assert.Equal((from, to, false), (batch.From, batch.To, batch.Evacuation));
        Assert.True(batch.Rounds.Tons > 0 && batch.RemainingDays > 1);
        Assert.Equal(45, batch.AgeDays);
        var origin = moved.At(from)!.Warehouse!;
        var target = moved.At(to)!.Warehouse!;
        Assert.Equal(batch.Rounds, origin.Forwarded.Rounds);
        Assert.Equal(0, target.Received.Ammunition);
        Assert.Equal(rounds.Ammunition, origin.Stock.Ammunition + batch.Rounds.Tons, 8);
        Assert.Equal(rounds.Ammunition + target.Stock.Rounds.SmallArms,
            AmmunitionLedger.Reserved(moved).SmallArms, 8);
        Assert.True(moved.AccruedCost >= batch.Rounds.Tons / CampaignFreight.StandardLoad *
            policy.DailyCostMillionsPerThousand / 1000);
        var resting = deployed with { Deployment = null, Composition = force.Composition! with { Formations = [] }, DeploymentSupply = moved };
        var later = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), date.AddDays(1), null, null);
        var kept = DeploymentLogistics.Advance(resting, policy, null, later.Date,
            ImmutableArray.CreateBuilder<WorldEvent>(), traffic: later).DeploymentSupply!;
        Assert.Equal(batch, Assert.Single(kept.Transfers!.Value));
        Assert.NotNull(kept.At(to)?.Warehouse);

        // A formation still in transit carries its own allocation. It cannot
        // draw a second shipment through a neighbouring land depot.
        var lift = new OverseasLift("port", "dock", 0, unit.Personnel, 4) { VoyageDays = 6 };
        var sailing = unit with { Mission = unit.Mission! with { Lift = lift } };
        var embarked = deployed with { Composition = deployed.Composition! with { Formations = [sailing] } };
        var afloat = DeploymentLogistics.Advance(embarked, policy, null, date,
            ImmutableArray.CreateBuilder<WorldEvent>(), traffic: day).DeploymentSupply!;
        Assert.Null(afloat.Transfers);
        Assert.Equal(1, afloat.At(to)!.Warehouse!.Aboard);
        Assert.Equal(0, afloat.At(to)!.Warehouse!.OnLand.Tons);
        Assert.Equal(rounds.Rounds, afloat.At(from)!.Warehouse!.Stock.Rounds);
    }

    [Fact]
    public void DepotFacilitiesSuspendedEmptyStoresCannotDispatchAndAggregateUnitsKeepCoverage()
    {
        var world = February.Value;
        var date = world.Date;
        const string owner = "CZE";
        var areas = Scenario.Countries.Single(c => c.Id == owner).Regions;
        var from = areas[0].Id;
        var to = areas[1].Id;
        var scenario = Scenario with { Security = Scenario.Security! with { FormationNetwork = new([new(from, to)]) } };
        var force = world.Security!.Defense.Single(f => f.CountryId == owner);
        var day = new MovementDay(scenario, world.Security, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var goods = default(FieldCargo).WithRounds(new(5, 0, 0, 0, 0));
        var held = new RegionalDeploymentSupply(from, 0, 0, 0, date.AddDays(1))
        {
            Warehouse = CampaignModel.Consume(goods, goods, default, goods, default, default, 0)
        };
        var unit = new ArmyFormation("deployed", from, MilitaryBranch.Land, 1000, Mission: new("fight", to, true));
        var deployed = force with
        {
            ApprovedMonthlyBudget = 1000000,
            Deployment = new(0, 0, 0, 0, []),
            Composition = force.Composition! with { Formations = [unit] },
            Sustainment = WarProduction.Start(force, scenario.Security!, date),
            DeploymentSupply = new([held], 0)
        };
        var policy = scenario.Security!.Defense.Single(f => f.CountryId == owner).Logistics!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var paused = DeploymentLogistics.Advance(deployed, policy, null, date, events,
            [new("closed", from, owner, 1, false, false, SuppliedLine())], day).DeploymentSupply!;
        Assert.True(paused.Transfers is not { IsEmpty: false });
        Assert.Equal(goods, paused.At(from)!.Warehouse!.Stock);

        var ordinary = deployed with { Deployment = null, DeploymentSupply = null };
        var aggregate = ordinary with { DeploymentSupply = new([held with { RegionId = to, WithdrawUntil = null }], 0) };
        var baseline = DeploymentLogistics.Advance(ordinary, policy, null, date, events, traffic: day).DeploymentSupply!;
        var actual = DeploymentLogistics.Advance(aggregate, policy, null, date, events, traffic: day).DeploymentSupply!.At(to)!;
        Assert.True(baseline.At(to)!.Coverage > 0);
        Assert.Equal(baseline.At(to)!.Coverage, actual.Coverage);
        Assert.Equal(goods, actual.Warehouse!.Stock);
        Assert.Equal(default, actual.Warehouse.Used);
        Assert.Equal(default, actual.Warehouse.Incoming);
    }

    [Fact]
    public void DepotFacilitiesInspectionAndProlongedShortagesReduceCombatEnduranceGradually()
    {
        var day = Scenario.Start;
        var damaged = new DepotFacility("Field", day, day, 5, 10, .1, 1200, 0, 0, 10);
        var load = default(FieldCargo).WithRounds(new(10, 0, 0, 0, 0));
        var issued = CampaignModel.Consume(load, default, default, load, default, default, 0);
        var rationed = DepotFacilities.InspectIssue(issued, damaged);
        Assert.True(rationed.Coverage < issued.Coverage);
        Assert.Equal(load.Ammunition, rationed.Used.Ammunition + rationed.Stock.Ammunition, 9);
        Assert.Same(issued, DepotFacilities.InspectIssue(issued, damaged with { AgeDays = 1, Condition = 1 }));
        Assert.Equal(0, FieldOperations.AmmunitionStrain(1, 0, 0));
        var fourth = FieldOperations.AmmunitionStrain(4, .1, .2);
        var prolonged = FieldOperations.AmmunitionStrain(10, .1, .2);
        Assert.True(fourth > 0 && prolonged > fourth);
        Assert.True(FieldOperations.AmmunitionStrain(8, 1, .7) < fourth);
    }
}
