using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class StationTests
{
    private static Scenario Load() => WorldTestData.Opening;

    [Fact]
    public void OpeningSitesAreRegionalAggregatesAndForeignPostingsAreNotExtraPersonnel()
    {
        var scenario = Load();
        var state = new WorldEngine(scenario).Create().Security!;
        var book = state.Stations!;
        Assert.NotEmpty(book.Agreements);
        Assert.Contains(book.Sites, s => s.Shared);
        Assert.True(book.Sites.Count(s => s.Country == "USA" && s.Country == s.Host && s.Branch == MilitaryBranch.Land) > 4);
        Assert.True(book.Sites.Count(s => s.Country == "USA" && s.Branch == MilitaryBranch.Air) > 1);
        Assert.All(book.Agreements, p => Assert.Contains(book.Sites, s => s.Host == p.Host && s.Region == p.Region && s.Country == p.Guest));
        Assert.All(book.Sites, s => Assert.InRange(s.Permanent, 1, s.Capacity));
        foreach (var f in state.Defense)
            Assert.Equal(f.ActivePersonnel ?? 0, book.Sites.Where(s => s.Country == f.CountryId).Sum(s => s.Permanent + s.Temporary));
    }

    [Fact]
    public void MonthlyReviewKeepsCapturedSitesUnavailableUntilControlReturns()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var state = world.Security!;
        var site = state.Stations!.Sites.First(s => s.Country == s.Host && s.Branch == MilitaryBranch.Land &&
            s.Permanent > 0 && !state.Stations.Agreements.Any(p => p.Guest == s.Country));
        var controller = world.Countries.First(c => c.Id != site.Country).Id;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var day = scenario.Start.AddDays(1);
        var calendar = new StationCalendar(scenario);
        Station Read(SecurityState s) => s.Stations!.Sites.Single(x => x.Id == site.Id);
        var held = calendar.Reconcile(state with
        {
            Occupations = [new(site.Region, site.Country, controller, "war", "episode", "battle", day)]
        }, day);
        for (var month = 1; month <= 2; month++)
        {
            var date = scenario.Start.AddMonths(month);
            held = calendar.Update(held, countries, date);
            Assert.Equal("Occupied", Read(held).Status);
            Assert.Equal(0, Read(held).Permanent + Read(held).Temporary);
            held = calendar.Reconcile(held, date);
        }
        Assert.Single(Read(held).History, h => h.Status == "Occupied");
        var released = calendar.Reconcile(held with { Occupations = null }, day.AddMonths(2));
        Assert.Equal("Active", Read(released).Status);
        Assert.Equal(site.Permanent, Read(released).Permanent);
        Assert.Equal(site.Permanent, Read(released).History[^1].Personnel);
    }

    [Fact]
    public void ClosedFrontStopsWearingDownStationsWhileTheWarContinues()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var state = world.Security!;
        var site = state.Stations!.Sites.First(s => s.Country == s.Host && s.Permanent > 0);
        var battle = new BattleState("sector", site.Region, site.Host, scenario.Start, 0, 0, 0, 0, [0]);
        var war = state.Disputes.First() with { WarSince = scenario.Start, PeaceOn = null };
        var calendar = new StationCalendar(scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        double Condition(params BattleState[] battles) => calendar.Update(
            state with { Disputes = [war with { Battles = [.. battles] }] }, countries, scenario.Start.AddMonths(2))
            .Stations!.Sites.Single(s => s.Id == site.Id).Condition;
        var closed = battle with { ClosedOn = scenario.Start.AddDays(1) };
        Assert.Equal(Condition(), Condition(closed));
        Assert.Equal(.004, Condition(closed) - Condition(closed, battle with { Id = "reopened" }), 8);
    }

    [Fact]
    public void EndingAHostilePostingDoesNotReturnTheGuestUntilItCanLeave()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var state = world.Security!;
        var pact = state.Stations!.Agreements.First();
        var war = new DisputeState("hostile", "War", pact.Host, pact.Guest, "", "", 0, 0,
            scenario.Start, null, null, "", []);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var date = scenario.Start.AddMonths(1);
        var calendar = new StationCalendar(scenario);
        DefenseState Guest(SecurityState current) => current.Defense.Single(f => f.CountryId == pact.Guest);
        var posted = ArmyFormations.For(Guest(state).Composition!).Single(g => g.Id == "exchange-" + pact.Host);
        var trapped = calendar.Update(state with { Disputes = [war] }, countries, date);
        Assert.Equal(date, trapped.Stations!.Agreements.First().Ended);
        Assert.Contains(posted, ArmyFormations.For(Guest(trapped).Composition!));
        var peace = calendar.Update(trapped with { Disputes = [war with { PeaceOn = date.AddDays(1) }] },
            countries, date.AddMonths(1));
        Assert.Equal(date, peace.Stations!.Agreements.First().Ended);
        var roster = ArmyFormations.For(Guest(peace).Composition!);
        Assert.DoesNotContain(roster, g => g.Id == posted.Id && g.RegionId == posted.RegionId);
        Assert.Equal(ArmyFormations.For(Guest(state).Composition!).Sum(g => g.Personnel), roster.Sum(g => g.Personnel));
        var retired = trapped with { Defense = trapped.Defense.Remove(Guest(trapped)) };
        var later = calendar.Update(retired, countries, date.AddMonths(1));
        Assert.Equal(trapped.Stations.Agreements.First(), later.Stations!.Agreements.First());
    }

    [Fact]
    public void TreatyPostingsNeedCurrentCoverageForEveryService()
    {
        var date = new DateOnly(2000, 3, 5);
        var lease = new StationAgreement("A", "B", "coast", date, date.AddYears(2), "Lease", null, 65, 0);
        var posting = lease with { Treaty = "defense" };
        var pact = new DefensePact("defense", "Test", date, false, ["A", "B"], 80, [])
        {
            Providers = ["A"],
            Recipients = ["B"],
            Regions = ["coast", "inland"],
            ExcludedRegions = ["inland"]
        };
        var port = new Station("port", "A", "coast", "B", MilitaryBranch.Navy, 100, 40, 0,
            .9, "Active", false, 0, 0, 0, 50, []);
        var controllers = new Dictionary<string, string>();
        void Check(StationAgreement agreement, DefensePact? treaty, bool expected)
        {
            var register = new StationRegister([port], [agreement], []);
            var state = new SecurityState([], [], Stations: register, DefensePacts: treaty == null ? [] : [treaty]);
            foreach (var branch in new[] { MilitaryBranch.Land, MilitaryBranch.Air, MilitaryBranch.Navy })
                Assert.Equal(expected, agreement.Usable(branch, date, state, controllers));
            Assert.Equal(expected, MovementDay.NavalAccess(register, controllers, date, state).ContainsKey("A"));
        }
        Check(posting, pact, true);
        Check(posting, pact with { ExcludedRegions = ["coast"] }, false);
        Check(posting, pact with { Regions = ["inland"] }, false);
        Check(posting, pact with { Since = date.AddDays(1) }, false);
        Check(posting, pact with { Providers = ["B"] }, false);
        Check(posting, pact with { DissolvedOn = date }, false);
        Check(posting, null, false);
        Check(lease, null, true);
    }

    [Fact]
    public void MonthlyReviewUsesTheCurrentLeaseAndClosesItWhenTheRegionIsExcluded()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var state = world.Security!;
        var before = state.Stations!;
        var first = before.Agreements.First();
        var date = scenario.Start.AddMonths(1);
        var defense = new DefensePact("lease", "Test", scenario.Start, false, [first.Guest, first.Host], 80, []);
        var old = first with { Support = 10, Ended = date.AddDays(-1) };
        var current = first with { From = date, Treaty = defense.Id };
        var updated = state with
        {
            DefensePacts = [defense],
            Stations = before with { Agreements = before.Agreements.SetItem(0, old).Add(current) }
        };
        var calendar = new StationCalendar(scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var active = calendar.Update(updated, countries, date);
        var register = active.Stations!;
        Assert.Null(register.Agreements[^1].Ended);
        Assert.Equal(register.Agreements[^1].Support, Assert.Single(register.Sites, s => s.Country == first.Guest &&
            s.Host == first.Host && s.Region == first.Region && s.Branch == MilitaryBranch.Land).PublicSupport);
        var next = date.AddMonths(1);
        var revised = active with { DefensePacts = [defense with { ExcludedRegions = [first.Region] }] };
        var ended = calendar.Update(revised, countries, next).Stations!;
        Assert.Equal(old, ended.Agreements[0]);
        Assert.Equal(next, ended.Agreements[^1].Ended);
        Assert.Equal("Authority withdrawn", ended.Agreements[^1].Reason);
        Assert.Equal(0, ended.Agreements[^1].FeeUsd);
        Assert.Equal(before.Sites.Sum(s => s.Permanent + s.Temporary), ended.Sites.Sum(s => s.Permanent + s.Temporary));
    }

    [Fact]
    public void WithdrawalReconcilesPeopleAndPreservesEarlierPostings()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var state = world.Security!;
        var before = state.Stations!;
        var pact = before.Agreements.First();
        var updated = state with { Stations = before with { Agreements = before.Agreements.SetItem(0, pact with { Support = 0 }) } };
        var result = new StationCalendar(scenario).Update(updated, world.Countries.ToDictionary(c => c.Id), scenario.Start.AddMonths(1));
        Assert.Null(pact.Ended);
        Assert.NotNull(result.Stations!.Agreements.First().Ended);
        Assert.Equal(before.Sites.Sum(s => s.Permanent), result.Stations.Sites.Sum(s => s.Permanent));
        Assert.DoesNotContain(result.Stations.Sites, s => s.Host == pact.Host && s.Country == pact.Guest && s.Permanent > 0);
        Assert.Contains(result.Stations.Postings, p => p.Formation.EndsWith("-" + pact.Host, StringComparison.Ordinal));
    }

    [Fact]
    public void StalemateRequiresThreeFullWeeksWithLittleChangeInWorldScenario()
    {
        var battle = new BattleState("episode", "region", "owner", new(2000, 1, 1), 0, 21, 0, 0,
            [.. Enumerable.Repeat(0d, 21)], Dynamic: true);
        Assert.False(battle.IsStalemate);
        Assert.True((battle with { RecentScores = battle.RecentScores.Add(1.5) }).IsStalemate);
        Assert.False((battle with { RecentScores = battle.RecentScores.Add(1.51) }).IsStalemate);
    }

    [Fact]
    public void SubstantialOppositionMustConsentToASettlement()
    {
        var report = new ConflictHistory(null, null, "Ceasefire", 0, 0, 0, 2, 60, 65, 20,
            [new("Assembly", 18, 30)], []);
        Assert.False(ConflictEvolution.Approved(report));
        Assert.True(ConflictEvolution.Approved(report with { Factions = [new("Assembly", 18, 40)] }));
        Assert.False(ConflictEvolution.Approved(report with { Rounds = 1, Factions = [] }));
    }

    [Fact]
    public void MonthlyChronicleOnlyCountsConfirmedContactAndBalancesPayments()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var count = 0;
        while (world.Date < scenario.Start.AddMonths(2))
        {
            world = engine.Advance(world, true);
            count += world.Security!.BattleUpdates.Count(x => x.Calculation != null);
        }
        var state = world.Security!;
        var records = state.Disputes.Where(d => d.Chronicle != null).Select(d => d.Chronicle!).ToArray();
        Assert.NotEmpty(records);
        Assert.Equal(count, records.Sum(h => h.FrontDays));
        Assert.All(records, h =>
        {
            Assert.Equal(h.Days, h.Timeline.Sum(m => m.Days));
            Assert.Equal(h.Days > 0, h.FirstContact != null);
            Assert.All(h.Timeline, m => Assert.True(m.Date <= world.Date));
        });
        Assert.Equal((state.ServiceLosses ?? []).Sum(s => (long)(s.Deaths ?? 0)), records.Sum(r => r.ServiceDeaths));
        Assert.Equal((state.CivilianCasualties ?? []).Sum(s => s.Deaths), records.Sum(r => r.CivilDeaths));
        Assert.All(state.Stations!.Sites, s => Assert.InRange(s.Permanent, 0, s.Capacity));
        Assert.Equal(0, state.Defense.Sum(f => f.Burden!.HostFeesUsd), 7);
        Assert.Contains(state.Defense, f => f.Burden!.HostFeesUsd > 0);
        var options = ScenarioLoader.JsonOptions;
        var copy = JsonSerializer.Deserialize<SecurityState>(JsonSerializer.Serialize(state, options), options)!;
        Assert.Equal(state.Stations!.Sites.Length, copy.Stations!.Sites.Length);
        Assert.Equal(count, copy.Disputes.Sum(d => d.Chronicle?.FrontDays ?? 0));
    }
}
