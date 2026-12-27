using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OccupationAmidStateCollapseStartsConsultationsWithoutAutomaticFirstUse()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var month = world.Date;
        while (world.Date.AddDays(2).Day != 1) world = engine.Advance(world, true);
        var security = world.Security!;
        const string owner = "USA";
        var regions = Scenario.Countries.Single(c => c.Id == owner).Regions.Select(r => r.Id).ToHashSet();
        var definition = Scenario.Security!.Disputes.First(d => d.SideB == owner && d.SideA != owner &&
            d.Fronts.Any(f => regions.Contains(f.RegionId)));
        var region = definition.Fronts.First(f => regions.Contains(f.RegionId)).RegionId;
        var dispute = security.Disputes.Single(d => d.Id == definition.Id);
        var war = dispute with
        {
            WarSince = month,
            PeaceOn = null,
            AttitudeA = -30,
            AttitudeB = -30,
            Battles = [new("closed", region, owner, month, 100, 25, 10, 70, [], ClosedOn: world.Date)]
        };
        world = engine.Advance(world with
        {
            Security = security with { Disputes = security.Disputes.Replace(dispute, war) }
        }, true);
        Assert.Contains(world.Security!.Occupations!.Value, o => o.RegionId == region && o.Sovereign == owner);
        Assert.DoesNotContain(world.Events, e => e.Type == "nuclear_use");

        var country = world.Countries.Single(c => c.Id == owner);
        var crisis = country with
        {
            Politics = country.Politics! with { Power = country.Politics.Power with { CrisisMonths = 5, Stability = 10 } },
            GovernmentSupport = 10,
            Society = country.Society! with { Administration = 15 },
            Safety = country.Safety! with { SenseOfSafety = 20 }
        };
        var next = engine.Advance(world with { Countries = world.Countries.Replace(country, crisis) }, true);
        Assert.DoesNotContain(next.Events, e => e.Type == "nuclear_use");
        var affairs = next.Security!.NuclearAffairs!;
        Assert.Contains(affairs.Councils ?? [], c => c.Country == owner && c.DisputeId == war.Id);
        Assert.DoesNotContain(affairs.Reports ?? [], r => r.Action != null);
        Assert.DoesNotContain(affairs.Emergencies, e => e.Aftermath != null);
    }

    private static SecurityState NuclearWar(string owner = "USA", string enemy = "CZE")
    {
        var world = February.Value;
        var state = world.Security!;
        var war = state.Disputes[0] with
        {
            Id = "survival",
            SideA = owner,
            SideB = enemy,
            DomesticOpposition = null,
            WarSince = world.Date,
            ActiveWarId = "current",
            PeaceOn = null,
            Battles = [],
            Surrender = null,
            Chronicle = null
        };
        var occupied = Scenario.Countries.Single(c => c.Id == owner).Regions.Select(r =>
            new RegionalOccupation(r.Id, owner, enemy, war.Id, "current", r.Id, world.Date));
        var affairs = new NuclearDiplomacy(Scenario, Scenario.Security!).Open(world.Countries.ToDictionary(c => c.Id));
        return state with
        {
            Disputes = [war],
            Occupations = [.. occupied],
            CeasefireOffers = null,
            NuclearAffairs = affairs,
            Defense = [.. state.Defense.Select(f => f.CountryId == owner || f.CountryId == enemy ?
                f with { Sustainment = WarProduction.Start(f, Scenario.Security!, world.Date) with { Alert = 3 } } : f)]
        };
    }

    private static SecurityState ReviewDays(SecurityState state, int seed, int start, int count,
        ImmutableArray<WorldEvent>.Builder events, IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        var world = February.Value;
        governments ??= world.Countries.ToDictionary(c => c.Id);
        var diplomacy = new CrisisDiplomacy(Scenario.History, Scenario.Security!);
        var model = new NuclearDiplomacy(Scenario with { EventSeed = seed }, Scenario.Security!);
        for (var day = start; day < start + count; day++)
            state = model.Advance(state, governments, world.Date.AddDays(day), diplomacy, events);
        return state;
    }

    [Fact]
    public void NuclearCeasefireStandsDownReadinessAndInvalidatesAnUnfinishedReview()
    {
        var state = NuclearWar();
        var war = state.Disputes[0];
        var start = February.Value.Date;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        state = ReviewDays(state, 5727, 0, 3, events);
        Assert.False(Assert.Single(state.NuclearAffairs!.Councils!.Value).Decided);
        var day = start.AddDays(3);
        var truce = new CeasefireOffer(Guid.Empty, war.Id, start, war.SideB, war.SideA, 7,
            day.AddDays(-1), day.AddDays(1), day, true, day, day.AddDays(7), day);
        Assert.False(NuclearDiplomacy.Paused(state with { CeasefireOffers = [truce with { RegionId = "local" }] }, war, day));
        Assert.False(NuclearDiplomacy.Paused(state with { CeasefireOffers = [truce with { WarSince = start.AddYears(-1) }] }, war, day));
        state = state with { CeasefireOffers = [truce] };
        for (var i = 0; i < 7; i++)
        {
            state = WarProduction.Open(Scenario, state, day.AddDays(i), events);
            state = ReviewDays(state, 5727, 3 + i, 1, events);
            Assert.Empty(state.NuclearAffairs!.Councils ?? []);
            Assert.Equal(Math.Max(0, 2 - i), state.Defense.Single(f => f.CountryId == war.SideA).Sustainment!.Alert);
            Assert.Null(state.NuclearAffairs.Reports);
        }
        Assert.False(NuclearDiplomacy.Paused(state, war, day.AddDays(7)));
        var next = WarProduction.Open(Scenario, state, day.AddDays(7), events);
        Assert.Equal(1, next.Defense.Single(f => f.CountryId == war.SideA).Sustainment!.Alert);
        var resumed = ReviewDays(next, 5727, 10, 1, events);
        Assert.Equal(day.AddDays(7), Assert.Single(resumed.NuclearAffairs!.Councils!.Value).Since);
        Assert.Null(resumed.NuclearAffairs.Reports);
    }

    [Fact]
    public void NuclearCouncilRequiresActiveForeignOccupationOfThisEpisodeOrConfirmedUse()
    {
        var state = NuclearWar();
        var war = state.Disputes[0];
        var day = February.Value.Date;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var occupied = state.Occupations!.Value;
        foreach (var excluded in new[]
        {
            state with { Occupations = [] },
            state with { Occupations = [.. occupied.Select(o => o with { CessionOn = day })] },
            state with { Occupations = [.. occupied.Select(o => o with { WithdrawalOn = day })] },
            state with { Occupations = [.. occupied.Select(o => o with { Since = day.AddMonths(1) })] },
            state with { Occupations = [.. occupied.Select(o => o with { Controller = "POL" })] },
            state with { Disputes = [war with { ActiveWarId = "renewed" }] },
            state with { Disputes = [war with { PeaceOn = day }] },
            state with { Disputes = [war with { WarSince = null }] },
            state with { Disputes = [war with { DomesticOpposition = new("local", "Local", 50, 50, "test") }] }
        })
        {
            var result = ReviewDays(excluded, 5727, 0, 6, events);
            Assert.Empty(result.NuclearAffairs!.Councils ?? []);
            Assert.Null(result.NuclearAffairs.Reports);
        }
        Assert.Empty(events);
    }

    [Fact]
    public void NuclearCouncilCanDeclineAndDoesNotRerollEveryMorningOrOnRestore()
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var pending = ReviewDays(NuclearWar(), 42, 0, 3, events);
        var council = Assert.Single(pending.NuclearAffairs!.Councils!.Value);
        Assert.Equal(3, council.Level);
        Assert.False(council.Decided);
        var next = ReviewDays(pending, 42, 3, 1, events);
        var closed = next.NuclearAffairs!;
        Assert.True(Assert.Single(closed.Councils!.Value).Decided);
        Assert.Null(closed.Reports);
        var restored = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(closed));
        var same = ReviewDays(next with { NuclearAffairs = restored }, 5727, 3, 35, events);
        Assert.Null(same.NuclearAffairs!.Reports);
        Assert.Single(events, e => e.Title == "Restraint");
        var peace = ReviewDays(same with { Occupations = [] }, 42, 38, 1, events);
        Assert.Empty(peace.NuclearAffairs!.Councils ?? []);
        Assert.Single(events, e => e.Title == "Review concluded");
    }

    [Fact]
    public void NuclearResponseDeclinedOnceStaysClosedAcrossAlertChangesReloadAndCeasefire()
    {
        var date = February.Value.Date;
        var state = NuclearWar("RUS", "USA");
        var first = new NuclearCrisisReport("prior", "survival", date, date.AddDays(3), "RUS", "USA", UsedBy: "RUS")
        {
            Action = new("RUS", "Bomber", 1, 0, 1, "Local", "test")
        };
        state = state with { Occupations = [], NuclearAffairs = state.NuclearAffairs! with { Reports = [first] } };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        state = ReviewDays(state, 42, 4, 4, events);
        Assert.Single(events, e => e.Title == "Restraint");
        var stored = JsonSerializer.Serialize(state.NuclearAffairs);
        state = state with { NuclearAffairs = JsonSerializer.Deserialize<NuclearAffairs>(stored) };

        // After declining a response the alert can fall. A lower alert must
        // not create a new consultation about the very same confirmed event.
        var day = date.AddDays(11);
        var truce = new CeasefireOffer(Guid.Empty, "survival", date, "USA", "RUS", 3,
            day.AddDays(-1), day.AddDays(1), day, true, day, day.AddDays(3), day);
        for (var i = 8; i <= 25; i++)
        {
            if (i == 11) state = state with { CeasefireOffers = [truce] };
            state = WarProduction.Open(Scenario, state, date.AddDays(i), events);
            state = ReviewDays(state, 42, i, 1, events);
        }
        Assert.Single(events, e => e.Title == "Critical review");
        Assert.DoesNotContain(events, e => e.Title == "Emergency consultations");
        Assert.Single(events, e => e.Title == "Restraint");
        Assert.Equal(date.AddDays(7), Assert.Single(state.NuclearAffairs!.Reports!.Value).ReplyDecidedOn);
        Assert.Empty(state.NuclearAffairs.Councils ?? []);
        Assert.InRange(state.Defense.Single(f => f.CountryId == "USA").Sustainment!.Alert, 0, 2);
    }

    [Fact]
    public void NuclearFirstUseCanBreachEvenACrediblePledgeAndChargesOnceWithTraceableConsequences()
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var state = NuclearWar();
        var affairs = state.NuclearAffairs!;
        var actor = affairs.Countries["USA"];
        var pledged = actor.Doctrine! with { PledgeOn = Scenario.Start, Credibility = .92, Posture = "No first use" };
        state = state with
        {
            NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem("USA", actor with { Doctrine = pledged }) }
        };
        var pending = ReviewDays(state, 5727, 0, 3, events);
        Assert.Null(pending.NuclearAffairs!.Reports);
        var result = ReviewDays(pending, 5727, 3, 1, events);
        var report = Assert.Single(result.NuclearAffairs!.Reports!.Value);
        var action = report.Action!;
        var use = Assert.Single(events, e => e.Type == "nuclear_use");
        Assert.Equal("USA", report.UsedBy);
        Assert.Equal("CZE", use.PartnerCountryId);
        Assert.Equal(use.Id, report.EventId);
        Assert.True(action.Breach);
        Assert.NotNull(action.RegionId);
        Assert.Equal(action.RegionId, use.RegionId);
        Assert.Equal(use.Id, Assert.Single(events, e => e.Type == "nuclear_breach").CauseId);
        Assert.Equal(use.Id, result.NuclearAffairs.MarketCause);
        var emergency = Assert.Single(result.NuclearAffairs.Emergencies);
        Assert.Equal(use.Id, emergency.CauseId);
        Assert.True(emergency.Aftermath!.Contamination > 0);
        var policy = result.NuclearAffairs.Countries["USA"].Doctrine!;
        Assert.Equal(pledged.Reserve - action.Committed, policy.Reserve);
        Assert.Equal(report.On, policy.BreachOn);
        Assert.True(policy.Credibility < pledged.Credibility);
        Assert.True(result.Disputes[0].AttitudeB < state.Disputes[0].AttitudeB);
        var restored = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(result.NuclearAffairs))!;
        var again = ReviewDays(result with { NuclearAffairs = restored }, 5727, 3, 35, events);
        Assert.Equal(report, Assert.Single(again.NuclearAffairs!.Reports!.Value));
        Assert.Single(events, e => e.Type == "nuclear_use");
        var renewed = state with
        {
            NuclearAffairs = again.NuclearAffairs,
            Disputes = [state.Disputes[0] with { WarSince = report.On.AddDays(35), ActiveWarId = "renewed" }],
            Occupations = [.. state.Occupations!.Value.Select(o => o with { WarId = "renewed", Since = report.On.AddDays(35) })]
        };
        Assert.False(Assert.Single(ReviewDays(renewed, 42, 38, 1, events).NuclearAffairs!.Councils!.Value).Decided);
    }
}
