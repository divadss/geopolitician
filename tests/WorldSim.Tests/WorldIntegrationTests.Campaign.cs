using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CampaignFreightConservesEveryCommodityAndCannotSpendFuelAsFood()
    {
        FieldCargo stock = new(8, 9, 2, 4);
        FieldCargo dispatched = new(1, 0, 0, 3);
        FieldCargo need = new(1, 1, 3, 3);
        var depot = CampaignModel.Consume(stock, default, default, need, dispatched, default, 0);
        Assert.Equal(stock, depot.Used.Plus(depot.Stock).Plus(dispatched));
        Assert.Equal(new FieldCargo(1, 1, 2, 1), depot.Used);
        Assert.InRange(depot.Coverage, .7, .99);
        var next = CampaignModel.Consume(depot.Stock, default, default, need, default, default, 0);
        Assert.True(next.Coverage < depot.Coverage);
        Assert.Equal(0, next.Used.Food);
    }

    [Fact]
    public void CampaignOrdersAndConvoysSurviveSaveAndLegacyStates()
    {
        var date = new DateOnly(2002, 4, 1);
        var food = new FieldCargo(0, 0, 3, 0);
        var warehouse = CampaignModel.Consume(default, default, default, food, default, default, 0)
            with
        { OnRoute = [new(date, food)] };
        var depot = new RegionalDeploymentSupply("r", 100, 0, 0, null) { Warehouse = warehouse };
        var saved = JsonSerializer.Deserialize<RegionalDeploymentSupply>(JsonSerializer.Serialize(depot));
        Assert.Equal(food, Assert.Single(saved!.Warehouse!.OnRoute).Cargo);
        var legacy = JsonSerializer.Deserialize<RegionalDeploymentSupply>("""{"RegionId":"r","Personnel":12}""");
        Assert.Null(legacy!.Warehouse);
        var order = new CampaignOrder(date, date, "Prepare", 1000, 500, 10, 11, 0, null);
        var theatre = new TheatreBudget("war", "Border", 1000, 500, 0, [], 0, null) { Order = order };
        Assert.Equal(order, JsonSerializer.Deserialize<TheatreBudget>(JsonSerializer.Serialize(theatre))!.Order);
    }

    [Fact]
    public void CampaignLogisticsRespectsPostureAndAvailableCommand()
    {
        var idle = CampaignModel.Consumption(1000, .9, .1, 0);
        var assault = CampaignModel.Consumption(1000, .9, 1, 0);
        var moving = CampaignModel.Consumption(1000, .9, .1, 1);
        Assert.True(moving.Fuel > idle.Fuel);
        Assert.True(assault.Ammunition > moving.Ammunition);
        Assert.Equal(idle.Food, assault.Food);
        Assert.True(CampaignModel.FrontLimit(500000, .9, 8, 0) > CampaignModel.FrontLimit(500000, .9, 8, 1));
        Assert.Equal(1, CampaignModel.FrontLimit(500000, .9, 1, 0));
        Assert.True(CampaignModel.Throughput(200000, .7, .5, .9, CampaignTuning.Default) >
            CampaignModel.Throughput(200000, .7, .5, .1, CampaignTuning.Default));
    }

    [Fact]
    public void CampaignArtilleryNeedsAmmunitionAndFiringOrdersOnQuietDays()
    {
        var a = SuppliedLine();
        var b = a with { Guns = 30, Posture = "Offensive preparation" };
        var member = new BattleParticipation("A", ConflictSide.A, 1, 70, 70, DeployedPersonnel: a.Committed);
        var line = new FieldFront(new(2000, 1, 1), "Holding", 0, 50, .1, .9, 0,
            .6, a, b, [new(.4, .4, .4, .4)], 0, 0, 0);
        var risk = ConflictRecoveryCalendar.Exposure(line, member, out var artillery);
        Assert.True(risk > 0);
        Assert.Equal(artillery, risk);
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(line with { Right = b with { Ammunition = 0 } }, member));
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(line with { Right = b with { Posture = "Conserve" } }, member));
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(line with { Intensity = 0 }, member));
    }

    [Fact]
    public void CampaignDetachmentsRetainTheirShareOfAuthorisedStrength()
    {
        var unit = new ArmyFormation("g", "r", MilitaryBranch.Land, 2000) { Establishment = 3000 };
        var split = unit with { Personnel = 500, Establishment = CampaignModel.Establishment(unit, 500) };
        Assert.Equal(CampaignModel.Staffing(unit), CampaignModel.Staffing(split));
        Assert.True(CampaignModel.Staffing(split with { ServiceType = "Mobilized" }) < CampaignModel.Staffing(split));
    }

    [Fact]
    public void CampaignLandingTransfersOnlyTheDisembarkingShareOfStores()
    {
        var stock = new FieldCargo(12, 4, 8, 8);
        var depot = CampaignModel.Consume(stock, default, default, default, default, default, 0);
        DeploymentSupply supplies = new([new RegionalDeploymentSupply("port", 400, 1, 0, null) { Warehouse = depot }], 0);
        var landed = CampaignFreight.Land(supplies, "port", "island", 100)!;
        Assert.Equal(stock.Scale(.25), landed.Regions.Single(r => r.RegionId == "island").Warehouse!.Stock);
        Assert.Equal(stock, landed.Regions[0].Warehouse!.Stock.Plus(landed.Regions[1].Warehouse!.Stock));
        Assert.Equal(400, landed.Regions.Sum(r => r.Personnel));
    }

    [Fact]
    public void CampaignSmallLandingDoesNotDivertAnEntireConvoysRations()
    {
        var crossing = new OverseasLift("port", "base", 0, 900, 8) { VoyageDays = 12 };
        var unit = new ArmyFormation("g", "r", MilitaryBranch.Land, 900,
            Mission: new("war", "coast", false, crossing));
        var landed = unit with { Personnel = 100, Mission = new("war", "coast", false, crossing with { Remaining = 0 }) };
        var voyage = CampaignFreight.Voyage([landed, unit], 1000);
        Assert.Equal(.9, voyage.Aboard);
        Assert.Equal(12, voyage.Days);
        Assert.Equal(10.8, voyage.Carry, 5);
        Assert.Equal(0, CampaignFreight.Voyage([landed], 100).Carry);
    }

    [Fact]
    public void CampaignOrdersAndFreightRunInsideAnOrdinaryWarDay()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        for (var i = 0; i < 10; i++) world = engine.Advance(world, true);
        var forces = world.Security!.Defense.Where(d => d.CountryId is "RUS" or "UKR").ToArray();
        Assert.All(forces, f =>
        {
            var budget = Assert.IsType<ForceBudget>(f.Deployment);
            Assert.InRange(budget.MovementUsed, 0, budget.MovementCapacity);
            var committed = ArmyFormations.For(f.Composition!)
                .Where(g => DeploymentLogistics.CommittedMission(g) != null).Sum(g => g.Personnel);
            Assert.InRange(budget.Theatres.Sum(t => t.Assigned), 0, committed);
            Assert.Contains(budget.Theatres, t => t.Order is { DailyTons: > 0 } && t.Order.Approved < world.Date);
        });
        Assert.Contains(forces.SelectMany(f => f.DeploymentSupply?.Regions ?? []),
            r => r.Warehouse is { Demand.Tons: > 0, Used.Tons: > 0 });
    }
}
