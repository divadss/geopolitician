using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FRA")]
    [InlineData("IND")]
    [InlineData("CZE")]
    public void AmmunitionPeacetimeEstimateMatchesTheOpeningAccountWithoutStartingADailyBook(string id)
    {
        var date = February.Value.Date;
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == id) with { Sustainment = null };
        var rules = Scenario.Security!;
        var estimate = AmmunitionBalance.Read(rules, force, date, includeEstimate: true)!;
        Assert.True(estimate.Estimated);
        Assert.Null(force.Sustainment);
        Assert.Equal(date, estimate.On);
        Assert.Equal(default, estimate.Used);
        Assert.True(estimate.Stock.Tons > 0);
        var book = WarProduction.Start(force, rules, date.AddDays(1));
        var mobilised = force with { Sustainment = book };
        var actual = AmmunitionBalance.Read(rules, mobilised, date)!;
        Assert.Equal(estimate with { Estimated = false }, actual);
        Assert.Null(AmmunitionBalance.Read(rules, mobilised, date.AddDays(-1), includeEstimate: true));
        Assert.Null(AmmunitionBalance.Read(rules, force, date));
    }

    [Fact]
    public void AmmunitionSuspendingADeploymentKeepsTheStockButDoesNotRepeatYesterdaysIssues()
    {
        var world = February.Value;
        var day = world.Date;
        var security = NuclearWar();
        var cargo = default(FieldCargo).WithRounds(new(5, 2, 1, 0, 0));
        var depot = new RegionalWarehouse(cargo, cargo, cargo, default, default, default, 1, .2)
        { Used = cargo, OnRoute = [new(day.AddDays(1), cargo)], ShoreTons = 8 };
        var row = new RegionalDeploymentSupply("paused", 0, 0, 1, day.AddDays(3)) { Warehouse = depot };
        var owner = security.Defense.Single(f => f.CountryId == "USA");
        var force = owner with
        {
            Composition = owner.Composition! with { Formations = [] },
            DeploymentSupply = new([row], 0) { IssuedOn = day.AddDays(-1) }
        };
        var traffic = new MovementDay(Scenario, security, world.Countries.ToDictionary(c => c.Id), day, null, null);
        var next = DeploymentLogistics.Advance(force, new(600, 1, .2, .5, 14, 14), null, day,
            System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>(), traffic: traffic);
        var paused = Assert.Single(next.DeploymentSupply!.Regions).Warehouse!;
        Assert.Equal(cargo, paused.Stock);
        Assert.Equal(cargo, Assert.Single(paused.OnRoute).Cargo);
        Assert.Equal(default, paused.Used);
        Assert.Equal(default, paused.Incoming);
        Assert.Equal(cargo.Rounds.Scale(2), AmmunitionLedger.Reserved(next.DeploymentSupply));
    }

    [Fact]
    public void AmmunitionQueuesStayWithTheirOwnWarehouseAfterTheLastUnitLeaves()
    {
        var world = February.Value;
        var day = world.Date;
        var force = world.Security!.Defense.Single(f => f.CountryId == "CZE");
        var areas = Scenario.Countries.Single(c => c.Id == force.CountryId).Regions
            .Select(r => r.Id).Order(StringComparer.Ordinal).Take(3).ToArray();
        var later = new FreightShipment(day.AddDays(1), default(FieldCargo).WithRounds(new(1, 0, 3, 0, 0)));
        var today = new FreightShipment(day, default(FieldCargo).WithRounds(new(2, 1, 0, 4, 0)));
        var old = new Dictionary<string, RegionalDeploymentSupply>();
        foreach (var i in new[] { 1, 0 })
            old[areas[i]] = new(areas[i], 0, 0, 0, null)
            {
                Warehouse = CampaignModel.Consume(default, default, default, default, default, default, 0,
                    [i == 0 ? later : today])
            };
        var traffic = new MovementDay(Scenario, world.Security, world.Countries.ToDictionary(c => c.Id), day, null, null);
        var result = CampaignFreight.Supply(force, new() { [areas[2]] = 0, [areas[1]] = 0 },
            Array.Empty<ArmyFormation>().ToLookup(g => g.Mission!.RegionId), old, [], traffic, 0, _ => 1, out var spent);
        Assert.Equal(0, spent);
        Assert.Equal(3, result.Count);
        Assert.Equal(later, Assert.Single(result[areas[0]].OnRoute));
        Assert.Equal(default, result[areas[0]].Stock);
        Assert.Empty(result[areas[1]].OnRoute);
        Assert.Equal(today.Cargo, result[areas[1]].Stock);
        Assert.Equal(today.Cargo, result[areas[1]].Incoming);
        Assert.Empty(result[areas[2]].OnRoute);
        Assert.Equal(default, result[areas[2]].Stock);
        Assert.Equal(today, Assert.Single(old[areas[1]].Warehouse!.OnRoute));
    }

    [Fact]
    public void AmmunitionFieldLoadsRespectLocalEquipmentAndIgnoreForeignWings()
    {
        var target = new AmmunitionLoad(4, 2, 1, 1, 2);
        static FieldLot Lot(string id, string role) => new(id, "formation", role, 1, 3, 0, 0, 1, 1, 0, 0);
        var initial = AmmunitionLedger.FieldMix(target, "X", null, false);
        Assert.Equal(new AmmunitionLoad(.5, .25, .125, .125, 0), initial);
        var ground = AmmunitionLedger.FieldMix(target, "X",
            [Lot("X", "TowedArtillery"), Lot("Y", "Fighters"), Lot("Y", "RocketArtillery")], false);
        Assert.Equal(new AmmunitionLoad(.8, 0, .2, 0, 0), ground);
        var joint = AmmunitionLedger.FieldMix(target, "Y", [Lot("X", "TowedArtillery"), Lot("Y", "Fighters")], false);
        Assert.Equal(1d / 3, joint.Aviation, 12);
        Assert.Equal(0, joint.Tube);
        Assert.Equal(1, joint.Tons, 12);
        Assert.Equal(.2, AmmunitionLedger.FieldMix(target, "X", null, true).Aviation, 12);
    }

    [Fact]
    public void AmmunitionFieldIssuesReturnToTheirOwnDepotsAfterLocalCombat()
    {
        var day = new DateOnly(2000, 1, 4);
        var draw = new FieldCargo(2, 0, 1, 4).WithRounds(new(5, 1, 2, 0, 3));
        var loaded = CampaignModel.Consume(draw.Scale(2), default, default, draw, default, default, 0);
        RegionalDeploymentSupply Row(string region) => new(region, 500, 1, 0, null) { Warehouse = loaded };
        var supply = new DeploymentSupply([Row("front"), Row("rear")], 0) { IssuedOn = day };
        var fighting = new Dictionary<string, AmmunitionLoad> { ["front"] = new(3, 4, 0, 2, 0) };
        Assert.Same(supply, AmmunitionLedger.Settle(supply, day.AddDays(1), fighting));
        var closed = AmmunitionLedger.Settle(supply, day, fighting)!;
        var front = closed.At("front")!.Warehouse!;
        var rear = closed.At("rear")!.Warehouse!;
        Assert.Equal(draw.WithRounds(new(3, 1, 0, 0, 0)), front.Used);
        Assert.Equal(draw.WithRounds(new(7, 1, 4, 0, 6)), front.Stock);
        Assert.Equal(draw.WithRounds(default), rear.Used);
        Assert.Equal(draw.WithRounds(draw.Rounds.Scale(2)), rear.Stock);
        Assert.Same(closed, AmmunitionLedger.Settle(closed, day, fighting));
        Assert.Equal(draw.Rounds.Scale(4), AmmunitionLedger.Reserved(closed).Add(front.Used.Rounds));
    }

    [Theory]
    [InlineData(null, 0, 0)]
    [InlineData("front", 1, 1)]
    [InlineData("other", 1, 0)]
    public void AmmunitionOnlyFightingInTheSameRegionSpendsTheLocalIssue(string? region, int national, int local)
    {
        var world = February.Value;
        var day = world.Date.AddDays(1);
        var force = world.Security!.Defense.Single(d => d.CountryId == "IND") with { ApprovedMonthlyBudget = 0 };
        var book = WarProduction.Start(force, Scenario.Security!, day);
        var issue = default(FieldCargo).WithRounds(new(5, 0, 0, 0, 1));
        var depot = CampaignModel.Consume(issue, default, default, issue, default, default, 0);
        var row = new RegionalDeploymentSupply("front", 300, 1, 0, null) { Warehouse = depot };
        var owner = force with { Sustainment = book, DeploymentSupply = new([row], 0) { IssuedOn = day } };
        var state = world.Security with { Defense = [owner], BattleUpdates = [], Disputes = [], StrategicHistory = [] };
        if (region != null)
        {
            var side = SuppliedLine() with { Committed = 300, Engaged = 200 };
            var battle = new BattleDay("local", day, "Active", 0, 0, 1, null, "Holding",
                Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), Participation: [new(force.CountryId, ConflictSide.A, 1, 1, 1)],
                RegionId: region)
            {
                Line = new(day, "Holding", 0, 40, .1, 1, .2, 1, side, side, [new(0, 1, 0, 0) { Hours = 8 }], 0, 0, 0)
            };
            state = state with { BattleUpdates = [battle] };
        }
        var next = WarProduction.Close(Scenario, state, day, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
        var actual = Assert.Single(next.Defense);
        Assert.Equal(national, actual.Sustainment!.Used.SmallArms, 8);
        Assert.Equal(book.Stock.SmallArms - national, actual.Sustainment.Stock.SmallArms, 8);
        Assert.Equal(book.Stock.Aviation, actual.Sustainment.Stock.Aviation, 8);
        var expected = issue.WithRounds(issue.Rounds with { SmallArms = 5 - local });
        Assert.Equal(expected, actual.DeploymentSupply!.At("front")!.Warehouse!.Stock);
        Assert.Equal(expected.Rounds, AmmunitionLedger.Reserved(actual.DeploymentSupply));
    }

    [Fact]
    public void AmmunitionDistributionPreservesClassesAndNoLoadCanReplaceAnother()
    {
        var request = new AmmunitionLoad(1, 2, 4, 8, 16);
        var available = request with { Tube = 0, Tank = 6 };
        var depot = CampaignModel.Consume(default, default(FieldCargo).WithRounds(available), default,
            default(FieldCargo).WithRounds(request), default, default, 0);
        Assert.Equal(0, depot.Used.Rounds.Tube);
        Assert.Equal(2, depot.Used.Rounds.Tank);
        Assert.Equal(4, depot.Stock.Rounds.Tank);
        Assert.Equal(27, depot.Used.Ammunition);
        Assert.True(depot.Coverage < 1);
        var ratio = AmmunitionLedger.Shares(available, request.Scale(2));
        Assert.Equal(new AmmunitionLoad(1, 4, 0, 8, 16), request.Share(ratio).Scale(2));
        var cargo = new FieldCargo(2, 0, 1, 3).WithRounds(request);
        var stock = CampaignModel.Consume(cargo, default, default, default, default, default, 0) with
        { OnRoute = [new(Scenario.Start.AddDays(1), cargo) { Sea = true }] };
        var (damaged, lost) = ConflictRecoveryCalendar.RaidStores(stock, StrikeTarget.Depot, "a", Scenario.Start, .25);
        var (after, sunk) = ConflictRecoveryCalendar.RaidStores(damaged, StrikeTarget.Convoy, "a", Scenario.Start, .5);
        Assert.Equal(cargo.Scale(.25), lost);
        Assert.Equal(cargo.Scale(.5), sunk);
        Assert.Equal(cargo.Scale(2), lost.Plus(sunk).Plus(after.Stock).Plus(Assert.Single(after.OnRoute).Cargo));
        Assert.Equal(cargo, JsonSerializer.Deserialize<FieldCargo>(JsonSerializer.Serialize(cargo)));
    }

    [Fact]
    public void AmmunitionRestoreKeepsOldTonnageAndClassifiesOnce()
    {
        var day = Scenario.Start;
        var load = new FieldCargo(1, 4, 2, 3);
        var depot = CampaignModel.Consume(load, default, default, default, default, default, 0) with
        { OnRoute = [new(day.AddDays(1), load)] };
        DeploymentSupply old = new([new RegionalDeploymentSupply("r", 200, 1, 0, null) { Warehouse = depot }], 0);
        var save = JsonSerializer.Serialize(old);
        Assert.DoesNotContain("Rounds", save);
        var total = new AmmunitionLoad(2, 2, 2, 1, 1);
        var next = AmmunitionLedger.Restore(JsonSerializer.Deserialize<DeploymentSupply>(save), total)!;
        Assert.Equal(total, AmmunitionLedger.Reserved(next));
        Assert.Equal(load.Tons, next.At("r")!.Warehouse!.Stock.Tons);
        Assert.Same(next, AmmunitionLedger.Restore(next, total.Scale(2)));
        var landed = CampaignFreight.Land(next, "r", "s", 100)!;
        Assert.Equal(total, AmmunitionLedger.Reserved(landed));
        Assert.Equal(total.Scale(.25), landed.At("s")!.Warehouse!.Stock.Rounds);
    }

    [Theory]
    [InlineData("FRA")]
    [InlineData("IND")]
    public void AmmunitionDamagePostsOnlyOnceAndReservedCargoCannotBeSpentOrDonated(string id)
    {
        var world = February.Value;
        var day = world.Date.AddDays(1);
        var force = world.Security!.Defense.Single(d => d.CountryId == id) with { ApprovedMonthlyBudget = 0 };
        var rules = Scenario.Security!;
        var book = WarProduction.Start(force, rules, day) with { ReserveKits = 0 };
        var plan = CampaignCapacityModel.Requirements(rules.EquipmentEstimates![id]);
        var opening = AmmunitionLedger.National(book, plan);
        Assert.True(opening.SmallArms > 0 && opening.Heavy.Total > 0 && opening.Aviation > 0);
        var cargo = default(FieldCargo).WithRounds(opening.Scale(.25));
        var depot = CampaignModel.Consume(cargo, default, default, default, default, default, 0);
        var (after, lost) = ConflictRecoveryCalendar.RaidStores(depot, StrikeTarget.Depot, "area", day, .5);
        var enemy = "opponent";
        var contact = new AirContact("war", id, StrikeTarget.Depot, "area", null, day, 1, enemy);
        var raid = new StrategicIncidentRecord(new("report", day, "war", enemy, "area", StrategicIncidentKind.Bombardment), "report")
        { Mission = new(contact, StrikePlatform.Bomber, "base", 0, false, false, 1, 1) { Supplies = lost } };
        var country = force with
        {
            Sustainment = book,
            DeploymentSupply = new([new RegionalDeploymentSupply("area", 100, 1, 0, null) { Warehouse = after }], 0)
        };
        var state = world.Security with { Defense = [country], BattleUpdates = [], Disputes = [], StrategicHistory = [raid] };
        var events = System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>();
        var next = WarProduction.Close(Scenario, state, day, events);
        var ledger = next.Defense[0].Sustainment!;
        Assert.Equal(lost.Rounds, ledger.LostToday);
        Assert.Equal(lost.Rounds, ledger.TotalLost);
        Assert.Equal(book.Stock.Shells - lost.Rounds.Heavy.Total, ledger.Stock.Shells, 7);
        Assert.Equal(ledger.Stock.Shells, ledger.Capacity!.Magazine.Total, 7);
        var replay = WarProduction.Close(Scenario, next, day, events);
        Assert.Equal(ledger, replay.Defense[0].Sustainment);
        var held = AmmunitionLedger.Reserved(country.DeploymentSupply);
        var (balance, pledged, shipment) = AmmunitionLedger.Pledge(ledger, held, plan, ledger.Stock);
        var returned = AmmunitionLedger.Receive(balance, plan, pledged, shipment);
        Assert.Equal(ledger.Stock.Shells, returned.Stock.Shells, 7);
        Assert.Equal(ledger.Capacity.Magazine.Tank, returned.Capacity!.Magazine.Tank, 7);
        Assert.Equal(ledger.Stock.SmallArms - held.SmallArms, pledged.SmallArms, 8);
        Assert.Equal(ledger.Stock.Shells - held.Heavy.Total, pledged.Shells, 7);
        var consumed = WarProduction.Produce(country, rules, day.AddDays(1), ledger,
            book.Stock, 1, 0, 0, 0, requested: opening.Heavy);
        Assert.Equal(held.SmallArms, consumed.Stock.SmallArms, 7);
        Assert.Equal(held.Heavy.Total, consumed.Stock.Shells, 7);
        Assert.Equal(held.Aviation, consumed.Stock.Aviation, 7);
        Assert.Equal(book.Stock.Shells, consumed.Stock.Shells + consumed.Used.Shells + lost.Rounds.Heavy.Total, 7);
    }
}
