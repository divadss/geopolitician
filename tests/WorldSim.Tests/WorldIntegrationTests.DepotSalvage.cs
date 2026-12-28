using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static DefenseState SalvageForce(string owner, DateOnly date, double stock)
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == owner);
        var book = WarProduction.Start(force, Scenario.Security!, date.AddDays(1)) with
        {
            Stock = new(0, stock, 0, 0, 0),
            Target = new(0, 100, 0, 0, 0),
            Capacity = null
        };
        return force with { Sustainment = book, Governance = null, DeploymentSupply = null, Readiness = 80 };
    }

    private static RegionalDeploymentSupply SalvageStore(string region, double tons)
    {
        var cargo = default(FieldCargo).WithRounds(new(tons, 0, 0, 0, 0));
        return new(region, 500, 1, 0, null)
        {
            Warehouse = CampaignModel.Consume(cargo, default, default, default, default, default, 0)
        };
    }

    private static SecurityState SalvageAfterFall(DateOnly date)
    {
        var owner = SalvageForce("CZE", date, 50) with { DeploymentSupply = new([SalvageStore("site", 20)], 0) };
        var state = new SecurityState([owner, SalvageForce("FRA", date, 0)], [],
            Occupations: [new("site", "CZE", "FRA", "war", "war", "front", date)]);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var lost = AmmunitionLedger.EvacuateStores(Scenario, state,
            [new("CZE", "site", "FRA", "war", true, 1, .25, [])], date, reports);
        var notice = Assert.Single(reports);
        Assert.Equal(5, notice.Destroyed.Tons);
        Assert.Equal(15, notice.Pending.Tons + notice.Abandoned.Tons, 8);
        Assert.True(notice.Pending.Tons > 0 && notice.Abandoned.Tons > 0);
        Assert.Equal(30, lost.Defense[0].Sustainment!.Stock.SmallArms);
        Assert.Equal(0, lost.Defense[1].Sustainment!.Stock.SmallArms);
        return lost;
    }

    [Fact]
    public void DepotSalvageInspectionNeedsConsecutiveUncontestedDaysAndSurvivesSaving()
    {
        var start = February.Value.Date;
        var state = SalvageAfterFall(start);
        var lot = Assert.Single(state.Salvage!.Value);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        SecurityState Check(SecurityState snapshot, int day) =>
            AmmunitionLedger.Inspect(Scenario, snapshot, start.AddDays(day), reports);
        state = Check(Check(state, 0), 1);
        state = Check(state, 1);
        Assert.Equal(1, Assert.Single(state.Salvage!.Value).HeldDays);
        state = Check(state with { ContestedControl = [new("site", start.AddDays(2), [])] }, 2);
        Assert.Equal(0, Assert.Single(state.Salvage!.Value).HeldDays);
        var saved = JsonSerializer.Deserialize<SecurityState>(JsonSerializer.Serialize(state))!;
        state = saved with { ContestedControl = [] };
        for (var n = 1; n < lot.InspectionDays; n++) state = Check(state, 2 + n);
        Assert.Empty(reports);
        Assert.Equal(0, state.Defense[1].Sustainment!.Stock.SmallArms);
        state = Check(state, 2 + lot.InspectionDays);
        state = Check(state, 2 + lot.InspectionDays);
        var released = Assert.Single(reports);
        Assert.Equal("Released", released.Stage);
        Assert.Equal(lot.Pending, released.Captured);
        Assert.Equal(lot.Pending.SmallArms, state.Defense[1].Sustainment!.Stock.SmallArms);
        Assert.Equal(lot.Abandoned, Assert.Single(state.Salvage!.Value).Abandoned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DepotSalvageLiberationReturnsOnlyIntactRoundsStillAtTheSite(bool afterInspection)
    {
        var start = February.Value.Date;
        var state = SalvageAfterFall(start);
        var lot = Assert.Single(state.Salvage!.Value);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var date = start;
        if (afterInspection)
            for (var i = 0; i < lot.InspectionDays; i++)
            {
                date = date.AddDays(1);
                state = AmmunitionLedger.Inspect(Scenario, state, date, reports);
            }
        var credited = state.Defense[1].Sustainment!.Stock.SmallArms;
        Assert.Equal(afterInspection ? lot.Pending.Tons : 0, credited);
        state = AmmunitionLedger.Inspect(Scenario, state with { Occupations = [] }, date.AddDays(1), reports);
        state = AmmunitionLedger.Inspect(Scenario, state, date.AddDays(2), reports);
        Assert.Null(state.Salvage);
        Assert.Equal(15 - credited, Assert.Single(reports, r => r.Stage == "Recovered").Recovered.Tons, 8);
        Assert.Equal(45 - credited, state.Defense[0].Sustainment!.Stock.SmallArms, 8);
        Assert.Equal(credited, state.Defense[1].Sustainment!.Stock.SmallArms);
        Assert.Equal(20, state.Defense[0].Sustainment!.TotalLost.Tons);
    }

    [Fact]
    public void DepotSalvageUnclearedLotsExpireAfterThirtyDaysWithoutFurtherDebits()
    {
        var date = February.Value.Date;
        var state = SalvageAfterFall(date) with { ContestedControl = [new("site", date, [])] };
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var lastDay = AmmunitionLedger.Inspect(Scenario, state, date.AddDays(30), reports);
        Assert.Single(lastDay.Salvage!.Value);
        var later = AmmunitionLedger.Inspect(Scenario, lastDay with { Occupations = [], ContestedControl = [] },
            date.AddDays(31), reports);
        Assert.Null(later.Salvage);
        Assert.Empty(reports);
        Assert.Equal(state.Defense, later.Defense);
    }

    [Fact]
    public void DepotSalvageExpiredAmmunitionIsChargedOnceBeforeTheFacilityChangesHands()
    {
        var date = February.Value.Date;
        var row = SalvageStore("site", 20) with
        {
            Facility = new("Field", date.AddDays(-420), date, 20, 32, .5, 420, 0, 0, 0)
        };
        var owner = SalvageForce("CZE", date, 50) with { DeploymentSupply = new([row], 0) };
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var next = AmmunitionLedger.Retire(Scenario, new([owner], []), date, reports);
        var expired = Assert.Single(reports);
        Assert.Equal("Expired", expired.Stage);
        Assert.True(expired.Destroyed.Tons > 0);
        Assert.Equal(expired.Destroyed, next.Defense[0].Sustainment!.LostToday);
        Assert.Same(next, AmmunitionLedger.Retire(Scenario, next, date, reports));
        var closed = AmmunitionLedger.EvacuateStores(Scenario, next,
            [new("CZE", "site", "FRA", "war", true, 1, .5, [])], date, reports);
        var loss = Assert.Single(reports, r => r.Stage == "Overrun");
        Assert.Equal(20, expired.Destroyed.Tons + loss.Pending.Tons + loss.Destroyed.Tons + loss.Abandoned.Tons, 8);
        Assert.Equal(20, closed.Defense[0].Sustainment!.TotalLost.Tons, 8);
        Assert.Equal(30, closed.Defense[0].Sustainment!.Stock.SmallArms, 8);
    }

    [Theory]
    [InlineData("FRA", false)]
    [InlineData("IND", true)]
    public void DepotSalvageSignedCapitulationTransfersOnlyConventionalStoresOnHeldFronts(string owner, bool reverse)
    {
        var date = February.Value.Date;
        var state = WarheadDepots(owner);
        var sites = state.NuclearAffairs!.Countries[owner].Doctrine!.Inventory!.Stores;
        var region = sites[0].RegionId;
        var rear = sites[1].RegionId;
        var side = SuppliedLine();
        var line = new FieldFront(date, "Advance", 0, 10, 0, 1, .3, .7, side, side,
            [reverse ? new(.6, .3, 0, 0) : new(.3, .6, 0, 0)], 0, 0, 0);
        var battle = new BattleState("front", region, owner, date.AddDays(-4), 0, 4, 0, 0, []) { Line = line };
        var signed = new CapitulationState(owner, "Capitulation", date.AddDays(-1), date, .6, .6);
        var war = new DisputeState("war", "", reverse ? "PAK" : owner, reverse ? owner : "PAK", "", "",
            0, 0, date.AddDays(-5), date, null, "", [battle], Surrender: signed);
        var defender = SalvageForce(owner, date, 50) with
        {
            DeploymentSupply = new([SalvageStore(region, 10), SalvageStore(rear, 15)], 0)
        };
        state = state with
        {
            Disputes = [war],
            Defense = [defender, SalvageForce("PAK", date, 0)],
            Administration = [new(region, owner, owner, owner, "title", date.AddDays(-20), "Existing administration")]
        };
        ImmutableArray<DepotThreat> Assess(DisputeState conflict) =>
            DepotSecurity.Assess(Scenario, state with { Disputes = [conflict] }, date, null);
        Assert.Empty(Assess(war with { Surrender = null }));
        Assert.Empty(Assess(war with { Surrender = signed with { SignedOn = null } }));
        Assert.Empty(Assess(war with { Surrender = signed with { SignedOn = date.AddDays(-1) } }));
        foreach (var invalid in new[]
        {
            line with { LimitedTheatre = true }, line with { On = date.AddDays(-3) },
            line with { On = date.AddDays(1) }, line with { Sectors = [new(.3, .3, 0, 0)] },
            line with { Left = side with { Committed = 0 }, Right = side with { Committed = 0 } }
        })
            Assert.Empty(Assess(war with { Battles = [battle with { Line = invalid }] }));
        var threat = Assert.Single(Assess(war));
        Assert.True(threat.Overrun && threat.Surrendered);
        Assert.Equal(0, threat.Readiness);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var nuclear = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var same = nuclear.EvacuateStores(state, [threat], date, reports);
        Assert.Empty(reports);
        Assert.Same(state.NuclearAffairs, same.NuclearAffairs);
        var next = AmmunitionLedger.EvacuateStores(Scenario, same, [threat], date, reports);
        var lot = Assert.Single(next.Salvage!.Value);
        Assert.True(lot.Surrendered);
        Assert.Equal(0, Assert.Single(reports).Destroyed.Tons);
        Assert.Equal(40, next.Defense[0].Sustainment!.Stock.SmallArms);
        Assert.Equal(15, next.Defense[0].DeploymentSupply!.At(rear)!.Warehouse!.Stock.Ammunition);
        for (var i = 1; i <= lot.InspectionDays; i++)
            next = AmmunitionLedger.Inspect(Scenario, next, date.AddDays(i), reports);
        Assert.Equal(lot.Pending.Tons, next.Defense[1].Sustainment!.Stock.SmallArms);
        Assert.Empty(next.Occupations ?? []);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DepotSalvageEarlyWarningRequiresARapidBreakthroughOrSustainedPressure(bool ownerA)
    {
        var date = February.Value.Date;
        LineSample Sample(int age, double pressure) => new(date.AddDays(-age), ownerA ? 0 : pressure,
            ownerA ? pressure : 0, 100, 100);
        var battle = new BattleState("front", "region", "owner", date.AddDays(-4), 0, 4, 0, 0, []);
        bool Warn(double pressure, params LineSample[] history) =>
            DepotSecurity.Warned(battle with { Track = [.. history] }, ownerA, pressure, date);
        Assert.True(Warn(.45));
        Assert.False(Warn(.44));
        Assert.False(Warn(.29, Sample(1, .05)));
        Assert.True(Warn(.31, Sample(1, .15)));
        Assert.False(Warn(.31, Sample(1, .27)));
        Assert.True(Warn(.34, Sample(3, .32), Sample(2, .31), Sample(1, .34)));
        Assert.False(Warn(.34, Sample(4, .35), Sample(2, .31), Sample(1, .34)));
        Assert.False(Warn(.34, Sample(2, .32), Sample(1, .34), Sample(0, .45), Sample(-1, .9)));

        var closed = battle with
        {
            Administrator = "CZE",
            ClosedOn = date.AddDays(-1),
            Score = ownerA ? -100 : 100,
            Track = [Sample(3, .15), Sample(2, .31), Sample(1, 1)]
        };
        var war = new DisputeState("war", "", ownerA ? "CZE" : "FRA", ownerA ? "FRA" : "CZE", "", "",
            0, 0, battle.OpenedOn, null, null, "", [closed]);
        var state = new SecurityState([SalvageForce("CZE", date, 50)], [war],
            Occupations: [new("region", "CZE", "FRA", "war", "war", "front", date)]);
        var fall = Assert.Single(DepotSecurity.Assess(Scenario, state, date, null));
        Assert.Equal(.8 / 3, fall.Readiness, 8);
    }
}
