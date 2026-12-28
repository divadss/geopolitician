using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NuclearWarheadsFollowDatedNationalBalancesAndSeededRegionalPlacement()
    {
        NuclearAffairs Open(int seed) => new NuclearDiplomacy(Scenario with { EventSeed = seed }, Scenario.Security!).Open();
        var first = Open(2000);
        var replay = Open(2000);
        var other = Open(42);
        var estimates = Scenario.History!.NuclearPolicies.Where(p => p.Value.Warheads != null).ToArray();
        Assert.Equal(estimates.Length, first.Countries.Values.Count(p => p.Doctrine != null));
        foreach (var (id, policy) in estimates)
        {
            var doctrine = first.Countries[id].Doctrine!;
            var inventory = doctrine.Inventory!;
            Assert.True(inventory.Balances(doctrine));
            Assert.False(inventory.Migrated);
            Assert.Equal(policy.Warheads!.Count, doctrine.Available);
            Assert.Equal(doctrine.Available, other.Countries[id].Doctrine!.Available);
            Assert.Equal(inventory.Stores.Length, inventory.Stores.DistinctBy(s => s.RegionId).Count());
            Assert.All(inventory.Stores, s => Assert.True(s.Available > 0));
            Assert.All(inventory.Stores, s =>
            {
                var index = ScenarioIndex.For(Scenario);
                Assert.Equal(id, index.Owners[s.RegionId]);
                Assert.True(index.Regions[s.RegionId].Population > 1);
                Assert.Equal("First-level region", Scenario.History.Territories[s.RegionId].Status);
            });
            Assert.Equal(inventory.Stores.ToArray(), replay.Countries[id].Doctrine!.Inventory!.Stores.ToArray());
        }
        Assert.True(first.Countries["USA"].Doctrine!.Inventory!.Stores.Select(s => s.Available).Distinct().Count() > 1);
        Assert.NotEqual(first.Countries["USA"].Doctrine!.Inventory!.Stores.Select(s => s.RegionId).ToArray(),
            other.Countries["USA"].Doctrine!.Inventory!.Stores.Select(s => s.RegionId).ToArray());

        var policies = Scenario.History.NuclearPolicies.ToDictionary();
        policies["CZE"] = policies["CZE"] with { Warheads = new(3, Scenario.Start, "test") };
        policies["USA"] = policies["USA"] with { Warheads = null };
        var variant = Scenario with { History = Scenario.History with { NuclearPolicies = policies } };
        var simulated = new NuclearDiplomacy(variant, variant.Security!).Open();
        Assert.Null(simulated.Countries["USA"].Doctrine);
        Assert.Equal(3, simulated.Countries["CZE"].Doctrine!.Reserve);
    }

    [Fact]
    public void NuclearWarheadsMigrateAllSixShareBalancesOnceWithoutRestoringPreviousLosses()
    {
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var affairs = model.Open();
        var governments = February.Value.Countries;
        var id = "IND";
        var old = affairs.Countries[id];
        var declaration = new PledgeStatement(Scenario.Start, "Pledge withdrawn");
        for (var held = 0; held <= 6; held++)
            for (var sealedCount = 0; sealedCount <= held; sealedCount++)
                for (var lost = 0; lost <= 6 - held; lost++)
                    for (var retired = 0; retired <= 6 - held - lost; retired++)
                    {
                        var legacy = new NuclearDoctrine("Last resort", Scenario.Start, held, .3,
                            Sealed: sealedCount, Lost: lost, Retired: retired)
                        { Statement = declaration };
                        var state = affairs with { Countries = affairs.Countries.SetItem(id, old with { Doctrine = legacy }) };
                        var restored = model.Restore(state, governments);
                        var current = restored.Countries[id].Doctrine!;
                        var inventory = current.Inventory!;
                        Assert.True(inventory.Migrated);
                        Assert.True(inventory.Balances(current));
                        Assert.Equal(8, inventory.Opening);
                        Assert.Equal(held == 0, current.Reserve == 0);
                        Assert.Equal(held == sealedCount, current.Available == 0);
                        Assert.Equal(sealedCount == 0, current.Sealed == 0);
                        Assert.Equal(lost == 0, current.Lost == 0);
                        Assert.Equal(retired == 0, current.Retired == 0);
                        Assert.Equal(held + retired + lost == 6, inventory.Used == 0);
                        Assert.Equal(current.Lost, inventory.LegacyLost);
                        Assert.Equal(inventory.Used, inventory.LegacyUsed);
                        Assert.False(current.Pledged);
                        Assert.Equal(declaration, current.Statement);
                        Assert.Same(restored, model.Restore(restored, governments));
                    }
    }

    [Fact]
    public void NuclearWarheadsSpentAndDestroyedRemainGoneAfterSavingAndChangingSeed()
    {
        var state = NuclearWar("IND") with { Occupations = [] };
        var date = February.Value.Date;
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries["IND"];
        var original = position.Doctrine!;
        var region = original.Inventory!.Stores[0].RegionId;
        var hit = NuclearDiplomacy.DamageStore(original, region, date, .01, .5);
        var spent = NuclearDiplomacy.Withdraw(hit, 3, date);
        var retired = NuclearDiplomacy.Withdraw(spent, 2, date, dismantle: true);
        Assert.Equal(2, retired.Available);
        Assert.Equal(1, retired.Lost);
        Assert.Equal(3, retired.Inventory!.Used);
        Assert.Equal(2, retired.Retired);
        Assert.Throws<ArgumentOutOfRangeException>(() => NuclearDiplomacy.Withdraw(retired, 3, date));
        var after = affairs with { Countries = affairs.Countries.SetItem("IND", position with { Doctrine = retired }) };
        var saved = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(after))!;
        var restored = new NuclearDiplomacy(Scenario with { EventSeed = 7 }, Scenario.Security!)
            .Restore(saved, February.Value.Countries);
        var current = restored.Countries["IND"].Doctrine!;
        Assert.True(current.Inventory!.Balances(current));
        Assert.Equal(retired.Inventory.Stores.ToArray(), current.Inventory.Stores.ToArray());
        var map = StrategicSituation.Read(state with { NuclearAffairs = restored }, date)!;
        var country = map.Countries.Single(c => c.CountryId == "IND");
        Assert.Equal((2, 2, 1), (country.Warheads, country.Accessible, country.Destroyed));
        var loss = map.Stores.Single(s => s.RegionId == region);
        Assert.Equal((0, 0, 1), (loss.Available, loss.Sealed, loss.Destroyed));
        Assert.Equal(date, loss.LastHit);
        Assert.Equal(1, loss.LastDestroyed);
        Assert.Equal(country.Accessible, map.Stores.Where(s => s.CountryId == "IND").Sum(s => s.Available));
    }

    [Fact]
    public void NuclearWarheadsStayWithOneOwnerWhenRegionalControlIsDisputedOrTransferred()
    {
        var state = NuclearWar("IND", "PAK") with { Occupations = [], Administration = [] };
        var day = February.Value.Date;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var before = state.NuclearAffairs!.Countries["IND"].Doctrine!;
        var store = before.Inventory!.Stores[0];
        var region = store.RegionId;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var dispute = state with { ContestedControl = [new(region, day, [])] };
        Assert.Same(dispute, model.SecureStores(dispute, day.AddDays(-1), events));
        var guarded = model.SecureStores(dispute, day, null);
        Assert.True(guarded.NuclearAffairs!.Countries["IND"].Doctrine!.Inventory!.Stores[0].Blocked);
        Assert.Equal(state.NuclearAffairs.Minutes, guarded.NuclearAffairs.Minutes);
        var split = new Independence("new", "New", "", "IND", [region], day);
        var successor = new NuclearDiplomacy(Scenario with { Successions = [split] }, Scenario.Security!);
        var separated = model.SecureStores(state, day, events, [split]);
        Assert.Single(events);
        Assert.Same(separated, successor.SecureStores(separated, day.AddDays(1), events));
        var held = separated.NuclearAffairs!.Countries["IND"].Doctrine!;
        Assert.Equal(before.Available - store.Available, held.Available);
        Assert.Equal(store.Available, held.Sealed);
        Assert.True(held.Inventory!.Balances(held));
        var entry = Assert.Single(StrategicSituation.Read(separated, day)!.Stores, s => s.RegionId == region);
        Assert.Equal("IND", entry.CountryId);
        Assert.True(entry.Blocked);
        var returned = separated with
        {
            Administration = [new(region, "IND", "IND", "IND", "return", day.AddDays(5), "Agreement", "IND")]
        };
        var checking = successor.SecureStores(returned, day.AddDays(5), events);
        var after = checking.NuclearAffairs!.Countries["IND"].Doctrine!;
        Assert.False(after.Inventory!.Stores[0].Blocked);
        Assert.Equal(held.Sealed, after.Sealed);
        Assert.Equal(day.AddDays(5), after.Inventory.Stores[0].SecuredOn);
    }

    [Fact]
    public void NuclearWarheadsCannotBeSeizedSpentOrReleasedDuringOccupation()
    {
        var state = NuclearWar("IND", "PAK");
        var day = February.Value.Date;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var before = state.NuclearAffairs!.Countries["IND"].Doctrine!;
        var occupied = model.SecureStores(state, day, events);
        Assert.Same(state.NuclearAffairs.Countries["PAK"], occupied.NuclearAffairs!.Countries["PAK"]);
        var held = occupied.NuclearAffairs.Countries["IND"].Doctrine!;
        Assert.Equal(0, held.Available);
        Assert.Equal(before.Available, held.Sealed);
        Assert.True(held.Inventory!.Balances(held));
        Assert.Equal(held.Inventory.Stores.Length, events.Count);
        Assert.Equal(held.Sealed, occupied.NuclearAffairs.Minutes!.Value.Sum(m => m.Sealed));
        Assert.All(held.Inventory.Stores, s => Assert.True(s.Blocked));
        Assert.Same(occupied, model.SecureStores(occupied, day.AddDays(1), events));
        Assert.Same(held, NuclearDiplomacy.ReleaseChecked(held, day.AddYears(1)));
        Assert.Throws<InvalidOperationException>(() => NuclearDiplomacy.Withdraw(held, 1, day));
        Assert.Throws<InvalidOperationException>(() => NuclearDiplomacy.Withdraw(held, 1, day, dismantle: true));
        var restored = model.SecureStores(occupied with { Occupations = [] }, day.AddDays(10), events);
        var checking = restored.NuclearAffairs!.Countries["IND"].Doctrine!;
        Assert.Same(checking, NuclearDiplomacy.ReleaseChecked(checking, day.AddDays(99)));
        var released = NuclearDiplomacy.ReleaseChecked(checking, day.AddDays(100));
        Assert.Equal(before.Available, released.Available);
        Assert.Equal(0, released.Sealed);
        Assert.True(released.Inventory!.Balances(released));
    }
}
