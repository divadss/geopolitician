using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ConflictCalendarTests
{
    private static readonly Lazy<Scenario> ScenarioData = new(() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));

    [Fact]
    public void MonthlyServiceBalancesAndPoliticalCostsSurviveReload()
    {
        var scenario = ScenarioData.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var security = world.Security!;
        Assert.True(scenario.Security!.Defense.Count(d => d.Mobilization is not null) > 150);
        Assert.All(scenario.Security.Defense.Where(f => f.ActivePersonnel == 0), f => Assert.Null(f.Mobilization));
        var since = scenario.Start.AddMonths(1);
        while (world.Date < since) world = engine.Advance(world, true);
        var next = world.Security!;
        var report = next.Defense.Single(f => f.CountryId == "ETH");
        Assert.True(report.Service!.Weariness > 0);
        Assert.True(report.Service.RecoveryBurden > 0);
        Assert.True(report.Service.ActiveDays > 13);
        Assert.Contains(next.Defense, f => f.MobilizedPersonnel > 0);
        Assert.Contains(next.Defense, f => f.Service?.Recruits > 0);
        Assert.All(next.Defense.Where(f => f.Service is not null), force =>
        {
            var initial = security.Defense.Single(i => i.CountryId == force.CountryId);
            Assert.Equal(initial.Reserves, force.Reserves + force.MobilizedPersonnel);
            Assert.Equal(force.ActivePersonnel, force.Composition!.Services.Sum(s => s.Plan.Personnel));
            Assert.Equal(force.Reserves, force.Composition.Services.Sum(s => s.Plan.Reserves));
            Assert.Equal(0, force.Service!.Graduates);
        });
        var serialized = JsonSerializer.Serialize(next, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<SecurityState>(serialized, ScenarioLoader.JsonOptions)!;
        var reloaded = engine.RestoreSecurity(world with { Security = restored });
        Assert.Equal(report.Service, reloaded.Security!.Defense.Single(f => f.CountryId == "ETH").Service);
        Assert.Equal(JsonSerializer.Serialize(engine.Advance(world, true).Security, ScenarioLoader.JsonOptions),
            JsonSerializer.Serialize(engine.Advance(reloaded, true).Security, ScenarioLoader.JsonOptions));
    }

    [Fact]
    public void DomesticEscalationRequiresSustainedPressureAndWeakInstitutions()
    {
        var scenario = ScenarioData.Value;
        var world = new WorldEngine(scenario).Create();
        var security = world.Security!;
        var input = security.Disputes.Single(d => d.Id == "autonomy-CZE");
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = security.Defense.ToDictionary(f => f.CountryId);
        var czechia = countries["CZE"];
        var politics = new ConflictPolitics("Autonomy", 85, 3, input.ObjectiveA, input.ObjectiveB, [], []);
        var crisis = input with { Politics = politics };
        countries["CZE"] = czechia with { GovernmentSupport = 40, Safety = czechia.Safety! with { SenseOfSafety = 50 } };
        Assert.Null(ConflictCalendar.Initiator(crisis, countries, forces));
        countries["CZE"] = countries["CZE"] with { Safety = czechia.Safety with { SenseOfSafety = 49 } };
        Assert.Null(ConflictCalendar.Initiator(crisis with { Politics = politics with { Months = 2 } }, countries, forces));
        Assert.Equal("CZE", ConflictCalendar.Initiator(crisis, countries, forces));
        var engine = new SecuritySimulation(scenario, scenario.Security!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.Replace(czechia, countries["CZE"]);
        var opened = engine.Advance(security with { Disputes = security.Disputes.Replace(input, crisis) },
            governments, scenario.Start.AddDays(7), events);
        var episode = opened.Disputes.Single(d => d.Id == input.Id);
        Assert.Single(episode.Battles);
        var date = new DateOnly(2002, 1, 1);
        var settled = episode with
        {
            PeaceOn = date.AddDays(-400),
            AttitudeA = -80,
            AttitudeB = -80,
            Politics = politics with { Pressure = 100 }
        };
        var resumed = engine.Advance(opened with { Disputes = opened.Disputes.Replace(episode, settled) }, governments, date, events);
        var renewal = resumed.Disputes.Single(d => d.Id == input.Id);
        Assert.Equal(date, renewal.WarSince);
        Assert.Equal(episode.WarSince, Assert.Single(renewal.EarlierWars!.Value).BeganOn);
        Assert.Equal(episode.Battles[0].Id, renewal.Battles[0].PreviousBattleId);
        Assert.NotEqual(episode.Battles[0].Id, renewal.Battles[0].Id);
    }

    [Fact]
    public void AnnualReviewUsesNominalOutputAndKeepsThePreviousLedger()
    {
        var scenario = ScenarioData.Value;
        var world = new WorldEngine(scenario).Create();
        var rules = scenario.Security!;
        var simulation = new SecuritySimulation(scenario, rules);
        var month = new DateOnly(2000, 12, 1);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var start = world.Security!;
        var initial = start.Defense.Single(f => f.CountryId == "CZE");
        var higher = world with { Regions = [.. world.Regions.Select(r => r with { NominalOutput = r.NominalOutput * 2 })] };
        DefenseState Close(WorldState w) => simulation.Close(start, month, w, null, [], events).State.Defense.Single(f => f.CountryId == "CZE");
        var ordinary = Close(world);
        var increased = Close(higher);
        Assert.True(increased.PendingBudget!.Ceiling > ordinary.PendingBudget!.Ceiling);
        Assert.Equal(initial.ApprovedMonthlyBudget, increased.BudgetHistory!.Value.Single().Approved);
        var revised = MilitaryAccounting.Revise(increased, rules.Defense.Single(f => f.CountryId == "CZE"),
            world.Countries.Single(c => c.Id == "CZE"), 0, month.AddMonths(1));
        Assert.Null(revised.PendingBudget);
        Assert.Equal(increased.PendingBudget.Ceiling, revised.ApprovedMonthlyBudget);
        Assert.Equal(revised.ApprovedMonthlyBudget!.Value, revised.Composition!.Services.Sum(s => s.Approved)!.Value, 6);
    }

    [Fact]
    public void ReleasesAndRecoveryContinueAfterTheLastActiveMonth()
    {
        var scenario = ScenarioData.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var rules = scenario.Security!;
        var simulation = new SecuritySimulation(scenario, rules);
        var security = world.Security!;
        var initial = security.Defense.Single(d => d.CountryId == "CZE");
        var serving = initial with { ActiveDaysThisMonth = 31 };
        security = security with { Defense = security.Defense.Replace(initial, serving) };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.Select(c => c.Id == "CZE" ? c with { GovernmentSupport = 75 } : c).ToImmutableArray();
        world = world with { Countries = governments };
        DefenseState Settle(int month)
        {
            security = simulation.Close(security, scenario.Start.AddMonths(month), world, null, [], events).State;
            return security.Defense.Single(f => f.CountryId == "CZE");
        }
        var active = Settle(0);
        Assert.True(active.MobilizedPersonnel > 0);
        Assert.Equal(active.MobilizedPersonnel, Settle(1).MobilizedPersonnel);
        Assert.Equal(active.MobilizedPersonnel, Settle(2).MobilizedPersonnel);
        var rested = Settle(3);
        Assert.Equal(0, rested.MobilizedPersonnel);
        Assert.Equal(initial.Reserves, rested.Reserves);
        Assert.True(rested.Service!.Weariness < active.Service!.Weariness);
        Assert.InRange(rested.Service.RecoveryBurden, 0.01, active.Service.RecoveryBurden);
        Assert.True(rested.Service.Graduates > 0);
    }

    [Fact]
    public void TreatyMembersReviewSupportWithoutAutomaticallyJoiningTheDispute()
    {
        var scenario = ScenarioData.Value;
        var world = new WorldEngine(scenario).Create();
        var rules = scenario.Security!;
        var security = world.Security!;
        var dispute = security.Disputes.Single(d => d.Id == "relations-CZE-SVK") with
        {
            WarSince = scenario.Start,
            Initiator = "SVK",
            Chronicle = new(scenario.Start, scenario.Start, "Open conflict", 1, 1, 1, 0, 0, 0, 0, [], [])
        };
        var calendar = new ConflictCalendar(scenario, rules);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = security.Defense.ToDictionary(f => f.CountryId);
        ConflictPolitics Review(double support)
        {
            countries["USA"] = countries["USA"] with { GovernmentSupport = support };
            var date = scenario.Start.AddMonths(1);
            var reviewed = new CollectiveDefense(scenario).Review(security with { Disputes = [dispute] },
                countries, forces, date, events);
            return calendar.Review(reviewed.Disputes[0], reviewed, countries, forces,
                new(rules, security, date), date, events).Politics!;
        }
        var consultations = Review(60);
        var refusal = Review(15);
        var decision = consultations.Responses.Single(r => r.CountryId == "USA");
        Assert.NotEqual(CollectiveDefense.Declined, decision.Decision);
        Assert.Equal(decision.Decision == "Economic sanctions" ? "SVK" : "CZE", decision.Partner);
        Assert.Equal(CollectiveDefense.Declined, refusal.Responses.Single(r => r.CountryId == "USA").Decision);
        Assert.Equal(0, refusal.Responses.Single(r => r.CountryId == "USA").Mediation);
        Assert.DoesNotContain(consultations.Responses, r => r.CountryId == "CZE" || r.CountryId == "SVK");
    }

    [Fact]
    public void RegionalPressureMeasuresLocalDisparityAndIgnoresSharedShocks()
    {
        var scenario = ScenarioData.Value;
        var country = scenario.Countries.Single(c => c.Id == "CZE");
        var local = country.Regions[0].Id;
        var observations = new WorldEngine(scenario).Create().Regions.ToDictionary(r => r.Id,
            r => r with { Satisfaction = 55, Employment = 0.9 });
        Assert.Equal(0, ConflictCalendar.Strain(country, local, observations));
        observations[local] = observations[local] with { Satisfaction = 45, Employment = 0.8 };
        Assert.Equal(15, ConflictCalendar.Strain(country, local, observations));
        observations[local] = observations[local] with { Satisfaction = 75, Employment = 1 };
        Assert.Equal(0, ConflictCalendar.Strain(country, local, observations));
    }
}
