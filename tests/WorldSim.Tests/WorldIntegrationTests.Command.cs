using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldSupportIncludesOpeningMilitaryElectronicsBeforeCivilMilestones()
    {
        Assert.Equal(0, FieldOperations.MobileDefence(0, 1000, 100, 80));
        Assert.Equal(0, FieldOperations.MobileDefence(5000, 0, 0, 80));
        Assert.Equal(2, FieldOperations.MobileDefence(5000, 110, 30, 80));
        var opening = FieldOperations.Electronics(12, 80, 0);
        Assert.InRange(opening, .1, .25);
        Assert.Equal(0, FieldOperations.Electronics(0, 80, 0));
        Assert.True(FieldOperations.Electronics(12, 80, 4) > opening);
    }

    [Fact]
    public void FieldCommandNeedsSustainedCollapseAndRespectsGovernmentInExile()
    {
        Assert.Null(FieldOperations.Capitulation(.49, 1, 0, 0, 100, true, false, false));
        Assert.Null(FieldOperations.Capitulation(1, 1, 0, 0, 100, true, true, true));
        Assert.Equal("Negotiated surrender", FieldOperations.Capitulation(.6, .7, 18, 19, 40, false, false, false));
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var security = world.Security!;
        var war = WorldEngine.Pair(Scenario, security, "RUS", "UKR")!;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = security.Defense.ToDictionary(d => d.CountryId);
        forces["UKR"] = forces["UKR"] with { ActivePersonnel = 0 };
        var occupied = security with
        {
            Occupations = [.. Scenario.Countries.Single(c => c.Id == "UKR").Regions.Select(r =>
                new RegionalOccupation(r.Id, "UKR", "RUS", war.Id, war.ActiveWarId ?? war.Id, war.Battles[0].Id, world.Date))]
        };
        var fields = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = world.Date.AddDays(40);
        var pending = fields.ReviewCommand(war, occupied, null, countries, forces, date, events);
        Assert.Equal("Unconditional surrender", pending.Surrender?.Kind);
        Assert.Null(pending.Surrender?.SignedOn);
        Assert.Null(fields.ReviewCommand(pending, security, null, countries, forces, date.AddDays(7), events).Surrender);
        var signed = fields.ReviewCommand(pending, occupied, null, countries, forces, date.AddDays(7), events);
        Assert.Equal(date.AddDays(7), signed.Surrender?.SignedOn);
    }

    [Fact]
    public void FieldPrisonerExchangePreservesBothPersonnelAndEligibility()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var security = world.Security!;
        var war = WorldEngine.Pair(Scenario, security, "RUS", "UKR")!;
        var date = new DateOnly(2000, 2, 1);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        ServiceRecoveryCohort Captive(string id, int n) => new(id, id, id, MilitaryBranch.Land,
            date.AddDays(70), n, n - 1, 0, 0, "captive", WarId: war.ActiveWarId ?? war.Id);
        var talks = security with { Disputes = [war with { MediationOfferedOn = date }] };
        var rows = ConflictRecoveryCalendar.Exchange(talks, [Captive("RUS", 11), Captive("UKR", 5)], date, events);
        Assert.Equal(16, rows.Sum(c => c.Personnel));
        Assert.Equal(14, rows.Sum(c => c.EligibleForService));
        Assert.Equal(10, rows.Where(c => c.DueOn == date).Sum(c => c.Personnel));
        var rest = Assert.Single(rows, c => c.DueOn > date);
        var peace = security with { Disputes = [war with { PeaceOn = date }] };
        Assert.Equal(date, Assert.Single(ConflictRecoveryCalendar.Exchange(peace, [rest], date, events)).DueOn);
    }

    [Fact]
    public void FieldShipmentsArriveOnceAndFailWhenTheDepotIsCutOff()
    {
        var world = new WorldEngine(Scenario).Create();
        var state = world.Security!;
        var depot = Scenario.Countries.Single(c => c.Id == "UKR").Regions.MaxBy(r => r.Population)!.Id;
        var fields = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        MovementDay Next(FieldLogistics? prior, int days, bool blocked = false)
        {
            var day = new MovementDay(Scenario, state with { FieldLogistics = prior }, world.Countries.ToDictionary(c => c.Id),
                world.Date.AddDays(days), null, blocked ? new Dictionary<string, double> { [depot] = 1 } : null);
            day.Supplies[("b", "UKR")] = new(1, 800, 1, true, false);
            fields.Dispatch(day, [new("b", "UKR", 1200, [[depot]])], null);
            return day;
        }
        var dispatched = Next(null, 0);
        Assert.Equal(0, dispatched.Supplies[("b", "UKR")].Capacity);
        Assert.Equal(2, dispatched.Supplies[("b", "UKR")].Delay);
        Assert.Equal(1200, Assert.Single(dispatched.Logistics!.Shipments).Load);
        var arrived = Next(dispatched.Logistics, 2);
        Assert.Equal(1, arrived.Supplies[("b", "UKR")].Capacity);
        Assert.Equal(0, Next(arrived.Logistics, 3).Supplies[("b", "UKR")].Capacity);
        Assert.Equal(0, Next(dispatched.Logistics, 2, true).Supplies[("b", "UKR")].Capacity);
    }

    [Fact]
    public void FieldLossesOfPurchasedEquipmentCannotBeRestoredByReassigningCrews()
    {
        var world = new WorldEngine(Scenario).Create();
        var force = world.Security!.Defense.Single(d => d.CountryId == "RUS");
        var depot = Scenario.Countries.Single(c => c.Id == "RUS").Regions[0].Id;
        var purchase = new EquipmentPurchase(Guid.NewGuid(), EquipmentType.MainBattleTanks, 1000, 60, depot,
            CrewSource.Infantry, 4, 1000, world.Date, ProcurementStatus.Delivered, world.Date);
        var crew = new ArmyFormation("crew", depot, MilitaryBranch.Land, 4000, EquipmentPurchaseId: purchase.Id);
        force = force with { EquipmentPurchases = [purchase], Composition = force.Composition! with { Formations = [crew] } };
        var side = new FieldForce(4000, 4000, 0, .8, .8, .8, 1, .5, 0, 0, .5, .5, 0, 0, 16, 0, 1, 50, .5, 0, 0, 0, 1000, 0, 0);
        var fields = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var issued = new FieldLot("RUS", crew.Id, purchase.Type.ToString(), 60, 1000, 0, 0, 4, .6, 0, .8, purchase.Id);
        var opposition = Kit([]) with { Units = [new("UKR", "guard", 1000, 0, 0, "land", 0, 0)] };
        var line = new FieldFront(world.Date, "Isolated", 20, 100, .4, .8, .1, 1,
            side with { Report = Kit([issued]) }, side with { Report = opposition },
            [new(.4, .5, 0, 0) { Hours = 16, Intensity = 1, EngagedA = 4000, EngagedB = 1000 }], .4, .1, .2);
        line = line with { Left = fields.CloseField(line, ConflictSide.A, "test") };
        var day = new BattleDay("test", world.Date, "Active", 0, 0, 4, null, "Isolated",
            Calculation: new(0, 0, 0, 0, 0, 0, 1, 0),
            Participation: [new("RUS", ConflictSide.A, 1, 50, 50, null, 4000),
                new("UKR", ConflictSide.B, .01, 50, 50, null, 1000)])
        { Line = line };
        var security = world.Security with { Defense = [force, world.Security.Defense.Single(d => d.CountryId == "UKR")], BattleUpdates = [day] };
        var result = fields.Inventory(security, world.Date);
        var unit = result.Defense[0];
        var loss = unit.EquipmentPurchases!.Value[0].FieldLoss!;
        Assert.True(loss.Abandoned > 0);
        Assert.True(result.Defense[1].FieldInventory!.Value.Single(r => r.Category == EquipmentCategory.Tanks).Salvaged >= loss.Abandoned);
        var entry = Assert.Single(EquipmentRoster.PurchasesAt(unit, world.Date));
        Assert.Equal(1000 - loss.Destroyed - loss.Abandoned, entry.Count);
        Assert.Equal(entry.Count - loss.InRepair, Assert.Single(entry.Groups!).ReadyCount);
    }

    [Fact]
    public void FieldClearanceAndTaxCollectionRespectActualControl()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var state = world.Security!;
        var war = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!;
        var date = world.Date.AddDays(12);
        var side = new FieldForce(100, 100, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 1, 50, .5, 0, 0, 0, 0, 0, 0);
        var line = new FieldFront(date, "Advance", 20, 100, .4, .8, .1, .6, side, side, [new(.4, .5, 0, 0)], .4, .1, .2);
        var battle = war.Battles[0] with { Line = line };
        var active = state with { Disputes = [war with { Battles = [battle] }] };
        Assert.InRange(FieldOperations.CollectionLoss(active)[battle.RegionId], .1, .5);
        var closed = state with { Disputes = [war with { Battles = [battle with { ClosedOn = date }] }] };
        Assert.Empty(FieldOperations.CollectionLoss(closed));
        var hazard = FieldOperations.ClearMines(closed, date);
        Assert.Equal(.4, Assert.Single(hazard.Clearance!.Value).Hazard);
        var next = FieldOperations.ClearMines(hazard, new DateOnly(2000, 3, 1));
        Assert.Equal(.38, Assert.Single(next.Clearance!.Value).Hazard, 6);
        Assert.Null(FieldOperations.ClearMines(active with { Clearance = next.Clearance }, date).Clearance);
    }
}
