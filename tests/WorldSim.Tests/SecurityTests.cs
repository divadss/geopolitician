using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void WtoAccessionUnlocksConsultationsAndHistoricalRequestsUseTheirRecordedDate()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var body = scenario.Security!.VotingBodies!.Value.Single(item => item.Id == "WTO");
        Assert.Equal(132, body.EligibleSeats(scenario.Start, []).Count());
        Assert.Equal(137, body.EligibleSeats(new DateOnly(2000, 12, 31), []).Count());
        Assert.Equal(143, body.EligibleSeats(new DateOnly(2003, 4, 4), []).Count());
        var june = new DateOnly(2000, 6, 13);
        var live = new WorldEngine(scenario);
        var independent = live.Advance(live.Create() with { Date = june.AddDays(-1) }, false);
        Assert.DoesNotContain(independent.Security!.TradeCases ?? [], item => item.CaseId == "ds202");
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var previous = Advance(engine, june.AddDays(-1));
        Assert.DoesNotContain(previous.Security!.TradeCases ?? [], item => item.CaseId == "ds202");
        var requestDay = engine.Advance(previous, false);
        // Modeled challenges can run concurrently with dated historical filings.
        var ds202 = Assert.Single(requestDay.Security!.TradeCases ?? [], item => item.CaseId == "ds202");
        Assert.Equal(june, ds202.RequestedOn);
        Assert.Equal("ds202", ds202.CaseId);
        Assert.Contains(requestDay.Events, item => item.Id == "trade-case-ds202");
        Assert.Throws<InvalidOperationException>(() => engine.OrderTrade(requestDay, new(Guid.NewGuid(), "trade-request", null,
            Trade: new("GEO", "caucasus-certification", requestDay.Revision))));

        var admission = engine.Advance(requestDay, false);
        Assert.Contains(admission.Events, item => item.Type == "organization_admission" && item.CountryId == "GEO");
        var georgia = engine.OrderTrade(admission, new(Guid.NewGuid(), "trade-request", null,
            Trade: new("GEO", "caucasus-certification", admission.Revision)));
        var request = georgia.Security!.TradeCases!.Value.Single(item => item.CaseId == "caucasus-certification");
        Assert.Equal(new DateOnly(2000, 6, 14), request.RequestedOn);
    }

    [Theory]
    [InlineData("LTU", 2001, 5, 31)]
    [InlineData("MDA", 2001, 7, 26)]
    [InlineData("CHN", 2001, 12, 11)]
    [InlineData("TWN", 2002, 1, 1)]
    [InlineData("ARM", 2003, 2, 5)]
    [InlineData("MKD", 2003, 4, 4)]
    public void LaterWtoAccessionsTakeEffectOnTheMembershipDateInReferenceExperiments(string country, int year, int month, int day)
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var body = scenario.Security!.VotingBodies!.Value.Single(item => item.Id == "WTO");
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var date = new DateOnly(year, month, day);
        var previous = engine.Create() with { Date = date.AddDays(-1) };
        var current = engine.Advance(previous, false);
        var caseDefinition = new TradeCaseDefinition("example", "Example", body.Id, country, "USA", date);
        Assert.False(TradeCaseState.HaveStanding(body, previous.Security!, caseDefinition, previous.Date, previous.Countries));
        Assert.True(TradeCaseState.HaveStanding(body, current.Security!, caseDefinition, current.Date, current.Countries));
        var independent = OrganizationPolicy.OpeningSeats(scenario, body);
        Assert.False(TradeCaseState.HaveStanding(independent, previous.Security!, caseDefinition, date, current.Countries));
        Assert.Contains(current.Events, item => item.Type == "organization_admission" && item.CountryId == country);
    }

    [Fact]
    public void HistoricalWtoCasesExposeOnlyReachedMilestonesToTheRelevantProfiles()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var archive = scenario.Security!.TradeArchive!.Value;
        var linePipe = archive.Single(item => item.Id == "ds202");
        var steel = archive.Single(item => item.Id == "ds214");
        Assert.False(linePipe.IsVisible("USA", linePipe.RequestedOn.AddDays(-1)));
        Assert.True(linePipe.IsVisible("KOR", linePipe.RequestedOn));
        Assert.False(linePipe.IsVisible("DEU", linePipe.RequestedOn));
        Assert.True(steel.IsVisible("DEU", steel.RequestedOn));
        Assert.Equal("European Communities", steel.Complainant);
        Assert.Equal("Korea requested consultations", linePipe.Through(linePipe.RequestedOn).Last().Title);
        Assert.Equal("Panel composed", linePipe.Through(new(2001, 1, 22)).Last().Title);
        Assert.Equal("Reports adopted", linePipe.Through(new(2002, 3, 8)).Last().Title);
        Assert.Equal("Safeguard terminated", linePipe.Through(new(2003, 3, 1)).Last().Title);
        Assert.DoesNotContain(steel.Through(new(2003, 3, 18)), item => item.Title == "Panel report circulated");
    }

    [Theory]
    [InlineData(-1, -1, 11)]
    [InlineData(10, -1, 31)]
    [InlineData(10, 30, 60)]
    [InlineData(11, 12, 11)]
    public void TradePanelEligibilityRespectsReplyAndConsultationDeadlines(int reply, int talks, int days)
    {
        var start = new DateOnly(2000, 1, 15);
        var input = new TradeCaseDefinition("trade", "Trade case", "forum", "VES", "ARV", start);
        var caseState = new TradeCaseState("trade", start, reply < 0 ? null : start.AddDays(reply), talks < 0 ? null : start.AddDays(talks));
        Assert.Equal(start.AddDays(days), caseState.PanelEligibleOn);
        Assert.False(TradeCaseState.Allows("trade-panel", input, caseState, input.Complainant, start.AddDays(days - 1)));
        Assert.True(TradeCaseState.Allows("trade-panel", input, caseState, input.Complainant, start.AddDays(days)));
        Assert.False(TradeCaseState.Allows("trade-panel", input, caseState, input.Respondent, start.AddDays(days)));
    }

    [Fact]
    public void TradeConsultationsPreserveBilateralConsentInTheSavedWorld()
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-trade-consultations-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            runner.Execute(new(Guid.NewGuid(), "month", null));
            WorldCommand Order(WorldRunner branch, string kind, string country) =>
                new(Guid.NewGuid(), kind, null, Trade: new(country, "bay-certification", branch.Current.World.Revision));

            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order(runner, "trade-request", "ARV")));
            var request = Order(runner, "trade-request", "VES");
            var result = runner.Execute(request);
            Assert.Equal(result, runner.Execute(request));
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order(runner, "trade-agree", "VES")));
            runner.Execute(Order(runner, "trade-reply", "ARV"));
            runner.Execute(Order(runner, "trade-talk", "VES"));
            runner.Execute(Order(runner, "trade-agree", "VES"));

            var reloaded = new WorldRunner(scenario, store, TimeProvider.System);
            var partial = Assert.Single(reloaded.Current.World.Security!.TradeCases ?? []);
            Assert.Null(partial.SettledOn);
            Assert.Equal(result.Date, partial.ComplainantAgreedOn);
            reloaded.Execute(Order(reloaded, "trade-agree", "ARV"));
            var settled = Assert.Single(reloaded.Current.World.Security!.TradeCases ?? []);
            Assert.Equal(result.Date, settled.SettledOn);
            Assert.Null(settled.PanelRequestedOn);
            Assert.Empty(reloaded.Checkpoint(scenario.Start)!.World.Security!.TradeCases ?? []);
            Assert.Contains(reloaded.Events(result.Date), item => item.Title == "Trade dispute settled by agreement");
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("bay-certification", "VES")]
    [InlineData("valley-export-limit", "ARV")]
    public void TradeAppealPreventsOriginalAdoptionAndReplacesTheAdoptedFinding(string caseId, string appellant)
    {
        var scenario = StrategicFixture();
        var item = scenario.Security!.TradeCases!.Value.Single(input => input.Id == caseId);
        var procedure = item.Panel!;
        var appellate = procedure.Appeal!;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        void Until(DateOnly date)
        {
            while (world.Date < date)
                world = engine.Advance(world, false);
        }
        WorldState Order(string kind, string country) =>
            engine.OrderTrade(world, new(Guid.NewGuid(), kind, null, Trade: new(country, caseId, world.Revision)));
        TradePanelState Panel() => world.Security!.TradeCases!.Value.Single().Panel!;

        Until(new(2000, 1, caseId == "bay-certification" ? 15 : 3));
        world = Order("trade-request", item.Complainant);
        Until(world.Date.AddDays(11));
        world = Order("trade-panel", item.Complainant);
        Assert.Throws<InvalidOperationException>(() => Order("trade-appeal", appellant));
        Until(world.Date.AddDays(procedure.EstablishmentDays + procedure.ReportDays));
        var originalFinding = Panel().Finding;
        Assert.NotNull(originalFinding);
        world = Order("trade-appeal", appellant);
        Assert.Equal(appellant, Panel().Appeal!.FiledBy);
        Assert.Throws<InvalidOperationException>(() => Order("trade-appeal", appellant));
        var originalAdoption = world.Date.AddDays(procedure.AdoptionDays);
        var reportOn = world.Date.AddDays(appellate.ReportDays);

        Until(reportOn.AddDays(-1));
        Assert.Null(Panel().AdoptedOn);
        Assert.Null(Panel().Appeal!.Finding);
        Until(reportOn);
        Assert.Equal(reportOn, Panel().Appeal!.ReportedOn);
        Assert.Equal(originalFinding, Panel().Finding);
        Assert.NotEqual(originalFinding, Panel().Appeal!.Finding);
        Assert.Contains(world.Events, item => item.Type == "trade_appeal_reported" &&
            item.CauseId == Panel().Appeal!.OrderEventId);

        Until(originalAdoption);
        Assert.Null(Panel().AdoptedOn);
        Until(reportOn.AddDays(appellate.AdoptionDays));
        Assert.Equal(world.Date, Panel().AdoptedOn);
        Assert.Equal(world.Date, Panel().ClosedOn);
        Assert.Null(Panel().ImplementationDueOn);
        Assert.Contains(world.Events, entry => entry.Type == "trade_panel_adopted" &&
            entry.CauseId == "trade_appeal_reported-" + caseId);
        if (appellate.OverturnsRemedy)
            Assert.Null(Assert.Single(world.Security!.Sanctions!.Value).EndedOn);
    }

    [Fact]
    public void TradePanelAdoptionAndLateComplianceWithdrawTheRestrictionAndReconcileCosts()
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-trade-adjudication-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var request = new DateOnly(2000, 1, 3);
            void Until(DateOnly date)
            {
                while (runner.Current.World.Date < date)
                    runner.Execute(new(Guid.NewGuid(), "step", null));
            }
            TradeCaseState Case() => runner.Current.World.Security!.TradeCases!.Value.Single(item => item.CaseId == "valley-export-limit");
            WorldCommand Order(string kind, string country) =>
                new(Guid.NewGuid(), kind, null, Trade: new(country, "valley-export-limit", runner.Current.World.Revision));

            Until(request);
            runner.Execute(Order("trade-request", "LYD"));
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order("trade-panel", "LYD")));
            Until(request.AddDays(11));
            runner.Execute(Order("trade-panel", "LYD"));
            Assert.Null(Case().Panel);
            Until(new(2000, 1, 21));
            Assert.Equal(new DateOnly(2000, 1, 21), Case().Panel!.EstablishedOn);
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order("trade-implement", "ARV")));
            Until(new(2000, 1, 31));
            Assert.Equal(new DateOnly(2000, 1, 31), Case().Panel!.ReportedOn);
            Assert.Null(Case().Panel!.AdoptedOn);
            Until(new(2000, 2, 20));
            Assert.Equal(new DateOnly(2000, 2, 20), Case().Panel!.AdoptedOn);
            Assert.Equal(new DateOnly(2000, 2, 26), Case().Panel!.ImplementationDueOn);
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order("trade-implement", "LYD")));
            Until(new(2000, 2, 27));
            Assert.Contains(runner.Events(runner.Current.World.Date), item => item.Type == "trade_panel_overdue");
            var order = Order("trade-implement", "ARV");
            var result = runner.Execute(order);
            var reopened = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Equal(result, reopened.Execute(order));
            Assert.Equal(result.Date, reopened.Current.World.Security!.TradeCases!.Value.Single().Panel!.ImplementationOrderedOn);
            Assert.Null(Case().Panel!.ImplementedOn);
            runner = reopened;
            Until(new(2000, 2, 28));
            Assert.Equal(runner.Current.World.Date, Case().Panel!.ImplementedOn);
            Assert.Null(Case().Panel!.ClosedOn);
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order("trade-review", "ARV")));
            var review = Order("trade-review", "LYD");
            var reviewResult = runner.Execute(review);
            Assert.Equal(reviewResult, runner.Execute(review));
            Assert.Throws<InvalidOperationException>(() => runner.Execute(Order("trade-review", "LYD")));
            Assert.Equal(Case().Panel!.ImplementedOn, Assert.Single(runner.Current.World.Security!.Sanctions!.Value).EndedOn);
            Assert.Contains(runner.Events(runner.Current.World.Date), item => item.Type == "sanction_ended" &&
                item.CauseId == "trade_panel_implemented-valley-export-limit");
            Until(new(2000, 3, 1));
            var world = runner.Current.World;
            var impact = Assert.Single(world.Security!.TradeImpacts!.Value);
            var flow = Assert.Single(world.FoodMarket!.Flows);
            Assert.Equal(55 * (29 - 0.4 * 27) / 29, flow.Capacity, 8);
            Assert.Equal(flow.Capacity, impact.Capacity, 8);
            Assert.Equal(flow.Delivered, impact.Delivered, 8);
            Assert.Equal(55, impact.CapacityWithoutRestriction, 8);
            Assert.True(impact.DeliveredWithoutRestriction > impact.Delivered);
            Assert.Equal((impact.DeliveredWithoutRestriction - impact.Delivered) * scenario.FoodMarket!.ReferencePriceUsd,
                impact.LostExportReceiptsUsd, 8);
            Assert.Equal(impact.LostExportReceiptsUsd * 0.25, impact.ExtraReplacementCostUsd, 8);
            Assert.Equal(15, Assert.Single(world.Security.FoodAid!.Value).Deliveries.Last().Units, 8);
            Until(new(2000, 3, 5));
            Assert.Null(Case().Panel!.ClosedOn);
            Until(new(2000, 3, 6));
            var finding = Assert.Single(Case().Panel!.Reviews!.Value);
            Assert.True(finding.Compliant);
            Assert.Equal(finding.ReportedOn, Case().Panel!.ClosedOn);
            Assert.Contains(runner.Events(runner.Current.World.Date), item =>
                item.Type == "trade_compliance_reported" && item.CauseId == $"trade-order-{review.Id:N}");
            var april = new DateOnly(2000, 4, 1);
            Until(april);
            var afterRemoval = Assert.Single(runner.Current.World.Security!.TradeImpacts!.Value);
            Assert.Equal(55, afterRemoval.Capacity, 8);
            Assert.Equal(0, afterRemoval.ExtraReplacementCostUsd, 8);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void UnsuccessfulComplianceReviewAllowsAnotherReviewAfterWithdrawal()
    {
        var scenario = StrategicFixture();
        var security = scenario.Security!;
        var cases = security.TradeCases!.Value;
        var item = cases.Single(item => item.Id == "valley-export-limit");
        var panel = item.Panel! with { Compliance = new(1, 14) };
        var engine = new WorldEngine(scenario with
        {
            Security = security with { TradeCases = cases.Replace(item, item with { Panel = panel }) }
        });
        var world = Advance(engine, new(2000, 1, 3));
        void Until(DateOnly date)
        {
            while (world.Date < date)
                world = engine.Advance(world, false);
        }
        WorldState Order(string kind, string country) =>
            engine.OrderTrade(world, new(Guid.NewGuid(), kind, null, Trade: new(country, item.Id, world.Revision)));
        TradePanelState Panel() => world.Security!.TradeCases!.Value.Single().Panel!;

        world = Order("trade-request", "LYD");
        Until(world.Date.AddDays(11));
        world = Order("trade-panel", "LYD");
        Until(new(2000, 2, 26));
        Assert.Throws<InvalidOperationException>(() => Order("trade-review", "LYD"));
        Until(new(2000, 2, 27));
        world = Order("trade-review", "LYD");
        Until(new(2000, 2, 28));
        Assert.False(Assert.Single(Panel().Reviews!.Value).Compliant);
        Assert.Throws<InvalidOperationException>(() => Order("trade-review", "LYD"));
        Assert.Null(Panel().ClosedOn);

        world = Order("trade-implement", "ARV");
        Until(new(2000, 2, 29));
        Assert.Equal(world.Date, Assert.Single(world.Security!.Sanctions!.Value).EndedOn);
        world = Order("trade-review", "LYD");
        Until(new(2000, 3, 1));
        Assert.Equal(new bool?[] { false, true }, Panel().Reviews!.Value.Select(entry => entry.Compliant));
        Assert.Equal(world.Date, Panel().ClosedOn);
    }

    [Fact]
    public void MigrationBalancesResidentsAndSurvivesAStoreRestart()
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-migration-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Null(runner.Current.World.Migration);
            runner.Execute(new(Guid.NewGuid(), "month", null));
            var state = runner.Current.World;
            var migration = Assert.IsType<MigrationState>(state.Migration);
            var flow = Assert.Single(migration.Flows);
            Assert.True(flow.Requested > 80);
            Assert.Equal(80, flow.Moved);
            Assert.Equal(80, migration.Regions.Single(item => item.RegionId == "ARV-01").Departures);
            Assert.Equal(80, migration.Regions.Single(item => item.RegionId == "VES-01").Arrivals);
            var beforeMoves = DisplacementLedger.PresenceChanges(state.Security);
            var afterMoves = DisplacementLedger.PresenceChanges(state.Security, migration);
            Assert.Equal(beforeMoves.Values.Sum(), afterMoves.Values.Sum());
            Assert.Equal(beforeMoves["ARV-01"] - 80, afterMoves["ARV-01"]);
            Assert.Equal(80, afterMoves["VES-01"]);
            Assert.Contains(runner.Events(state.Date), item => item.Id == flow.CauseId);
            var restored = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Equal(flow, Assert.Single(restored.Current.World.Migration!.Flows));
            Assert.Null(restored.Checkpoint(scenario.Start)!.World.Migration);
            restored.Execute(new(Guid.NewGuid(), "step", null));
            Assert.Equal(flow, Assert.Single(restored.Current.World.Migration!.Flows));
            restored.Execute(new(Guid.NewGuid(), "month", null));
            var destination = restored.Current.World.Regions.Single(item => item.Id == "VES-01");
            var workers = (990_000 + afterMoves["VES-01"]) * 0.5;
            var jobs = destination.Accounts!.Production.Industry.Jobs + destination.Accounts.Production.Services.Jobs
                + destination.Accounts.DefensePersonnel;
            Assert.Equal(jobs / workers, destination.Employment, 8);
            var next = restored.Current.World.Migration!;
            Assert.Equal(80 + next.Regions.Single(item => item.RegionId == "VES-01").Arrivals,
                next.Regions.Single(item => item.RegionId == "VES-01").TotalArrivals);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void CompetingMigrationRoutesShareHousingAndApplyAdmissionsOnlyAtTheBorder()
    {
        var scenario = StrategicFixture();
        var policy = scenario.Migration!;
        var configured = policy with
        {
            Regions = [policy.Regions[0], new("ARV-02", 920_000, 0.001), new("VES-01", 990_031, 0.001), new("VES-02", 760_000, 0.001)],
            Routes = [policy.Routes[0], new("highlands-west-bay", "ARV-02", "VES-01", 12000)],
            EntryRules = [new("VES", scenario.Start, null, 51)]
        };
        var world = Advance(new WorldEngine(scenario with { Migration = configured }), scenario.Start.AddMonths(1));
        Assert.Equal(31, world.Migration!.Flows.Sum(item => item.Moved));
        Assert.Equal(31, world.Migration.Regions.Single(item => item.RegionId == "VES-01").Arrivals);
        Assert.All(world.Migration.Flows, item => Assert.True(item.Moved > 0));
        Assert.Equal(31, world.Migration.Regions.Sum(item => item.Departures));
        var domestic = configured with
        {
            Routes = configured.Routes.Add(new("east-cape-west-bay", "VES-02", "VES-01", 12000)),
            EntryRules = [new("VES", scenario.Start, null, 0)]
        };
        var restricted = Advance(new WorldEngine(scenario with { Migration = domestic }), scenario.Start.AddMonths(1));
        Assert.Equal(31, restricted.Migration!.Flows.Single(item => item.FromCountryId == item.ToCountryId).Moved);
        Assert.All(restricted.Migration.Flows.Where(item => item.FromCountryId != item.ToCountryId),
            item => Assert.Equal(0, item.Moved));
    }

    [Fact]
    public void LimitedAdmissionsAreSharedAcrossOriginsBeforeChoosingRoutes()
    {
        var scenario = StrategicFixture();
        var policy = scenario.Migration!;
        var engine = new WorldEngine(scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country with
            {
                Historical = [new(scenario.Start.Year, NetMigration: country.Id == "VES" ? 2400 : -1200)]
            })],
            Migration = policy with
            {
                Regions = [.. policy.Regions, new("LYD-01", 10_000_000, .001)],
                Routes = [],
                EntryRules = [new("VES", scenario.Start, null, 80)]
            }
        });
        var flows = Advance(engine, scenario.Start.AddMonths(1)).Migration!.Flows;
        Assert.Equal(40, flows.Single(f => f.FromCountryId == "ARV").Moved);
        Assert.Equal(40, flows.Single(f => f.FromCountryId == "LYD").Moved);
        Assert.Equal(80, flows.Sum(f => f.Moved));
    }

    [Fact]
    public void PooledMigrationRespectsRemainingDepartureCapacityAndContinuesAfterObservedYears()
    {
        var scenario = StrategicFixture();
        var policy = scenario.Migration!;
        var start = scenario.Start.Year;
        var engine = new WorldEngine(scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country with
            {
                Historical = [.. Enumerable.Range(start - 3, 3).Select(year =>
                    new HistoricalYearCalibration(year, NetMigration: country.Id == "ARV" ? -1200 : 1200))]
            })],
            Migration = policy with
            {
                Regions = [policy.Regions[0] with { MonthlyDepartureShare = 25.5 / scenario.Countries
                    .Single(country => country.Id == "ARV").Regions.Single(region => region.Id == "ARV-01").Population },
                    policy.Regions[1]],
                Routes = [policy.Routes[0] with { MonthlyCapacity = 10, BaseMonthlyDemand = 10 }]
            }
        });
        var state = Advance(engine, scenario.Start.AddMonths(1));
        var flows = state.Migration!.Flows;
        Assert.Equal(25, flows.Sum(flow => flow.Moved));
        var pooled = Assert.Single(flows, flow => flow.Id.StartsWith("estimated-net-", StringComparison.Ordinal));
        Assert.Equal(15, pooled.Moved);
        Assert.Contains(state.Events, item => item.Id == pooled.CauseId && item.Type == "estimated_migration");
    }

    [Fact]
    public void MigrationBaseDemandAllowsTwoWayMovesWithinRouteAndAdmissionLimits()
    {
        var scenario = StrategicFixture();
        var policy = scenario.Migration!;
        var configured = policy with
        {
            Routes =
            [
                policy.Routes[0] with { MonthlyCapacity = 22, BaseMonthlyDemand = 22 },
                new("west-bay-north-coast", "VES-01", "ARV-01", 31, BaseMonthlyDemand: 11)
            ],
            EntryRules = [new("VES", scenario.Start, null, 10)]
        };

        var world = Advance(new WorldEngine(scenario with { Migration = configured }), scenario.Start.AddMonths(1));
        var flows = world.Migration!.Flows;
        var outbound = flows.Single(flow => flow.FromCountryId == "ARV");
        var inbound = flows.Single(flow => flow.FromCountryId == "VES");
        Assert.Equal(22, outbound.Requested);
        Assert.Equal(10, outbound.Moved);
        Assert.Equal(11, inbound.Requested);
        Assert.Equal(11, inbound.Moved);
    }

    [Fact]
    public void HistoricalBirthAndDeathEstimatesCoverTheAtlasAndSettleAgainstCurrentPopulation()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var rates = scenario.Security!.VitalRates!.Value.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        Assert.Equal(scenario.Countries.Sum(country => country.Regions.Length), rates.Count);
        Assert.All(rates.Values, item => Assert.Equal(2000, item.Evidence?.Year));
        Assert.Equal("GRL", rates["GRL"].Evidence!.AreaId);
        Assert.Equal("HKG", rates["HKG"].Evidence!.AreaId);
        Assert.Equal("XKX", rates["KOS"].Evidence!.AreaId);
        Assert.Equal("BES", rates["NL-BQ2"].Evidence!.AreaId);
        Assert.Equal("SSD", rates["SS-EC"].Evidence!.AreaId);
        Assert.Equal("Scenario estimate", rates["GRL"].Evidence!.Publisher);
        var local = scenario.Countries.SelectMany(c => c.Regions.Where(r => c.Id switch
        {
            "ARG" or "AUT" or "BGR" or "CAN" or "CHE" or "CZE" or "DEU" or "ESP" or "FIN" or "JPN" or
                "LTU" or "ROU" or "SVK" or "SWE" => true,
            "AUS" => r.Id is "AU-ACT" or "AU-NT" or "AU-QLD" or "AU-SA" or "AU-VIC" or "AU-WA",
            "COL" => r.Id is not ("CO-VAC" or "COL+99?"),
            "FRA" => r.Id is not ("FR-93" or "FR-GP" or "FR-YT" or "BLM" or "MAF" or "CLP" or "PYF" or "ATF" or "NCL" or "SPM" or "WLF"),
            "ISL" => r.Id is not ("IS-0" or "IS-1"),
            "ITA" => r.Id is not ("IT-MI" or "IT-MB" or "IT-PU" or "IT-RN" or "IT-AP" or "IT-FM" or "IT-FG" or "IT-BA" or
                "IT-BT" or "IT-SS" or "IT-NU" or "IT-OR" or "IT-CA" or "IT-OT" or "IT-OG" or "IT-CI" or "IT-VS"),
            "KOR" => r.Id is not ("KR-43" or "KR-44" or "KR-50"),
            "NLD" => r.Id is not ("ABW" or "CUW" or "SXM" or "NL-BQ1" or "NL-BQ2" or "NL-BQ3"),
            "RUS" => r.Id is not ("RU-CE" or "RUS+99?"),
            "USA" => r.Id != "UMI",
            _ => false
        })).ToArray();
        Assert.Equal(726, local.Length);
        Assert.Equal(local.Select(r => r.Id).Order(), rates.Values.Where(r => r.Evidence is { Regional: true, Publication.Length: > 0 })
            .Select(r => r.RegionId).Order());
        Assert.Null(rates["GRL"].Evidence!.Publication);
        var region = scenario.Countries.Single(item => item.Id == "CZE").Regions.Single(item => item.Id == "CZ-10");
        var rate = rates[region.Id];
        Assert.Equal(9_453d / 1_183_900, rate.AnnualBirthRate, 12);
        Assert.Equal(13_425d / 1_183_900, rate.AnnualOrdinaryDeathRate, 12);
        Assert.Equal(4_761d / 521_019, rates["CZ-63"].AnnualBirthRate, 12);
        Assert.Equal(5_375d / 521_019, rates["CZ-63"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0101, rates["DE-BW"].AnnualBirthRate, 12);
        Assert.Equal(0.0091, rates["DE-BW"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0082, rates["JP-01"].AnnualBirthRate, 12);
        Assert.Equal(0.0077, rates["JP-01"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(4_895d / 617_129, rates["SK-BL"].AnnualBirthRate, 12);
        Assert.Equal(5_839d / 617_129, rates["SK-BL"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(10_245d / 786_078, rates["SK-PV"].AnnualBirthRate, 12);
        Assert.Equal(0.0100, rates["AT-9"].AnnualBirthRate, 12);
        Assert.Equal(0.0089, rates["CH-ZH"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0096, rates["ALD"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0077, rates["RO-B"].AnnualBirthRate, 12);
        Assert.Equal(0.0120, rates["SE-AB"].AnnualBirthRate, 12);
        Assert.Equal(531_959d / 33_871_648, rates["US-CA"].AnnualBirthRate, 12);
        Assert.Equal(6_001d / 572_059, rates["US-DC"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(43_941d / 5_894_121, rates["US-WA"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(28_365d / 3_808_610, rates["PRI"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(3_766d / 154_805, rates["GUM"].AnnualBirthRate, 12);
        Assert.Equal(0.01217, rates["ES-GC"].AnnualBirthRate, 12);
        Assert.Equal(0.00651, rates["ES-ML"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0091, rates["NL-ZH"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0115, rates["FR-2A"].AnnualBirthRate, 12);
        Assert.Equal(0.0309, rates["FR-GF"].AnnualBirthRate, 12);
        Assert.Equal(36_121d / 3_833_310, rates["IT-RM"].AnnualBirthRate, 12);
        Assert.Equal(12_196d / 905_468, rates["IT-GE"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(5_426d / 463_903, rates["IT-BZ"].AnnualBirthRate, 12);
        Assert.Equal(5_136d / 475_787, rates["IT-TN"].AnnualBirthRate, 12);
        Assert.Equal(0.0092, rates["CA-NL"].AnnualBirthRate, 12);
        Assert.Equal(0.0106, rates["CA-PE"].AnnualBirthRate, 12);
        Assert.Equal(0.0264, rates["CA-NU"].AnnualBirthRate, 12);
        Assert.Equal(0.0041, rates["AU-ACT"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.0185, rates["AU-NT"].AnnualBirthRate, 12);
        Assert.Equal(0.0143, rates["AR-C"].AnnualBirthRate, 12);
        Assert.Equal(0.0175, rates["AR-B"].AnnualBirthRate, 12);
        Assert.Equal(0.0091, rates["BG-22"].AnnualBirthRate, 12);
        Assert.Equal(0.0087, rates["BG-23"].AnnualBirthRate, 12);
        Assert.Equal(0.0210, rates["BG-05"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.019865, rates["COL-1399"].AnnualBirthRate, 12);
        Assert.Equal(0.004941, rates["COL-1398"].AnnualOrdinaryDeathRate, 12);
        Assert.Equal(0.014901, rates["IS-2"].AnnualBirthRate, 12);
        Assert.Equal(0.013212, rates["KR-11"].AnnualBirthRate, 12);
        Assert.Equal(0.010428, rates["LT-VL"].AnnualOrdinaryDeathRate, 12);

        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        Assert.Empty(opening.Security!.VitalBalances ?? []);
        var january = Advance(engine, scenario.Start.AddMonths(1));
        var balances = january.Security!.VitalBalances!.Value.ToDictionary(b => b.RegionId);
        foreach (var area in local)
        {
            var balance = balances[area.Id];
            var regional = rates[area.Id];
            Assert.Equal(scenario.Start, balance.Month);
            Assert.Equal((long)Math.Floor(area.Population * regional.AnnualBirthRate / 12), balance.LastMonthBirths);
            Assert.Equal((long)Math.Floor(area.Population * regional.AnnualOrdinaryDeathRate / 12), balance.LastMonthDeaths);
        }
        var first = january.Security!.VitalBalances!.Value.Single(item => item.RegionId == region.Id);
        Assert.Equal(scenario.Start, first.Month);
        Assert.Equal((long)Math.Floor(region.Population * rate.AnnualBirthRate / 12), first.LastMonthBirths);
        Assert.Equal((long)Math.Floor(region.Population * rate.AnnualOrdinaryDeathRate / 12), first.LastMonthDeaths);
        var residents = region.Population + first.TotalBirths - first.TotalOrdinaryDeaths;
        Assert.Equal(residents - region.Population, DisplacementLedger.PresenceChanges(january.Security)[region.Id]);
        var february = Advance(engine, scenario.Start.AddMonths(2));
        var second = february.Security!.VitalBalances!.Value.Single(item => item.RegionId == region.Id);
        Assert.Equal((long)Math.Floor(residents * rate.AnnualBirthRate / 12 + first.BirthRemainder), second.LastMonthBirths);
        Assert.Equal((long)Math.Floor(residents * rate.AnnualOrdinaryDeathRate / 12 + first.DeathRemainder), second.LastMonthDeaths);
        Assert.Equal(first.TotalBirths + second.LastMonthBirths, second.TotalBirths);
        Assert.Equal(first.TotalOrdinaryDeaths + second.LastMonthDeaths, second.TotalOrdinaryDeaths);
    }

    [Fact]
    public void FormationRoutesSeparateGroundAirAndNavalTravel()
    {
        var scenario = StrategicFixture();
        var routes = new FormationRoutes(scenario, scenario.Security!.FormationNetwork!);
        var regions = ArmyFormations.RegionOwners(scenario).Keys.ToHashSet(StringComparer.Ordinal);
        var infantry = new ArmyFormation("foot", "ARV-02", MilitaryBranch.Land, 100);
        var mechanized = infantry with { Mobility = GroundMobility.Mechanized };
        var road = Assert.IsType<FormationRoute>(routes.Find(infantry, "ARV-01", regions));
        var armored = Assert.IsType<FormationRoute>(routes.Find(mechanized, "ARV-01", regions));
        Assert.True(road.Days > armored.Days);

        var air = infantry with { Branch = MilitaryBranch.Air };
        var flight = Assert.IsType<FormationRoute>(routes.Find(air, "LYD-02", regions));
        Assert.Collection(flight.Regions, origin => Assert.Equal("ARV-02", origin), destination => Assert.Equal("LYD-02", destination));
        Assert.Null(routes.Find(air, "ARV-01", regions));

        var navy = infantry with { RegionId = "ARV-01", Branch = MilitaryBranch.Navy };
        var sea = Assert.IsType<FormationRoute>(routes.Find(navy, "VES-01", regions));
        Assert.True(sea.Days < routes.Find(infantry with { RegionId = "ARV-01" }, "VES-01", regions)!.Days);
        Assert.Null(routes.Find(navy, "ARV-02", regions));
        Assert.Null(routes.Find(navy, "LYD-02", regions));

        var rules = scenario.Security!;
        var dispute = Assert.Single(rules.Disputes);
        var limit = new RegionalAccessRestriction("closed-road", scenario.Start.AddDays(1), scenario.Start.AddDays(4), 0, "Road closed");
        var restricted = scenario with
        {
            Security = rules with
            {
                Disputes = [dispute with
            {
                Fronts = [new FrontDefinition("ARV-01", 0.1, 0.1, AccessRestrictions: [limit])]
            }]
            }
        };
        var roadNetwork = new FormationRoutes(restricted, rules.FormationNetwork!);
        Assert.Null(roadNetwork.Find(infantry, "ARV-01", regions, date: limit.From));
        var march = new FormationMovement("ARV-01", limit.From, "road-test", Route: road.Regions);
        Assert.False(roadNetwork.IsOpen(infantry.Branch, march, limit.From));
        Assert.True(roadNetwork.IsOpen(infantry.Branch, march, limit.Until));

        regions.Remove("ARV-01");
        Assert.Null(routes.Find(infantry, "VES-01", regions));
    }

    [Fact]
    public void HistoricalFleetLinksConnectCoastalPortsWithoutOpeningGroundCrossings()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var network = scenario.Security!.FormationNetwork!;
        var links = new FormationRoutes(scenario, network);
        var fleet = new ArmyFormation("test-fleet", "AUS-2654", MilitaryBranch.Navy, 100);
        var ports = new HashSet<string>(StringComparer.Ordinal) { "AUS-2654", "AU-TAS" };
        Assert.NotNull(links.Find(fleet, "AU-TAS", ports));
        Assert.Null(links.Find(fleet with { Branch = MilitaryBranch.Land }, "AU-TAS", ports));
        Assert.Null(links.Find(fleet, "AU-TAS", new HashSet<string>(StringComparer.Ordinal) { "AUS-2654" }));
    }

    [Fact]
    public void GovernmentsDeployToAnActiveFrontThenReturnToTheirOwnBases()
    {
        var scenario = StrategicFixture();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var current = engine.Advance(opening, false);
        var ground = Assert.Single(Groups(current, "ARV"), item => item.Branch == MilitaryBranch.Land && item.Mission is not null);
        var march = Assert.IsType<FormationMovement>(ground.Movement);
        Assert.Equal(MarchPurpose.Deployment, march.Purpose);
        Assert.Equal("LYD-01", march.DestinationRegionId);
        Assert.NotEqual("LYD-01", ground.RegionId);
        Assert.False(ground.Mission!.Defending);
        var parentId = Assert.IsType<string>(ground.DetachmentOf);
        var parent = Assert.Single(Groups(current, "ARV"), item => item.Id == parentId);
        Assert.Equal(ground.Home, parent.RegionId);
        Assert.Null(parent.Mission);
        Assert.Null(parent.Movement);
        var openingParent = Assert.Single(Groups(opening, "ARV"), item => item.Id == parentId);
        Assert.InRange(parent.Personnel, 1, openingParent.Personnel - 1);
        Assert.Equal(openingParent.Personnel, parent.Personnel + ground.Personnel);
        Assert.Contains(Groups(current, "LYD"), item => item is
        { Branch: MilitaryBranch.Land, RegionId: "LYD-01", Movement: null, Mission.Defending: true });
        Assert.Contains(Groups(current, "ARV"), item => item is
        { Branch: MilitaryBranch.Air, RegionId: "ARV-02", Movement: null, Mission.RegionId: "LYD-01" });
        Assert.Contains(Groups(current, "LYD"), item => item is
        { Branch: MilitaryBranch.Navy, RegionId: "LYD-02", Movement: null, Mission.RegionId: "LYD-01" });
        Assert.All(Groups(current, "VES"), item => Assert.Null(item.Movement));

        while (current.Date < march.ArrivesOn) current = engine.Advance(current, false);
        var deployed = Assert.Single(Groups(current, "ARV"), item => item.Id == ground.Id);
        Assert.Equal("LYD-01", deployed.RegionId);
        Assert.Equal(ground.Home, deployed.Home);
        Assert.Null(deployed.Movement);
        var departureDay = engine.Advance(opening, false);
        var before = Assert.Single(Assert.Single(departureDay.Security!.BattleUpdates).Participation ?? [], item => item.CountryId == "ARV");
        var after = Assert.Single(Assert.Single(current.Security!.BattleUpdates).Participation ?? [], item => item.CountryId == "ARV");
        Assert.Equal(100, before.DeployedPersonnel);
        Assert.Equal(100 + deployed.Personnel, after.DeployedPersonnel);
        var dispute = Dispute(current);
        var offer = Guid.NewGuid();
        current = engine.NegotiateCeasefire(current, new(offer, "ceasefire-propose", null, Ceasefire:
            new("ARV", dispute.Id, current.Revision, Days: 14)));
        current = engine.NegotiateCeasefire(current, new(Guid.NewGuid(), "ceasefire-accept", null, Ceasefire:
            new("LYD", dispute.Id, current.Revision, OfferId: offer)));
        current = engine.Advance(current, false);
        var returning = Assert.IsType<FormationMovement>(Groups(current, "ARV").Single(item => item.Id == ground.Id).Movement);
        Assert.Equal(MarchPurpose.Return, returning.Purpose);
        Assert.Equal(ground.Home, returning.DestinationRegionId);
        while (current.Date < returning.ArrivesOn) current = engine.Advance(current, false);
        Assert.DoesNotContain(Groups(current, "ARV"), item => item.Id == ground.Id);
        var reunited = Assert.Single(Groups(current, "ARV"), item => item.Id == parentId);
        Assert.Equal(openingParent.Personnel, reunited.Personnel);
        Assert.Equal(ground.Home, reunited.RegionId);
        Assert.Null(reunited.Movement);
        Assert.Null(reunited.Mission);
        Assert.Contains(current.Events, item => item.Type == "army_formations_merged");
        Assert.Equal(Groups(opening, "ARV").Sum(item => item.Personnel), Groups(current, "ARV").Sum(item => item.Personnel));

        static ImmutableArray<ArmyFormation> Groups(WorldState state, string country) =>
            ArmyFormations.For(state.Security!.Defense.Single(item => item.CountryId == country).Composition!);
    }

    [Fact]
    public void FormationOrdersConserveTheRosterAndRejectUnpermittedTransfers()
    {
        var scenario = StrategicFixture();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var source = Groups(opening).Single(item => item.RegionId == "ARV-01" && item.Branch == MilitaryBranch.Land);
        var split = new WorldCommand(Guid.NewGuid(), "army-split", null, new("ARV", source.Id, opening.Revision, Personnel: 250));
        Assert.True(WorldRunner.IsValid(split));
        foreach (var kind in new[] { "army-move", "fleet-transfer", "army-split" })
        {
            var command = split with { Kind = kind, Army = new("ARV", source.Id, opening.Revision, DestinationRegionId: "ARV-02") };
            Assert.False(WorldRunner.IsValid(command));
            Assert.Throws<InvalidOperationException>(() => engine.OrderArmy(opening, command));
        }
        var divided = engine.OrderArmy(opening, split);
        var detached = Assert.Single(Groups(divided), item => item.Id != source.Id && item.RegionId == source.RegionId &&
            item.Branch == source.Branch && item.Personnel == 250);
        Assert.Equal(Groups(opening).Sum(item => item.Personnel), Groups(divided).Sum(item => item.Personnel));
        Assert.Throws<InvalidOperationException>(() => engine.OrderArmy(divided, split));

        var copy = JsonSerializer.Deserialize<WorldState>(
            JsonSerializer.Serialize(divided, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        var merged = engine.OrderArmy(copy, new(Guid.NewGuid(), "army-merge", null,
            new("ARV", source.Id, copy.Revision, MergeWith: detached.Id)));
        Assert.Equal<ArmyFormation>(Groups(opening), Groups(merged));
        Assert.Throws<InvalidOperationException>(() => engine.OrderArmy(merged, new(Guid.NewGuid(), "army-move", null,
            new("ARV", source.Id, merged.Revision, DestinationRegionId: "VES-02"))));

        static ImmutableArray<ArmyFormation> Groups(WorldState state) =>
            ArmyFormations.For(state.Security!.Defense.Single(item => item.CountryId == "ARV").Composition!);
    }

    [Fact]
    public void DividingAnUnderstrengthUnitPreservesItsStaffingAndCannotChangeTheTypeOfService()
    {
        var engine = new WorldEngine(StrategicFixture());
        var world = engine.Create();
        var initial = world.Security!.Defense.Single(d => d.CountryId == "ARV");
        var unit = new ArmyFormation("depleted", "ARV-01", MilitaryBranch.Land, 801, Fatigue: 32)
        {
            Establishment = 1200,
            ServiceType = "Reserve",
            Experience = .65
        };
        var regular = unit with { Id = "regular", ServiceType = null };
        var force = initial with { Composition = ArmyFormations.Apply(initial.Composition!, [unit, regular], world.Date) };
        world = world with { Security = world.Security with { Defense = world.Security.Defense.Replace(initial, force) } };
        var split = engine.OrderArmy(world, new(Guid.NewGuid(), "army-split", null,
            new("ARV", unit.Id, world.Revision, Personnel: 267)));
        var units = ArmyFormations.For(split.Security!.Defense.Single(f => f.CountryId == "ARV").Composition!);
        var separate = Assert.Single(units, g => g.Id != unit.Id && g.Id != regular.Id);
        Assert.Equal(400, separate.Establishment);
        Assert.Equal(800, units.Single(g => g.Id == unit.Id).Establishment);
        Assert.Equal(CampaignModel.Staffing(unit), CampaignModel.Staffing(separate));
        WorldState Merge(string id) => engine.OrderArmy(split, new(Guid.NewGuid(), "army-merge", null,
            new("ARV", unit.Id, split.Revision, MergeWith: id)));
        Assert.Throws<InvalidOperationException>(() => Merge(regular.Id));
        var joined = Merge(separate.Id);
        var restored = ArmyFormations.For(joined.Security!.Defense.Single(f => f.CountryId == "ARV").Composition!);
        Assert.Equal(unit, restored.Single(g => g.Id == unit.Id));
    }

    [Fact]
    public void SimultaneousTerritorialClaimsAreIndependentOfDisputeOrder()
    {
        var fixture = StrategicFixture();
        var original = Assert.Single(fixture.Security!.Disputes);
        var alternate = original with { Id = "alternate-claim", SideA = "VES" };
        foreach (var list in new DisputeDefinition[][] { [original, alternate], [alternate, original] })
        {
            var scenario = fixture with { Security = fixture.Security with { Disputes = [.. list] } };
            var engine = new WorldEngine(scenario);
            var opening = engine.Create();
            var security = opening.Security!;
            var settled = engine.Advance(opening with
            {
                Security = security with
                {
                    Disputes = [.. security.Disputes.Select(dispute => dispute with
                    {
                        Battles = [.. dispute.Battles.Select(battle => battle with
                        {
                            Score = 100, ClosedOn = opening.Date, Outcome = "Side A prevails"
                        })]
                    })]
                }
            }, false);
            var contested = Assert.Single(settled.Security!.ContestedControl!.Value);
            Assert.Equal("LYD-01", contested.RegionId);
            Assert.Collection(contested.Claimants, first => Assert.Equal("ARV", first), second => Assert.Equal("VES", second));
            Assert.Empty(settled.Security.Occupations ?? []);
            Assert.Empty(settled.Security.Administration ?? []);
            Assert.Contains(settled.Events, item => item.Type == "region_control_contested");
        }
    }

    [Fact]
    public void AutomaticDetachmentsSurviveRestart()
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-formation-automation-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var initial = ArvenianForce(runner.Current.World);
            var orders = ArmyFormations.For(initial.Composition!);
            var source = orders.Single(item => item.RegionId == "ARV-01" && item.Branch == MilitaryBranch.Land);

            runner.Execute(new(Guid.NewGuid(), "step", null));
            var separated = ArmyFormations.For(ArvenianForce(runner.Current.World).Composition!);
            var detached = Assert.Single(separated, item => item.DetachmentOf == source.Id);
            var movement = Assert.IsType<FormationMovement>(detached.Movement);
            Assert.Equal("LYD-01", movement.DestinationRegionId);
            Assert.Equal(orders.Length + 1, separated.Length);
            Assert.Equal(orders.Sum(item => item.Personnel), separated.Sum(item => item.Personnel));

            var restored = new WorldRunner(scenario, store, TimeProvider.System);
            var before = Assert.Single(ArmyFormations.For(ArvenianForce(restored.Current.World).Composition!),
                item => item.Id == detached.Id);
            Assert.Equal("ARV-01", before.RegionId);
            Assert.Equal(source.Id, before.DetachmentOf);
            Assert.Equal(movement.OrderId, before.Movement?.OrderId);
            Assert.Equal(movement.ArrivesOn, before.Movement?.ArrivesOn);
            while (restored.Current.World.Date < movement.ArrivesOn)
                restored.Execute(new(Guid.NewGuid(), "step", null));
            var arrived = ArvenianForce(restored.Current.World);
            Assert.Equal(initial.ActivePersonnel, arrived.ActivePersonnel);
            Assert.Equal(initial.Composition!.Presence.Sum(item => item.Personnel), arrived.Composition!.Presence.Sum(item => item.Personnel));
            Assert.Equal("LYD-01", ArmyFormations.For(arrived.Composition).Single(item => item.Id == detached.Id).RegionId);
            Assert.Contains(restored.Current.World.Events, item => item.Type == "army_arrived" && item.CauseId is not null);
            Assert.Null(ArvenianForce(restored.Checkpoint(scenario.Start)!.World).Composition!.Formations);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }

        static DefenseState ArvenianForce(WorldState state) => state.Security!.Defense.Single(item => item.CountryId == "ARV");
    }

    [Fact]
    public void RegionalEquipmentKeepsModelCountsAndLevelsSeparate()
    {
        var scenario = StrategicFixture();
        var rules = scenario.Security!;
        var force = rules.Defense.Single(item => item.CountryId == "ARV");
        var date = scenario.Start;
        var national = EquipmentRoster.At(rules, force, date);
        var tanks = national.Where(item => item.Category == EquipmentCategory.Tanks).ToArray();
        Assert.Equal(40, tanks.Sum(item => item.Count));
        Assert.Equal<string?>(["Bastion C3", "Cairn A1", "Rook M2"], tanks.Select(item => item.Model));

        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var composition = opening.Security!.Defense.Single(item => item.CountryId == "ARV").Composition!;
        var north = EquipmentRoster.ForRegion(national, composition, "ARV-01").Where(item => item.Category == EquipmentCategory.Tanks);
        Assert.Collection(north,
            item => Assert.Equal(("Bastion C3", 5, 85), (item.Model, item.Count!.Value, item.Level!.Value)),
            item => Assert.Equal(("Cairn A1", 5, 35), (item.Model, item.Count!.Value, item.Level!.Value)),
            item => Assert.Equal(("Rook M2", 7, 60), (item.Model, item.Count!.Value, item.Level!.Value)));
        var port = EquipmentRoster.ForRegion(national, composition, "ARV-02");
        Assert.Contains(port, item => item is { Category: EquipmentCategory.Aircraft, Count: 8, Level: 50 });

        var first = engine.Advance(opening, false);
        var assigned = first.Security!.Defense.Single(item => item.CountryId == "ARV").Composition!;
        var march = Assert.Single(ArmyFormations.For(assigned), item => item.DetachmentOf is not null).Movement!;
        while (first.Date < march.ArrivesOn) first = engine.Advance(first, false);
        var deployed = first.Security!.Defense.Single(item => item.CountryId == "ARV").Composition!;
        var front = EquipmentRoster.ForRegion(national, deployed, "LYD-01");
        Assert.Equal(3, front.Count(item => item is { Category: EquipmentCategory.Tanks, Count: > 0 }));

        var changes = rules with
        {
            EquipmentModelInventories = [rules.EquipmentModelInventories!.Value[0] with
            { EffectiveOn = date.AddDays(1), Count = 10, Level = 0 }]
        };
        Assert.DoesNotContain(EquipmentRoster.At(changes, force, date), item => item.Model is not null);
        var partial = EquipmentRoster.At(changes, force, date.AddDays(1)).Where(item => item.Category == EquipmentCategory.Tanks);
        Assert.Contains(partial, item => item is { Model: null, Count: 30, Level: null });
        Assert.Contains(partial, item => item is { Model: "Cairn A1", Count: 10, Level: 0 });
    }

    [Fact]
    public void EquipmentOrdersReserveFundsAndCrewAndSurviveSettlementAndReload()
    {
        var fixture = StrategicFixture();
        var scenario = fixture with
        {
            Security = fixture.Security! with
            {
                Disputes = [],
                StrategicIncidents = [],
                ServiceLosses = [],
                TransportRestrictions = [],
                ReconstructionGrants = []
            }
        };
        var directory = Directory.CreateTempSubdirectory("worldsim-equipment-purchase-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var opening = Force(runner.Current.World);
            var tank = EquipmentMarket.Offers.Single(item => item.Type == EquipmentType.MainBattleTanks);
            Assert.True(tank.UnitPrice(85) > tank.UnitPrice(35));
            var localInfantry = EquipmentMarket.CrewAvailable(opening.Composition!, CrewSource.Infantry, "ARV-01");
            var unused = EquipmentMarket.CrewAvailable(opening.Composition!, CrewSource.Unallocated, "ARV-01");
            var first = Order(EquipmentType.MainBattleTanks, 1, 50, CrewSource.Infantry);
            var ticket = runner.Execute(first);
            Assert.Equal(ticket, runner.Execute(first));
            Assert.Throws<InvalidOperationException>(() => runner.Execute(first with { Id = Guid.NewGuid() }));
            Assert.Throws<InvalidOperationException>(() =>
                runner.Execute(Order(EquipmentType.MainBattleTanks, 2, 100, CrewSource.Infantry)));
            runner.Execute(Order(EquipmentType.TowedArtillery, 1, 50, CrewSource.Unallocated));
            var queued = Force(runner.Current.World);
            Assert.Equal(localInfantry - 4, EquipmentMarket.AvailableCrew(queued, CrewSource.Infantry, "ARV-01"));
            Assert.Equal(unused - 4, EquipmentMarket.AvailableCrew(queued, CrewSource.Unallocated, "ARV-01"));
            Assert.Equal(EquipmentMarket.AvailableBudget(opening) - 4.5, EquipmentMarket.AvailableBudget(queued), 10);
            Assert.Empty(EquipmentRoster.PurchasesAt(queued, runner.Current.World.Date));

            runner = new WorldRunner(scenario, store, TimeProvider.System);
            runner.Execute(new(Guid.NewGuid(), "month", null));
            var finished = runner.Current.World;
            var force = Force(finished);
            Assert.All(force.EquipmentPurchases!.Value, item => Assert.Equal(ProcurementStatus.Delivered, item.Status));
            Assert.Equal(4.5, force.EquipmentSpending, 10);
            var composition = force.Composition!;
            var crews = ArmyFormations.For(composition).Where(item => item.EquipmentPurchaseId is not null).ToArray();
            Assert.Equal(8, crews.Sum(item => item.Personnel));
            Assert.Equal(localInfantry - 4, EquipmentMarket.CrewAvailable(composition, CrewSource.Infantry, "ARV-01"));
            Assert.Equal(unused - 4, EquipmentMarket.CrewAvailable(composition, CrewSource.Unallocated, "ARV-01"));
            Assert.Equal(opening.ActivePersonnel, force.ActivePersonnel);
            Assert.Equal(opening.Composition!.UnassignedPersonnel - 4, composition.UnassignedPersonnel);
            var purchased = EquipmentRoster.PurchasesAt(force, finished.Date).ToArray();
            Assert.Equal(2, purchased.Sum(item => item.Count));
            Assert.Contains(purchased.SelectMany(item => item.Groups!), group =>
                group is { Type: EquipmentType.MainBattleTanks, Count: 1, TechPower: 50, ReadyCount: 1 });
            Assert.Empty(EquipmentRoster.PurchasesAt(force, finished.Date, "ARV-02"));
            var afterLoss = force with
            {
                Composition = composition with
                { Formations = ArmyFormations.For(composition).RemoveAll(item => item.EquipmentPurchaseId == first.Id) }
            };
            Assert.Contains(EquipmentRoster.PurchasesAt(afterLoss, finished.Date).SelectMany(item => item.Groups!), group =>
                group is { Type: EquipmentType.MainBattleTanks, Count: 1, ReadyCount: 0 });

            var baseline = Force(Advance(new WorldEngine(scenario), finished.Date));
            Assert.Equal(baseline.LastMonthlySpending, force.LastMonthlySpending);
            Assert.Equal(baseline.Capacity!.PendingInvestments.Sum(item => item.Millions) - 4.5,
                force.Capacity!.PendingInvestments.Sum(item => item.Millions), 10);
            Assert.Equal(force.EquipmentPurchases!.Value.ToArray(),
                Force(new WorldRunner(scenario, store, TimeProvider.System).Current.World).EquipmentPurchases!.Value.ToArray());

            WorldCommand Order(EquipmentType type, int quantity, int power, CrewSource source) =>
                new(Guid.NewGuid(), "equipment-buy", null, Equipment:
                    new("ARV", "ARV-01", type, quantity, power, source, runner.Current.World.Revision));
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }

        static DefenseState Force(WorldState world) => world.Security!.Defense.Single(item => item.CountryId == "ARV");
    }

    [Fact]
    public void World2000EquipmentProcurementUsesTheOrdinaryDefenseBudget()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        WorldCommand Order(string country, int quantity = 1)
        {
            var force = opening.Security!.Defense.Single(d => d.CountryId == country);
            var location = Assert.IsType<MilitaryCompositionState>(force.Composition)
                .Presence.First(item => item.Branch == MilitaryBranch.Land && item.Personnel > 0).RegionId;
            return new WorldCommand(Guid.NewGuid(), "equipment-buy", null,
                Equipment: new(country, location, EquipmentType.ArmoredPersonnelCarriers, quantity, 35, CrewSource.Infantry, opening.Revision));
        }
        // Two carriers in two instalments require the previous single-unit monthly appropriation.
        var overBudget = Assert.Throws<InvalidOperationException>(() => engine.OrderEquipment(opening, Order("SVK", 2)));
        Assert.Contains("investment budget", overBudget.Message, StringComparison.Ordinal);
        var command = Order("CZE");
        var region = command.Equipment!.RegionId;
        var queued = engine.OrderEquipment(opening, command);
        var state = queued;
        while (state.Date.Month == opening.Date.Month) state = engine.Advance(state, false);
        var firstClose = Assert.Single(Force(state).EquipmentPurchases!.Value);
        Assert.Equal(ProcurementStatus.Pending, firstClose.Status);
        Assert.Empty(EquipmentRoster.PurchasesAt(Force(state), state.Date, region));
        var spent = Force(state).EquipmentSpending;
        for (int i = 0; i < 6 && Force(state).EquipmentPurchases!.Value[0].Status == ProcurementStatus.Pending; ++i)
        {
            var next = state.Date.AddMonths(1);
            while (state.Date < next) state = engine.Advance(state, false);
            spent += Force(state).EquipmentSpending;
        }
        var delivery = Assert.Single(Force(state).EquipmentPurchases!.Value);
        Assert.Equal(ProcurementStatus.Delivered, delivery.Status);
        Assert.Equal(delivery.CostMillions, spent, 7);
        Assert.Equal(delivery.Instalments, delivery.Paid);
        Assert.Contains(Force(state).Armaments!.Receipts, r => r.Mode == "Cabinet" && r.On == state.Date &&
            r.Supplier == delivery.Supplier && r.Plant == delivery.Plant && r.Type == delivery.Type && r.Quantity == delivery.Quantity);
        var purchased = Assert.Single(EquipmentRoster.PurchasesAt(Force(state), state.Date, region));
        Assert.Equal(EquipmentCategory.ArmoredVehicles, purchased.Category);
        Assert.Equal(new EquipmentTechGroup(EquipmentType.ArmoredPersonnelCarriers, 1, 35, 1), Assert.Single(purchased.Groups!));

        var lastDay = new DateOnly(opening.Date.Year, opening.Date.Month, DateTime.DaysInMonth(opening.Date.Year, opening.Date.Month));
        var blocked = engine.Advance(queued with
        {
            Date = lastDay,
            Countries = [.. queued.Countries.Select(item => item.Id == "CZE" && item.Institutions is { } government
                ? item with { Institutions = government with { Practice = government.Practice with { Authority = InstitutionRules.Community } } }
                : item)]
        }, false);
        Assert.Equal(ProcurementStatus.Cancelled, Assert.Single(Force(blocked).EquipmentPurchases!.Value).Status);
        Assert.Equal(0, Force(blocked).EquipmentSpending);

        static DefenseState Force(WorldState world) => world.Security!.Defense.Single(item => item.CountryId == "CZE");
    }

    [Fact]
    public void BattleCountsPurchasedEquipmentOnlyWhenItHasCrews()
    {
        var scenario = StrategicFixture();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var force = opening.Security!.Defense.Single(item => item.CountryId == "ARV");
        var purchase = new EquipmentPurchase(Guid.NewGuid(), EquipmentType.MainBattleTanks, 5, 90, "ARV-01",
            CrewSource.Infantry, 4, 10, scenario.Start, ProcurementStatus.Delivered, scenario.Start);

        Assert.Equal(40, TanksInBattle(0), 10);
        Assert.Equal(42, TanksInBattle(8), 10);

        double TanksInBattle(int crew)
        {
            var composition = force.Composition!;
            var updated = force with { EquipmentPurchases = [purchase] };
            if (crew > 0)
            {
                var formations = ArmyFormations.For(composition).Select(item => item is { Branch: MilitaryBranch.Land, RegionId: "ARV-01" }
                    ? item with { Personnel = item.Personnel - crew } : item);
                updated = updated with
                {
                    Composition = ArmyFormations.Apply(composition,
                    formations.Append(new("purchased-crews", "ARV-01", MilitaryBranch.Land, crew, EquipmentPurchaseId: purchase.Id)),
                    scenario.Start)
                };
            }
            var state = opening with { Security = opening.Security! with { Defense = opening.Security.Defense.Replace(force, updated) } };
            var battle = Assert.Single(engine.Advance(state, false).Security!.BattleUpdates);
            var comparison = Assert.Single(battle.Calculation!.Equipment!, item => item.Type == EquipmentType.MainBattleTanks);
            return comparison.UnitsA!.Value / Share(battle, "ARV");
        }
    }

    [Fact]
    public void WorldEquipmentBreakdownPreservesTotalsAndKeepsTechnologyGroupsSeparate()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var rules = scenario.Security!;
        var engine = new WorldEngine(scenario);
        var day = engine.Advance(engine.Create(), false);
        Assert.Equal(scenario.Countries.Length, rules.EquipmentEstimates!.Count);
        // The federal opening inventory combines the Serbian and Montenegrin rows.
        Assert.Equal(865 + 20, rules.EquipmentEstimates["SRB"].ArmoredVehicles);
        Assert.Empty(EquipmentRoster.DetailedAt(rules, "USA", scenario.Start.AddDays(-1)));

        foreach (var country in scenario.Countries)
        {
            var inventory = EquipmentRoster.DetailedAt(rules, country.Id, day.Date);
            Assert.All(inventory.Where(item => item.Count > 0), item =>
            {
                var groups = Assert.IsAssignableFrom<IReadOnlyList<EquipmentTechGroup>>(item.Groups);
                Assert.Equal(item.Count, groups.Sum(group => group.Count));
                Assert.Equal(groups.Count, groups.DistinctBy(group => (group.Type, group.TechPower)).Count());
                Assert.All(groups, group =>
                {
                    Assert.True(group.Count > 0);
                    Assert.InRange(group.TechPower, 0, 100);
                });
            });
        }

        var usa = EquipmentRoster.DetailedAt(rules, "USA", day.Date);
        var aircraft = Assert.Single(usa, item => item.Category == EquipmentCategory.Aircraft);
        Assert.Equal(15647, aircraft.Count);
        Assert.Equal(3560, aircraft.Groups!.Where(group => group.Type is EquipmentType.Bombers or EquipmentType.Fighters)
            .Sum(group => group.Count));
        Assert.Equal(1407, aircraft.Groups!.Where(group => group.Type == EquipmentType.AttackHelicopters).Sum(group => group.Count));
        Assert.Equal(13, aircraft.Groups!.DistinctBy(group => group.Type).Count());

        var usaTanks = Assert.Single(usa, item => item.Category == EquipmentCategory.Tanks);
        var uganda = EquipmentRoster.DetailedAt(rules, "UGA", day.Date);
        var ugandaTanks = Assert.Single(uganda, item => item.Category == EquipmentCategory.Tanks);
        var usaPower = usaTanks.Groups!.Where(group => group.Type == EquipmentType.MainBattleTanks).Select(group => group.TechPower);
        var ugandaPower = ugandaTanks.Groups!.Where(group => group.Type == EquipmentType.MainBattleTanks).Select(group => group.TechPower);
        Assert.True(ugandaPower.Max() < usaPower.Max());
        Assert.True(usaPower.Count() > 1);

        var australia = EquipmentRoster.DetailedAt(rules, "AUS", day.Date);
        var submarines = Assert.Single(australia, item => item.Category == EquipmentCategory.Submarines);
        Assert.Equal(4, submarines.Count);
        Assert.NotNull(submarines.Source);
        var japan = EquipmentRoster.DetailedAt(rules, "JPN", day.Date);
        Assert.Equal(128, japan.Where(item => item.Category is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers)
            .Sum(item => item.Count));

        var force = day.Security!.Defense.Single(item => item.CountryId == "USA");
        var composition = force.Composition!;
        var airRegion = composition.Presence.First(item => item.Branch == MilitaryBranch.Air && item.Personnel > 0);
        var regional = Assert.Single(EquipmentRoster.ForRegion(usa, composition, airRegion.RegionId),
            item => item.Category == EquipmentCategory.Aircraft);
        Assert.Equal(regional.Count, regional.Groups!.Sum(group => group.Count));
        Assert.All(regional.Groups!, group =>
            Assert.Contains(aircraft.Groups!, national => national.Type == group.Type && national.TechPower == group.TechPower &&
                national.Count >= group.Count));
    }

    [Fact]
    public void HistoricalBattlesUseOpeningEquipmentAndApplyDatedEquipmentRatings()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var rules = scenario.Security!;
        var australia = rules.Defense.Single(item => item.CountryId == "AUS");
        var submarines = Assert.Single(EquipmentRoster.At(rules, australia, scenario.Start));
        Assert.Equal(EquipmentCategory.Submarines, submarines.Category);
        Assert.Equal(4, submarines.Count);
        Assert.Null(submarines.Level);
        Assert.Equal(new DateOnly(1999, 6, 30), submarines.ObservedOn);
        Assert.Empty(EquipmentRoster.At(rules, australia, scenario.Start.AddDays(-1)));

        var dispute = rules.Disputes.First(item => item.SideA == "ETH" && item.SideB == "ERI");
        var dated = scenario.Start.AddDays(2);
        var source = submarines.Source!;
        var withEntries = scenario with
        {
            Security = rules with
            {
                EquipmentInventories =
                [
                    new("ETH", EquipmentCategory.Tanks, scenario.Start, 80, EvidenceStatus.Estimated, source, Level: 60),
                    new("ERI", EquipmentCategory.Tanks, scenario.Start, 20, EvidenceStatus.Estimated, source),
                    new("ERI", EquipmentCategory.Tanks, dated, 20, EvidenceStatus.Estimated, source, Level: 100)
                ]
            }
        };
        var autonomous = AutonomousWorld.Open(withEntries);
        Assert.DoesNotContain(autonomous.Security!.EquipmentInventories!.Value, item => item.EffectiveOn == dated);
        var engine = new WorldEngine(withEntries with { ReferenceExperiment = true });
        var first = engine.Advance(engine.Create(), false);
        var before = Assert.Single(first.Security!.BattleUpdates, item => item.BattleId == dispute.Id + "-ET-TI");
        var openingTanks = Assert.Single(before.Calculation!.Equipment!, row => row.Type == EquipmentType.MainBattleTanks);
        Assert.Contains(before.Calculation.Equipment!, row => row.Category == EquipmentCategory.Artillery);
        Assert.DoesNotContain(before.Calculation.Equipment!, row =>
            row.Type == EquipmentType.TrainerAircraft || EquipmentRoster.UsesFleetRegister(row.Category));
        var updated = engine.Advance(first, false);
        var after = Assert.Single(updated.Security!.BattleUpdates, item => item.BattleId == before.BattleId);
        var match = Assert.Single(after.Calculation!.Equipment!, row => row.Type == EquipmentType.MainBattleTanks);
        Assert.Equal(EquipmentCategory.Tanks, match.Category);
        // National comparisons still use the dated inventory. The field consumes
        // only whole pieces assigned to the specific battle and actually delivered.
        EquipmentComparison National(BattleDay day, SecurityState security)
        {
            var members = day.Participation!.Value;
            return Assert.Single(EquipmentContest.Compare(
                members.Where(p => p.Side == ConflictSide.A).ToArray(),
                members.Where(p => p.Side == ConflictSide.B).ToArray(), withEntries.Security!,
                security.Defense.ToDictionary(f => f.CountryId), false, day.Date)!, row => row.Type == EquipmentType.MainBattleTanks);
        }
        var initial = National(before, first.Security!);
        var revised = National(after, updated.Security!);
        // Both dated totals inherit the all-main-tank mix from the national register.
        Assert.Equal(0, rules.EquipmentEstimates!["ERI"].Ground!.Light);
        Assert.Equal(20, initial.UnitsB!.Value / Share(before, "ERI"), 10);
        Assert.Equal(20, revised.UnitsB!.Value / Share(after, "ERI"), 10);
        Assert.True(revised.SideB / revised.UnitsB > initial.SideB / initial.UnitsB);
        foreach (var (day, comparison) in new[] { (before, openingTanks), (after, match) })
        {
            var ready = day.Line!.Right.Report!.Lots.Where(l => l.Type == EquipmentType.MainBattleTanks).Sum(l => l.Ready);
            Assert.Equal(ready, comparison.UnitsB!.Value);
            Assert.True(ready <= Math.Floor(20 * Share(day, "ERI")));
        }
    }

    [Fact]
    public void FictionalEquipmentChangesTheConfirmedContestScore()
    {
        var fixture = Fixture();
        var input = fixture.Security!;
        var dispute = input.Disputes[0] with
        {
            WarSince = fixture.Start,
            OngoingAtOpening = true,
            Fronts = [input.Disputes[0].Fronts[0]]
        };
        var first = input.Defense[0] with { OpeningReadiness = 73 };
        var baseRules = input with { Defense = [first, input.Defense[1]], Disputes = [dispute] };
        var basic = new WorldEngine(fixture with { Security = baseRules });
        var before = Assert.Single(basic.Advance(basic.Create(), false).Security!.BattleUpdates);

        var upgradedRules = baseRules with
        {
            Defense =
            [
                first with { Equipment = [new(EquipmentCategory.Tanks, 80, 40)] },
                input.Defense[1] with { Equipment = [new(EquipmentCategory.Tanks, 0, 40)] }
            ]
        };
        var upgraded = new WorldEngine(fixture with { Security = upgradedRules });
        var after = Assert.Single(upgraded.Advance(upgraded.Create(), false).Security!.BattleUpdates);
        var calculation = Assert.IsType<BattleCalculation>(after.Calculation);
        var tanks = Assert.Single(calculation.Equipment!, row => row.Type == EquipmentType.MainBattleTanks);
        Assert.Equal(EquipmentCategory.Tanks, tanks.Category);
        var shareA = Share(after, first.CountryId);
        var shareB = Share(after, input.Defense[1].CountryId);
        Assert.Equal(36 * shareA, tanks.UnitsA!.Value, 10);
        Assert.Equal(36 * shareB, tanks.UnitsB!.Value, 10);
        Assert.Equal(shareA * (12 * 0.715 + 15 * 0.85 + 9 * 0.9625), tanks.SideA, 10);
        Assert.Equal(shareB * (33 * 0.25 + 3 * 0.3625), tanks.SideB, 10);
        var rows = calculation.Equipment!;
        Assert.Equal(rows.Sum(row => row.Adjustment * (row.UnitsA!.Value + row.UnitsB!.Value)) /
            (40 * (shareA + shareB)), calculation.EquipmentAdjustment, 10);
        Assert.True(after.Score > before.Score);
    }

    [Fact]
    public void FictionalNavalMatchupsRequireTheFrontAndBothOpposingCategories()
    {
        var scenario = StrategicFixture();
        var security = scenario.Security!;
        var dispute = Assert.Single(security.Disputes);
        var front = Assert.Single(dispute.Fronts);

        var day = Calculate(scenario);
        var withFleet = day.Calculation!;
        var surfaceVsSubmarine = Assert.Single(withFleet.Equipment!, row =>
            row is { Category: EquipmentCategory.SurfaceShips, OpposingCategory: EquipmentCategory.Submarines });
        Assert.Equal(4 * Share(day, "ARV"), surfaceVsSubmarine.SideA, 10);
        Assert.Equal(2 * Share(day, "LYD"), surfaceVsSubmarine.SideB, 10);
        Assert.Contains(withFleet.Equipment!, row => row.Type == EquipmentType.SurfaceCombatants);
        Assert.DoesNotContain(withFleet.Equipment!, row =>
            row is { Category: EquipmentCategory.Submarines, OpposingCategory: EquipmentCategory.SurfaceShips });
        Assert.Contains(withFleet.Equipment!, row =>
            row is { Category: EquipmentCategory.Aircraft, OpposingCategory: EquipmentCategory.AircraftCarriers });

        var landOnly = Calculate(scenario with
        {
            Security = security with { Disputes = [dispute with { Fronts = [front with { IncludesNavalEquipment = false }] }] }
        }).Calculation!;
        Assert.DoesNotContain(landOnly.Equipment!, row => EquipmentRoster.UsesFleetRegister(row.Category) ||
            row.OpposingCategory is { } opponent && EquipmentRoster.UsesFleetRegister(opponent));
        Assert.Contains(landOnly.Equipment!, row =>
            row is { Category: EquipmentCategory.Tanks, OpposingCategory: EquipmentCategory.Aircraft });
        Assert.NotEqual(landOnly.EquipmentAdjustment, withFleet.EquipmentAdjustment);

        static BattleDay Calculate(Scenario input)
        {
            var engine = new WorldEngine(input);
            var active = engine.Advance(engine.Create(), false);
            return Assert.Single(active.Security!.BattleUpdates);
        }
    }

    private static double Share(BattleDay day, string countryId) =>
        Assert.Single(day.Participation!.Value, item => item.CountryId == countryId).AllocatedShare;

    [Fact]
    public void FictionalRecoveryAccountsReconcileServiceLossesPopulationFundingAndFood()
    {
        var scenario = StrategicFixture();
        var engine = new WorldEngine(scenario);
        var january = Advance(engine, new DateOnly(2000, 2, 1));
        var february = Advance(engine, new DateOnly(2000, 3, 1));
        var opening = engine.Create().Security!.Defense.Single(item => item.CountryId == "LYD");
        var losses = Assert.Single(january.Security!.ServiceLosses ?? []);
        var force = january.Security.Defense.Single(item => item.CountryId == losses.CountryId);
        Assert.True(losses.PersonnelUnavailable > 0);
        Assert.Equal(opening.ActivePersonnel - losses.PersonnelUnavailable, force.ActivePersonnel);
        Assert.Equal(force.ActivePersonnel, force.Composition!.Presence.Sum(item => item.Personnel) + force.Composition.UnassignedPersonnel);
        var vital = january.Security.VitalBalances!.Value.Single(item => item.RegionId == "LYD-01");
        Assert.True(vital.LastMonthBirths > vital.LastMonthDeaths);
        Assert.True(losses.Deaths > 0);
        Assert.Equal(losses.Injuries, losses.Recovering);
        Assert.Equal(losses.PersonnelUnavailable, losses.Deaths + losses.Injuries);
        var civilians = Assert.Single(january.Security.CivilianCasualties ?? []);
        var evacuees = Assert.Single(january.Security.Displacement ?? []);
        Assert.True(civilians.Deaths > 0 && evacuees.Away > 0);
        Assert.Equal(vital.TotalBirths - vital.TotalOrdinaryDeaths - losses.Deaths - civilians.Deaths - evacuees.Away,
            DisplacementLedger.PresenceChanges(january.Security)["LYD-01"]);
        Assert.Equal(evacuees.Away, DisplacementLedger.PresenceChanges(january.Security)[evacuees.HostRegionId]);
        var staple = Assert.Single(january.FoodMarket!.Flows);
        Assert.InRange(staple.Capacity, 30, 40);
        Assert.True(january.Regions.Single(item => item.Id == "LYD-01").Accounts!.Food!.AidReceived > 0);

        Assert.Equal(0, Assert.Single(february.Security!.ReconstructionGrants ?? []).SpentMillionsUsd);
        var recovered = Assert.Single(february.Security.ServiceLosses ?? []);
        Assert.True(recovered.ReturnedToService > 0);
        Assert.True(recovered.ReturnedToCivilianLife > 0);
        Assert.Equal(recovered.Injuries, recovered.Recovering + recovered.ReturnedToService + recovered.ReturnedToCivilianLife);
        var closedForce = february.Security.Defense.Single(item => item.CountryId == "LYD");
        Assert.Equal(opening.ActivePersonnel - recovered.PersonnelUnavailable + recovered.ReturnedToService, closedForce.ActivePersonnel);
        var march = Advance(engine, new DateOnly(2000, 4, 1));
        var benefits = march.Security!.Defense.Single(item => item.CountryId == "LYD").LastVeteranBenefits;
        Assert.True(benefits > 0);
        Assert.Equal(benefits, march.Regions.Where(region => region.Id.StartsWith("LYD-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.VeteranBenefits), 8);
        // The global disruption delays the first net repair by one month.
        Assert.Equal(0, Assert.Single(march.Security!.ReconstructionGrants ?? []).SpentMillionsUsd);
        Assert.Equal(0, march.Regions.Single(item => item.Id == "LYD-01").Accounts!.CapitalRecovery!.SettledSpending);
        var april = Advance(engine, new DateOnly(2000, 5, 1));
        var grant = Assert.Single(april.Security!.ReconstructionGrants ?? []);
        Assert.InRange(grant.SpentMillionsUsd, 0.0001, 15);
        var repair = april.Regions.Single(item => item.Id == "LYD-01").Accounts!.CapitalRecovery!;
        Assert.InRange(repair.ExternalGrantSpending, 0.0001, repair.SettledSpending);
        var arv = february.Security.Defense.Single(item => item.CountryId == "ARV").Composition!;
        Assert.Equal(790, arv.Services.Single(item => item.Plan.Branch == MilitaryBranch.Joint).Plan.Personnel);

        var resumed = JsonSerializer.Deserialize<WorldState>(
            JsonSerializer.Serialize(january, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        while (resumed.Date < march.Date) resumed = engine.Advance(resumed, false);
        Assert.Equal(march.Security.ServiceLosses!.Value.ToArray(), resumed.Security!.ServiceLosses!.Value.ToArray());
        Assert.Equal(benefits, resumed.Security.Defense.Single(item => item.CountryId == "LYD").LastVeteranBenefits);
    }

    [Fact]
    public void DefenseInvestmentIsFundedBeforeItAddsCapacity()
    {
        var scenario = StrategicFixture();
        var security = scenario.Security!;
        var opening = security.Defense.Single(item => item.CountryId == "ARV");
        var peace = scenario with
        {
            Security = security with
            {
                Defense = [opening],
                Disputes = [],
                ServiceLosses = [],
                VitalRates = [],
                ReconstructionGrants = [],
                StrategicIncidents = [],
                AutomaticAirRaids = false
            }
        };
        var march = new DateOnly(2000, 3, 1);
        var may = new DateOnly(2000, 5, 1);
        var engine = new WorldEngine(peace);
        var funded = Assert.Single(Advance(engine, march).Security!.Defense);
        Assert.Equal("General Iona Reed", funded.Governance!.Commander);
        var queued = funded.Capacity!;
        Assert.Equal(0, queued.InvestmentCommissioned);
        Assert.InRange(queued.EquipmentIndex, 0, 1);
        Assert.Equal(2, queued.PendingInvestments.Length);
        var commissioned = Assert.Single(Advance(engine, may).Security!.Defense).Capacity!;
        Assert.Equal(queued.PendingInvestments[0].Millions, commissioned.InvestmentCommissioned);
        Assert.True(commissioned.EquipmentIndex > queued.EquipmentIndex * Math.Pow(0.95, 2));
        Assert.True(commissioned.TrainingCoverage > 0);
        Assert.True(commissioned.MaintenanceCoverage > 0);
    }

    [Fact]
    public void CivilAuthorityCanSuspendMandatesAndRejectAnAppointmentDuringAConstitutionalCrisis()
    {
        var scenario = Fixture();
        var security = scenario.Security!;
        var start = scenario.Start;
        var pending = new CommanderAppointment("appointment", start.AddDays(1), start.AddDays(3), "New commander");
        var governance = new MilitaryGovernancePolicy(DefenseApprover.Executive, "Opening commander", [pending],
            AllowTemporaryAdministration: true, TransitionDays: 2);
        var engine = new WorldEngine(scenario with
        {
            Security = security with
            {
                Defense = security.Defense.SetItem(0, security.Defense[0] with { Governance = governance }),
                Disputes = [security.Disputes[0] with { OngoingAtOpening = true }]
            }
        });
        var approved = Advance(engine, start.AddDays(1));
        Assert.Equal(pending, approved.Security!.Defense[0].Governance!.PendingAppointment);

        var crisis = engine.Advance(WithControl(approved, 20, 35), false);
        Assert.Equal(MilitaryAuthority.MilitaryAdministration, crisis.Security!.Defense[0].Governance!.Authority);
        Assert.All(Dispute(crisis).Battles, battle => Assert.True(battle.Suspended));
        var blocked = engine.Advance(crisis, false);
        Assert.Equal("Opening commander", blocked.Security!.Defense[0].Governance!.Commander);
        Assert.Null(blocked.Security.Defense[0].Governance!.PendingAppointment);
        Assert.Contains(blocked.Events, item => item.Type == "military_appointment_blocked");

        var transition = engine.Advance(WithControl(blocked, 85, 75), false);
        Assert.Equal(MilitaryAuthority.Transition, transition.Security!.Defense[0].Governance!.Authority);
        var completed = engine.Advance(engine.Advance(transition, false), false);
        Assert.Equal(MilitaryAuthority.Civilian, completed.Security!.Defense[0].Governance!.Authority);
        Assert.True(completed.Security.Defense[0].Governance!.CanAuthorize);

        static WorldState WithControl(WorldState state, double civilianControl, double support)
        {
            var country = state.Countries[0];
            var institutions = country.Institutions!;
            var practice = institutions.Practice with { Axes = institutions.Practice.Axes with { CivilianControl = civilianControl } };
            return state with
            {
                Countries = state.Countries.SetItem(0, country with
                {
                    GovernmentSupport = support,
                    Institutions = institutions with { Practice = practice }
                })
            };
        }
    }

    [Fact]
    public void LegislativeMandatesRequireAnEffectiveMajorityAndExcludeCaretakers()
    {
        var fixture = Fixture();
        var start = fixture.Start;
        var appointment = new CommanderAppointment("legislative-appointment", start.AddDays(2), start.AddDays(3), "Appointee");
        var policy = new MilitaryGovernancePolicy(DefenseApprover.Legislature, "Opening commander", [appointment]);
        var security = fixture.Security!;
        var seats = new Dictionary<string, int> { ["cabinet"] = 4, ["partner"] = 2, ["opposition"] = 4 };
        var assembly = new AssemblyDefinition(
            seats.Keys.ToDictionary(id => id, id => new AssemblyParty(id), StringComparer.Ordinal),
            new(start, 10, seats, ["cabinet"], Confidence: new(["partner"], "Fictional confidence agreement", start.AddDays(2))),
            new Dictionary<int, AssemblyBaseline>());
        var engine = new WorldEngine(fixture with
        {
            Countries = fixture.Countries.SetItem(0, fixture.Countries[0] with { Assembly = assembly }),
            Security = security with { Defense = security.Defense.SetItem(0, security.Defense[0] with { Governance = policy }) }
        });
        var state = engine.Advance(engine.Create(), false);
        Assert.False(state.Security!.Defense[0].Governance!.CanAuthorize);
        state = engine.Advance(state, false);
        Assert.Equal(appointment, state.Security!.Defense[0].Governance!.PendingAppointment);
        state = engine.Advance(state with
        {
            Countries = state.Countries.SetItem(0,
                state.Countries[0] with { Assembly = state.Countries[0].Assembly! with { Caretaker = true } })
        }, false);
        Assert.Equal(MilitaryAuthority.Caretaker, state.Security!.Defense[0].Governance!.Authority);
        Assert.True(state.Security.Defense[0].Governance!.CanContinue);
        Assert.False(state.Security.Defense[0].Governance!.CanAuthorize);
        Assert.Equal("Opening commander", state.Security.Defense[0].Governance!.Commander);
    }

    [Fact]
    public void ConflictTransportSharesCapacityAndSettlesDeferredEnergyAfterTheBlockade()
    {
        var fixture = StrategicFixture();
        var security = fixture.Security!;
        var blockade = security.TransportRestrictions!.Value.Single(item => item.IssuerCountryId is not null);
        var overlapping = blockade with { Id = "overlapping-blockade", LostShare = blockade.LostShare / 2 };
        var engine = new WorldEngine(fixture with
        {
            Security = security with { TransportRestrictions = security.TransportRestrictions.Value.Add(overlapping) }
        });
        var during = Advance(engine, new DateOnly(2000, 1, 5));
        Assert.All(during.Security!.Transport!.Actions, action => Assert.True(action.Active));
        var exposure = during.Security.Transport.Exposure.Single(item => item.TerminalId == blockade.TerminalId);
        Assert.Equal(exposure.RestrictedDays * blockade.LostShare, exposure.LostCapacityDays, 8);

        var january = JsonSerializer.Deserialize<WorldState>(
            JsonSerializer.Serialize(during, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        while (january.Date < new DateOnly(2000, 2, 1)) january = engine.Advance(january, false);
        var energy = january.CivilTransport!.Movements.Where(item => item.Traffic == "energy").ToArray();
        Assert.All(energy, item =>
        {
            Assert.True(item.DeferredEnergy > 0);
            Assert.True(item.Delivered < item.WithoutRestriction);
            Assert.Equal(item.WithoutRestriction!.Value - item.Delivered, item.DeferredEnergy, 8);
            Assert.True(item.ForegoneReceiptsMillionsUsd > 0);
        });
        Assert.Equal(energy.Sum(item => item.Delivered), january.EnergyFlows.Sum(), 8);
        var airport = january.CivilTransport.Movements.Single(item => item.Traffic == "passengers");
        Assert.True(airport.EquivalentDelayDays > 0);
        Assert.Equal(airport.Delivered, (double)january.Tourism!.Flows.Sum(item => item.OvernightTrips + item.DayTrips), 8);
        Assert.All(january.Security!.Transport!.Actions, action => Assert.False(action.Active));

        var february = january;
        while (february.Date < new DateOnly(2000, 3, 1)) february = engine.Advance(february, false);
        var terminal = february.CivilTransport!.Terminals.Single(item => item.TerminalId == blockade.TerminalId);
        var recovered = february.CivilTransport.Movements.Sum(item => item.RecoveredEnergy);
        Assert.InRange(recovered, 0.0001, energy.Sum(item => item.DeferredEnergy));
        Assert.Equal(february.EnergyFlows.Sum(), terminal.Handled.Energy, 8);
        Assert.InRange(terminal.Handled.Energy, 76, terminal.Available.Energy);
        Assert.Equal(energy.Sum(item => item.DeferredEnergy) - recovered,
            february.CivilTransport.Movements.Sum(item => item.DeferredEnergy), 8);
    }

    [Fact]
    public void InsufficientDeploymentSupplyTriggersWithdrawalAndSettlesOnlyWithinOperations()
    {
        var fixture = StrategicFixture();
        var security = fixture.Security!;
        var arv = security.Defense[0];
        var limited = arv.Logistics! with { DailyTransportCapacity = 10, ShortfallDays = 2 };
        var engine = new WorldEngine(fixture with
        {
            Security = security with { Defense = security.Defense.SetItem(0, arv with { Logistics = limited }) }
        });
        var state = engine.Create();
        while (!state.Events.Any(item => item.Type == "deployment_supply_withdrawal") && state.Date < fixture.Start.AddDays(10))
            state = engine.Advance(state, false);
        Assert.Contains(state.Events, item => item.Type == "deployment_supply_withdrawal" && item.CountryId == "ARV");
        var withdrawn = state.Security!.Defense[0].DeploymentSupply!.Regions.Single(item => item.WithdrawUntil > state.Date);
        Assert.Equal(0, withdrawn.Coverage);
        state = engine.Advance(state, false);
        Assert.DoesNotContain(ArmyFormations.For(state.Security!.Defense[0].Composition!),
            item => item.Mission?.RegionId == withdrawn.RegionId && item.Home != withdrawn.RegionId);
        Assert.DoesNotContain(state.Security.BattleUpdates.SelectMany(item => item.Participation ?? []),
            item => item.CountryId == "ARV");
        while (state.Date < new DateOnly(2000, 2, 1)) state = engine.Advance(state, false);
        var force = state.Security!.Defense[0];
        var spending = force.DeploymentSupply!.LastMonthSpending;
        var operations = force.Composition!.Services.Sum(item => item.Operations!.Value);
        Assert.InRange(spending, 0.0000001, operations);
        var movement = Assert.IsType<MovementAccount>(force.Travel);
        Assert.InRange(movement.LastMonth.Total, .0000001, operations - spending);
        var policyCost = state.Security.NuclearAffairs!.Countries[force.CountryId].PolicySpending;
        Assert.InRange(policyCost, 0, operations - spending - movement.LastMonth.Total);
        Assert.Equal(operations - spending - movement.LastMonth.Total - policyCost, force.Capacity!.TrainingSpending + force.Capacity.MaintenanceSpending, 8);
    }

    [Fact]
    public void HistoricalRegionalCeasefirePausesOnlyTheChosenFront()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var dispute = opening.Security!.Disputes.Single(item => item.Id == "second-congo-war");
        var offer = Guid.NewGuid();
        var proposal = engine.NegotiateCeasefire(opening, new(offer, "ceasefire-propose", null, Ceasefire:
            new("COD", dispute.Id, opening.Revision, Days: 14, RegionId: "CD-NK")));
        Assert.Throws<InvalidOperationException>(() => engine.NegotiateCeasefire(proposal,
            new(Guid.NewGuid(), "ceasefire-propose", null, Ceasefire: new("UGA", dispute.Id, proposal.Revision, Days: 7))));
        Assert.True(CeasefireAccords.CanPropose(proposal.Security!.CeasefireOffers!.Value, dispute, opening.Date, "CD-EQ"));
        Assert.Throws<InvalidOperationException>(() => engine.NegotiateCeasefire(proposal, new(Guid.NewGuid(),
            "ceasefire-accept", null, Ceasefire: new("RWA", dispute.Id, proposal.Revision, OfferId: offer))));
        var accepted = engine.NegotiateCeasefire(proposal, new(Guid.NewGuid(), "ceasefire-accept", null, Ceasefire:
            new("UGA", dispute.Id, proposal.Revision, OfferId: offer)));
        var effective = engine.Advance(accepted, false);
        var fronts = effective.Security!.Disputes.Single(item => item.Id == dispute.Id).Battles;
        Assert.Equal(effective.Date.AddDays(14), fronts.Single(item => item.RegionId == "CD-NK").CeasefireUntil);
        Assert.Null(fronts.Single(item => item.RegionId == "CD-EQ").CeasefireUntil);
        var other = Assert.Single(effective.Security.BattleUpdates, item => item.RegionId == "CD-EQ");
        Assert.Equal("Suspended", other.Status);
        Assert.Null(other.Calculation);
        Assert.Equal("One side lacks available participation", other.Decision);
        Assert.Contains(effective.Events, item => item.Type == "ceasefire_effective" && item.RegionId == "CD-NK");
    }

    [Fact]
    public void NegotiatedCeasefireSurvivesRestartAndSuspendsContestsForTheAgreedTerm()
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-ceasefire-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var opening = runner.Current.World;
            var dispute = Dispute(opening);
            var initial = Assert.Single(dispute.Battles);
            var proposal = new WorldCommand(Guid.NewGuid(), "ceasefire-propose", null, Ceasefire:
                new("ARV", dispute.Id, opening.Revision, Days: 7));
            var proposed = runner.Execute(proposal);
            Assert.Equal(proposed, runner.Execute(proposal));
            var restored = new WorldRunner(scenario, store, TimeProvider.System);
            var offer = Assert.Single(restored.Current.World.Security!.CeasefireOffers ?? []);
            Assert.True(offer.CanRespond(opening.Date));

            var accept = new WorldCommand(Guid.NewGuid(), "ceasefire-accept", null, Ceasefire:
                new("LYD", dispute.Id, proposed.Revision, OfferId: proposal.Id));
            Assert.Throws<InvalidOperationException>(() => restored.Execute(accept with
            {
                Ceasefire = accept.Ceasefire! with { CountryId = "ARV" }
            }));
            Assert.Throws<InvalidOperationException>(() => restored.Execute(accept with
            {
                Ceasefire = accept.Ceasefire! with { ExpectedRevision = opening.Revision }
            }));
            Assert.Throws<InvalidOperationException>(() => restored.Execute(proposal with
            {
                Id = Guid.NewGuid(),
                Ceasefire = proposal.Ceasefire! with { ExpectedRevision = proposed.Revision }
            }));
            var accepted = restored.Execute(accept);
            Assert.Equal(accepted, restored.Execute(accept));
            Assert.Null(Assert.Single(Dispute(restored.Current.World).Battles).CeasefireUntil);

            var resumed = new WorldRunner(scenario, store, TimeProvider.System);
            var start = opening.Date.AddDays(1);
            var end = start.AddDays(7);
            while (resumed.Current.World.Date < end.AddDays(-1))
                resumed.Execute(new(Guid.NewGuid(), "step", null));

            var inEffect = resumed.Current.World;
            var implemented = Assert.Single(inEffect.Security!.CeasefireOffers ?? []);
            Assert.Equal(start, implemented.ImplementedOn);
            Assert.Equal(end, implemented.EndsOn);
            Assert.Equal("In effect", implemented.StatusOn(inEffect.Date));
            Assert.Empty(inEffect.Security.StrategicHistory ?? []);
            var battle = Assert.Single(Dispute(inEffect).Battles);
            Assert.Equal(end, battle.CeasefireUntil);
            Assert.Equal(initial.ActiveDays, battle.ActiveDays);
            Assert.Equal(initial.Score, battle.Score);
            var quietDays = resumed.BattleHistory(resumed.Current.BranchId, battle.Id, inEffect.Date, 7);
            Assert.Equal(7, quietDays.Count);
            Assert.All(quietDays, day =>
            {
                Assert.Equal("Ceasefire", day.Status);
                Assert.Null(day.Calculation);
            });
            Assert.Null(resumed.Checkpoint(opening.Date)!.World.Security!.CeasefireOffers);
            resumed.Execute(new(Guid.NewGuid(), "step", null));
            Assert.Equal("Ended", implemented.StatusOn(resumed.Current.World.Date));
            var events = resumed.Events(end);
            var effective = Assert.Single(events, item => item.Type == "ceasefire_effective");
            Assert.Equal(implemented.ResponseEventId, effective.CauseId);
            Assert.Contains(events, item => item.Type == "ceasefire_term_ended" && item.CauseId == effective.Id);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(TerritorialTerm.ReturnControl)]
    [InlineData(TerritorialTerm.CivilAdministration)]
    public void AcceptedTerritorialClauseSurvivesRestartAndGovernsThePeaceAgreement(TerritorialTerm term)
    {
        var scenario = StrategicFixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-territorial-offer-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            runner.Execute(new(Guid.NewGuid(), "month", null));
            var occupied = runner.Current.World;
            Assert.Single(occupied.Security!.Occupations ?? []);
            var offer = new WorldCommand(Guid.NewGuid(), "peace-propose", null, Peace:
                new("LYD", "LYD-01", occupied.Revision, term));
            var proposed = runner.Execute(offer);
            Assert.Equal(proposed, runner.Execute(offer));
            Assert.Throws<InvalidOperationException>(() => runner.Execute(offer with
            {
                Id = Guid.NewGuid(),
                Peace = offer.Peace! with { ExpectedRevision = proposed.Revision }
            }));

            var restored = new WorldRunner(scenario, store, TimeProvider.System);
            var recorded = Assert.Single(restored.Current.World.Security!.TerritorialOffers ?? []);
            Assert.True(recorded.CanRespond);
            var response = new WorldCommand(Guid.NewGuid(), "peace-accept", null, Peace:
                new("ARV", "LYD-01", proposed.Revision, OfferId: offer.Id));
            Assert.Throws<InvalidOperationException>(() => restored.Execute(response with
            {
                Peace = response.Peace! with { CountryId = "LYD" }
            }));
            Assert.Throws<InvalidOperationException>(() => restored.Execute(response with
            {
                Peace = response.Peace! with { OfferId = Guid.NewGuid() }
            }));
            var accepted = restored.Execute(response);
            Assert.Equal(accepted, restored.Execute(response));
            Assert.Single(restored.Current.World.Security!.Occupations ?? []);

            var negotiating = new WorldRunner(scenario, store, TimeProvider.System);
            negotiating.Execute(new(Guid.NewGuid(), "month", null));
            var peace = negotiating.Current.World.Security!;
            Assert.Empty(peace.Occupations ?? []);
            if (term == TerritorialTerm.CivilAdministration)
            {
                var administration = Assert.Single(peace.Administration ?? []);
                Assert.Equal("ARV", administration.Administrator);
                Assert.Equal("LYD", administration.AccountingAuthority);
                Assert.Equal("LYD", administration.Sovereign ?? administration.RecognizedTerritory);
                Assert.Equal(Dispute(negotiating.Current.World).PeaceOn, administration.EffectiveOn);
            }
            else Assert.DoesNotContain(peace.Administration ?? [], item => item.RegionId == "LYD-01");
            var settled = Assert.Single(peace.TerritorialOffers ?? []);
            Assert.True(settled.Accepted);
            Assert.Equal(peace.Disputes.Single().PeaceOn, settled.SettledOn);
            Assert.Contains(negotiating.Events(negotiating.Current.World.Date),
                item => item.Id == settled.ResponseEventId && item.CauseId == recorded.EventId);
            var result = term == TerritorialTerm.CivilAdministration ? "regional_administration_changed" : "occupation_ended";
            Assert.Contains(negotiating.Events(negotiating.Current.World.Date),
                item => item.Type == result && item.CauseId == settled.ResponseEventId);
            Assert.Null(negotiating.Checkpoint(scenario.Start)!.World.Security!.TerritorialOffers);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OccupationChangesControlThenPeaceTransfersOrRestoresTheRegion(bool cede)
    {
        var fixture = StrategicFixture();
        var security = fixture.Security!;
        var dispute = Assert.Single(security.Disputes);
        var front = Assert.Single(dispute.Fronts) with { AllowCessionInPeace = cede };
        var engine = new WorldEngine(fixture with { Security = security with { Disputes = [dispute with { Fronts = [front] }] } });
        var occupied = Advance(engine, new DateOnly(2000, 1, 25));
        var control = Assert.Single(occupied.Security!.Occupations ?? []);
        Assert.Equal("LYD-01", control.RegionId);
        Assert.Equal("ARV", control.Controller);
        Assert.Equal("LYD", control.Sovereign);
        Assert.Null(control.CessionOn);
        Assert.Empty(occupied.Security.Administration ?? []);

        var resumed = JsonSerializer.Deserialize<WorldState>(
            JsonSerializer.Serialize(occupied, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        resumed = engine.RestoreSecurity(resumed);
        while (resumed.Date < new DateOnly(2000, 4, 1)) resumed = engine.Advance(resumed, false);
        Assert.NotNull(Dispute(resumed).PeaceOn);
        Assert.Empty(resumed.Security!.Occupations ?? []);
        if (cede)
        {
            var transfer = Assert.Single(resumed.Security.Administration ?? []);
            Assert.Equal("LYD", transfer.RecognizedTerritory);
            Assert.Equal("ARV", transfer.Sovereign);
            Assert.Equal("ARV", transfer.AccountingAuthority);
            Assert.Equal(1, transfer.EffectiveOn.Day);
        }
        else Assert.Empty(resumed.Security.Administration ?? []);
    }

    [Fact]
    public void FictionalIncidentsSpendOneGameUnitAndFeedTheCivilianSettlement()
    {
        var fixture = StrategicFixture();
        var engine = new WorldEngine(fixture);
        var incidentDay = Advance(engine, new DateOnly(2000, 1, 5));
        var history = incidentDay.Security!.StrategicHistory ?? [];
        Assert.Collection(history, item =>
        {
            Assert.Equal(StrategicIncidentKind.Bombardment, item.Incident.Kind);
            Assert.Equal(new DateOnly(2000, 1, 3), item.Incident.On);
            Assert.NotNull(item.AirRaid);
        }, item => Assert.Equal(StrategicIncidentKind.NuclearUse, item.Incident.Kind));
        Assert.Equal(-25, Dispute(incidentDay).AttitudeB);
        Assert.Equal(incidentDay.Date, Dispute(incidentDay).Escalation!.Value[^1].On);
        Assert.Contains(incidentDay.Events, item => item.Type == "nuclear_diplomatic_response" && item.CauseId == history[^1].EventId);

        var quieter = new WorldEngine(fixture with { Security = fixture.Security! with { StrategicIncidents = [], AutomaticAirRaids = false } });
        var settled = Advance(engine, new DateOnly(2000, 2, 1));
        var without = Advance(quieter, settled.Date);
        var savedStrike = Assert.Single(settled.Security!.StrategicHistory!.Value, item => item.Incident.Kind == StrategicIncidentKind.NuclearUse);
        Assert.Equal(history[1].EventId, savedStrike.EventId);
        Assert.Equal(history[1].MissileFlight!.Reached, savedStrike.MissileFlight!.Reached);
        Assert.Equal(history[1].MissileFlight!.Engagements!.Value.AsEnumerable(), savedStrike.MissileFlight!.Engagements!.Value.AsEnumerable());
        var impact = Assert.Single(settled.Security.CivilianImpacts ?? []);
        var baseline = Assert.Single(without.Security!.CivilianImpacts ?? []);
        Assert.True(impact.LastExposure > baseline.LastExposure);
        Assert.Contains(settled.Events, item => item.Type == "conflict_civilian_impacts" && item.CauseId == history[^1].EventId);
    }

    [Fact]
    public void AirDefenseReducesRaidEffectsAndCeasefirePreventsNewRaids()
    {
        var fixture = StrategicFixture();
        var rules = fixture.Security! with { StrategicIncidents = [] };
        var date = fixture.Start.AddDays(2);
        var engine = new WorldEngine(fixture with { Security = rules });
        var stopped = Advance(engine, date);
        var raid = Assert.IsType<AirRaidOutcome>(Assert.Single(stopped.Security!.StrategicHistory ?? []).AirRaid);
        var engagement = Assert.Single(raid.Engagements!.Value);
        Assert.Equal(InterceptionSource.AirDefense, engagement.Source);
        Assert.Equal(Math.Clamp((40 + (engagement.DefenseTechPower - engagement.TargetTechPower) * 0.8) / 100, 0.05, 0.95),
            engagement.Chance, 12);
        Assert.Equal(0, raid.Reached);
        Assert.Equal(raid.Committed, raid.Intercepted);
        var unprotected = Advance(new WorldEngine(fixture with { Security = rules with { AirDefenses = [] } }), date);
        var clear = Assert.IsType<AirRaidOutcome>(Assert.Single(unprotected.Security!.StrategicHistory ?? []).AirRaid);
        Assert.Empty(clear.Engagements!.Value);
        Assert.Equal(clear.Committed, clear.Reached);

        var reloaded = JsonSerializer.Deserialize<WorldState>(
            JsonSerializer.Serialize(stopped, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        var attacker = reloaded.Security!.Defense.Single(force => force.CountryId == "ARV");
        Assert.Equal(raid.Intercepted, attacker.AircraftLosses!.Value.Sum(item => item.Count));
        var openingInventory = EquipmentRoster.DetailedAt(rules, "ARV", date);
        var actualInventory = EquipmentRoster.DetailedAt(rules, "ARV", date, attacker);
        Assert.Equal(openingInventory.Single(item => item.Category == EquipmentCategory.Aircraft).Count - raid.Intercepted,
            actualInventory.Single(item => item.Category == EquipmentCategory.Aircraft).Count);
        Assert.Equal(raid.Intercepted, Assert.Single(reloaded.Security.StrategicHistory!.Value).AirRaid!.Intercepted);

        var baseline = Advance(new WorldEngine(fixture with { Security = rules with { AutomaticAirRaids = false } }), date);
        Assert.Equal(Assert.Single(baseline.Security!.CivilianImpacts ?? []).WeightedDays,
            Assert.Single(stopped.Security.CivilianImpacts ?? []).WeightedDays);

        var day = engine.Create();
        var dispute = Dispute(day);
        var offer = Guid.NewGuid();
        day = engine.NegotiateCeasefire(day, new(offer, "ceasefire-propose", null, Ceasefire:
            new("ARV", dispute.Id, day.Revision, Days: 14)));
        day = engine.NegotiateCeasefire(day, new(Guid.NewGuid(), "ceasefire-accept", null, Ceasefire:
            new("LYD", dispute.Id, day.Revision, OfferId: offer)));
        while (day.Date <= date) day = engine.Advance(day, false);
        Assert.Empty(day.Security!.StrategicHistory ?? []);
    }

    [Fact]
    public void OnlyFightersStationedInTheRegionCanInterceptABomberWithoutGroundDefense()
    {
        var fixture = StrategicFixture();
        var rules = fixture.Security! with { StrategicIncidents = [], AirDefenses = [] };
        var engine = new WorldEngine(fixture with { Security = rules });
        var state = Advance(engine, fixture.Start.AddDays(1));
        var battle = Assert.Single(Dispute(state).Battles);
        var security = state.Security!;
        var defender = security.Defense.Single(item => item.CountryId == "LYD");
        var composition = defender.Composition!;
        var formations = ArmyFormations.For(composition).Select(item => item.Branch == MilitaryBranch.Air
            ? item with
            {
                RegionId = battle.RegionId,
                HomeRegionId = battle.RegionId,
                Movement = null,
                Mission = new(battle.Id, battle.RegionId, Defending: true)
            } : item);
        var stationed = state with
        {
            Security = security with
            {
                Defense = security.Defense.Replace(defender, defender with
                {
                    Composition = ArmyFormations.Apply(composition, formations, state.Date)
                })
            }
        };
        var defended = engine.Advance(stationed, false);
        var raid = Assert.IsType<AirRaidOutcome>(Assert.Single(defended.Security!.StrategicHistory ?? []).AirRaid);
        Assert.NotEmpty(raid.Engagements!.Value);
        Assert.All(raid.Engagements.Value, step =>
        {
            Assert.Equal(InterceptionSource.Fighters, step.Source);
            Assert.Equal(battle.RegionId, step.RegionId);
        });
        var withoutFighters = engine.Advance(state, false);
        Assert.Empty(Assert.Single(withoutFighters.Security!.StrategicHistory ?? []).AirRaid!.Engagements!.Value);
    }

    [Fact]
    public void FrontRaidsRequireAnAvailableCrewAtAnAccessibleAirfield()
    {
        var fixture = StrategicFixture();
        var rules = fixture.Security! with { StrategicIncidents = [] };
        var world = Advance(new WorldEngine(fixture with { Security = rules }), fixture.Start.AddDays(1));
        var date = world.Date.AddDays(1);
        var state = world.Security!;
        var war = Dispute(world);
        var battle = Assert.Single(war.Battles) with { ActiveDays = 2, Line = null };
        var force = state.Defense.Single(f => f.CountryId == "ARV");
        var composition = force.Composition!;
        var roster = ArmyFormations.For(composition);
        var other = roster.Where(g => g.Branch != MilitaryBranch.Air);
        var ready = roster.First(g => g.Branch == MilitaryBranch.Air) with
        {
            RegionId = "ARV-02",
            Personnel = 100,
            Mission = new(battle.Id, battle.RegionId, false),
            Movement = null,
            RestUntil = date
        };
        var calendar = new AutomaticAirOperations(fixture, rules);
        SecurityState Fly(params ArmyFormation[] units)
        {
            var deployed = force with { Composition = ArmyFormations.Apply(composition, other.Concat(units), date) };
            var input = state with
            {
                Disputes = [war with { Battles = [battle] }],
                Defense = state.Defense.Replace(force, deployed),
                StrategicHistory = []
            };
            return calendar.Advance(input, date, ImmutableArray.CreateBuilder<WorldEvent>());
        }

        Assert.Single(Fly(ready).StrategicHistory ?? []);
        Assert.Empty(Fly(ready with { RestUntil = date.AddDays(1) }).StrategicHistory ?? []);
        Assert.Empty(Fly(ready with { DispersedUntil = date }).StrategicHistory ?? []);
        Assert.Empty(Fly(ready with { SuppressedUntil = date }).StrategicHistory ?? []);
        var stranded = ready with { Id = "stranded", RegionId = "ARV-01" };
        Assert.Empty(Fly(stranded).StrategicHistory ?? []);
        var recovered = Fly(stranded with { Personnel = 10 }, ready with { Personnel = 90 });
        Assert.Single(recovered.StrategicHistory ?? []);
        Assert.All(recovered.Defense.Single(f => f.CountryId == "ARV").AircraftLosses ?? [],
            loss => Assert.Equal("ARV-02", loss.RegionId));
    }

    [Fact]
    public void AnIntercontinentalMissileCanBeStoppedWhileCrossingADefendedRegion()
    {
        var fixture = StrategicFixture();
        var rules = fixture.Security!;
        var incident = Assert.Single(rules.StrategicIncidents!.Value);
        var flight = incident.Flight! with { TechPower = 20 };
        var scenario = fixture with
        {
            Security = rules with
            {
                StrategicIncidents = [incident with { Flight = flight }],
                AutomaticAirRaids = false,
                AirDefenses = [new("LYD", "LYD-01", 4, 100), new("LYD", "LYD-02", 0, 0, 1, 100)]
            }
        };
        var blocked = Advance(new WorldEngine(scenario), incident.On);
        var record = Assert.Single(blocked.Security!.StrategicHistory!.Value);
        Assert.Equal(0, record.MissileFlight!.Reached);
        var interception = Assert.Single(record.MissileFlight.Engagements!.Value);
        Assert.Equal(InterceptionSource.MissileDefense, interception.Source);
        Assert.Equal("LYD-02", interception.RegionId);
        Assert.Equal(0.95, interception.Chance, 12);
        Assert.Contains(blocked.Events, item => item.Type == "intercontinental_missile_intercepted" && item.RegionId == "LYD-02");
        Assert.DoesNotContain(blocked.Events, item => item.Type == "fictional_nuclear_use");

        var aircraftOnly = Advance(new WorldEngine(scenario with
        {
            Security = scenario.Security! with { AirDefenses = [new("LYD", "LYD-01", 4, 100)] }
        }), incident.On);
        var arrived = Assert.Single(aircraftOnly.Security!.StrategicHistory!.Value);
        Assert.Equal(1, arrived.MissileFlight!.Reached);
        Assert.Empty(arrived.MissileFlight.Engagements!.Value);
        Assert.True(Assert.Single(aircraftOnly.Security.CivilianImpacts!.Value).WeightedDays >
            Assert.Single(blocked.Security.CivilianImpacts!.Value).WeightedDays);
    }

    [Fact]
    public void PublishedPersonnelTotalsReconcileWithEveryRegionalDeploymentAndService()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var defense = opening.Security!.Defense;
        Assert.True(defense.Length >= 165);
        Assert.Equal(59_600, defense.Single(item => item.CountryId == "CZE").ActivePersonnel);
        var slovakia = defense.Single(item => item.CountryId == "SVK");
        Assert.Equal(47_480, slovakia.ActivePersonnel);
        Assert.Equal(1254.012, slovakia.ApprovedMonthlyBudget!.Value, 5);
        var taiwan = defense.Single(item => item.CountryId == "TWN");
        Assert.Equal(370_000, taiwan.ActivePersonnel);
        Assert.Contains("Correlates of War", taiwan.Composition!.Source);
        foreach (var country in defense.Where(item => item.ActivePersonnel > 0))
        {
            var composition = country.Composition!;
            Assert.Equal(country.ActivePersonnel, composition.Presence.Sum(row => row.Personnel));
            Assert.Equal(0, composition.UnassignedPersonnel);
            Assert.All(composition.Services, account => Assert.Equal(account.Plan.Personnel ?? 0,
                composition.Presence.Where(row => row.Branch == account.Plan.Branch).Sum(row => row.Personnel)));
        }

        var old = opening with
        {
            Security = opening.Security with
            {
                Defense = [.. defense.Where(item => item.CountryId == "ETH").Select(item => item with { Composition = null })]
            }
        };
        var resumed = engine.RestoreSecurity(old);
        Assert.Equal(opening.Revision, resumed.Revision);
        Assert.Equal(defense.Length, resumed.Security!.Defense.Length);
        Assert.Equal(325_500, resumed.Security.Defense.Single(item => item.CountryId == "ETH").Composition!.Presence.Sum(row => row.Personnel));
        Assert.Equal(taiwan.ActivePersonnel, resumed.Security.Defense.Single(item => item.CountryId == "TWN").ActivePersonnel);
    }

    [Fact]
    public void OverlappingAccessRestrictionsExpireIndependentlyAndKeepPreviousProgress()
    {
        var fixture = Fixture();
        var start = fixture.Start;
        var first = new RegionalAccessRestriction("spring-rain", start.AddDays(2), start.AddDays(4), 0.5, "Fictional heavy rain");
        var second = new RegionalAccessRestriction("route-closure", start.AddDays(3), start.AddDays(5), 0.5, "Fictional access interruption");
        var input = fixture.Security!.Disputes[0];
        var flank = input.Fronts[1] with { Availability = 0.8, AccessRestrictions = [first, second] };
        var security = fixture.Security with { Disputes = [input with { WarSince = start, Fronts = [flank] }] };
        var engine = new WorldEngine(fixture with { Security = security });
        var state = Advance(engine, start.AddDays(3));
        var day = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.2, day.Calculation!.Availability, 8);
        Assert.Equal(2, day.Calculation.AccessRestrictions!.Count);
        Assert.True(day.Change > 0);
        state = engine.Advance(state, false);
        var partial = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.4, partial.Calculation!.Availability, 8);
        Assert.Equal(day.Score, partial.Calculation.PreviousScore, 8);
        state = engine.Advance(state, false);
        var restored = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.8, restored.Calculation!.Availability, 8);
        Assert.Empty(restored.Calculation.AccessRestrictions!);
        Assert.Equal(partial.Score, restored.Calculation.PreviousScore, 8);
    }

    [Fact]
    public void DocumentedTuvaluAdmissionAddsItsVoteAfterTheRecommendationAndEffectiveDate()
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var world = new WorldEngine(source);
        var opening = Assert.Single(world.Create().Security!.Memberships!.Value);
        Assert.Equal(MembershipStatus.Applicant, opening.Status);
        var body = source.Security!.VotingBodies!.Value.Single(item => item.Id == "UN");
        Assert.DoesNotContain(body.EligibleSeats(source.Start, [opening]), item => item.CountryId == "TUV");
        var before = Advance(world, new(2000, 9, 4));
        Assert.Equal(MembershipStatus.Recommended, before.Security!.Memberships!.Value[^1].Status);
        Assert.DoesNotContain(body.EligibleSeats(before.Date, before.Security.Memberships.Value), item => item.CountryId == "TUV");
        var after = world.Advance(before, false);
        Assert.Equal(MembershipStatus.Member, after.Security!.Memberships!.Value[^1].Status);
        Assert.Contains(body.EligibleSeats(after.Date, after.Security.Memberships.Value), item => item.CountryId == "TUV");
        var resolved = Advance(world, new(2000, 9, 13));
        var ballot = resolved.Security!.InternationalDecisions!.Value.Single(item => item.ProposalId == "recommend-dialogue-sierra-leone");
        Assert.Contains(ballot.Votes, item => item.CountryId == "TUV" && item.Choice != VoteChoice.Absent);
    }

    [Fact]
    public void DomesticOppositionParticipatesWithoutCreatingAnotherStateOrSharingItsDefenseBudget()
    {
        var fixture = Fixture();
        var definition = fixture.Security!.Disputes[0];
        var opposition = new DomesticConflictParty("regional-movement", "Regional Movement", 55, 32, "Fictional control case");
        var input = definition with
        {
            SideB = "ARV",
            WarSince = fixture.Start,
            DomesticOpposition = opposition,
            Fronts = [new("ARV-01", 0.4, 0.4)]
        };
        var engine = new WorldEngine(fixture with { Security = fixture.Security with { Disputes = [input] } });
        var opening = engine.Create();
        var observed = engine.Advance(opening, false);
        Assert.Equal(opening.Countries.Length, observed.Countries.Length);
        Assert.Equal(opening.Regions.ToArray(), observed.Regions.ToArray());
        var battle = Assert.Single(observed.Security!.BattleUpdates);
        var actor = Assert.Single(battle.Participation!.Value, item => item.Side == ConflictSide.B);
        Assert.Equal(opposition.Name, actor.ActorName);
        Assert.Equal(opposition.Readiness, actor.Readiness);
        Assert.Equal(0.4, actor.AllocatedShare, 8);
        Assert.DoesNotContain(observed.Security.Defense, item => item.CountryId == opposition.Id);
        Assert.Equal(2, observed.Security.Defense.Single(item => item.CountryId == "ARV").ActiveDaysThisMonth);
        Assert.Equal(0, observed.Security.Defense.Single(item => item.CountryId == "LYD").ActiveDaysThisMonth);
    }

    [Theory]
    [InlineData("north-coast-port", true)]
    [InlineData("north-coast-airport", false)]
    public void SharedMilitaryPortRequiresACivilPortInTheSameRegion(string terminalId, bool valid)
    {
        var fixture = Fixture();
        using var transit = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "demo-civil-transport.json"));
        var catalog = JsonSerializer.Deserialize<CivilTransportDefinition>(transit, ScenarioLoader.JsonOptions)!;
        var transport = catalog with { Connections = [.. catalog.Connections.Where(item => item.Traffic != "passengers")] };
        var military = fixture.Security!.Defense[0] with
        {
            Composition = new([new(MilitaryBranch.Navy, 10_000, null, 0.1)],
                [new("ARV-01", MilitaryBranch.Navy, 2_000, true, terminalId, "Fictional shared port")],
                "Fictional site", EvidenceStatus.Estimated),
        };
        var scenario = fixture with { CivilTransport = transport, Security = fixture.Security with { Defense = [military], Disputes = [] } };
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(scenario, ScenarioLoader.JsonOptions));
            if (!valid)
            {
                var failure = Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
                Assert.Contains("Invalid military presence", failure.Message, StringComparison.Ordinal);
                return;
            }
            var loaded = ScenarioLoader.Load(path);
            var site = Assert.Single(new WorldEngine(loaded).Create().Security!.Defense[0].Composition!.Presence);
            Assert.Equal(terminalId, site.SharedTerminalId);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BranchAppropriationChangesAfterApprovalAndRetainsLastYearsSettlement()
    {
        var fixture = Fixture();
        var active = fixture.Security!.Defense[0];
        var approved = new DateOnly(2000, 1, 15);
        var effective = new DateOnly(2000, 2, 1);
        var composition = new MilitaryComposition(
            [new(MilitaryBranch.Land, 50_000, null, 0.5), new(MilitaryBranch.Air, 20_000, null, 0.25)],
            [], "Fictional control case", EvidenceStatus.Estimated);
        var revision = new DefenseBudgetRevision("new-priorities", approved, effective, "Fictional budget revision",
            0.04, new Dictionary<MilitaryBranch, double> { [MilitaryBranch.Land] = 0.3, [MilitaryBranch.Air] = 0.5 });
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with
            {
                Defense = [active with { Composition = composition, BudgetRevisions = [revision] }],
                Disputes = []
            }
        });
        var opening = Assert.Single(engine.Create().Security!.Defense);
        var authorized = Assert.Single(Advance(engine, approved).Security!.Defense);
        Assert.Equal(opening.ApprovedMonthlyBudget, authorized.ApprovedMonthlyBudget);
        Assert.Equal(revision.Id, authorized.PendingBudget?.Id);
        var changed = Assert.Single(Advance(engine, effective).Security!.Defense);
        Assert.Null(changed.PendingBudget);
        Assert.Equal(revision.Id, changed.BudgetAuthority?.Id);
        Assert.Equal(opening.ApprovedMonthlyBudget * 0.75, changed.LastMonthlySpending);
        Assert.Equal(opening.ApprovedMonthlyBudget * 2, changed.ApprovedMonthlyBudget);
        Assert.Equal(0.5, changed.Composition!.Services.Single(item => item.Plan.Branch == MilitaryBranch.Air).Plan.BudgetShare);
        Assert.Equal(changed.ApprovedMonthlyBudget!.Value, changed.Composition.Services.Sum(item => item.Approved)!.Value, 8);
        var yearLater = Assert.Single(Advance(engine, effective.AddYears(1)).Security!.Defense);
        Assert.Equal(changed.LastMonthlySpending, yearLater.SpendingYearAgo);
        Assert.Equal(changed.Composition.Services[1].Spent, yearLater.Composition!.Services[1].SpentYearAgo);
    }

    [Fact]
    public void ANewCrisisCanRenewAnOldDisputeWithoutRewritingItsEarlierBattles()
    {
        var fixture = Fixture();
        var definition = fixture.Security!.Disputes[0];
        var trigger = new ConflictRenewal("renewed-mandate", new(2000, 5, 15), "Fictional breakdown in negotiations", 100, 0);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with { Disputes = [definition with { Renewals = [trigger] }] }
        });
        var before = Advance(engine, trigger.ReviewOn.AddDays(-1));
        var settled = Dispute(before);
        Assert.NotNull(settled.PeaceOn);
        Assert.Null(settled.EarlierWars);
        var renewed = engine.Advance(before, false);
        var current = Dispute(renewed);
        Assert.Equal(trigger.ReviewOn, current.WarSince);
        Assert.Null(current.PeaceOn);
        Assert.Equal("border-dispute-renewed-mandate", current.ActiveWarId);
        var earlier = Assert.Single(current.EarlierWars!.Value);
        Assert.Equal(settled.PeaceOn, earlier.EndedOn);
        Assert.Equal(settled.Battles, earlier.Battles);
        Assert.Equal(settled.Battles[0].Id, current.Battles[0].PreviousBattleId);
        Assert.NotEqual(settled.Battles[0].Id, current.Battles[0].Id);
        Assert.Contains(renewed.Events, item => item.Type == "war_renewed");
    }

    [Fact]
    public void ACoalitionMemberSharesAConservedCapacityAndWithdrawalKeepsTheBattleRunning()
    {
        var fixture = Fixture();
        var mandate = new CoalitionMandate("VES", ConflictSide.B, fixture.Start.AddDays(1), fixture.Start.AddDays(3),
            0.8, "Fictional authorization to participate", Morale: 60);
        var original = fixture.Security!.Disputes[0];
        var fronts = original.Fronts.Select(front => front with
        {
            Coalition = [mandate],
            ExhaustionA = 0,
            ExhaustionB = 0
        }).ToImmutableArray();
        var composition = new MilitaryComposition([new(MilitaryBranch.Land, 40_000, null, 1)],
            [new("ARV-01", MilitaryBranch.Land, 20_000)], "Fictional opening roster", EvidenceStatus.Estimated);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with
            {
                Defense = fixture.Security.Defense.Add(new("VES", 40_000, null, 0.02, 75, composition)),
                Disputes = [original with { WarSince = fixture.Start, Fronts = fronts }],
            }
        });
        var opening = engine.Create();
        Assert.All(Dispute(opening).Battles, battle => Assert.Empty(battle.Coalition!.Value));
        var joined = engine.Advance(opening, false);
        var journal = joined.Security!.BattleUpdates;
        var northern = journal[0].Participation!.Value.Single(item => item.CountryId == "VES");
        Assert.DoesNotContain(journal[1].Participation!.Value, item => item.CountryId == "VES");
        Assert.Equal(20_000, northern.DeployedPersonnel);
        Assert.Equal(0.5, northern.AllocatedShare, 8);
        Assert.Equal(2, joined.Events.Count(item => item.Type == "coalition_joined"));

        var withdrawn = Advance(engine, fixture.Start.AddDays(3));
        Assert.All(withdrawn.Security!.BattleUpdates, entry => Assert.DoesNotContain(entry.Participation!.Value, item => item.CountryId == "VES"));
        Assert.Equal(2, withdrawn.Events.Count(item => item.Type == "coalition_left"));
        Assert.All(Dispute(withdrawn).Battles, battle =>
        {
            Assert.Null(battle.ClosedOn);
            Assert.Equal(3, battle.ActiveDays);
            Assert.Equal(mandate.Until, Assert.Single(battle.Coalition!.Value).LeftOn);
        });
        Assert.All(Dispute(joined).Battles, battle => Assert.Null(Assert.Single(battle.Coalition!.Value).LeftOn));
    }

    [Fact]
    public void AGuaranteeChangesOnlyDirectionalPoliticalRiskAndExpiresOnItsOwnDate()
    {
        var scenario = Fixture();
        var start = scenario.Start;
        var security = scenario.Security! with
        {
            Guarantees =
            [new("VES", "LYD", start, start.AddDays(10), 0.9, "Fictional assurance", "Control case")]
        };
        var protectedEngine = new WorldEngine(scenario with { Security = security });
        var comparison = new WorldEngine(scenario);
        var reference = comparison.Create();
        var opening = protectedEngine.Create();
        Assert.Equal(reference.Security!.Defense, opening.Security!.Defense.ToArray());
        var assessment = Dispute(opening).Escalation!.Value[0];
        var unprotected = Dispute(reference).Escalation!.Value[0];
        Assert.Equal(45, assessment.ViewedByA.Risk - unprotected.ViewedByA.Risk, 7);
        Assert.Equal(unprotected.ViewedByB, assessment.ViewedByB);
        Assert.Null(Dispute(Advance(protectedEngine, start.AddDays(7))).WarSince);
        Assert.NotNull(Dispute(Advance(comparison, start.AddDays(7))).WarSince);
        var expired = Dispute(Advance(protectedEngine, start.AddDays(10))).Escalation!.Value[^1];
        Assert.Equal(0, expired.ViewedByA.PoliticalCost);
        Assert.Equal(start.AddDays(10), expired.On);

        var continuing = security.Guarantees!.Value[0] with { Until = new DateOnly(2000, 3, 10) };
        var longCrisis = new WorldEngine(scenario with { Security = security with { Guarantees = [continuing] } });
        var february = Advance(longCrisis, new(2000, 2, 1));
        Assert.True(february.Countries[0].CrisisInvestmentRisk > 0);
        Assert.Equal(0, february.Countries[1].CrisisInvestmentRisk);
        var april = Advance(longCrisis, new(2000, 4, 1));
        Assert.True(april.Countries[0].CrisisInvestmentRisk < Advance(longCrisis, new(2000, 3, 1)).Countries[0].CrisisInvestmentRisk);
    }

    [Fact]
    public void DirectMediationChangesWillingnessToAcceptACeasefireDuringItsMandate()
    {
        var scenario = StrategicFixture();
        var original = scenario.Security!;
        var on = scenario.Start.AddDays(7);
        var previous = Advance(new WorldEngine(scenario), on.AddDays(-1));
        var dispute = Dispute(previous);
        var battle = Assert.Single(dispute.Battles) with { ActiveDays = 7, ExhaustionA = 57, ExhaustionB = 57, RecentScores = [] };
        previous = previous with { Security = previous.Security! with { Disputes = [dispute with { Battles = [battle] }] } };
        var channel = new MediationChannel("neutral-talks", dispute.Id, "Neutral council", "Direct talks", on, on.AddDays(7), 10,
            "https://example.invalid/mediation");
        var mediated = new WorldEngine(scenario with { Security = original with { MediationChannels = [channel] } }).Advance(previous, false);
        Assert.NotNull(Dispute(mediated).Battles.Single().CeasefireUntil);
        Assert.Contains(mediated.Events, item => item.Type == "mediation_channel_opened");
        var expired = channel with { From = on.AddDays(-7), Until = on };
        var comparison = new WorldEngine(scenario with { Security = original with { MediationChannels = [expired] } }).Advance(previous, false);
        Assert.Null(Dispute(comparison).Battles.Single().CeasefireUntil);
        Assert.DoesNotContain(comparison.Events, item => item.Type == "mediation_channel_opened");
    }

    [Theory]
    [InlineData(VoteRule.CouncilSubstantive, false)]
    [InlineData(VoteRule.CouncilProcedural, true)]
    public void APermanentNegativeVoteBlocksOnlySubstantiveCouncilDecisions(VoteRule rule, bool adopted)
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var original = source.Security!.Proposals!.Value.Single(item => item.Id == "horn-border-mediation");
        var proposal = original with
        {
            Rule = rule,
            BaseSupport = 60,
            SupportAdjustments = new Dictionary<string, double> { ["RUS"] = -100 },
            RequirePartiesToAbstain = false
        };
        var engine = new WorldEngine(source with { Security = source.Security with { Proposals = [proposal] } });
        Assert.Null(Advance(engine, proposal.VoteOn.AddDays(-1)).Security!.InternationalDecisions?.SingleOrDefault());
        var state = Advance(engine, proposal.VoteOn);
        var record = Assert.Single(state.Security!.InternationalDecisions!.Value);
        Assert.Equal(15, record.Votes.Length);
        Assert.Equal(9, record.RequiredFor);
        Assert.Equal(adopted, record.Adopted);
        Assert.Equal(adopted, record.MediationOffered);
        Assert.Equal(VoteChoice.Against, record.Votes.Single(vote => vote.CountryId == "RUS").Choice);
        if (adopted) Assert.Empty(record.Vetoes);
        else Assert.Equal("RUS", Assert.Single(record.Vetoes));
        Assert.Equal(adopted, state.Security.Disputes[0].MediationOfferedOn.HasValue);
    }

    [Fact]
    public void OverlappingContestsShareOneCivilianImpactAndUseTheHigherIntensity()
    {
        var fixture = Fixture();
        var original = fixture.Security!.Disputes[0];
        var first = original with
        {
            WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.2, 0.2, OpeningIntensity: BattleIntensity.High)]
        };
        var second = original with
        {
            Id = "second-dispute",
            SideA = "VES",
            WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.2, 0.2, OpeningIntensity: BattleIntensity.Low)]
        };
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with
            {
                Disputes = [first, second],
                CivilianImpacts =
                [new("LYD-01", 0.2, 0.4, 200, "Fictional disruption model", Casualties: new(4, 130), CapitalDamageSharePerMonth: 0.05)]
            }
        });
        var oneDay = engine.Advance(engine.Create(), false);
        var impact = Assert.Single(oneDay.Security!.CivilianImpacts!.Value);
        Assert.Equal(1, impact.WeightedDays);
        Assert.Equal(2, impact.BattleIds.Length);
        var initialCasualties = Assert.Single(oneDay.Security.CivilianCasualties!.Value);
        Assert.Equal(4, initialCasualties.Deaths);
        Assert.Equal(130, initialCasualties.Injuries);
        Assert.Equal(-4, DisplacementLedger.PresenceChanges(oneDay.Security)["LYD-01"]);
        Assert.Contains(oneDay.Security.BattleUpdates, item => item.Intensity == BattleIntensity.High);
        var february = Advance(engine, new(2000, 2, 1));
        var stable = Advance(new WorldEngine(fixture), new(2000, 2, 1));
        var observed = february.Regions.Single(item => item.Id == "LYD-01").PublicServices!.Healthcare!;
        var control = stable.Regions.Single(item => item.Id == "LYD-01").PublicServices!.Healthcare!;
        Assert.True(observed.Capacity.Demand > control.Capacity.Demand);
        Assert.True(observed.Capacity.PhysicalUnits < control.Capacity.PhysicalUnits);
        var closingCasualties = Assert.Single(february.Security!.CivilianCasualties!.Value);
        Assert.Equal(closingCasualties.Injuries - closingCasualties.LastMonthTreated, closingCasualties.AwaitingCare);
        Assert.True(closingCasualties.LastMonthTreated > 0);
        var accounts = february.Regions.Single(item => item.Id == "LYD-01").Accounts!;
        Assert.True(accounts.ConflictCapitalLoss > 0);
        Assert.Equal(accounts.ConflictCapitalLoss, accounts.CapitalRecovery!.Unrestored);
        Assert.Equal(0, accounts.CapitalRecovery.Restored);
        Assert.True(accounts.ProductiveCapital < stable.Regions.Single(item => item.Id == "LYD-01").Accounts!.ProductiveCapital);
        Assert.Equal(0, accounts.StatisticalDiscrepancy, 8);
    }

    [Fact]
    public void ReconstructionUsesDeliveredInvestmentAfterCoveringDepreciation()
    {
        var engine = new WorldEngine(Fixture());
        var february = Advance(engine, new(2000, 2, 1));
        var region = february.Regions.Single(item => item.Id == "LYD-01");
        var opening = region.Accounts! with
        {
            ProductiveCapital = region.Accounts.ProductiveCapital * 0.1,
            IndustryInventory = 10 * region.Accounts.Production.Industry.RealOutput,
            ConflictCapitalLoss = 1_000
        };
        var state = february with
        {
            Date = new(2000, 2, 29),
            Regions = february.Regions.Replace(region, region with { Accounts = opening })
        };
        var march = engine.Advance(state, false).Regions.Single(item => item.Id == region.Id).Accounts!;
        var recovery = march.CapitalRecovery!;
        Assert.True(recovery.Restored > 0);
        Assert.True(recovery.Unrestored > 0);
        Assert.Equal(opening.ConflictCapitalLoss, recovery.Unrestored + recovery.Restored, 8);
        Assert.Equal(recovery.Restored, march.ProductiveCapital - opening.ProductiveCapital, 8);
        Assert.InRange(recovery.SettledSpending, double.Epsilon, march.Expenditure.FixedInvestment);
        Assert.Equal(0, march.StatisticalDiscrepancy, 8);
        Assert.Equal(recovery, System.Text.Json.JsonSerializer.Deserialize<MonthlyAccounts>(
            System.Text.Json.JsonSerializer.Serialize(march))!.CapitalRecovery);
    }

    [Fact]
    public void DisplacedResidentsAddToHostDemandAndReturnAfterTheQuietPeriod()
    {
        var fixture = Fixture();
        var initial = fixture.Security!.Disputes[0];
        var definition = initial with
        {
            WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.3, 0.3, 58, 58, OpeningIntensity: BattleIntensity.High)]
        };
        var security = fixture.Security with { Disputes = [definition] };
        var impacts = new ConflictImpactPolicy("LYD-01", 0, 0, 0, "Fictional displacement and return inputs",
            new("LYD-02", 1_000, 500, 2_000, 20));
        var engine = new WorldEngine(fixture with { Security = security with { CivilianImpacts = [impacts] } });
        var reference = new WorldEngine(fixture with { Security = security });
        var february = Advance(engine, new(2000, 2, 1));
        var displacement = Assert.Single(february.Security!.Displacement!.Value);
        Assert.Equal(2_000, displacement.Away);
        var presence = DisplacementLedger.PresenceChanges(february.Security);
        Assert.Equal(0, presence.Values.Sum());
        Assert.Equal(-2_000, presence["LYD-01"]);
        Assert.Equal(2_000, presence["LYD-02"]);
        var normal = Advance(reference, february.Date);
        Assert.True(TreatmentDemand(february, "LYD-02") > TreatmentDemand(normal, "LYD-02"));
        Assert.True(TreatmentDemand(february, "LYD-01") < TreatmentDemand(normal, "LYD-01"));
        var ceasefire = AcceptCeasefire(engine, february, "LYD-01", 30);
        var march = Advance(engine, new(2000, 3, 1), ceasefire);
        Assert.Empty(DisplacementLedger.PresenceChanges(march.Security));
        Assert.Equal(2_000, Assert.Single(march.Security!.Displacement!.Value).LastMonthReturned);

        static int TreatmentDemand(WorldState state, string region) =>
            state.Regions.Single(item => item.Id == region).PublicServices!.Healthcare!.Capacity.Demand;
    }

    [Fact]
    public void FiscalHandoverAcrossCurrenciesReconcilesLocalBooksAndTheReceivingTreasury()
    {
        var fixture = Fixture();
        var transfer = new AdministrationAgreement("cross-currency", "ARV-02", "ARV", "LYD", new(2000, 3, 1),
            "Fictional revenue and spending agreement");
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security! with { AdministrationAgreements = [transfer] }
        });
        var baseline = new WorldEngine(fixture);
        var beforeClose = Advance(engine, new(2000, 3, 31));
        var openingQuotes = beforeClose.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
        var rate = openingQuotes["CROWN"] / openingQuotes["SOL"];
        var state = engine.Advance(beforeClose, false);
        var tax = state.Countries.Single(item => item.Id == "LYD");
        var defense = state.Security!.Defense.Single(item => item.CountryId == "LYD");
        var arvRegion = state.Regions.Single(item => item.Id == transfer.RegionId);
        var lyd = state.Regions.Where(item => item.Id.StartsWith("LYD-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(lyd.Sum(item => item.Accounts!.IncomeTax) + arvRegion.Accounts!.IncomeTax * rate, tax.IncomeTaxCollected, 8);
        Assert.Equal(lyd.Sum(item => item.Accounts!.Expenditure.GovernmentConsumption) +
            arvRegion.Accounts.Expenditure.GovernmentConsumption * rate, tax.Budget!.PublicConsumption, 8);
        Assert.Equal(defense.LastMonthlySpending!.Value,
            lyd.Sum(item => item.Accounts!.Production.Defense) + arvRegion.Accounts.Production.Defense * rate, 8);
        Assert.All(state.Regions, item => Assert.Equal(0, item.Accounts!.StatisticalDiscrepancy, 8));
        Assert.Equal(Advance(baseline, transfer.EffectiveOn).Regions.ToArray(), Advance(engine, transfer.EffectiveOn).Regions.ToArray());
    }

    [Fact]
    public void DatedAdministrationAgreementMovesFiscalResponsibilityWithoutDuplicatingTheRegion()
    {
        var fixture = Fixture();
        var transfer = new AdministrationAgreement("civil-transfer", "LYD-01", "LYD", "VES",
            new(2000, 3, 1), "Fictional civil administration agreement");
        var conditional = new AdministrationAgreement("unratified", "ARV-01", "ARV", "LYD",
            new(2000, 2, 1), "Requires ratification", "border-dispute", TransferAccounts: false);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security! with { AdministrationAgreements = [conditional, transfer] }
        });
        var comparison = new WorldEngine(fixture);
        var before = Advance(engine, transfer.EffectiveOn.AddDays(-1));
        Assert.Empty(before.Security!.Administration!.Value);
        var changed = engine.Advance(before, false);
        var record = Assert.Single(changed.Security!.Administration!.Value);
        Assert.Equal("LYD", record.RecognizedTerritory);
        Assert.Equal("VES", record.Administrator);
        Assert.Equal("VES", record.AccountingAuthority);
        Assert.Equal(Advance(comparison, changed.Date).Regions.ToArray(), changed.Regions.ToArray());
        var april = Advance(engine, new(2000, 4, 1));
        Assert.Equal(fixture.Countries.SelectMany(item => item.Regions).Select(item => item.Id), april.Regions.Select(item => item.Id));
        var ves = april.Countries.Single(item => item.Id == "VES");
        var lyd = april.Countries.Single(item => item.Id == "LYD");
        var region = april.Regions.ToDictionary(item => item.Id, StringComparer.Ordinal);
        Assert.Equal(region["VES-01"].Accounts!.IncomeTax + region["VES-02"].Accounts!.IncomeTax + region["LYD-01"].Accounts!.IncomeTax,
            ves.IncomeTaxCollected, 8);
        Assert.Equal(region["LYD-02"].Accounts!.IncomeTax, lyd.IncomeTaxCollected, 8);
        Assert.All(april.Regions, item => Assert.Equal(0, item.Accounts!.StatisticalDiscrepancy, 8));
        Assert.Empty(before.Security.Administration.Value);
    }

    [Fact]
    public void SanctionsAffectOnlyImplementedDaysAndLeaveHumanitarianShipmentsExempt()
    {
        var fixture = Fixture();
        var sanction = new EnergySanction("energy", "ARV", "LYD", new(2000, 1, 1), new(2000, 1, 6),
            new(2000, 1, 16), new(2000, 1, 21), 0.5, "Fictional trade restriction");
        var aid = new FoodAidOffer("food", "ARV-02", "LYD-01", new(2000, 1, 7), new(2000, 1, 1),
            new(2000, 1, 1), 0.25, 0.25, true, "Fictional emergency");
        var engine = new WorldEngine(fixture with { Security = fixture.Security! with { Sanctions = [sanction], FoodAid = [aid] } });
        Assert.Null(Assert.Single(engine.Create().Security!.Sanctions!.Value).ImplementedOn);
        var january = Advance(engine, new(2000, 2, 1));
        var record = Assert.Single(january.Security!.Sanctions!.Value);
        var restricted = 60 * 15 / 31d * 0.5;
        Assert.Equal(restricted, record.LastContractUnitsRestricted, 8);
        Assert.Equal(60 - restricted, january.EnergyFlows[0], 8);
        Assert.Equal(16, january.EnergyFlows[1]);
        Assert.Equal(sanction.BackedFrom, record.ImplementedOn);
        Assert.Equal(sanction.ReviewOn, record.ReviewedOn);
        Assert.Equal(sanction.EndsOn, record.EndedOn);
        Assert.Equal(0.25, Assert.Single(january.Security.FoodAid!.Value).Delivered);
        Assert.Equal(60, Advance(engine, new(2000, 3, 1)).EnergyFlows[0]);
    }

    [Fact]
    public void FoodAidSeparatesPledgedAndDeliveredUnitsAndPreservesBothStockLedgers()
    {
        var fixture = Fixture();
        var offer = new FoodAidOffer("food-aid", "ARV-02", "LYD-01", new(2000, 1, 5), new(2000, 1, 1),
            new(2000, 2, 1), 0.5, 0.25, true, "Fictional emergency");
        var engine = new WorldEngine(fixture with { Security = fixture.Security! with { FoodAid = [offer] } });
        var pledged = Advance(engine, offer.PledgedOn);
        Assert.Equal(0, Assert.Single(pledged.Security!.FoodAid!.Value).Delivered);
        Assert.Equal(0, Assert.Single(pledged.Security.FoodAid.Value).RecipientTrustOn(pledged.Date, offer.PledgedUnits));
        var february = Advance(engine, new(2000, 2, 1));
        var program = Assert.Single(february.Security!.FoodAid!.Value);
        Assert.Equal(0.25, program.Delivered);
        Assert.Equal(4, program.RecipientTrustOn(february.Date, offer.PledgedUnits), 8);
        Assert.Equal(2, program.RecipientTrustOn(february.Date.AddYears(1), offer.PledgedUnits), 8);
        Assert.Equal(1, program.RecipientTrustOn(february.Date.AddYears(2), offer.PledgedUnits), 8);
        TestLedger(offer.FromRegion, received: 0, sent: 0.25);
        TestLedger(offer.ToRegion, received: 0.25, sent: 0);
        Assert.Equal(offer.PledgedUnits, Assert.Single(Advance(engine, new(2000, 3, 1)).Security!.FoodAid!.Value).Delivered);

        void TestLedger(string regionId, double received, double sent)
        {
            var old = pledged.Regions.Single(item => item.Id == regionId);
            var current = february.Regions.Single(item => item.Id == regionId);
            var accounts = current.Accounts!;
            var food = accounts.Food!;
            Assert.Equal(received, food.AidReceived);
            Assert.Equal(sent, food.AidSent);
            Assert.Equal(current.FoodStock, old.FoodStock + food.Harvest + food.Imports - food.Exports + received - sent - food.Consumed, 8);
            Assert.Equal(0, accounts.StatisticalDiscrepancy, 8);
        }
    }

    [Fact]
    public void BranchAndRegionalPersonnelReconcileBeforeAndAfterAReassignment()
    {
        var scenario = Fixture();
        var original = scenario.Security!.Defense[0];
        var composition = new MilitaryComposition(
            [new(MilitaryBranch.Land, 60_000, null, 0.4, Infantry: 35_000),
             new(MilitaryBranch.Navy, 15_000, null, 0.2, SubmarinePersonnel: 2_000),
             new(MilitaryBranch.Air, 20_000, null, 0.2), new(MilitaryBranch.Joint, 5_000, null, 0.1)],
            [new("ARV-01", MilitaryBranch.Land, 50_000), new("ARV-02", MilitaryBranch.Land, 10_000),
             new("ARV-02", MilitaryBranch.Air, 20_000), new("LYD-01", MilitaryBranch.Navy, 15_000)],
            "Fictional control case", EvidenceStatus.Estimated,
            [new(new(2000, 1, 2), MilitaryBranch.Land, "ARV-01", "ARV-02", 2_000)]);
        var engine = new WorldEngine(scenario with
        {
            Security = scenario.Security with { Defense = [original with { ActivePersonnel = 100_000, Composition = composition }] }
        });
        var opening = engine.Create();
        var next = engine.Advance(opening, false);
        Assert.Equal(50_000, opening.Security!.Defense[0].Composition!.Presence[0].Personnel);
        Assert.Equal(48_000, next.Security!.Defense[0].Composition!.Presence[0].Personnel);
        Assert.Equal(32_000, next.Security.Defense[0].Composition!.Presence.Where(item => item.RegionId == "ARV-02").Sum(item => item.Personnel));
        var settled = Advance(engine, new(2000, 2, 1)).Security!.Defense[0];
        Assert.Equal(100_000, settled.ActivePersonnel);
        Assert.Equal(5_000, settled.Composition!.UnassignedPersonnel);
        Assert.Equal(100_000, settled.Composition.Services.Sum(item => item.Plan.Personnel));
        Assert.Equal(settled.ApprovedMonthlyBudget!.Value, settled.Composition.Services.Sum(item => item.Approved)!.Value, 8);
        Assert.Equal(settled.LastMonthlySpending!.Value, settled.Composition.Services.Sum(item => item.Spent)!.Value, 8);
        Assert.Equal(settled.LastPayroll!.Value, settled.Composition.Services.Sum(item => item.Payroll)!.Value, 8);
        Assert.All(settled.Composition.Services, item => Assert.Equal(item.Spent!.Value,
            (item.Payroll + item.Operations + item.Investment)!.Value, 8));
    }

    [Fact]
    public void MobilizationReallocatesWorkersThenReturnsThemWhenTheCommitmentEnds()
    {
        var scenario = Fixture();
        var defense = scenario.Security!.Defense[0] with { Mobilization = new(2_000, 30_000, 0.7, CommitmentMonths: 2) };
        var engine = new WorldEngine(scenario with { Security = scenario.Security with { Defense = scenario.Security.Defense.SetItem(0, defense) } });
        var february = Advance(engine, new(2000, 2, 1));
        Assert.Equal(152_000, february.Security!.Defense[0].ActivePersonnel);
        Assert.Equal(28_000, february.Security.Defense[0].Reserves);
        Assert.Equal(150_000, february.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.DefensePersonnel), 7);
        var march = Advance(engine, new(2000, 3, 1));
        Assert.Equal(152_000, march.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.DefensePersonnel), 7);
        var ended = march with
        {
            Security = march.Security! with
            {
                Disputes = [Dispute(march) with
                {
                    PeaceOn = march.Date,
                    Battles = [.. Dispute(march).Battles.Select(battle => battle with { ClosedOn = march.Date, Outcome = "Peace agreement" })]
                }]
            }
        };
        var july = Advance(engine, new(2000, 7, 1), ended).Security!.Defense[0];
        Assert.Equal(150_000, july.ActivePersonnel);
        Assert.Equal(30_000, july.Reserves);
        Assert.Empty(july.ReserveCohorts!.Value);
    }

    [Fact]
    public void DomesticEnergyReserveRetainsExportsAndRecordsImportersGrievances()
    {
        var fixture = Fixture();
        var original = fixture.Countries[0];
        var producer = original.Regions[0] with { EnergyProduction = 76, EssentialEnergy = 55 };
        var scenario = fixture with
        {
            GlobalCalibration = true,
            Countries = fixture.Countries.SetItem(0, original with { Regions = original.Regions.SetItem(0, producer) })
        };
        var world = Advance(new WorldEngine(scenario), scenario.Start.AddMonths(1));
        var region = world.Regions.Single(item => item.Id == producer.Id);
        Assert.Equal(producer.EssentialEnergy, region.Accounts!.EnergyHouseholdUse, 9);
        var restriction = Assert.Single(world.Events, item => item.Type == "energy_export_restricted" && item.Id.EndsWith("/ARV/LYD", StringComparison.Ordinal));
        var cut = Assert.Single(world.Security!.EnergyExportCuts!.Value, item => item.Exporter == "ARV" && item.Importer == "LYD");
        Assert.Equal(60, world.EnergyFlows[0] + cut.UnitsRetained, 9);
        Assert.True(cut.Pressure > 0);
        Assert.Contains(world.Events, item => item.Type == "regional_energy_shortage" && item.CauseId == restriction.Id);
    }

    [Fact]
    public void ModeledEscalationRequiresAConcreteIssueAndOnlyTheInitiatorsMandate()
    {
        var fixture = Fixture();
        var input = fixture.Security!.Disputes[0] with { Modeled = true, AttitudeB = -8 };
        var sanction = new EnergySanction("bilateral-restriction", "LYD", "ARV", fixture.Start, fixture.Start.AddDays(1),
            fixture.Start.AddMonths(2), fixture.Start.AddMonths(3), 0.85, "Trade restrictions remain in effect");
        var scenario = fixture with
        {
            GlobalCalibration = true,
            Security = fixture.Security with { Disputes = [input], Sanctions = [sanction] }
        };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        opening = opening with
        {
            Date = scenario.Start.AddDays(6),
            Countries = [.. opening.Countries.Select(item => item with { GovernmentSupport = item.Id == "ARV" ? 61 : 30 })],
            Security = opening.Security! with { Sanctions = [] }
        };
        Assert.Null(Dispute(engine.Advance(opening, false)).WarSince);

        var withRestriction = opening with
        {
            Security = opening.Security! with
            {
                Sanctions = [new(sanction.Id, sanction.ApprovedOn, ImplementedOn: sanction.BackedFrom)]
            }
        };
        var escalated = engine.Advance(withRestriction, false);
        Assert.Equal(scenario.Start.AddDays(7), Dispute(escalated).WarSince);
        Assert.Equal("ARV", Assert.Single(escalated.Events, item => item.Type == "war_opened").CountryId);
    }

    [Fact]
    public void GovernmentsOpenWarAndAPartialCeasefireLeavesTheOtherContestRunning()
    {
        var scenario = Fixture();
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        Assert.Null(Dispute(state).WarSince);
        do state = engine.Advance(state, false);
        while (state.Date < new DateOnly(2000, 1, 16));

        var dispute = Dispute(state);
        Assert.Equal(new DateOnly(2000, 1, 8), dispute.WarSince);
        Assert.Equal("Ceasefire", dispute.Battles[0].Status);
        Assert.Equal("Active", dispute.Battles[1].Status);
        var next = engine.Advance(state, false);
        Assert.Equal(dispute.Battles[0].Score, Dispute(next).Battles[0].Score);
        Assert.Equal(dispute.Battles[0].ActiveDays, Dispute(next).Battles[0].ActiveDays);
        Assert.True(Dispute(next).Battles[1].ActiveDays > dispute.Battles[1].ActiveDays);

        var february = Advance(engine, new DateOnly(2000, 2, 1));
        var baseline = Advance(new WorldEngine(scenario with { Security = null }), new DateOnly(2000, 2, 1));
        Assert.All(february.Regions, region => Assert.InRange(Math.Abs(region.Accounts!.StatisticalDiscrepancy), 0, 1e-8));
        var defense = february.Security!.Defense[0];
        Assert.NotNull(defense.LastMonthlySpending);
        Assert.True(defense.LastMonthlySpending < defense.ApprovedMonthlyBudget);
        var military = february.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(defense.LastMonthlySpending.Value, military.Sum(region => region.Accounts!.Production.Defense), 7);
        Assert.Equal(defense.ActivePersonnel!.Value, military.Sum(region => region.Accounts!.DefensePersonnel), 7);
        Assert.Equal(military.Sum(region => region.Accounts!.Expenditure.GovernmentConsumption), february.Countries[0].Budget!.PublicConsumption, 7);
        Assert.True(military.Sum(region => region.Accounts!.Production.Industry.Jobs + region.Accounts.Production.Services.Jobs) <
            baseline.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
                .Sum(region => region.Accounts!.Production.Industry.Jobs + region.Accounts.Production.Services.Jobs));

        var march = Advance(engine, new DateOnly(2000, 3, 1));
        Assert.True(march.Security!.Defense[0].LastMonthlySpending < defense.LastMonthlySpending);
        var april = Advance(engine, new DateOnly(2000, 4, 1));
        Assert.NotNull(Dispute(april).PeaceOn);
        Assert.All(Dispute(april).Battles, battle => Assert.NotNull(battle.ClosedOn));
        Assert.Equal("ARV", Dispute(april).Battles[0].Administrator);
    }

    [Fact]
    public void AnExpiredLocalCeasefireResumesOnlyAtTheGovernmentReview()
    {
        var scenario = Fixture();
        var input = scenario.Security!.Disputes[0];
        var fronts = input.Fronts.SetItem(0, input.Fronts[0] with { ExhaustionA = 0, ExhaustionB = 0 });
        var engine = new WorldEngine(scenario with { Security = scenario.Security with { Disputes = [input with { Fronts = fronts }] } });
        var before = Advance(engine, new DateOnly(2000, 1, 17));
        Assert.Null(Dispute(before).Battles[0].CeasefireUntil);
        var paused = AcceptCeasefire(engine, before, Dispute(before).Battles[0].RegionId, 14);
        var ceasefire = Dispute(paused).Battles[0];
        Assert.NotNull(ceasefire.CeasefireUntil);
        var expiry = Advance(engine, ceasefire.CeasefireUntil.Value, paused);
        Assert.Equal(ceasefire.ActiveDays, Dispute(expiry).Battles[0].ActiveDays);
        var reviewed = Advance(engine, ceasefire.CeasefireUntil.Value.AddDays(7), expiry);
        Assert.Null(Dispute(reviewed).Battles[0].CeasefireUntil);
        Assert.True(Dispute(reviewed).Battles[0].ActiveDays > ceasefire.ActiveDays);
    }

    [Fact]
    public void ExpandingTheOpeningCatalogKeepsTheSavedBranchAndReconcilesItsArchive()
    {
        var scenario = Fixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-opening-security-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var before = new WorldRunner(scenario, store, TimeProvider.System).Current;
            var disputes = scenario.Security!.Disputes;
            var newDispute = disputes[0] with { Id = "additional-dispute", OngoingAtOpening = true };
            var updated = scenario with { Security = scenario.Security with { Disputes = disputes.Add(newDispute) } };
            var runner = new WorldRunner(updated, store, TimeProvider.System);
            Assert.Equal(before.BranchId, runner.Current.BranchId);
            Assert.Equal(before.World.Revision, runner.Current.World.Revision);
            Assert.Equal(disputes[0].Id, runner.Current.World.Security!.Disputes[0].Id);
            Assert.Contains(runner.Checkpoint(updated.Start)!.World.Security!.Disputes,
                item => item.Id == newDispute.Id && item.WarSince == updated.Start);
            runner.Execute(new(Guid.NewGuid(), "step", null));
            Assert.Contains(runner.Current.World.Security!.BattleUpdates, item => item.BattleId.StartsWith(newDispute.Id, StringComparison.Ordinal));
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheBattleHistoryIsDurableUniqueAndLimitedByTheReadDate()
    {
        var scenario = Fixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-security-");
        try
        {
            var path = Path.Combine(directory.FullName, "world.db");
            Guid branch;
            string battle;
            using (var store = new SqliteRunStore(path))
            {
                var runner = new WorldRunner(scenario, store, TimeProvider.System);
                var command = new WorldCommand(Guid.NewGuid(), "month", null);
                Assert.Equal(runner.Execute(command), runner.Execute(command));
                branch = runner.Current.BranchId;
                battle = Dispute(runner.Current.World).Battles[0].Id;
            }
            using var reopened = new SqliteRunStore(path);
            var restored = new WorldRunner(scenario, reopened, TimeProvider.System);
            Assert.Equal(branch, restored.Current.BranchId);
            var cutoff = new DateOnly(2000, 1, 20);
            var history = restored.BattleHistory(branch, battle, cutoff, 5);
            Assert.Equal(5, history.Count);
            Assert.Equal(history.Count, history.Select(day => day.Date).Distinct().Count());
            Assert.Equal(cutoff, history[0].Date);
            Assert.All(history, day => Assert.Null(day.Outcome));
            Assert.Empty(restored.Checkpoint(scenario.Start)!.World.Security!.Disputes[0].Battles);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory.FullName, "world.db"),
                DefaultTimeout = 5
            }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    private static DisputeState Dispute(WorldState state) => Assert.Single(state.Security!.Disputes);

    private static Scenario StrategicFixture() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));

    private static WorldState AcceptCeasefire(WorldEngine engine, WorldState state, string region, int days)
    {
        var dispute = Dispute(state);
        var offer = Guid.NewGuid();
        var proposal = engine.NegotiateCeasefire(state, new(offer, "ceasefire-propose", null, Ceasefire:
            new(dispute.SideA, dispute.Id, state.Revision, Days: days, RegionId: region)));
        var accepted = engine.NegotiateCeasefire(proposal, new(Guid.NewGuid(), "ceasefire-accept", null, Ceasefire:
            new(dispute.SideB, dispute.Id, proposal.Revision, OfferId: offer)));
        return engine.Advance(accepted, false);
    }

    private static WorldState Advance(WorldEngine engine, DateOnly through, WorldState? opening = null)
    {
        var state = opening ?? engine.Create();
        while (state.Date < through) state = engine.Advance(state, false);
        return state;
    }

    private static Scenario Fixture()
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        return source with
        {
            Id = "security-test",
            Tourism = null,
            Security = new([
                new("ARV", 150_000, 30_000, 0.02, 60), new("LYD", 150_000, null, 0.02, 60)
            ], [new("border-dispute", "Two-region dispute", "ARV", "LYD", "Maintain administration", "Contest administration",
                -80, -70, null, [new("ARV-01", 0.2, 0.2, 58, 58), new("LYD-01", 0.8, 0.05)])], true)
        };
    }
}
