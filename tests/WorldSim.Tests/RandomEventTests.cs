using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class RandomEventTests
{
    private static readonly Lazy<Scenario> Laboratory = new(() => ScenarioLoader.Load(
        Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json")));

    private static readonly Lazy<IReadOnlyDictionary<string, EventDefinition>> Catalog = new(() => EventCatalog.Load(
        Path.Combine(AppContext.BaseDirectory, "data", "catalogs", "events.cs.json")));

    [Fact]
    public void DroughtRequiresPersistentRainDeficitAndLowWater()
    {
        var dry = new Community(.5, "", .6, 0, .7, .35, .2, .5, 0, 0, "", .7, .6, 1, 1);
        Assert.False(RandomEventCalendar.ProlongedDrought(dry));
        for (var i = 0; i < 3; i++)
            dry = dry with { DryMonths = WorldEngine.NextDryMonths(dry.DryMonths, dry.Rainfall) };
        Assert.True(RandomEventCalendar.ProlongedDrought(dry));
        Assert.False(RandomEventCalendar.ProlongedDrought(dry with { Water = .8 }));
        Assert.False(RandomEventCalendar.ProlongedDrought(dry with { DryMonths = WorldEngine.NextDryMonths(3, 1.05) }));
    }

    [Fact]
    public void CatalogSuppliesFiveHundredExecutableRules()
    {
        Assert.Equal(500, Catalog.Value.Count);
        Assert.All(Catalog.Value.Values, definition => Assert.NotNull(definition.Runtime));
        Assert.Contains(Catalog.Value.Values, definition => definition.Id == "slug_outbreak");
        Assert.Contains(Catalog.Value["presidential_assassination"].Runtime!.Conditions!,
            condition => condition.Metric == "safety" && condition.Below == 50);
    }

    [Fact]
    public void GroundMotionAndEarlierEpicentresBothQualifyRegionsForTheSameMonthlyRule()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario with { RandomEvents = [Certain("major_quake")] });
        var opening = engine.Create();
        var month = engine.Advance(opening with { Date = new(2000, 1, 31) }, true);
        var quakes = month.Events.Where(e => e.Type == "random_major_quake").Select(e => e.RegionId).ToArray();
        Assert.Contains("NZ-WGN", quakes); // High 1999 PGA, no qualifying recent epicentre.
        Assert.Contains("PT-20", quakes); // No grid value, recent epicentre.
        Assert.DoesNotContain("CZ-10", quakes);
        Assert.DoesNotContain("GRL", quakes);
        Assert.Equal(1, quakes.Count(id => id == "JP-13"));
        Assert.Equal(scenario.SeismicRegions!.Count, quakes.Length);
    }

    [Fact]
    public void SpringThawUsesTheLocalSeasonInBothHemispheres()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario with { RandomEvents = [Certain("spring_snowmelt_flood")] });
        var opening = engine.Create();
        var april = engine.Advance(opening with { Date = new(2000, 4, 30) }, true);
        var october = engine.Advance(opening with { Date = new(2000, 10, 31) }, true);
        Assert.Contains(april.Events, item => item.Type == "random_spring_snowmelt_flood" && item.RegionId == "CZ-10");
        Assert.DoesNotContain(april.Events, item => item.Type == "random_spring_snowmelt_flood" && item.RegionId == "NZ-CAN");
        Assert.DoesNotContain(october.Events, item => item.Type == "random_spring_snowmelt_flood" && item.RegionId == "CZ-10");
        Assert.Contains(october.Events, item => item.Type == "random_spring_snowmelt_flood" && item.RegionId == "NZ-CAN");
    }

    [Fact]
    public void PresidentialDeathRequiresSafetyStrictlyBelowFiftyAndPersistsTheSuccessor()
    {
        var scenario = PresidentialLaboratory() with { RandomEvents = [Certain("presidential_assassination")] };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();

        var safeEnough = Advance(engine, SetSafety(opening, 50), 31);
        Assert.DoesNotContain(safeEnough.Events, item => item.Type == "random_presidential_assassination");
        Assert.Equal("Sitting President", safeEnough.Countries[0].ExecutiveCycle!.Officeholder.Name);

        var eventDay = Advance(engine, SetSafety(opening, 49.99), 31);
        var occurrence = Assert.Single(eventDay.Events, item => item.Type == "random_presidential_assassination");
        Assert.Equal("ARV", occurrence.CountryId);
        Assert.Contains(eventDay.Events, item => item.Type == "acting_president" && item.CauseId == occurrence.Id);
        var cycle = eventDay.Countries[0].ExecutiveCycle!;
        Assert.True(cycle.Officeholder.Acting);
        Assert.NotEqual("Sitting President", cycle.Officeholder.Name);
        Assert.Equal(opening.Countries[0].ExecutiveCycle!.NextElection, cycle.NextElection);
        Assert.Contains("Sitting President", cycle.DeceasedOfficeholders!);
        var restored = new WorldEngine(scenario).RestoreElections(RoundTrip(eventDay));
        Assert.Equal(cycle.Officeholder, restored.Countries[0].ExecutiveCycle!.Officeholder);
        Assert.DoesNotContain(Advance(engine, restored, 29).Events, item => item.Type == "random_presidential_assassination");
    }

    [Fact]
    public void DelayedOccurrenceKeepsItsCooldownAndRechecksTheConfirmedState()
    {
        var rule = Certain("presidential_assassination") with { OnsetDelayMonths = 1, CooldownMonths = 3 };
        var scenario = PresidentialLaboratory() with { RandomEvents = [rule] };
        var engine = new WorldEngine(scenario);
        var february = Advance(engine, SetSafety(engine.Create(), 40), 31);
        var pending = Assert.Single(february.RandomEvents!.Value);
        Assert.Equal(new DateOnly(2000, 3, 1), pending.DueOn);
        Assert.DoesNotContain(february.Events, item => item.Type == "random_presidential_assassination");

        var resumed = RoundTrip(february);
        var cancelled = Advance(new WorldEngine(scenario), SetSafety(resumed, 50), 29);
        Assert.DoesNotContain(cancelled.Events, item => item.Type == "random_presidential_assassination");
        Assert.Null(Assert.Single(cancelled.RandomEvents!.Value).DueOn);
        var april = Advance(engine, SetSafety(cancelled, 40), 31);
        Assert.DoesNotContain(april.Events, item => item.Type == "random_presidential_assassination");
        Assert.Null(Assert.Single(april.RandomEvents!.Value).DueOn);

        var observed = Advance(new WorldEngine(scenario), SetSafety(resumed, 40), 29);
        Assert.Contains(observed.Events, item => item.Type == "random_presidential_assassination");
        Assert.True(observed.Countries[0].ExecutiveCycle!.Officeholder.Acting);
    }

    [Fact]
    public void AWorldEventUsesOneDispatchForBothAffectedHarvestAccounts()
    {
        var rule = Certain("slug_outbreak") with { Scope = "world" };
        var engine = new WorldEngine(Laboratory.Value with { RandomEvents = [rule] });
        var baseline = new WorldEngine(Laboratory.Value);
        var opening = engine.Create();
        var before = Advance(engine, opening, new DateOnly(2000, 9, 1).DayNumber - opening.Date.DayNumber - 1);
        var observed = engine.Advance(before, shockEnabled: true);
        var normal = baseline.Advance(before, shockEnabled: true);

        var occurrence = Assert.Single(observed.Events, item => item.Type == "random_slug_outbreak");
        Assert.Equal("", occurrence.CountryId);
        Assert.Null(occurrence.RegionId);
        foreach (var id in new[] { "ARV-01", "LYD-01" })
        {
            var harvest = observed.Regions.Single(region => region.Id == id).Accounts!.Food!;
            var expected = normal.Regions.Single(region => region.Id == id).Accounts!.Food!.Harvest;
            Assert.Equal(expected * 0.92, harvest.Harvest, 8);
            Assert.Equal(occurrence.Id, harvest.CauseId);
        }
    }

    [Fact]
    public void PairEventsAreReproducibleAcrossRestartsAndEachConnectionIsRolledOnce()
    {
        var rule = Catalog.Value["cross_regional_road_reopening"] with { BaseProbability = 0.8 };
        var scenario = Laboratory.Value with { RandomEvents = [rule], EventSeed = 17 };
        var engine = new WorldEngine(scenario);

        var first = Dispatches(engine, engine.Create(), 180, out var saved);
        var uninterrupted = Dispatches(engine, saved, 185, out _);
        var restarted = Dispatches(new WorldEngine(scenario), RoundTrip(saved), 185, out _);
        var otherEngine = new WorldEngine(scenario with { EventSeed = 18 });
        var otherSeed = Dispatches(otherEngine, otherEngine.Create(), 365, out _);

        Assert.Equal(uninterrupted, restarted);
        Assert.NotEmpty(first.Concat(uninterrupted));
        Assert.False(first.Concat(uninterrupted).SequenceEqual(otherSeed));
        foreach (var dispatch in first.Concat(uninterrupted))
        {
            var pair = dispatch.Split('/')[^1].Split('+');
            Assert.Equal(2, pair.Length);
            Assert.True(string.CompareOrdinal(pair[0], pair[1]) < 0);
        }
        Assert.Equal(first.Concat(uninterrupted).Distinct().Count(), first.Count + uninterrupted.Count);
    }

    [Fact]
    public void DiplomaticPairsKeepTheirOrderAndBothActorsWhenTheRosterIsReversed()
    {
        var lab = Laboratory.Value;
        var exchange = Certain("archival_documents_exchange");
        var scenario = lab with
        {
            Countries = [.. lab.Countries.OrderByDescending(c => c.Id, StringComparer.Ordinal)],
            RandomEvents = [exchange with { Runtime = exchange.Runtime! with { Conditions = [] } }]
        };
        var engine = new WorldEngine(scenario);
        var next = Advance(engine, engine.Create(), 31);
        var exchanges = next.Events.Where(e => e.Type == "random_archival_documents_exchange");
        Assert.Equal(["ARV+LYD", "ARV+VES", "LYD+VES"],
            exchanges.Select(e => $"{e.CountryId}+{e.PartnerCountryId}"));
    }

    [Fact]
    public void DiplomaticEventsChangeBothDirectionsForAnUnconnectedPairAndSaveTheNewScores()
    {
        var lab = Laboratory.Value;
        var security = lab.Security! with
        {
            OpeningRelationships = new Dictionary<string, ImmutableArray<BilateralRelationship>>(StringComparer.Ordinal)
            {
                ["LYD"] = [new("VES", 12, -4)],
                ["VES"] = [new("LYD", -4, 12)],
            },
        };
        var contact = Certain("archival_documents_exchange");
        contact = contact with
        {
            CooldownMonths = 1,
            Runtime = contact.Runtime! with { Conditions = [new("relation", Below: 6)] },
        };
        var scenario = lab with { Security = security, RandomEvents = [contact, Certain("border_committee_meeting")] };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        const string pair = "LYD+VES";
        Assert.DoesNotContain(opening.Security!.Disputes, dispute => BilateralDiplomacy.Key(dispute.SideA, dispute.SideB) == pair);
        var february = Advance(engine, opening, 31);

        var news = Assert.Single(february.Events, item => item.Type == "random_archival_documents_exchange" &&
            item.CountryId == "LYD" && item.PartnerCountryId == "VES");
        Assert.EndsWith(pair, news.Id, StringComparison.Ordinal);
        Assert.DoesNotContain(february.Events, item => item.Type == "random_border_committee_meeting");
        Assert.DoesNotContain(february.Security!.Disputes, dispute => BilateralDiplomacy.Key(dispute.SideA, dispute.SideB) == pair);
        Assert.Equal(new BilateralScore(15, -1), february.Security.DiplomaticRelations![pair]);

        var restoredEngine = new WorldEngine(scenario);
        var march = Advance(restoredEngine, RoundTrip(february), 29);
        Assert.DoesNotContain(march.Events, item => item.Id.EndsWith(pair, StringComparison.Ordinal));
        Assert.Equal(new BilateralScore(-1, 15),
            BilateralDiplomacy.Score("VES", "LYD", security.OpeningRelationships["VES"][0], null, march.Security!.DiplomaticRelations));
    }

    [Fact]
    public void NationalEmploymentTriggerUsesTheSameLaborForceAsTheMonthlyAccounts()
    {
        var item = new EventDefinition("labor", "country", "year", 1, 1, 0, "Labor market",
            new("approval", -1, [new("employment", Below: 50)]));
        var engine = new WorldEngine(Laboratory.Value with { RandomEvents = [item] });
        var state = Advance(engine, engine.Create(), 31);
        var regions = state.Regions.ToBuilder();
        regions[0] = regions[0] with { Employment = 1, Accounts = regions[0].Accounts! with { LaborForce = 100 } };
        regions[1] = regions[1] with { Employment = 0, Accounts = regions[1].Accounts! with { LaborForce = 900 } };
        var march = Advance(engine, state with { Regions = regions.ToImmutable() }, 29);
        Assert.Contains(march.Events, entry => entry.Type == "random_labor" && entry.CountryId == "ARV");
    }

    private static EventDefinition Certain(string id)
    {
        var definition = Catalog.Value[id];
        return definition with { Runtime = definition.Runtime! with { Probability = 1 } };
    }

    private static Scenario PresidentialLaboratory()
    {
        var scenario = Laboratory.Value;
        var first = scenario.Countries[0];
        var holder = new ExecutiveOfficeholder("Sitting President", new(1999, 1, 1), 1);
        var law = new ExecutiveElectionLaw("President", 4, 2, new(1998, 11, 1), new(2002, 11, 1), new(2003, 1, 1),
            DayOfWeek.Sunday, 1, holder, "Fixture", "Fixture", "Fixture", "Fixture", ProjectByAnniversary: true);
        var profile = new LeadershipProfile(new("President", holder.Name!, holder.TermStarted, "Fixture"), ["Successor A", "Successor B"]);
        return scenario with
        {
            Countries = scenario.Countries.SetItem(0, first with
            {
                ExecutiveElectionLaw = law,
                Leadership = profile,
                Safety = new(200, 80, 90, 50, 0.6, 0.9, 175, 300),
            }),
        };
    }

    private static WorldState SetSafety(WorldState state, double safety)
    {
        var first = state.Countries[0];
        return state with { Countries = state.Countries.SetItem(0, first with { Safety = first.Safety! with { SenseOfSafety = safety } }) };
    }

    private static WorldState RoundTrip(WorldState world) => JsonSerializer.Deserialize<WorldState>(
        JsonSerializer.SerializeToUtf8Bytes(world, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;

    private static WorldState Advance(WorldEngine engine, WorldState state, int days)
    {
        for (var index = 0; index < days; index++) state = engine.Advance(state, shockEnabled: true);
        return state;
    }

    private static List<string> Dispatches(WorldEngine engine, WorldState state, int days, out WorldState ending)
    {
        var events = new List<string>();
        for (var index = 0; index < days; index++)
        {
            state = engine.Advance(state, shockEnabled: true);
            events.AddRange(state.Events.Where(item => item.Type == "random_cross_regional_road_reopening").Select(item => item.Id));
        }
        ending = state;
        return events;
    }
}
