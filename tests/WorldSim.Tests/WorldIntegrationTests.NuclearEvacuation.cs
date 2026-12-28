using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    // Give each test country the same four balances, including a previous raid
    // and a sealed batch. Only the regional identifiers depend on the scenario.
    private static SecurityState WarheadDepots(string owner)
    {
        var state = NuclearWar(owner, "PAK") with { Occupations = [], Administration = [], ContestedControl = [] };
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries[owner];
        var policy = position.Doctrine!;
        var stores = policy.Inventory!.Stores;
        var yesterday = February.Value.Date.AddDays(-1);
        var inventory = new WarheadInventory(12, [
            new(stores[0].RegionId, 6, 2, 1, yesterday, 1, SecuredOn: yesterday),
            new(stores[1].RegionId, 2),
            new(stores[2].RegionId, 1),
            new(stores[3].RegionId, 0)
        ], AsOf: yesterday);
        policy = policy with { Inventory = inventory, Reserve = 11, Sealed = 2, Lost = 1 };
        Assert.True(inventory.Balances(policy));
        return state with
        {
            NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem(owner, position with { Doctrine = policy }) }
        };
    }

    [Theory]
    [InlineData("IND")]
    [InlineData("FRA")]
    public void NuclearEvacuationMovesOnlyAvailableWarheadsAndPreservesTotals(string owner)
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots(owner);
        var policy = state.NuclearAffairs!.Countries[owner].Doctrine!;
        var stores = policy.Inventory!.Stores;
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var threat = new DepotThreat(owner, stores[0].RegionId, "PAK", "survival", false, .5, 1,
            [stores[0].RegionId, stores[1].RegionId]);
        var moved = model.EvacuateStores(state, [threat], date, reports);
        var report = Assert.Single(reports);
        Assert.Equal((stores[1].RegionId, 2, 0, 0), (report.Destination, report.Moved, report.Disabled, report.Blocked));
        var next = moved.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.True(next.Inventory!.Balances(next));
        Assert.Equal((policy.Available, policy.Sealed, policy.Lost), (next.Available, next.Sealed, next.Lost));
        Assert.Equal(stores[0] with { Available = 4 }, next.Inventory.Stores[0]);
        Assert.Equal(stores[1] with { Available = 4 }, next.Inventory.Stores[1]);
        Assert.Equal(report.EventId, Assert.Single(moved.NuclearAffairs.Minutes!.Value).EventId);
        Assert.Same(state, model.EvacuateStores(state, [threat with { Readiness = 0 }], date, reports));
        var cutOff = new DepotThreat(owner, stores[0].RegionId, "PAK", "survival", false, .9, 1, []);
        Assert.Same(state, model.EvacuateStores(state, [cutOff], date, reports));
        Assert.Single(reports);
    }

    [Fact]
    public void NuclearEvacuationSkipsFullAndBlockedWarehousesOnTheWayToAnEmptyStore()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("IND");
        var affairs = state.NuclearAffairs!;
        var country = affairs.Countries["IND"];
        var policy = country.Doctrine!;
        var inventory = policy.Inventory!;
        var stores = inventory.Stores;
        inventory = inventory with
        {
            Stores = [stores[0] with { Available = 2 }, stores[1] with { Available = 6 }, stores[2], stores[3]]
        };
        country = country with { Doctrine = policy with { Inventory = inventory } };
        state = model.SecureStores(state with
        {
            NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem("IND", country) },
            ContestedControl = [new(stores[2].RegionId, date, [])]
        }, date, null);
        var threat = new DepotThreat("IND", stores[0].RegionId, "PAK", "survival", false, .5, 1, [])
        {
            WarheadDestinations = [stores[1].RegionId, stores[2].RegionId, stores[3].RegionId]
        };
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var moved = model.EvacuateStores(state, [threat], date, reports);
        Assert.Equal(stores[3].RegionId, Assert.Single(reports).Destination);
        var next = moved.NuclearAffairs!.Countries["IND"].Doctrine!;
        Assert.True(next.Inventory!.Balances(next));
        Assert.Equal(1, next.Inventory.Stores[3].Available);
        Assert.True(next.Inventory.Stores[2].Blocked);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.5, 3)]
    [InlineData(1, 6)]
    public void NuclearOverrunDisablesOnlyWhatRemainsAndKeepsSurvivorsInaccessible(double readiness, int disabled)
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var date = February.Value.Date;
        var state = WarheadDepots("IND");
        var stores = state.NuclearAffairs!.Countries["IND"].Doctrine!.Inventory!.Stores;
        var region = stores[0].RegionId;
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var warning = new DepotThreat("IND", region, "PAK", "survival", false, .5, 1, [stores[1].RegionId]);
        state = model.EvacuateStores(state, [warning], date, reports);
        var day = date.AddDays(1);
        state = state with { Occupations = [new(region, "IND", "PAK", "survival", "current", "battle", day)] };
        var fall = warning with { Overrun = true, Pressure = 1, Readiness = readiness };
        var occupied = model.EvacuateStores(state, [fall], day, reports);
        Assert.Equal(2, reports.Count);
        Assert.Equal((0, disabled, 6 - disabled), (reports[1].Moved, reports[1].Disabled, reports[1].Blocked));
        Assert.Same(state.NuclearAffairs!.Countries["PAK"], occupied.NuclearAffairs!.Countries["PAK"]);
        Assert.Equal(state.NuclearAffairs.Emergencies, occupied.NuclearAffairs.Emergencies);
        Assert.Same(occupied, model.SecureStores(occupied, day, null));
        Assert.Same(occupied, model.EvacuateStores(occupied, [fall], day, reports));
        Assert.Equal(2, reports.Count);

        var saved = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(occupied.NuclearAffairs))!;
        var policy = saved.Countries["IND"].Doctrine!;
        Assert.True(policy.Inventory!.Balances(policy));
        var depot = policy.Inventory.Stores[0];
        Assert.Equal((0, 6 - disabled, 1 + disabled), (depot.Available, depot.Sealed, depot.Destroyed));
        Assert.Equal(stores[0].LastHit, depot.LastHit);
        Assert.Equal(1, depot.LastDestroyed);
        Assert.Equal(4, policy.Inventory.Stores[1].Available);
        Assert.Same(policy, NuclearDiplomacy.ReleaseChecked(policy, day.AddYears(1)));
        var returned = model.SecureStores(occupied with { NuclearAffairs = saved, Occupations = [] }, day.AddDays(1), null);
        var restored = NuclearDiplomacy.ReleaseChecked(returned.NuclearAffairs!.Countries["IND"].Doctrine!, day.AddDays(91));
        Assert.Equal(11 - disabled, restored.Available);
        Assert.True(restored.Inventory!.Balances(restored));
    }
}
