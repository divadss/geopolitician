using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PublicSafetyTests
{
    [Fact]
    public void HomicideCalibrationDescribesVictimsWithinExistingIncidents()
    {
        var country = LoadScenario().Countries[0];
        var safety = country.Safety!;
        SafetyMonth Close(double? rate)
        {
            var pilot = country with { Safety = safety with { IntentionalHomicideVictimsPer100k = rate } };
            var model = new PublicSafetyModel(pilot, [], pilot.Regions.ToDictionary(r => r.Id, r => r.Population));
            return model.Settle(model.Create(), new(2000, 1, 1), 100, 1, null,
                System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>(), 1_000_000).Months[0];
        }

        var baseline = Close(null);
        var all = Close(safety.Violence);
        Assert.Null(baseline.IntentionalHomicideVictims);
        Assert.Equal(0L, Close(0).IntentionalHomicideVictims);
        Assert.True(all.IntentionalHomicideVictims > 0);
        Assert.Equal(all.Crime.Single(c => c.Category == "Violence").Incidents, all.IntentionalHomicideVictims);
        Assert.Equal(baseline.Crime.ToArray(), all.Crime.ToArray());
        Assert.Equal(baseline.CourtReferred, all.CourtReferred);
    }

    [Fact]
    public void BacklogUsesSpareCourtTimeOnlyWhenFunded()
    {
        var country = LoadScenario().Countries[0] with { Fiscal = null };
        var model = new PublicSafetyModel(country, [], country.Regions.ToDictionary(r => r.Id, r => r.Population));
        var state = model.Create();
        var queue = state with { OpenCourtCases = 1_000_000 };
        SafetyMonth Close(SafetyState before, double budget) =>
            model.Settle(before, new(2000, 1, 1), 100, budget, null,
                System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>(), 1_000_000).Months[0];
        var normal = Close(state, 1);
        var busy = Close(queue, 1);
        var unfunded = Close(queue, 0);
        Assert.True(busy.CourtCapacity > normal.CourtCapacity);
        Assert.True(busy.CourtOpen < queue.OpenCourtCases);
        Assert.Equal(busy.CourtCapacity, busy.CourtClosed);
        Assert.Equal(0, unfunded.CourtClosed);
        Assert.Equal(queue.OpenCourtCases + unfunded.CourtOtherIntake, unfunded.CourtOpen);
    }

    [Fact]
    public void MigrationChangesSafetyExposureAndWorkforceAtTheFollowingClose()
    {
        var scenario = LoadScenario();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var country = scenario.Countries[0];
        var origin = country.Regions[0];
        var destination = scenario.Countries[1].Regions[0];
        var moved = origin.Population / 2;
        var migration = new MigrationState(scenario.Start.AddMonths(-1),
            [new(origin.Id, 0, moved, 0, moved), new(destination.Id, moved, 0, moved, 0)], []);
        var state = AdvanceTo(engine, scenario.Start.AddMonths(1), opening with { Migration = migration });
        var baseline = AdvanceTo(engine, scenario.Start.AddMonths(1), opening);
        var report = state.Countries[0].Safety!.Months[0];
        var comparison = baseline.Countries[0].Safety!.Months[0];
        Assert.Equal(country.Regions.Sum(region => region.Population) - moved, report.Population);
        Assert.True(report.Crime.Sum(item => item.Incidents) < comparison.Crime.Sum(item => item.Incidents));
        Assert.True(report.CourtCapacity < comparison.CourtCapacity);
        Assert.Equal(baseline.Regions[0].Accounts!.LaborForce / 2, state.Regions[0].Accounts!.LaborForce);
    }

    [Fact]
    public void MonthlyCasesBalanceAndAnAdoptedReportingReformPreservesIncidence()
    {
        var fixture = LoadScenario();
        var first = fixture.Countries[0];
        var reform = new CivicInput("case-reporting", first.Regions[0].Id, new(2000, 1, 15), "reportingReform", "A new reporting channel opens.");
        var baseline = new WorldEngine(fixture);
        var policy = new WorldEngine(fixture with { CivicInputs = [reform] });

        var baseMonth = AdvanceTo(baseline, new(2000, 2, 1)).Countries[0].Safety!.Months[0];
        var state = AdvanceTo(policy, new(2000, 2, 1));
        var altered = state.Countries[0].Safety!.Months[0];
        Assert.True(altered.Reporting > baseMonth.Reporting);
        Assert.Equal(baseMonth.Crime.Select(category => category.Incidents), altered.Crime.Select(category => category.Incidents));
        Assert.All(altered.Crime, category => Assert.InRange(category.Recorded, 0, category.Reports));
        Assert.Equal(altered.Crime.Sum(category => category.Recorded), altered.PoliceClosed + altered.PoliceOpen);
        Assert.Equal(altered.CourtOtherIntake, altered.CourtClosed + altered.CourtOpen);

        var restored = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(state))!;
        var march = AdvanceTo(policy, new(2000, 3, 1), restored).Countries[0].Safety!.Months[^1];
        Assert.Equal(altered.CourtReferred, march.CourtAcceptedReferrals);
        Assert.Equal(altered.CourtOpen + march.CourtAcceptedReferrals + march.CourtOtherIntake, march.CourtOpen + march.CourtClosed);
        Assert.Equal(altered.PoliceOpen + march.Crime.Sum(category => category.Recorded), march.PoliceOpen + march.PoliceClosed);
    }

    [Fact]
    public void VerifiedDisruptionAndNetStrikeHoursKeepIndependentCaseHistories()
    {
        var fixture = LoadScenario();
        var region = fixture.Countries[0].Regions[0].Id;
        var engine = new WorldEngine(fixture with
        {
            CivicInputs =
            [
                new("shift", region, new(2000, 1, 13), "strike", "Workers request mediation.",
                    PlannedHours: 240, OtherAbsences: 30, InterruptedHours: 60, Overlap: 12),
                new("incident", region, new(2000, 1, 15), "confirmedDisorder", "A service interruption was verified.",
                    ConfirmedCause: "documented-incident", InterruptedHours: 10),
            ],
        });
        var after = AdvanceTo(engine, new(2000, 1, 17)).Countries[0].Safety!;
        var strike = Assert.Single(after.Issues, issue => issue.Id == "shift");
        var disorder = Assert.Single(after.Issues, issue => issue.Id == "incident");
        Assert.Equal(48, strike.Timeline[0].InterruptedHours);
        Assert.Equal("Strike", strike.Timeline[0].Kind);
        Assert.Equal("documented-incident", disorder.Timeline[0].CauseId);
        Assert.Equal("Review", disorder.Timeline[^1].Kind);
        Assert.Equal("In negotiation", disorder.Status);
    }

    [Fact]
    public void APeacefulAssemblyKeepsItsCaseAndMakesNoAdditionalLoss()
    {
        var scenario = LoadScenario();
        var engine = new WorldEngine(scenario);
        var before = AdvanceTo(engine, new(2000, 2, 1));
        var end = AdvanceTo(engine, new(2000, 6, 1), before);
        var safety = end.Countries.Single(item => item.Id == "LYD").Safety!;
        var issue = Assert.Single(safety.Issues);
        var gathering = Assert.Single(issue.Timeline, entry => entry.Kind == "Assembly");
        Assert.Equal(0, gathering.InterruptedHours);
        Assert.DoesNotContain(issue.Timeline, entry => entry.Kind == "Verified disorder");
        Assert.Equal("Resolved", issue.Status);
        Assert.Equal(issue.CommittedFunding, issue.FulfilledFunding);
    }

    private static Scenario LoadScenario()
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        return fixture with
        {
            Countries = [.. fixture.Countries.Select(country => country with
            {
                Safety = new(2500, 300, 180, 90, 0.4, 0.9, 85, 180),
            })],
        };
    }

    private static WorldState AdvanceTo(WorldEngine engine, DateOnly date, WorldState? start = null)
    {
        var state = start ?? engine.Create();
        while (state.Date < date) state = engine.Advance(state, true);
        return state;
    }
}
