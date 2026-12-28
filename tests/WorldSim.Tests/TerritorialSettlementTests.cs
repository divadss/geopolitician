using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class TerritorialSettlementTests
{
    private static readonly Lazy<Scenario> Scenario = new(() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));

    private static ConstitutionalState Empty => new([], [], []) { Order = TerritorialOrder.Empty };

    [Fact]
    public void ReferendumIsNotIndependenceAndConflictPostponesTransfer()
    {
        var path = StatusPath.All.Single(p => p.Id == "BOU");
        ConstitutionalProcess? prior = null;
        for (int year = 2000; year <= 2024; year++)
        {
            prior = path.Step(2000, new(year, 2, 2), ["PG-NSB"], prior, 0, 0, false, true);
            Assert.NotEqual("Independent", prior.Stage);
            if (year >= 2019) Assert.Equal("Consultation", prior.Stage);
        }
        var decision = new DateOnly(2025, 2, 2);
        Assert.Equal("UN", prior!.ObserverMission);
        var suspended = path.Step(17, decision, ["PG-NSB"], prior, 0, 0, false, true, observersAvailable: false);
        Assert.Equal("Suspended", suspended.Stage);
        Assert.Null(suspended.ObserverMission);
        Assert.Equal("Suspended", path.Step(17, decision, ["PG-NSB"], prior, 0, 0, true, true).Stage);
        var results = Enumerable.Range(0, 1000).Select(s => path.Step(s, decision, ["PG-NSB"], prior, 0, 0, false, true)).ToArray();
        Assert.InRange(results.Count(p => p.Stage == "Independent"), 65, 140);
        Assert.All(results, p => Assert.Equal(prior!.Mandates.Single().Support, p.Mandates.Single().Support));
    }

    [Theory]
    [InlineData("TLS", 2002, "Transferred")]
    [InlineData("MNE", 2006, "Independent")]
    [InlineData("SDS", 2011, "Independent")]
    [InlineData("KOS", 2008, "Declared")]
    public void SettlementsDependOnInstitutionsAndCanFail(string id, int year, string success)
    {
        var path = StatusPath.All.Single(p => p.Id == id);
        var date = new DateOnly(year, 2, 2);
        var results = Enumerable.Range(0, 1000).Select(seed => path.Step(seed, date, [id], null, 0, 0, false, true)).ToList();
        Assert.Contains(results, p => p.Stage == success);
        Assert.Contains(results, p => p.Stage == "Rejected");
        Assert.Equal("Suspended", path.Step(42, date, [id], null, 0, 0, false, false).Stage);
        Assert.Equal("Suspended", path.Step(42, date.AddYears(100), [id], null, 0, 0, true, true).Stage);
    }

    [Fact]
    public void CharterDecisionsAreDatedReplayableAndConserveForceAndAssets()
    {
        var scenario = Scenario.Value;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        while (opening.Date < new DateOnly(2000, 2, 1)) opening = engine.Advance(opening, true);
        var original = opening.Security!;
        opening = opening with
        {
            Countries = [.. opening.Countries.Select(c => c.Id is "SRB" or "SDN" ? c with
            {
                Budget = c.Budget! with { Cash = 100, StabilizationFund = 100, ForeignFundUsd = 50 },
                PublicAccounts = c.PublicAccounts! with
                {
                    Law = c.PublicAccounts.Law with { Reserve = new(1998, .45, .6, .02) }
                }
            } : c)]
        };
        foreach (var (id, parent, count) in new[] { ("MNE", "SRB", 6), ("SDS", "SDN", 10) })
        {
            // Hold the opening economy fixed. Preserve the negotiations between annual reviews.
            var result = opening;
            for (var year = 2000; year < 2100; year++)
            {
                var old = result.Constitution ?? Empty;
                var process = old.Processes.Where(p => p.Id == id).ToImmutableArray();
                result = engine.ReviewConstitution(opening with
                {
                    Date = new(year, 2, 2),
                    Constitution = (opening.Constitution ?? Empty) with { Processes = process }
                });
                if (result.Constitution!.States.Any(s => s.Id == id)) break;
            }
            var state = result.Constitution!.States.Single(s => s.Id == id);
            Assert.Equal(count, state.Regions.Length);
            Assert.NotNull(state.Terms);
            var prior = opening.Countries.Single(c => c.Id == parent);
            var successors = result.Countries.Where(c => c.Id == parent || c.Id == id).ToArray();
            Assert.Equal(prior.Budget!.StabilizationFund, successors.Sum(c => c.Budget!.StabilizationFund), 6);
            Assert.Equal(100, successors.Sum(c => c.Budget!.Cash), 7);
            Assert.Equal(50, successors.Sum(c => c.Budget!.ForeignFundUsd), 7);
            Assert.All(successors, c =>
            {
                Assert.Equal(c.Budget!.Cash, c.Budget.StabilizationFund, 7);
                Assert.Equal(c.Budget.Cash, 2 * c.Budget.ForeignFundUsd, 7);
                Assert.Equal(prior.PublicAccounts!.Law.Reserve, c.PublicAccounts!.Law.Reserve);
            });
            if (prior.Development!.Ages.YearCohorts is { } cohorts)
                for (int i = 0; i < cohorts.Length; i++)
                    Assert.Equal(cohorts[i], successors.Sum(c => c.Development!.Ages.YearCohorts!.Value[i]), 5);
            var revised = scenario.At(result);
            Assert.Equal(count, revised.Countries.Single(c => c.Id == id).Regions.Length);
            Assert.True(engine.CanRestore(result));
            var copy = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(result, ScenarioLoader.JsonOptions),
                ScenarioLoader.JsonOptions)!;
            Assert.True(new WorldEngine(scenario).CanRestore(copy));
            Assert.Equal(result.Constitution.Order!.Status(id)!.Name, scenario.At(copy).Countries.Single(c => c.Id == id).Name);
            var force = original.Defense.Single(d => d.CountryId == parent);
            var pair = result.Security!.Defense.Where(d => d.CountryId == parent || d.CountryId == id).ToArray();
            Assert.Equal(2, pair.Length);
            Assert.Equal(force.ActivePersonnel, pair.Sum(f => f.ActivePersonnel));
            Assert.Equal(force.Reserves, pair.Sum(f => f.Reserves));
            var sites = result.Security.Stations!.Sites;
            Assert.Equal(sites.Length, sites.DistinctBy(s => s.Id).Count());
            Assert.All(sites.Where(s => state.Regions.Contains(s.Region)), site =>
            {
                Assert.Equal(id, site.Host);
                Assert.Equal($"{site.Country}/{site.Region}/{site.Branch}", site.Id);
            });
            foreach (var successor in pair)
                Assert.Equal(ArmyFormations.For(successor.Composition!).Sum(g => g.Personnel),
                    sites.Where(s => s.Country == successor.CountryId).Sum(s => s.Permanent + s.Temporary));
            foreach (var service in force.Composition!.Services)
            {
                var plans = pair.SelectMany(f => f.Composition!.Services).Select(s => s.Plan)
                    .Where(p => p.Branch == service.Plan.Branch).ToArray();
                Assert.Equal(service.Plan.Infantry ?? 0, plans.Sum(p => p.Infantry ?? 0));
                Assert.Equal(service.Plan.Aircraft ?? 0, plans.Sum(p => p.Aircraft ?? 0));
                Assert.Equal(service.Plan.SurfaceFleet ?? 0, plans.Sum(p => p.SurfaceFleet ?? 0));
            }
            Assert.Equal(force.ApprovedMonthlyBudget!.Value, pair.Sum(f => f.ApprovedMonthlyBudget!.Value), 6);
            Assert.All(pair, f => Assert.Equal(f.ActivePersonnel, f.Composition!.Presence.Sum(p => p.Personnel) +
                f.Composition.UnassignedPersonnel));
            var equipment = revised.Security!.EquipmentEstimates!;
            var before = scenario.Security!.EquipmentEstimates![parent];
            Assert.Equal(before.Tanks, equipment[parent].Tanks + equipment[id].Tanks);
            Assert.Equal(before.Aircraft, equipment[parent].Aircraft + equipment[id].Aircraft);
            foreach (var role in Enum.GetValues<EquipmentType>())
                Assert.Equal(before.Airframes!.Count(role),
                    equipment[parent].Airframes!.Count(role) + equipment[id].Airframes!.Count(role));
            Assert.Equal(before.Warships, equipment[parent].Warships + equipment[id].Warships);
            static int[] Hardware(EquipmentEstimate e)
            {
                var g = e.Ground!;
                var f = e.Fleet!;
                return [g.Main, g.Light, g.Fighting, g.Personnel, g.Scout, g.Towed, g.SelfPropelled, g.Rocket,
                    f.Corvettes, f.Frigates, f.Destroyers, f.Cruisers, f.Replenishment, f.Sweepers, f.Patrol,
                    f.Landing, f.Auxiliary, f.Diesel, f.NuclearAttack, f.Strategic, f.CoastalSubs, f.DeckSlots, f.NuclearCarriers];
            }
            Assert.Equal(Hardware(before), Hardware(equipment[parent]).Zip(Hardware(equipment[id]), (x, y) => x + y));
            Assert.DoesNotContain(scenario.Countries, c => c.Id == id);
            Assert.Contains(id, OrganizationPolicy.Roster(revised, result, "UN"));
            if (id == "MNE") Assert.Contains("SRB", OrganizationPolicy.Roster(revised, result, "UN"));
        }
    }

    [Fact]
    public void CollapseCanProduceSeveralSuccessorsOutsideTheCatalogue()
    {
        var scenario = Scenario.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < new DateOnly(2000, 2, 1)) world = engine.Advance(world, true);
        var country = world.Countries.Single(c => c.Id == "LUX");
        var areas = scenario.Countries.Single(c => c.Id == "LUX").Regions;
        var breakdown = country with
        {
            Politics = country.Politics! with { Power = country.Politics.Power with { Legitimacy = 5, Stability = 5 } }
        };
        var order = TerritorialOrder.Empty with
        {
            Movements = [.. areas.Select(r => new RegionalMovement("REG-" + r.Id, "LUX", r.Id, r.Name,
                .8, .8, .8, .8, .9, 90, 0, 92, 6, "Insurgency", null, 0, 1, 0))]
        };
        var result = engine.ReviewConstitution(world with
        {
            Date = new(2000, 2, 2),
            Countries = world.Countries.Replace(country, breakdown),
            Constitution = Empty with { Order = order }
        });
        var children = result.Constitution!.States.Where(s => s.Parent == "LUX").Select(s => s.Id).ToHashSet();
        Assert.Equal(2, children.Count);
        Assert.All(children, id => Assert.Equal("LUX", result.Constitution.Order!.Status(id)!.Claimant));
        Assert.Single(scenario.At(result).Countries.Single(c => c.Id == "LUX").Regions);
        children.Add("LUX");
        Assert.Equal(country.Development!.Observation.Population,
            result.Countries.Where(c => children.Contains(c.Id)).Sum(c => c.Development!.Observation.Population));
        Assert.True(engine.CanRestore(result));
        while (result.Date < new DateOnly(2000, 3, 1)) result = engine.Advance(result, true);
        Assert.All(result.Countries.Where(c => children.Contains(c.Id)), c => Assert.NotNull(c.EconomyReport));
    }

    [Fact]
    public void OccupationExileAnnexationAndRestorationDoNotDoubleBookTerritory()
    {
        var scenario = Scenario.Value;
        var world = new WorldEngine(scenario).Create() with { Constitution = Empty };
        var country = scenario.Countries.Single(c => c.Id == "KOS");
        var region = Assert.Single(country.Regions).Id;
        var occupied = new RegionalOccupation(region, "KOS", "SRB", "war", "war", "battle", world.Date);
        var first = TerritorialSettlement.Close(scenario, world with
        {
            Date = world.Date.AddYears(2),
            Security = world.Security! with { Occupations = [occupied] }
        });
        Assert.Equal("In exile", first.Constitution!.Order!.Status("KOS")!.Status);
        Assert.Equal("KOS", first.Constitution.Order.Zones.Single().Sovereign);
        Assert.Empty(first.Security!.Administration ?? []);
        var ceded = new RegionalAdministration(region, "KOS", "SRB", "SRB", "peace", first.Date, "Treaty", "SRB");
        var next = TerritorialSettlement.Close(scenario, first with
        {
            Date = first.Date.AddMonths(1),
            Security = first.Security with { Occupations = [], Administration = [ceded] }
        });
        Assert.Equal("Dissolved", next.Constitution!.Order!.Status("KOS")!.Status);
        Assert.Equal(0, next.Constitution.MarketAccess("KOS"));
        var restored = TerritorialSettlement.Close(scenario, next with
        {
            Date = next.Date.AddYears(3),
            Security = next.Security! with { Administration = [] }
        });
        Assert.Equal("Restored", restored.Constitution!.Order!.Status("KOS")!.Status);
        Assert.Equal(world.Regions.Length, restored.Regions.Length);
    }

    [Fact]
    public void LosingTheFinalRegionKeepsTheArchiveThroughMonthlySettlement()
    {
        var scenario = Scenario.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < new DateOnly(2000, 2, 1)) world = engine.Advance(world, true);
        var region = Assert.Single(scenario.Countries.Single(c => c.Id == "KOS").Regions).Id;
        var clause = new RegionalAdministration(region, "KOS", "SRB", "SRB", "peace", world.Date, "Treaty", "SRB");
        world = world with { Constitution = Empty, Security = world.Security! with { Administration = [clause] } };
        while (world.Date < new DateOnly(2000, 4, 1)) world = engine.Advance(world, true);
        Assert.Equal("Dissolved", world.Constitution!.Order!.Status("KOS")!.Status);
        Assert.Equal(0, world.Constitution.MarketAccess("KOS"));
        Assert.True(engine.CanRestore(world));
    }

    [Fact]
    public void ReciprocalCessionsArePairedWhileAnExplicitVetoSurvives()
    {
        var date = new DateOnly(2012, 1, 1);
        var start = date.AddYears(-1);
        var definitions = new DisputeDefinition("war", "war", "A", "B", "", "", 0, 0, start,
            [new("north", 1, 1), new("south", 1, 1)]);
        var current = new DisputeState("war", "war", "A", "B", "", "", 0, 0, start, date, date, "",
            [new("n", "north", "A", start, -100, 1, 0, 0, []), new("s", "south", "B", start, 100, 1, 0, 0, [])]);
        var security = new SecurityState([], [current], Occupations:
            [new("north", "A", "B", "war", "war", "n", start), new("south", "B", "A", "war", "war", "s", start)]);
        SecurityState Run(DisputeDefinition rules) =>
            new TerritorialControl(new Dictionary<string, string> { ["north"] = "A", ["south"] = "B" },
                new Dictionary<string, DisputeDefinition> { ["war"] = rules }).Advance(security, date, ImmutableArray.CreateBuilder<WorldEvent>());
        var exchange = Run(definitions);
        Assert.Equal(2, exchange.Administration!.Value.Length);
        Assert.All(exchange.Administration.Value, row => Assert.NotEqual(row.RecognizedTerritory, row.Sovereign));
        Assert.Empty(Run(definitions with { Fronts = [new("north", 1, 1, AllowCessionInPeace: false), new("south", 1, 1)] }).Administration ?? []);
    }
}
