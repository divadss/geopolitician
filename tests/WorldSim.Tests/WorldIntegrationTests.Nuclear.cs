using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OccupationDuringThreatenedStateCollapseConfirmsUseAtMonthlySettlement()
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
        var news = Assert.Single(next.Events, e => e.Type == "nuclear_use");
        Assert.Equal(owner, news.CountryId);
        Assert.Equal(war.SideA, news.PartnerCountryId);
        Assert.Null(news.RegionId);
        var affairs = next.Security!.NuclearAffairs!;
        var report = Assert.Single(affairs.Reports!.Value, r => r.UsedBy == owner);
        Assert.Equal(news.Id, report.EventId);
        Assert.Equal(next.Date, report.On);
        Assert.Equal(.1, report.CarePressure(next.Date));
        Assert.Equal(news.Id, affairs.MarketCause);
        Assert.Equal(.18, affairs.MarketShock);
        Assert.Contains(affairs.Crises, c => c.EventId == news.Id && c.ResolvedOn == null);
        Assert.True(next.Security.Disputes.Single(d => d.Id == war.Id).AttitudeA < -45);
        Assert.DoesNotContain(next.Events, e => e.Type == "nuclear_crisis_report");
    }

    [Fact]
    public void TerritorialThreatRequiresAnActiveOccupationOfTheParticipantAndDoesNotRepeatAfterRestore()
    {
        var world = February.Value;
        var month = world.Date;
        var security = world.Security!;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var governments = world.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var dispute = security.Disputes[0] with
        {
            Id = "survival",
            SideA = "USA",
            SideB = "CZE",
            DomesticOpposition = null,
            WarSince = month,
            ActiveWarId = "current",
            PeaceOn = null,
            Battles = []
        };
        ImmutableArray<RegionalOccupation> Occupied(string owner, string opponent) =>
            [.. Scenario.Countries.Single(c => c.Id == owner).Regions.OrderBy(r => r.Population)
                .Select(r => new RegionalOccupation(r.Id, owner, opponent, dispute.Id, "current", r.Id, month))];
        var occupied = Occupied("USA", "CZE");
        var population = Scenario.Countries.Single(c => c.Id == "USA").Regions.ToDictionary(r => r.Id, r => r.Population);
        var total = population.Values.Sum();
        var firstMajority = 1;
        while (occupied.Take(firstMajority).Sum(o => population[o.RegionId]) * 2 < total) firstMajority++;
        occupied = occupied[..firstMajority];
        var state = security with { Disputes = [dispute], Occupations = occupied };
        foreach (var excluded in new[]
        {
            state with { Occupations = occupied[..^1] },
            state with { Occupations = [.. occupied.Select(o => o with { CessionOn = month.AddMonths(1) })] },
            state with { Occupations = Occupied("CZE", "USA") },
            state with { Disputes = [dispute with { ActiveWarId = "renewed" }] },
            state with { Disputes = [dispute with { PeaceOn = month }] },
            state with { Disputes = [dispute with { WarSince = null }] },
            state with { Disputes = [dispute with { DomesticOpposition = new("local", "Local", 50, 50, "test") }] }
        })
            Assert.DoesNotContain(model.Close(excluded, governments, month, events).Reports ?? [], r => r.UsedBy != null);

        var result = model.Close(state, governments, month, events);
        var restored = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(result))!;
        Assert.Equal("USA", Assert.Single(restored.Reports!.Value).UsedBy);
        var again = model.Close(state with { NuclearAffairs = restored }, governments, month.AddMonths(1), events);
        Assert.Single(again.Reports!.Value);
        Assert.Single(events, e => e.Type == "nuclear_use");
        Assert.True(again.MarketShock < restored.MarketShock);

        var later = month.AddMonths(2);
        var renewed = state with
        {
            NuclearAffairs = again,
            Disputes = [dispute with { WarSince = later, ActiveWarId = "renewed" }],
            Occupations = [.. occupied.Select(o => o with { WarId = "renewed", Since = later })]
        };
        var history = model.Close(renewed, governments, later, events).Reports!.Value;
        Assert.Equal([month, later], history.Where(r => r.UsedBy == "USA").Select(r => r.WarSince));
    }
}
