using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NuclearTransfersWaitDivertAndReturnWithoutRestoringTheDepartedBalance()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("IND");
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        NuclearDoctrine Current() => state.NuclearAffairs!.Countries["IND"].Doctrine!;
        WarheadTransfer Active() => Assert.Single(Current().Inventory!.Transfers!.Value);
        var stores = Current().Inventory!.Stores;
        var threat = new DepotThreat("IND", stores[2].RegionId, "PAK", "survival", false, .5, 1, [stores[3].RegionId]);
        Assert.Same(state, model.EvacuateStores(state, [threat with { Surrendered = true }], date, reports));
        state = model.EvacuateStores(state, [threat], date, reports);
        var trip = Active();
        state = model.EvacuateStores(state with { BufferRegions = [.. stores.Select(s => s.RegionId)] },
            [], date.AddDays(1), reports);
        Assert.True(Active().Paused);
        Assert.Equal(trip.DurationDays, Active().RemainingDays);
        Assert.Single(reports);
        state = model.EvacuateStores(state with { BufferRegions = [stores[3].RegionId] }, [], date.AddDays(2), reports);
        Assert.True(Active().Diverted);
        Assert.Equal(stores[1].RegionId, Active().Destination);
        state = model.EvacuateStores(state with { BufferRegions = [stores[1].RegionId, stores[3].RegionId] },
            [], date.AddDays(3), reports);
        Assert.True(Active().Returning);
        Assert.Equal(stores[2].RegionId, Active().Destination);
        Assert.Equal(0, Current().Inventory!.Stores[2].Available);
        var duration = Active().DurationDays;
        for (var i = 1; i <= duration; i++)
            state = model.EvacuateStores(state, [], date.AddDays(3 + i), reports);
        Assert.Equal("Returned", reports[^1].Stage);
        var current = Current();
        Assert.Equal(0, current.InTransit);
        Assert.True(current.Inventory!.Balances(current));
        Assert.Equal(1, current.Inventory.Stores[2].Sealed);
    }

    [Fact]
    public void WarheadCustodyTalksNeedAStableTruceAndKeepNegotiatedReturnsUnderReview()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("IND");
        var governments = February.Value.Countries.ToDictionary(c => c.Id, c => c with { Assembly = null });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        NuclearDoctrine Current() => state.NuclearAffairs!.Countries["IND"].Doctrine!;
        WarheadStore Store() => Current().Inventory!.Stores[1];
        void Review(int days) => state = model.ReviewWarheadControl(state, governments, date.AddDays(days), events);
        var rival = state.NuclearAffairs!.Countries["PAK"].Doctrine;
        state = model.SecureStores(state with
        { Occupations = [new(Store().RegionId, "IND", "PAK", "survival", "current", "battle", date)] }, date, null);
        Review(0);
        Review(10);
        Assert.Equal("Custody disputed", Store().Custody!.Status);
        Assert.Single(events);
        Assert.Equal("survival", Assert.Single(state.NuclearAffairs!.Crises).DisputeId);
        Assert.True(state.NuclearAffairs!.Countries["IND"].CustodyPressure > 0);
        Assert.True(state.NuclearAffairs.Countries["PAK"].CustodyPressure > 0);
        var war = state.Disputes[0];
        state = state with { Disputes = [war with { PeaceOn = date.AddDays(11) }] };
        Review(11);
        Assert.Equal("Return talks", Store().Custody!.Status);
        state = state with { Disputes = [war] };
        Review(24);
        Assert.Equal("Custody disputed", Store().Custody!.Status);
        state = state with { Disputes = [war with { PeaceOn = date.AddDays(25) }] };
        Review(31);
        Review(45);
        Assert.Equal("International supervision", Store().Custody!.Status);
        Assert.Same(state, model.ReviewWarheadControl(state, governments, date.AddDays(52), events, changeOnly: true));
        Review(52);
        Assert.Equal(0, Store().Sealed);
        var trip = Assert.Single(Current().Inventory!.Transfers!.Value);
        Assert.True(trip.Supervised);
        Assert.Equal(2, trip.Count);
        for (var i = 1; i <= trip.DurationDays; i++)
            state = model.EvacuateStores(state, [], date.AddDays(52 + i), reports);
        Assert.Equal("Returned", Assert.Single(reports).Stage);
        var current = Current();
        Assert.True(current.Inventory!.Balances(current));
        var target = Assert.Single(current.Inventory.Stores, s => s.RegionId == trip.Destination);
        Assert.Equal(2, target.Sealed);
        Assert.Equal("Safety review", target.Custody!.Status);
        Assert.Same(rival, state.NuclearAffairs!.Countries["PAK"].Doctrine);
        Assert.True(state.NuclearAffairs.Countries["IND"].CustodyPressure > 0);
    }

    [Fact]
    public void NuclearControlRemainsUncertainOnlyInAffectedCivilWarRegions()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("FRA");
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var before = state.NuclearAffairs!.Countries["FRA"].Doctrine!;
        var region = before.Inventory!.Stores[1].RegionId;
        var conflict = new CivilConflict("FRA", "civil", "other", date, date, "Opposition", "Change", 0, 0,
            CivilTransition.CivilWar, [new(region, 65, 0, 0, 0, 0, 0, 90)], 0, 0);
        state = model.ReviewWarheadControl(state with { CivilConflicts = [conflict] }, governments, date, events, changeOnly: true);
        var held = state.NuclearAffairs!.Countries["FRA"].Doctrine!;
        Assert.Equal(before.Available - 2, held.Available);
        Assert.Equal("Custody uncertain", Assert.Single(held.Inventory!.Stores, s => s.Blocked).Custody!.Status);
        Assert.Same(state, model.SecureStores(state, date.AddDays(1), null));
        Assert.Same(state, model.ReviewWarheadControl(state, governments, date.AddDays(1), events));
        state = model.ReviewWarheadControl(state with { CivilConflicts = [] }, governments, date.AddDays(2), events);
        var returned = state.NuclearAffairs!.Countries["FRA"].Doctrine!;
        Assert.Equal("Safety review", returned.Inventory!.Stores[1].Custody!.Status);
        Assert.Equal(2, NuclearDiplomacy.ReleaseChecked(returned, date.AddDays(91)).Inventory!.Stores[1].Sealed);
        Assert.Equal(2, NuclearDiplomacy.ReleaseChecked(returned, date.AddDays(92)).Inventory!.Stores[1].Available);
    }

    [Fact]
    public void NuclearCollapseLeadsToSupervisionWithoutGrantingAccess()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("FRA");
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        var country = governments["FRA"];
        var institutions = country.Institutions!;
        governments["FRA"] = country with
        { Institutions = institutions with { Practice = institutions.Practice with { Authority = InstitutionRules.Community } } };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var stores = state.NuclearAffairs!.Countries["FRA"].Doctrine!.Inventory!.Stores;
        var threat = new DepotThreat("FRA", stores[1].RegionId, "PAK", "survival", false, .5, 1, [stores[2].RegionId]);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var traffic = new MovementDay(Scenario, state, governments, date, null, null);
        Assert.Same(state, model.EvacuateStores(state, [threat], date, reports, traffic));
        var moving = model.EvacuateStores(state, [threat], date.AddDays(-1), reports);
        var waiting = model.EvacuateStores(moving, [], date, reports, traffic);
        var trip = Assert.Single(waiting.NuclearAffairs!.Countries["FRA"].Doctrine!.Inventory!.Transfers!.Value);
        Assert.True(trip.Paused);
        Assert.Equal(trip.DurationDays, trip.RemainingDays);
        state = model.ReviewWarheadControl(state, governments, date, events);
        state = model.ReviewWarheadControl(state, governments, date.AddDays(14), events);
        var held = state.NuclearAffairs!.Countries["FRA"].Doctrine!;
        Assert.Equal(0, held.Available);
        Assert.True(held.Inventory!.Balances(held));
        Assert.All(held.Inventory.Stores.Where(s => s.Sealed > 0), s =>
        {
            Assert.True(s.Blocked);
            Assert.Equal("International supervision", s.Custody!.Status);
        });
        Assert.Same(held, NuclearDiplomacy.ReleaseChecked(held, date.AddYears(2)));
        governments["FRA"] = country;
        state = model.ReviewWarheadControl(state, governments, date.AddDays(15), events);
        var restored = state.NuclearAffairs!.Countries["FRA"].Doctrine!;
        Assert.Same(restored, NuclearDiplomacy.ReleaseChecked(restored, date.AddDays(104)));
        Assert.Equal(11, NuclearDiplomacy.ReleaseChecked(restored, date.AddDays(105)).Available);
    }
}
