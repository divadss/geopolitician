using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState RegimeCountry(string id) => February.Value.Countries.Single(c => c.Id == id);
    private static CountryState WithOrder(CountryState c, RegimeState order) =>
        c with { Institutions = c.Institutions! with { Government = order } };

    private static CountryState ReviewOrder(CountryState c, PoliticalSignals signals, int seed = 2000)
    {
        var date = c.Institutions!.Government!.Reviewed.AddMonths(1);
        return RegimeCalendar.Review(Scenario.Countries.Single(d => d.Id == c.Id), c, signals, date, seed,
            ImmutableArray.CreateBuilder<WorldEvent>());
    }

    [Fact]
    public void RegimeClassificationReusesStableOrdersAndClearsInterruptedChangesOnlyOnce()
    {
        foreach (var state in February.Value.Countries)
        {
            var g = state.Institutions!.Government!;
            var axes = state.Institutions.Practice.Axes;
            var date = g.Reviewed.AddMonths(1);
            var active = RegimeCalendar.Classify(g, axes, date, state);
            if (active.Candidate != null || active.Level != g.Level || g.Candidate != null) continue;
            Assert.Same(g, active);
            if (g.Suspended || g.Level is not (Closed or Restricted or Electoral or Liberal)) continue;
            var interrupted = g with { Candidate = g.Level == Liberal ? Electoral : Liberal, CandidateMonths = 3 };
            var cleared = RegimeCalendar.Classify(interrupted, axes, date, state);
            Assert.Equal(g, cleared);
            Assert.NotSame(interrupted, cleared);
            Assert.Same(cleared, RegimeCalendar.Classify(cleared, axes, date.AddMonths(1), state));
        }
    }

    [Fact]
    public void RegimeClassificationPreservesTheHistoricalBaselineAndRequiresPersistentMovement()
    {
        foreach (var c in February.Value.Countries)
        {
            var def = Scenario.Countries.Single(d => d.Id == c.Id);
            var g = Assert.IsType<RegimeState>(c.Institutions!.Government);
            Assert.Equal(def.Regime, Classification(def, c.Institutions));
            var axes = InstitutionProfiles.Opening(def).Practice.Axes;
            for (var month = 1; month <= 12; month++)
                g = RegimeCalendar.Classify(g, axes, g.Reviewed.AddMonths(month));
            Assert.Equal(def.Regime, g.Level);
        }
        var state = RegimeCountry("MLI").Institutions!;
        var order = state.Government! with { Level = Restricted, Offset = 0 };
        var first = order.Since.AddYears(1);
        var open = state.Practice.Axes with { Competition = 54, CivilLiberties = 54, ExecutiveChecks = 54 };
        for (var i = 0; i < 3; i++)
            order = RegimeCalendar.Classify(order, open, first.AddMonths(i));
        Assert.Equal(Restricted, order.Level);
        order = RegimeCalendar.Classify(order, open, first.AddMonths(3));
        Assert.Equal(Electoral, order.Level);
        Assert.Equal(Electoral, RegimeCalendar.Classify(order, open with { Competition = 46 }, first.AddMonths(4)).Level);
    }

    [Fact]
    public void RegimeCoupCanFailOrSuspendEveryElectionAcrossReloadAndRepeat()
    {
        var host = RegimeCountry("USA");
        var def = Scenario.Countries.Single(c => c.Id == host.Id);
        var original = host.Institutions!.Government!;
        var vulnerable = WithOrder(host, original with { OfficerAmbition = 82, ArmyLoyalty = 10, SecurityLoyalty = 85, Resilience = 38 });
        var date = original.Reviewed.AddMonths(1);
        double Draw(int seed, string key) => RandomEventCalendar.Sample(seed, date, "constitution/" + key, host.Id);
        var attempts = Enumerable.Range(1, 200000).Where(seed => Draw(seed, "putsch") < .0008);
        var defeat = attempts.First(seed => Draw(seed, "garrison") > .9);
        var victory = attempts.First(seed => Draw(seed, "garrison") < .2);
        var failed = ReviewOrder(vulnerable, new(), defeat);
        Assert.Contains(failed.Institutions!.Government!.History, h => h.Reason == "Coup attempt defeated");
        Assert.False(RegimeState.TookPower(failed, date));
        Assert.Equal(date, failed.Institutions!.Government!.InterventionAttempts?.Latest);
        Assert.NotNull(failed.ExecutiveCycle);
        var result = ReviewOrder(vulnerable, new(), victory);
        var g = result.Institutions!.Government!;
        Assert.True(RegimeState.TookPower(result, date));
        Assert.Equal(date, g.InterventionAttempts?.Latest);
        Assert.False(RegimeState.TookPower(result, date.AddDays(1)));
        Assert.Equal(Junta, g.Authority);
        Assert.Equal(Closed, g.Level);
        Assert.Null(result.ExecutiveCycle);
        Assert.Equal(DateOnly.MaxValue, result.NextElection);
        Assert.False(ElectionCalendar.IsDue(result, def, host.NextElection));
        var loaded = WithOrder(result, JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(g))!);
        Assert.Equal(g.InterventionAttempts, loaded.Institutions!.Government!.InterventionAttempts);
        var calendar = new InstitutionCalendar(InstitutionProfiles.Opening(def), [], def.InstitutionEvidence);
        Assert.Same(loaded.Institutions, calendar.Restore(loaded.Institutions, date));
        Assert.Same(loaded, ElectionCalendar.Restore(loaded, def, date, null));
        Assert.Same(loaded, ElectionCalendar.Advance(loaded, def, date, ImmutableArray.CreateBuilder<WorldEvent>()));
        Assert.False(ReviewOrder(vulnerable, new(Army: false), victory).Institutions!.Government!.Military);
        // A replay of this review must not credit a separate takeover.
        var replay = WithOrder(loaded, g with { Cooldown = 0, Reviewed = original.Reviewed });
        Assert.DoesNotContain(ReviewOrder(replay, new(), victory).Institutions!.Government!.History,
            h => h.Reason == "Rival officers seized power");
        var next = date.AddMonths(1);
        var challenge = Enumerable.Range(1, 200000).First(seed =>
            RandomEventCalendar.Sample(seed, next, "constitution/putsch", host.Id) < .002 &&
            RandomEventCalendar.Sample(seed, next, "constitution/garrison", host.Id) < .035);
        Assert.True(g.Cooldown > 1);
        var rival = WithOrder(loaded, loaded.Institutions!.Government! with { OfficerAmbition = 94, ArmyLoyalty = 12 });
        var second = ReviewOrder(rival, new(), challenge).Institutions!.Government!;
        Assert.Contains(second.History, h => h.Date == next && h.Reason == "Rival officers seized power");
        Assert.Equal(next, second.LastCoup);
        Assert.Equal(date, second.InterventionAttempts?.Previous);
        Assert.Equal(InterventionOrigin.Command, g.InterventionAttempts?.Origin);
        Assert.Equal(InterventionOrigin.Dissidents, second.InterventionAttempts?.Origin);
    }

    [Fact]
    public void RegimeOccupationRequiresControlAndWithdrawalAllowsReturnFromExile()
    {
        var c = RegimeCountry("CZE");
        var raid = ReviewOrder(c, new(Invader: "RUS", Occupied: .15, Fighting: true));
        Assert.NotEqual(Occupation, raid.Institutions!.Government!.Authority);
        var invaded = ReviewOrder(c, new(Invader: "RUS", Occupied: .74, Refuge: "DEU"));
        var g = invaded.Institutions!.Government!;
        Assert.Equal(Occupation, g.Authority);
        Assert.Equal("DEU", g.ExileHost);
        var restored = Enumerable.Range(1, 100).Select(i => ReviewOrder(invaded, new(), i))
            .First(x => x.Institutions!.Government!.Exile == null);
        Assert.Equal(c.Institutions!.Government!.Level, restored.Institutions!.Government!.Level);
        Assert.True(restored.NextElection < DateOnly.MaxValue);
        Assert.Contains(restored.Institutions.Government.History, h => h.Reason == "Government returned from exile");
    }

    [Fact]
    public void RegimeRebelVictoryAndReconstructionRequireSeparateCivilianSteps()
    {
        var c = RegimeCountry("THA");
        var victory = ReviewOrder(c, new(Rebellion: true, RebelsWon: true, Challenger: "opposition"));
        var g = victory.Institutions!.Government!;
        Assert.Equal(Interim, g.Authority);
        Assert.True(g.Suspended);
        Assert.Equal("opposition", g.GoverningParty);
        var broken = WithOrder(c, g with { Authority = Collapse, CalmMonths = 5, Cooldown = 0 });
        Assert.True(RegimeCalendar.WorkCapacity(broken) < 1);
        var on = g.Reviewed.AddMonths(1);
        var agreed = Enumerable.Range(1, 3000)
            .Where(s => RandomEventCalendar.Sample(s, on, "constitution/regional conference", c.Id) < .04)
            .Select(s => ReviewOrder(broken, new(Army: false), s))
            .First(candidate => candidate.Institutions!.Government!.Authority == Interim);
        Assert.Contains(agreed.Institutions!.Government!.History, change => change.CouncilVote?.Passed == true);
        Assert.Equal(Collapse, ReviewOrder(broken, new(Fighting: true)).Institutions!.Government!.Authority);
    }

    [Fact]
    public void RegimeTransitionHoldsNewPollWithoutBannedPartiesOrInheritedAppointments()
    {
        var c = RegimeCountry("CZE");
        var banned = c.Politics!.Parties.First(p => p.Admitted).Id;
        var date = c.Institutions!.Government!.Reviewed.AddMonths(1);
        var order = c.Institutions.Government with
        {
            NewConstitution = true,
            System = Parliamentary,
            Authority = Civil,
            SuppressedParty = banned
        };
        var state = WithOrder(c, order) with { NextElection = date };
        var result = ElectionCalendar.ConstitutionalPoll(state, order, date, null);
        Assert.DoesNotContain(banned, result.Assembly!.Seats.Keys);
        Assert.Equal(c.Assembly!.Seats.Values.Sum(), result.Assembly.Seats.Values.Sum());
        Assert.True(result.Assembly.Cabinet!.Sum(p => result.Assembly.Seats[p]) > result.Assembly.Seats.Values.Sum() / 2);
        Assert.Equal(date.AddYears(4), result.NextElection);
        Assert.Equal(result.Assembly.Cabinet![0], result.Institutions!.Government!.GoverningParty);
    }

    [Fact]
    public void RegimeProtestsCanEndInRepressionDefectionsOrAnEarlyElection()
    {
        var c = RegimeCountry("EGY");
        var order = c.Institutions!.Government! with
        {
            Protest = 98,
            Organization = 95,
            MobilizedMonths = 4,
            ArmyLoyalty = 20,
            SecurityLoyalty = 63,
            StrikeMonths = 2
        };
        var unrest = WithOrder(c, order);
        var outcomes = Enumerable.Range(1, 200).Select(i => ReviewOrder(unrest, new(Contagion: 1), i)
            .Institutions!.Government!).ToArray();
        Assert.Contains(outcomes, g => g.History.Any(h => h.Reason == "Demonstrations suppressed"));
        Assert.Contains(outcomes, g => g.Authority == Interim && g.LastRevolt != null &&
            g.History.Any(h => h.Reason == "Military defections"));
        var model = RegimeCountry("CZE");
        // With union ledgers the strike must actually be in progress across
        // at least two branches. A past counter alone cannot prolong it.
        var life = model.PublicAffairs!;
        var strike = life with { Unions = [.. life.Unions.Select(b => b with { Months = 2, Absent = .12 })] };
        var stable = WithOrder(model with { PublicAffairs = strike }, order with
        {
            Level = Liberal,
            Authority = Civil,
            ArmyLoyalty = 90,
            Resilience = 96,
            Charter = model.Institutions!.Government!.Charter
        });
        Assert.True(IndustrialRelations.General(stable));
        // A strike alone cannot replace a required parliamentary vote.
        Assert.DoesNotContain(Enumerable.Range(1, 40).Select(i => ReviewOrder(stable, new(Army: false), i)),
            x => x.Institutions!.Government!.History.Any(h => h.Reason == "Early elections after protests"));
        var discretionary = stable.Institutions!.Government!.Charter! with { Articles = new(Dissolution: DissolutionRule.Discretionary) };
        var authorized = WithOrder(stable, stable.Institutions!.Government! with { Charter = discretionary });
        var early = Enumerable.Range(1, 40).Select(i => ReviewOrder(authorized, new(Army: false), i))
            .First(x => x.Institutions!.Government!.History.Any(h => h.Reason == "Early elections after protests"));
        Assert.Equal(early.Institutions!.Government!.Reviewed.AddMonths(3), early.NextElection);
        Assert.False(early.Institutions.Government.Suspended);
    }

    [Fact]
    public void RegimeJuntaCanHandOverToAConventionAndAbolishTheCrown()
    {
        var c = RegimeCountry("NPL");
        var g = c.Institutions!.Government! with
        {
            Authority = Junta,
            Form = "Monarchy",
            Level = Closed,
            EmergencyMonths = 24,
            NewConstitution = true,
            LastRevolt = February.Value.Date
        };
        var interim = Enumerable.Range(1, 600).Select(i => ReviewOrder(WithOrder(c, g), new(Army: false), i))
            .First(x => x.Institutions!.Government!.Authority == Interim);
        var ready = WithOrder(interim, interim.Institutions!.Government! with
        {
            CalmMonths = 10,
            Cooldown = 0,
            EmergencyMonths = 14,
            Organization = 90,
            Resilience = 90
        });
        var ratified = Enumerable.Range(1, 300).Select(i => ReviewOrder(ready, new(Army: false), i))
            .First(x => x.Institutions!.Government!.History.Any(h => h.Reason == "Monarchy abolished"));
        var order = ratified.Institutions!.Government!;
        Assert.Equal("Republic", order.Form);
        Assert.Null(order.Crown);
        Assert.NotNull(order.Restoration);
        Assert.Equal(order.Reviewed, order.Restoration.Since);
        Assert.False(order.Suspended);
        Assert.Equal(order.Reviewed.AddMonths(3), ratified.NextElection);
        Assert.Contains(order.History, h => h.Reason == "Army relinquished power");
        Assert.All(order.History.Where(h => h.Date == order.Reviewed), h => Assert.Equal("Republic", h.Form));
    }

    [Fact]
    public void RegimeReviewUsesTheActualWorldAndPreservesSuspensionAfterRestoringItsCalendar()
    {
        var world = February.Value;
        var c = RegimeCountry("USA");
        var vulnerable = WithOrder(c, c.Institutions!.Government! with
        {
            Reviewed = world.Date.AddMonths(-1),
            OfficerAmbition = 98,
            ArmyLoyalty = 10,
            Resilience = 15,
            SecurityLoyalty = 25
        });
        double Draw(int seed, string key) => RandomEventCalendar.Sample(seed, world.Date, "constitution/" + key, c.Id);
        var seed = Enumerable.Range(1, 200000).First(s => Draw(s, "putsch") < .001 && Draw(s, "garrison") < .2);
        var junta = ReviewOrder(vulnerable, new(), seed);
        Assert.Equal(Junta, junta.Institutions!.Government!.Authority);
        var snapshot = world with { Countries = world.Countries.Replace(c, junta) };
        var engine = new WorldEngine(Scenario);
        var restored = engine.RestoreElections(snapshot);
        var date = world.Date.AddMonths(1);
        while (restored.Date < date)
            restored = engine.Advance(restored, true);
        var after = restored.Countries.Single(x => x.Id == c.Id);
        Assert.Equal(date, after.Institutions!.Government!.Reviewed);
        Assert.Equal(Junta, after.Politics!.Power.Regime);
        Assert.Equal(1, after.Institutions.Government.EmergencyMonths);
        Assert.Null(after.ExecutiveCycle);
        Assert.Null(after.ElectionCycle);
        Assert.Equal(DateOnly.MaxValue, after.NextElection);
        Assert.Equal(12, after.Institutions.Practice.Axes.Competition);
    }

    [Fact]
    public void RegimeLegacyContainsOnlyInformationAvailableAtTheStart()
    {
        Assert.Equal(new DateOnly(1999, 4, 9), CoupHistory.Opening("NER").Takeover);
        Assert.Equal(new DateOnly(1996, 1, 27), CoupHistory.Opening("NER").Attempts?.Previous);
        Assert.Null(CoupHistory.Opening("USA").Attempts);
        Assert.Equal(new DateOnly(1982, 3, 24), CoupHistory.Opening("BGD").Takeover);
        Assert.Equal(new DateOnly(1987, 5, 14), CoupHistory.Opening("FJI").Takeover);
        Assert.Null(CoupHistory.Opening("GHA").Takeover);
        Assert.Null(CoupHistory.Opening("YEM").Attempts);
        var prior = RegimeCountry("QAT").Institutions!.Government!;
        Assert.Equal(new DateOnly(1995, 6, 27), prior.LastCoup);
        Assert.Equal(new DateOnly(1996, 2, 20), prior.InterventionAttempts?.Latest);
        Assert.False(RegimeState.TookPower(RegimeCountry("QAT"), Scenario.Start));
        foreach (var country in Scenario.Countries)
        {
            var (takeover, attempts) = CoupHistory.Opening(country.Id);
            if (takeover.HasValue) Assert.True(takeover <= attempts?.Latest);
            if (attempts is { } history)
            {
                Assert.InRange(history.Latest.Year, 1982, 1999);
                if (history.Previous is { } previous) Assert.True(previous < history.Latest);
                if (history.Earlier is { } earlier) Assert.True(earlier < history.Previous);
            }
            var (years, shifts, closing) = RegimeLegacy.Before2000(country.Id);
            var changes = System.Numerics.BitOperations.PopCount(shifts);
            Assert.InRange(years + changes, 0, 20);
            Assert.True(shifts < 1u << RegimeContinuity.Horizon);
            Assert.True(System.Numerics.BitOperations.TrailingZeroCount(shifts) >= years);
            if (closing is null) Assert.Equal(0, years + changes);
        }
    }

    [Fact]
    public void RegimeOpeningAndConsolidationChangeActualRightsAndLaws()
    {
        var c = RegimeCountry("THA");
        var original = c.Institutions!.Government!;
        var erosion = ReviewOrder(WithOrder(c, original with { Programme = "Executive consolidation" }), new());
        var opening = ReviewOrder(WithOrder(c, original with { Programme = "Political opening" }), new());
        Assert.True(erosion.Institutions!.Practice.Axes.ExecutiveChecks < c.Institutions.Practice.Axes.ExecutiveChecks);
        Assert.True(opening.Institutions!.Laws.Axes.CivilLiberties > c.Institutions.Laws.Axes.CivilLiberties);
        Assert.True(RegimeCalendar.WorkCapacity(WithOrder(c, original with { StrikeMonths = 1 })) < 1);
        Assert.Equal(1, RegimeCalendar.WorkCapacity(c));
    }
}
