using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void PrewarCabinetCanCancelARealAssembly()
    {
        var (engine, world, order) = CampaignOrder("annex");
        var request = order with { Preparation = "rapid" };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, request with { Preparation = "unknown" }));
        var first = engine.Advance(engine.Govern(world, request).World, true);
        var plan = Assert.Single(first.Security!.Preparations!.Value);
        Assert.True(engine.CanRestore(first));
        Assert.Equal("SVK", plan.Opponent);
        Assert.Equal("rapid", plan.Mode);
        Assert.DoesNotContain(first.Security.Disputes, d => d.Opposes("CZE", "SVK"));
        var next = engine.Advance(first, true);
        Assert.NotNull(next.Security!.Defense.Single(d => d.CountryId == "CZE").AssemblyFor("SVK"));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(next, request with { Id = Guid.NewGuid() }));
        var cancel = order with { Id = Guid.NewGuid(), Option = "standDown", PeaceMode = null };
        var closed = engine.Advance(engine.Govern(next, cancel).World, true);
        Assert.Null(closed.Security!.Preparations);
        Assert.DoesNotContain(closed.Security.Disputes, d => d.Opposes("CZE", "SVK"));
        Assert.Contains(closed.PlayerStates!.Find("CZE")!.Office!.Minutes,
            m => m.Option == "standDown" && m.Result == "implemented");
    }

    [Fact]
    public void PrewarRapidAssemblyPreservesTheGovernmentAim()
    {
        var (engine, world, order) = CampaignOrder("annex");
        var day = engine.Advance(engine.Govern(world, order with { Preparation = "rapid" }).World, true);
        var plan = Assert.Single(day.Security!.Preparations!.Value);
        for (var i = 0; i < 25 && day.Security!.Preparations != null; i++)
            day = engine.Advance(day, true);
        Assert.Null(day.Security!.Preparations);
        var war = Assert.Single(day.Security.Disputes, d => d.Opposes("CZE", "SVK"));
        Assert.True(war.WarSince >= plan.Since.AddDays(2));
        Assert.Equal(plan.Aim.Goal, CampaignAims.Active(war)!.Goal);
        Assert.Equal("objective", WarTermination.Mode(war, day.Countries.Single(c => c.Id == "CZE")));
    }

    [Fact]
    public void PrewarStoresCanBeDetectedWithoutRevealingTheCabinetOrder()
    {
        var world = February.Value;
        var date = world.Date;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var engine = new IntelligenceCalendar(Scenario);
        var actor = world.Security!.Defense.Single(d => d.CountryId == "IND");
        var site = StateFrontier.Read(Scenario, world, "PAK").With("IND")!.TerritorialTargets.First();
        var state = world.Security with
        {
            Defense = world.Security.Defense.Replace(actor, actor with
            {
                Assembly = new("PAK", date, [site], 200000, 100000, 60000)
            }),
            Intelligence = [],
            DefensePacts = [],
            Disputes = [],
            OpinionCrises = null
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        IntelligenceReport? detection = null;
        for (var i = 0; i < 60 && detection == null; i++)
        {
            state = engine.Advance(state, countries, date.AddDays(i), events);
            detection = IntelligenceCalendar.Service(state, "PAK")!.Reports.FirstOrDefault(r =>
                r.Subject == "IND" && r.Observation is { Activity: "Concentration" } && r.Confidence >= 65);
        }
        Assert.NotNull(detection);
        Assert.Equal(site, detection.Observation!.Region);
        Assert.True(detection.Observation.Supply > 0);
        Assert.Equal(0, detection.Observation.Personnel);
        var day = new MovementDay(Scenario, state, countries, detection.On, null, null);
        var reaction = new SecuritySimulation(Scenario, Scenario.Security!).Preparations(state, day)["PAK"];
        Assert.True(reaction.Defensive);
        Assert.True(reaction.Alert > 0);
        Assert.Empty(state.Disputes);
    }

    [Fact]
    public void PrewarPrecautionsRequireCredibleEvidenceAndDoNotStack()
    {
        var world = February.Value;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var pair = Scenario.EnergyLinks.Where(l => l.MonthlyUnits > 0)
            .Select(l => (From: owners[l.FromRegionId], To: owners[l.ToRegionId]))
            .First(x => x.From != x.To && world.Countries.Count(c =>
                (c.Id == x.From || c.Id == x.To) && c.Institutions?.HasState == true) == 2);
        var policy = new TradePolicy(Scenario);
        var date = world.Date;
        IntelligenceReport report = new(pair.To, pair.From, "warning", date, date, 90, pair.From, null, date)
        { Observation = new("district", 20000, 900, 600, "Concentration") };
        WorldState With(IntelligenceReport r) => world with
        {
            Security = world.Security! with
            {
                Disputes = [],
                Measures = null,
                Intelligence = [new(pair.From, 90, date, [r])]
            }
        };
        Assert.Null(policy.Review(With(report with { Confidence = 50 })).Security!.Measures);
        Assert.Null(policy.Review(With(report with { On = date.AddDays(-14) })).Security!.Measures);
        var restricted = policy.Review(With(report));
        var measure = Assert.Single(policy.Review(restricted).Security!.Measures!.Value);
        Assert.Equal(pair.To, measure.Restriction.Target);
        Assert.Equal(date.AddDays(30), measure.Restriction.EndsOn);

        // A precaution and an ordinary trade measure coexist after a warning.
        // Re-dispatching the same incident through a "new" engine used to loop.
        Assert.True(TradePolicy.IsDynamic(measure.Restriction));
        var both = world with
        {
            Security = world.Security! with { Measures = (world.Security.Measures ?? []).Add(measure) }
        };
        var engine = new WorldEngine(Scenario);
        var updated = engine.OfficeIncident(both, "CZE", "presidency", true);
        Assert.True(engine.CanRestore(updated));
        Assert.Same(both.Security, updated.Security);
        var source = both.Countries.First(c => c.Id == "CZE");
        var affected = updated.Countries.First(c => c.Id == "CZE");
        Assert.NotEqual(source.Institutions!.Government, affected.Institutions!.Government);
        Assert.Equal(source.GovernmentTerm, affected.GovernmentTerm);
    }

    [Fact]
    public void PrewarSimultaneousThreatsShareCapacityAndExpire()
    {
        var world = February.Value;
        var date = world.Date;
        IntelligenceReport warning = new("CHN", "IND", "warning", date, date, 90, "IND", null, date)
        { Observation = new("district", 200000, 900, 600, "Concentration") };
        var state = world.Security! with
        {
            OpinionCrises = [new("IND", "PAK", date, "crisis")],
            Disputes = [],
            Intelligence = [new("IND", 90, date, [warning])]
        };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var def = Scenario.Security!;
        var simulator = new SecuritySimulation(Scenario, def);
        var day = new MovementDay(Scenario, state, countries, date, null, null);
        var directives = simulator.Preparations(state, day)["IND"];
        Assert.Equal("PAK", directives.Opponent);
        Assert.True(Assert.Single(directives.Others).Alert >= .5);
        var deployments = new FormationDeployments(Scenario, def.FormationNetwork!);
        var initial = state.Defense.Single(d => d.CountryId == "IND");
        var force = deployments.Advance(initial, state, [], true, date, ImmutableArray.CreateBuilder<WorldEvent>(), day,
            def.Defense.Single(d => d.CountryId == "IND").Logistics!, directives);
        Assert.True(force.AssemblyFor("CHN")!.Works > 0);
        Assert.Equal(0, force.AssemblyFor("PAK")!.Works);
        Assert.Equal(ArmyFormations.For(initial.Composition!).Sum(g => g.Personnel),
            ArmyFormations.For(force.Composition!).Sum(g => g.Personnel));
        Assert.True(ArmyFormations.For(force.Composition!).Where(FormationDeployments.Staged).Sum(g => g.Personnel)
            <= initial.ActivePersonnel * .06);
        var late = new MovementDay(Scenario, state, countries, date.AddDays(14), null, null);
        Assert.Empty(simulator.Preparations(state, late)["IND"].Others);
    }

    [Fact]
    public void PrewarReportsCanBeMistakenButDeterrenceRequiresAFreshObservation()
    {
        var date = February.Value.Date;
        var security = February.Value.Security!;
        var force = security.Defense.Single(f => f.CountryId == "CZE") with
        {
            Assembly = new("SVK", date, ["test"], 1000, 500, 300)
        };
        var exercise = IntelligenceCalendar.Interpret("test", 100000, 50, 80, false, true, 1, 0);
        var mistaken = IntelligenceCalendar.Interpret("test", 100000, 50, 80, false, true, .4, 0);
        Assert.Equal("Exercise", exercise.Activity);
        Assert.Equal("Concentration", mistaken.Activity);
        var defence = IntelligenceCalendar.Interpret("test", 100000, 50, 80, true, false, 1, 0);
        IntelligenceReport report = new("SVK", "CZE", "observation", date, date, 85, "CZE", null) { Observation = defence };
        var state = security with { Defense = [force], Intelligence = [new("CZE", 90, date, [report])] };
        Assert.True(PreparatoryReadiness.Deterred(state, "CZE", "SVK", date, 1.3));
        Assert.False(PreparatoryReadiness.Deterred(state, "CZE", "SVK", date.AddDays(14), 1.3));
        Assert.False(PreparatoryReadiness.Deterred(state, "CZE", "SVK", date.AddDays(-1), 1.3));
    }
}
