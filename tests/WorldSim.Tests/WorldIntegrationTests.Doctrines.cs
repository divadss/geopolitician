using System.Collections.Immutable;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NuclearOpeningGovernmentsDoNotReportPhantomRegimeChanges()
    {
        var world = February.Value;
        var initial = world.Security!.NuclearAffairs!;
        foreach (var country in world.Countries)
        {
            if (initial.Countries[country.Id].Doctrine is not { } policy) continue;
            var government = country.Institutions!.Government!;
            Assert.Equal(government.Since, policy.Regime!.Value.Since);
            Assert.Equal(government.Level, policy.Regime.Value.Level);
            Assert.Equal(government.Authority, policy.Regime.Value.Authority);
            Assert.Null(policy.RegimeChangedOn);
        }
        Assert.DoesNotContain(initial.Minutes ?? [], entry => entry.Reason == "Change of regime");
        var engine = new WorldEngine(Scenario with { EventSeed = 18 });
        var baseline = engine.Advance(world, true);
        Assert.DoesNotContain(baseline.Events, e => e.Type == "nuclear_policy");

        // Change just the political institutions. The ordinary daily step
        // evaluates both pledges, leaving all other governments untouched.
        var next = world.Date.AddDays(1);
        var altered = world.Countries.Select(c => c.Id is "IND" or "CHN" ? c with
        {
            Institutions = c.Institutions! with
            { Government = c.Institutions!.Government! with { Authority = RegimeState.Junta, Since = next } }
        } : c).ToImmutableArray();
        var changed = engine.Advance(world with { Countries = altered }, true);
        var events = changed.Events.Where(e => e.Type == "nuclear_policy").ToArray();
        Assert.Equal(2, events.Length);
        Assert.All(events, e => Assert.Equal("Change of regime", e.Explanation));
        var current = changed.Security!.NuclearAffairs!.Countries;
        Assert.Equal(next, current["CHN"].Doctrine!.ReviewStarted);
        Assert.True(current["CHN"].Doctrine!.Pledged);
        Assert.False(current["IND"].Doctrine!.Pledged);
        Assert.Null(current["IND"].Doctrine!.BreachOn);
        var status = StrategicSituation.Read(changed.Security, next)!.Countries;
        var india = status.Single(s => s.CountryId == "IND");
        Assert.Equal(next, india.RegimeChangedOn);
        Assert.Equal(new PledgeStatement(next, "Pledge withdrawn"), india.Statement);
        Assert.Null(india.Credibility);
        Assert.Null(status.Single(s => s.CountryId == "CHN").Statement);
        Assert.DoesNotContain(engine.Advance(changed, true).Events, e => e.Type == "nuclear_policy");
    }

    [Theory]
    [InlineData("CHN")]
    [InlineData("IND")]
    public void NuclearPledgeIsSourcedButCanChangeAfterARegimeTransition(string id)
    {
        var world = February.Value;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var position = new NuclearDiplomacy(Scenario, Scenario.Security!).Open(governments).Countries[id];
        var prior = position.Doctrine!;
        Assert.True(prior.Pledged);
        Assert.Equal(Scenario.History!.NuclearPolicies[id].NoFirstUse!.On, prior.PledgeOn);
        var previous = governments[id];
        var government = previous with
        {
            Assembly = null,
            Institutions = previous.Institutions! with
            { Government = previous.Institutions!.Government! with { Authority = RegimeState.Junta, Since = world.Date } }
        };
        var unchanged = NuclearDiplomacy.ReviewDoctrine(prior, position, previous, world.Date, false, .99);
        Assert.Null(unchanged.Decision);
        Assert.True(unchanged.Policy.Pledged);
        var reaffirmed = NuclearDiplomacy.ReviewDoctrine(prior, position, government, world.Date, true, .99);
        Assert.Equal("Pledge reaffirmed", reaffirmed.Decision);
        Assert.True(reaffirmed.Policy.Pledged);
        var reviewed = NuclearDiplomacy.ReviewDoctrine(prior, position, government, world.Date, true, .42);
        Assert.Equal("Pledge under review", reviewed.Decision);
        Assert.True(reviewed.Policy.Pledged);
        Assert.True(reviewed.Policy.Credibility < prior.Credibility);
        var withdrawn = NuclearDiplomacy.ReviewDoctrine(prior, position, government, world.Date, true, 0);
        Assert.Equal("Pledge withdrawn", withdrawn.Decision);
        Assert.False(withdrawn.Policy.Pledged);
        var again = NuclearDiplomacy.ReviewDoctrine(withdrawn.Policy, position, government, world.Date, true, .99);
        Assert.Null(again.Decision);
        Assert.Same(withdrawn.Policy, again.Policy);
        Assert.Equal(prior.Reserve, withdrawn.Policy.Reserve);
        Assert.Null(withdrawn.Policy.BreachOn);

        double Risk(NuclearDoctrine policy, bool response = false) => NuclearDiplomacy.Risk(
            position with { Doctrine = policy }, 1, response, false, true, .7);
        Assert.True(Risk(prior) > 0);
        Assert.True(Risk(prior) < Risk(reviewed.Policy));
        Assert.True(Risk(reviewed.Policy) < Risk(withdrawn.Policy));
        Assert.Equal(Risk(prior, true), Risk(withdrawn.Policy, true));
        Assert.Equal(0, Risk(prior with { Sealed = prior.Reserve }));
        Assert.True(Risk(prior with { Credibility = 1 }) > 0);
    }

    [Fact]
    public void NuclearGovernmentMayAdoptANewPledgeWithoutChangingTheOpeningRecord()
    {
        var government = February.Value.Countries.Single(c => c.Id == "FRA") with { Assembly = null };
        var current = NuclearWar("FRA").NuclearAffairs!.Countries["FRA"] with
        { Posture = "Seek agreements", DisarmamentSupport = 78, GovernmentTerm = government.GovernmentTerm };
        var policy = current.Doctrine!;
        Assert.False(policy.Pledged);
        var on = Scenario.Start.AddYears(1);
        Assert.Null(NuclearDiplomacy.ReviewDoctrine(policy, current, government, on, true, 0).Decision);
        var adopted = NuclearDiplomacy.ReviewDoctrine(policy, current, government, on, false, 0);
        Assert.Equal("Pledge adopted", adopted.Decision);
        Assert.Equal(new PledgeStatement(on, "Pledge adopted"), adopted.Policy.Statement);
        Assert.Equal(on, adopted.Policy.PledgeOn);
        Assert.Null(Scenario.History!.NuclearPolicies["FRA"].NoFirstUse);
        var successor = government with
        {
            Institutions = government.Institutions! with
            { Government = government.Institutions!.Government! with { Authority = RegimeState.Junta, Since = on.AddDays(1) } }
        };
        var withdrawn = NuclearDiplomacy.ReviewDoctrine(adopted.Policy, current, successor, on.AddDays(1), false, 0, true);
        Assert.Equal("Pledge withdrawn", withdrawn.Decision);
        Assert.Null(withdrawn.Policy.PledgeOn);
        Assert.Null(withdrawn.Policy.BreachOn);
    }

    [Fact]
    public void NuclearPledgeReviewInPeaceSurvivesSaveAndNeedsAMandateToConclude()
    {
        var world = February.Value;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var state = NuclearWar("CHN") with { Disputes = [], Occupations = [] };
        var original = governments["CHN"];
        var since = world.Date.AddDays(1);
        var successor = original.Institutions!.Government! with { Authority = RegimeState.Interim, Since = since };
        var interim = original with
        {
            Assembly = governments.Values.First(c => c.Assembly != null).Assembly! with { Caretaker = true },
            Institutions = original.Institutions with { Government = successor }
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        governments["CHN"] = original with { GovernmentTerm = original.GovernmentTerm + 1 };
        var ordinary = ReviewDays(state, 42, 0, 1, events, governments);
        Assert.Empty(events);
        Assert.Same(state, ordinary);
        governments["CHN"] = interim;
        var changed = ReviewDays(ordinary, 42, 1, 21, events, governments);
        var minute = Assert.Single(events);
        Assert.Equal("Change of regime", minute.Explanation);
        Assert.Equal("Pledge under review", minute.Title);
        Assert.Equal(since, minute.Date);
        var position = changed.NuclearAffairs!.Countries["CHN"];
        var reviewed = System.Text.Json.JsonSerializer.Deserialize<NuclearDoctrine>(
            System.Text.Json.JsonSerializer.Serialize(position.Doctrine!))!;
        Assert.Equal(since, reviewed.ReviewStarted);
        Assert.True(reviewed.Pledged);
        var waiting = NuclearDiplomacy.ReviewDoctrine(reviewed, position, interim, since.AddDays(110), false, 0);
        Assert.Null(waiting.Decision);
        var cabinet = interim with { Assembly = null };
        var early = NuclearDiplomacy.ReviewDoctrine(reviewed, position, cabinet, since.AddDays(89), false, 0);
        Assert.Null(early.Decision);
        var renewed = NuclearDiplomacy.ReviewDoctrine(waiting.Policy, position, cabinet, since.AddDays(140), false, .99);
        Assert.Equal("Pledge reaffirmed", renewed.Decision);
        Assert.Equal(new PledgeStatement(since.AddDays(140), "Pledge reaffirmed"), renewed.Policy.Statement);
        Assert.Null(renewed.Policy.ReviewStarted);
        Assert.True(renewed.Policy.Pledged);
        var withdrawn = NuclearDiplomacy.ReviewDoctrine(waiting.Policy, position, cabinet, since.AddDays(140), false, 0);
        Assert.Equal("Pledge withdrawn", withdrawn.Decision);
        Assert.Null(withdrawn.Policy.ReviewStarted);
        Assert.False(withdrawn.Policy.Pledged);
    }

    [Fact]
    public void NuclearRestoringALegacyWorldInitialisesMissingPoliciesWithoutReimposingWithdrawnPledges()
    {
        var world = February.Value;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var old = NuclearWar().NuclearAffairs!;
        var withdrawn = old.Countries["CHN"].Doctrine! with { PledgeOn = null, Since = world.Date, Posture = "Last resort" };
        var prior = old with
        {
            Countries = old.Countries.SetItem("CHN", old.Countries["CHN"] with { Doctrine = withdrawn })
                .SetItem("IND", old.Countries["IND"] with { Doctrine = null })
        };
        var restored = model.Restore(prior, world.Countries);
        Assert.Same(withdrawn, restored.Countries["CHN"].Doctrine);
        Assert.True(restored.Countries["IND"].Doctrine!.Pledged);
        Assert.NotNull(restored.Countries["IND"].Doctrine!.Regime);
        Assert.Same(restored, model.Restore(restored, world.Countries));
        Assert.Empty(restored.Minutes ?? []);
    }

    [Fact]
    public void NuclearRegimeReviewPrecedesCouncilEvenBetweenMonthlySettlements()
    {
        var state = NuclearWar("IND");
        var world = February.Value;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ReviewDays(state, 42, 0, 1, events);
        var original = governments["IND"];
        var successor = original.Institutions!.Government! with { Authority = RegimeState.Junta, Since = world.Date.AddDays(1) };
        governments["IND"] = original with { Institutions = original.Institutions with { Government = successor } };
        next = ReviewDays(next, 42, 1, 3, events, governments);
        var change = Assert.Single(events, e => e.Type == "nuclear_policy");
        Assert.Equal(successor.Since, change.Date);
        Assert.Equal("Change of regime", change.Explanation);
        Assert.Equal(successor.Since, next.NuclearAffairs!.Countries["IND"].Doctrine!.Regime!.Value.Since);
    }

    [Fact]
    public void NuclearDisarmamentRequiresSustainedAgreementAndInterruptedProgressResets()
    {
        var world = February.Value;
        var government = world.Countries.Single(c => c.Id == "IND") with { Assembly = null };
        var position = NuclearWar("IND").NuclearAffairs!.Countries["IND"] with
        {
            Posture = "Seek agreements",
            DisarmamentSupport = 75,
            Treaties = [new("accord-fixture", "Test accord", "In force")]
        };
        var prior = NuclearDiplomacy.Withdraw(position.Doctrine!, position.Doctrine!.Reserve - 1, world.Date) with { InspectionMonths = 35 };
        var cancelled = NuclearDiplomacy.ReviewDoctrine(prior, position, government, world.Date, true, .99);
        Assert.Equal(0, cancelled.Policy.InspectionMonths);
        Assert.Equal(1, cancelled.Policy.Reserve);
        var peace = NuclearDiplomacy.ReviewDoctrine(prior, position, government, world.Date, false, .99);
        Assert.Equal("Verified disarmament", peace.Decision);
        Assert.Equal(1, peace.Policy.Retired);
        Assert.Equal(0, peace.Policy.Available);
        Assert.False(NuclearDiplomacy.HoldsReserve(NuclearWar().NuclearAffairs! with
        { Countries = ImmutableDictionary<string, NuclearPosition>.Empty.Add("IND", position with { Doctrine = peace.Policy }) }, "IND", true));
    }

    [Fact]
    public void NuclearAssurancesAndMaintenanceReflectAvailableAndRetiredReserves()
    {
        var world = February.Value;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var rules = Scenario.Security! with
        { Guarantees = [new("IND", "BRA", Scenario.Start, null, .95, "Assurance", "Fixture")] };
        // Isolate this guarantee from the other international assurances BRA has at opening.
        var scenario = Scenario with { History = Scenario.History! with { Assurances = [] } };
        var model = new NuclearDiplomacy(scenario, rules);
        var state = NuclearWar("IND") with { Disputes = [], Occupations = [], DefensePacts = [] };
        var force = state.Defense.Single(f => f.CountryId == "IND");
        var opening = state.NuclearAffairs!;
        var position = opening.Countries["IND"];
        var before = position.Doctrine!;
        var isolated = position with { Doctrine = before with { Sealed = before.Reserve } };
        var retired = position with { Doctrine = before with { Retired = before.Reserve, Reserve = 0, Posture = "Disarmed" } };
        double Backing(NuclearPosition donor)
        {
            var affairs = opening with { Countries = opening.Countries.SetItem("IND", donor) };
            return model.Close(state with { NuclearAffairs = affairs }, governments, world.Date,
                ImmutableArray.CreateBuilder<WorldEvent>()).Countries["BRA"].AssuranceConfidence;
        }
        Assert.True(Backing(position) > 0);
        Assert.Equal(0, Backing(isolated));
        Assert.Equal(0, Backing(retired));
        Assert.Equal(model.Expense(force, position), model.Expense(force, isolated));
        Assert.True(model.Expense(force, position) > model.Expense(force, retired));

        var review = new CrisisDiplomacy(scenario.History, rules);
        var pair = world.Security!.Disputes[0] with { SideA = "CZE", DomesticOpposition = null, Escalation = null };
        double Cost(string partner, NuclearPosition donor)
        {
            var affairs = opening with { Countries = opening.Countries.SetItem("IND", donor) };
            var row = review.Review(pair with { SideB = partner }, world.Date, affairs: affairs);
            return Assert.Single(row.Escalation!.Value).ViewedByA.PoliticalCost;
        }
        Assert.True(Cost("BRA", position) > Cost("BRA", position with { Doctrine = before with { Credibility = .05 } }));
        Assert.Equal(0, Cost("BRA", isolated));
        Assert.Equal(0, Cost("BRA", retired));
        Assert.Equal(50, Cost("IND", position));
        Assert.Equal(0, Cost("IND", retired));
    }

    [Fact]
    public void NuclearCustodyRequiresAConfirmedDepotHitInTheRightRegionAndCountsItOnce()
    {
        var day = February.Value.Date;
        var state = NuclearWar() with { Occupations = [] };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var prior = state.NuclearAffairs!.Countries["USA"].Doctrine!;
        var home = prior.Inventory!.Stores[0].RegionId;
        var abroad = Scenario.Countries.Single(c => c.Id == "CZE").Regions[0].Id;
        var empty = Scenario.Countries.Single(c => c.Id == "USA").Regions
            .First(r => !prior.Inventory.Stores.Any(s => s.RegionId == r.Id)).Id;
        StrategicIncidentRecord Raid(string key, string region, StrikeTarget target, int hits = 1, bool falseReport = false)
        {
            var contact = new AirContact("survival", "USA", target, region, null, day, 1, "fixture", falseReport);
            var strike = new MissionReport(contact, StrikePlatform.Fighter, abroad, 0, false, false, 1, hits);
            return new(new(key, day, "survival", "CZE", region, StrategicIncidentKind.Bombardment), key)
            { Mission = strike };
        }
        var excluded = state with
        {
            StrategicHistory = [Raid("foreign", abroad, StrikeTarget.Depot), Raid("miss", home, StrikeTarget.Depot, 0),
                Raid("shipment", home, StrikeTarget.Convoy), Raid("empty", empty, StrikeTarget.Depot),
                Raid("wrong", home, StrikeTarget.Depot, falseReport: true)]
        };
        var valid = state with
        { StrategicHistory = [Raid("first", home, StrikeTarget.Depot), Raid("second", home, StrikeTarget.Depot)] };
        var outcomes = new HashSet<string>();
        for (var seed = 0; seed < 100 && outcomes.Count < 3; seed++)
        {
            var model = new NuclearDiplomacy(Scenario with { EventSeed = seed }, Scenario.Security!);
            events.Clear();
            Assert.Same(excluded, model.ReviewCustody(excluded, day, events));
            Assert.Empty(events);
            var after = model.ReviewCustody(valid, day, events);
            if (ReferenceEquals(valid, after)) { outcomes.Add("unaffected"); continue; }
            var notice = Assert.Single(events);
            Assert.Equal("nuclear_custody", notice.Type);
            Assert.Equal(home, notice.RegionId);
            Assert.Equal("first", notice.CauseId);
            Assert.Equal("CZE", notice.PartnerCountryId);
            outcomes.Add(notice.Title);
            var current = after.NuclearAffairs!.Countries["USA"].Doctrine!;
            var store = current.Inventory!.Stores[0];
            Assert.True(current.Inventory.Balances(current));
            Assert.Equal(prior.Inventory.Stores.Skip(1), current.Inventory.Stores.Skip(1));
            Assert.Equal(prior.Reserve - current.Reserve, store.LastDestroyed);
            Assert.Equal(current.Sealed, store.LastSealed);
            Assert.True(store.LastSealed + store.LastDestroyed > 0);
            Assert.Equal(day, store.LastHit);
            Assert.Same(after, model.ReviewCustody(after, day, events));
            Assert.Single(events);
            Assert.Empty(NuclearOutcome.On(after, day));
            Assert.Empty(after.NuclearAffairs.Emergencies);
        }
        Assert.Equal(["Warheads destroyed", "Warheads isolated", "unaffected"], outcomes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void NuclearCustodyLossHasNoDetonationAndCannotSpendOrRecoverAnAlreadyLostReserve()
    {
        var prior = new NuclearDoctrine("Last resort", Scenario.Start, 2, .8)
        { Inventory = new(2, [new("north", 1), new("south", 1)]) };
        var day = February.Value.Date;
        var held = NuclearDiplomacy.DamageStore(prior, "north", day, .25, .2);
        Assert.Equal(1, held.Sealed);
        Assert.Equal(1, held.Available);
        Assert.Same(held, NuclearDiplomacy.ReleaseChecked(held, day.AddDays(89)));
        var damaged = NuclearDiplomacy.DamageStore(held, "south", day, .05, .2);
        Assert.Equal(1, damaged.Lost);
        Assert.Equal(0, damaged.Available);
        Assert.Same(damaged, NuclearDiplomacy.DamageStore(damaged, "south", day.AddDays(1), 0, 1));
        Assert.Throws<InvalidOperationException>(() => NuclearDiplomacy.Withdraw(damaged, 1, day));
        var country = February.Value.Countries.Single(c => c.Id == "FRA") with { Assembly = null };
        var position = NuclearWar().NuclearAffairs!.Countries["FRA"];
        var cleared = NuclearDiplomacy.ReviewDoctrine(damaged, position, country, day.AddDays(180), false, .99);
        Assert.Equal(1, cleared.Policy.Available);
        Assert.Equal(prior.Reserve, cleared.Policy.Available + cleared.Policy.Lost);
        Assert.Null(cleared.Policy.BreachOn);
        var destroyed = NuclearDiplomacy.DamageStore(damaged, "north", day.AddDays(1), 0, 1);
        Assert.Equal(0, destroyed.Reserve);
        Assert.Equal(0, destroyed.Sealed);
        Assert.Equal(2, destroyed.Lost);
        Assert.Same(destroyed, NuclearDiplomacy.ReleaseChecked(destroyed, day.AddDays(180)));
    }
}
