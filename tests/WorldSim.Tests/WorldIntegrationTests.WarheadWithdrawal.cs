using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("IND")]
    [InlineData("FRA")]
    public void SeparationMovesSealedAndAvailableStockAndDivertsInboundCargoOnlyOnce(string owner)
    {
        var date = February.Value.Date;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var state = WarheadDepots(owner);
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries[owner];
        var original = position.Doctrine!;
        var inventory = original.Inventory!;
        var source = inventory.Stores[0];
        var sender = inventory.Stores[1];
        var leaving = inventory.Stores[2];
        var update = inventory with
        {
            Stores = inventory.Stores.SetItem(1, sender with { Available = 0 }),
            Transfers = [new("prior", date.AddDays(-1), sender.RegionId, source.RegionId, "OTHER", 2, date.AddDays(-1), 2, 2)]
        };
        var policy = original with { Inventory = update };
        Assert.True(update.Balances(policy));
        state = state with
        {
            NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem(owner, position with { Doctrine = policy }) }
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var separation = new Independence("NEW", "New", "", owner, [source.RegionId, leaving.RegionId], date);
        var moved = model.WithdrawRegion(state, owner, source.RegionId, date, [separation], events, out var report);
        Assert.Equal(new WarheadWithdrawal(date, 8, 2), report);
        var current = moved.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.True(current.Inventory!.Balances(current));
        Assert.Equal(11, current.Reserve);
        Assert.Equal(10, current.InTransit);
        Assert.Equal(1, current.Lost);
        Assert.Equal(source.LastHit, current.Inventory.Stores[0].LastHit);
        Assert.Equal(0, current.Inventory.Stores[0].Available + current.Inventory.Stores[0].Sealed);
        Assert.All(current.Inventory.Transfers!.Value, trip =>
        {
            Assert.NotEqual(source.RegionId, trip.Destination);
            Assert.NotEqual(leaving.RegionId, trip.Destination);
            Assert.Equal(source.RegionId, trip.WithdrawalFrom);
        });
        Assert.True(current.Inventory.Transfers.Value.Single(t => t.EventId == "prior").Diverted);
        Assert.Equal(2, events.Count);
        Assert.Same(moved, model.WithdrawRegion(moved, owner, source.RegionId, date, [separation], events, out var repeat));
        Assert.Null(repeat);
        Assert.Equal(2, events.Count);
        var after = new NuclearDiplomacy(Scenario with { Successions = [separation] }, Scenario.Security!);
        var resumed = moved with
        {
            NuclearAffairs = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(moved.NuclearAffairs))
        };
        var notices = ImmutableArray.CreateBuilder<DepotReport>();
        var days = current.Inventory.Transfers.Value.Max(t => t.DurationDays);
        for (var i = 1; i <= days; i++)
            resumed = after.EvacuateStores(resumed, [], date.AddDays(i), notices);
        current = resumed.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.Equal(0, current.InTransit);
        Assert.Equal(10, current.Sealed);
        Assert.Equal(1, current.Available);
        Assert.Equal(1, current.Lost);
        Assert.True(current.Inventory!.Balances(current));
        Assert.Equal(10, notices.Sum(t => t.Moved));
        Assert.DoesNotContain(notices, n => n.Destination == source.RegionId || n.Destination == leaving.RegionId);
    }

    [Fact]
    public void SoleStoreIsReplacedOnRetainedLandAndClosedReceiversDoNotReleaseTheLoad()
    {
        const string owner = "FRA";
        var date = February.Value.Date;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var state = WarheadDepots(owner);
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries[owner];
        var doctrine = position.Doctrine!;
        var source = doctrine.Inventory!.Stores[0].RegionId;
        var stock = new WarheadInventory(12, [new(source, 9, 2, 1, SecuredOn: date)], AsOf: date);
        var policy = doctrine with { Inventory = stock };
        Assert.True(stock.Balances(policy));
        var retained = Scenario.Countries.Single(c => c.Id == owner).Regions.Where(r => r.Id != source).ToArray();
        state = state with
        {
            NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem(owner, position with { Doctrine = policy }) },
            BufferRegions = [.. retained.Select(r => r.Id)]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var moved = model.WithdrawRegion(state, owner, source, date, [], events, out var report);
        Assert.Equal(11, report!.Dispatched);
        var pending = moved.NuclearAffairs!.Countries[owner].Doctrine!;
        var load = Assert.Single(pending.Inventory!.Transfers!.Value);
        Assert.True(load.Paused);
        Assert.Contains(retained, r => r.Id == load.Destination);
        Assert.Equal(0, pending.Available);
        Assert.Equal(11, pending.InTransit);
        var notices = ImmutableArray.CreateBuilder<DepotReport>();
        moved = model.EvacuateStores(moved, [], date.AddDays(1), notices);
        pending = moved.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.True(Assert.Single(pending.Inventory!.Transfers!.Value).Paused);
        Assert.Empty(notices);
        // A different region can reopen before the original destination.
        // The shipment must leave its holding state without crossing back.
        var diversion = model.EvacuateStores(moved with { BufferRegions = [load.Destination] }, [], date.AddDays(2), notices);
        var rerouted = Assert.Single(diversion.NuclearAffairs!.Countries[owner].Doctrine!.Inventory!.Transfers!.Value);
        Assert.False(rerouted.Paused);
        Assert.True(rerouted.Diverted);
        Assert.NotEqual(load.Destination, rerouted.Destination);
        Assert.NotEqual(source, rerouted.Destination);
        Assert.Equal("Diverted", Assert.Single(notices).Stage);
        notices.Clear();
        for (var i = 1; i <= rerouted.DurationDays; i++)
            diversion = model.EvacuateStores(diversion, [], date.AddDays(2 + i), notices);
        Assert.Equal("Delivered", Assert.Single(notices).Stage);
        var received = diversion.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.True(received.Inventory!.Balances(received));
        Assert.Equal(11, received.Inventory.Stores.Single(s => s.RegionId == rerouted.Destination).Sealed);
        notices.Clear();

        moved = moved with { BufferRegions = [] };
        for (var i = 1; i <= load.DurationDays; i++)
            moved = model.EvacuateStores(moved, [], date.AddDays(1 + i), notices);
        var final = moved.NuclearAffairs!.Countries[owner].Doctrine!;
        Assert.Equal(0, final.InTransit);
        Assert.Equal(11, final.Sealed);
        Assert.Equal(11, final.Inventory!.Stores.Single(s => s.RegionId == load.Destination).Sealed);
        Assert.True(final.Inventory.Balances(final));
        Assert.Equal("Delivered", Assert.Single(notices).Stage);
    }

    [Fact]
    public void RatifiedSeparationWithdrawsStockWithoutAPlayerReservation()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var plan = engine.Advance(world, true).Constitution!.Processes.Single(p => p.Id == "TIB");
        var region = Assert.Single(plan.Regions);
        var owner = Assert.Single(plan.Members);
        var state = world.Security!;
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries[owner];
        var policy = position.Doctrine!;
        var original = policy.Inventory!;
        // Force a positive balance in the leaving region, independently of
        // the opening scenario's choice of depots.
        var stock = original with { Stores = [new(region, policy.Available, policy.Sealed, policy.Lost)] };
        policy = policy with { Inventory = stock };
        Assert.True(stock.Balances(policy));
        var country = world.Countries.Single(c => c.Id == owner);
        var practice = country.Institutions!.Practice;
        world = world with
        {
            Constitution = new([plan with
            {
                Updated = world.Date.AddYears(-1),
                Stage = "Ratified",
                Years = 3,
                Mandates = [.. plan.Mandates.Select(v => v with { Support = 95, Consent = true, Turnout = 78 })]
            }], [], []),
            Countries = world.Countries.Replace(country, country with
            {
                Institutions = country.Institutions with
                {
                    Practice = practice with { Axes = practice.Axes with { Competition = 90, CivilLiberties = 85 } }
                },
                Politics = country.Politics! with
                {
                    Parties = [.. country.Politics.Parties.Select(p => p with { Program = p.Program with { Integration = 100 } })]
                }
            }),
            Security = state with
            {
                NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem(owner, position with { Doctrine = policy }) }
            }
        };
        var next = engine.Advance(world, true);
        Assert.Contains(next.Constitution!.States, s => s.Id == plan.Id);
        var updated = next.Security!.NuclearAffairs!;
        var parent = updated.Countries[owner].Doctrine!;
        Assert.Null(updated.Countries[plan.Id].Doctrine);
        Assert.True(parent.Inventory!.Balances(parent));
        var trip = Assert.Single(parent.Inventory.Transfers!.Value);
        Assert.Equal(region, trip.WithdrawalFrom);
        Assert.NotEqual(region, trip.Destination);
        Assert.Equal(policy.Reserve, trip.Count);
        Assert.True(engine.CanRestore(next));
    }

    [Fact]
    public void ADeclarationDoesNotRetrieveWarheadsFromAnOccupationOrInventANewInventory()
    {
        var date = February.Value.Date;
        var state = WarheadDepots("IND");
        var source = state.NuclearAffairs!.Countries["IND"].Doctrine!.Inventory!.Stores[0].RegionId;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var loss = new Independence("OTHER", "Other", "", "IND", [source], date.AddDays(-1));
        var locked = model.SecureStores(state, date, events, [loss]);
        events.Clear();
        Assert.Same(locked, model.WithdrawRegion(locked, "IND", source, date, [], events, out var transfer));
        Assert.Null(transfer);
        Assert.Same(state, model.WithdrawRegion(state, "IND", "unrelated", date, [], events, out _));
        Assert.Same(state, model.WithdrawRegion(state, "CZE", source, date, [], events, out _));
        Assert.Empty(events);
    }
}
