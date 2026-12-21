using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MicrostateLimitsUseTheWholeCountryAndShareSpaceAcrossCoalitions()
    {
        CountryDefinition Country(string id) => Scenario.Countries.Single(c => c.Id == id);
        var city = Country("VAT").Regions.Single();
        Assert.Equal(.44, city.AreaKm2);
        foreach (var id in new[] { "VAT", "MCO", "SMR", "AND", "LIE", "TUV" })
            Assert.True(Microstates.Includes(Country(id)));
        Assert.False(Microstates.Includes(Country("ITA") with { Regions = Country("ITA").Regions.Add(city) }));
        Assert.False(Microstates.Includes(Country("VAT") with { Regions = [city with { AreaKm2 = 1200 }] }));
        var forces = new WorldEngine(Scenario).Create().Security!.Defense.ToDictionary(f => f.CountryId);
        Assert.Equal(0, forces["VAT"].Reserves);
        Assert.Equal(100, forces["VAT"].ActivePersonnel);
        Assert.True(Scenario.Security!.Defense.Single(d => d.CountryId == "VAT").ProtectiveGuard);
        foreach (var id in new[] { "AND", "LIE" }) Assert.Equal(0, forces[id].ActivePersonnel);
        var requests = new ParticipationRequest[]
        {
            new("b", city.Id, "ITA", ConflictSide.B, .1, 50),
            new("b", city.Id, "FRA", ConflictSide.B, .1, 50),
            new("b", city.Id, "VAT", ConflictSide.A, .1, 50)
        };
        var scaled = Microstates.Limit(city, "VAT", requests, forces).ToArray();
        var cap = Microstates.Capacity(city);
        Assert.InRange(scaled.Where(p => p.Side == ConflictSide.B).Sum(p =>
            p.Commitment * forces[p.CountryId].ActivePersonnel!.Value), cap - 1.01, cap + .01);
        Assert.Equal(.75, scaled.Single(p => p.CountryId == "VAT").Commitment);
        var none = Microstates.Limit(city, "AND", [requests[2] with { CountryId = "AND" }], forces).Single();
        Assert.Equal(0, none.Commitment);
    }

    [Fact]
    public void MicrostateNeedsSustainedOccupationAndLossOfTheLastRearArea()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "ITA", "SMR", null);
        var state = world.Security!;
        var war = WorldEngine.Pair(Scenario, state, "ITA", "SMR")!;
        var regions = Scenario.Countries.Single(c => c.Id == "SMR").Regions;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var fields = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var lost = regions.Select(r => new RegionalOccupation(r.Id, "SMR", "ITA", war.Id,
            war.ActiveWarId!, war.Battles[0].Id, world.Date)).ToImmutableArray();
        var closed = war with { Battles = [war.Battles[0] with { ClosedOn = world.Date }] };
        DisputeState Review(DisputeState d, ImmutableArray<RegionalOccupation> zones, int day) =>
            fields.ReviewCommand(d, state with { Occupations = zones }, null, countries, forces, world.Date.AddDays(day), events);
        Assert.Null(Review(closed, lost, 6).Surrender);
        Assert.Null(Review(closed, lost.RemoveAt(0), 14).Surrender);
        Assert.Null(Review(war, lost, 14).Surrender);
        var talks = Review(closed, lost, 14);
        Assert.NotNull(talks.Surrender);
        Assert.Null(Review(talks, lost.SetItem(0, lost[0] with { Disrupted = true }), 21).Surrender);
        Assert.Equal(world.Date.AddDays(21), Review(talks, lost, 21).Surrender?.SignedOn);
    }

    [Fact]
    public void MicrostateWarEndsWithMonitoredWithdrawalAndNoAnnexation()
    {
        var scenario = Scenario with { EventSeed = 2000 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "ITA", "VAT", null);
        DisputeState War() => WorldEngine.Pair(scenario, world.Security!, "ITA", "VAT")!;
        var id = War().Id;
        var region = scenario.Countries.Single(c => c.Id == "VAT").Regions.Single();
        var cap = Microstates.Capacity(region);
        DateOnly? withdrawal = null;
        var consulted = false;
        var garrison = false;
        var opposed = false;
        for (var i = 0; i < 75; i++)
        {
            world = engine.Advance(world, true);
            var security = world.Security!;
            var war = War();
            var battle = war.Battles.Single();
            var deployed = security.Defense.Single(f => f.CountryId == "ITA").Composition!.Formations ?? [];
            var assigned = deployed.Where(g => g.Mission?.BattleId == battle.Id).Sum(g => g.Personnel);
            Assert.InRange(assigned, 0, cap);
            if (battle.Line is { } line && line.On == world.Date)
            {
                Assert.True(line.LimitedTheatre);
                opposed |= line.Right.Engaged > 0 && line.Left.Engaged > 0;
            }
            var zone = security.Occupations?.FirstOrDefault(o => o.DisputeId == id);
            if (zone != null)
            {
                Assert.Equal("VAT", zone.Sovereign);
                Assert.Null(zone.CessionOn);
                withdrawal ??= zone.WithdrawalOn;
                garrison |= assigned > 0 && assigned <= (cap + 4) / 5 && war.PeaceOn != null;
            }
            if (withdrawal <= world.Date)
            {
                Assert.Null(zone);
                Assert.Equal(0, assigned);
            }
            consulted |= world.Organizations?.Actions.Any(a => a.Body == "UN" && a.Country == "ITA" &&
                a.Partner == "VAT" && a.Decision == "Emergency consultations") == true;
            Assert.InRange((world.International?.Missions ?? []).Where(m => m.Host == "VAT" && m.Kind == "peace")
                .Sum(m => m.Personnel), 0, cap / 10);
        }
        Assert.True(opposed && consulted && garrison);
        var result = War();
        Assert.NotNull(result.PeaceOn);
        Assert.Equal(result.PeaceOn, result.Surrender?.SignedOn);
        Assert.Equal(1d, result.Surrender!.TerritoryLost);
        Assert.Equal(result.PeaceOn.Value.AddDays(30), withdrawal);
        Assert.True(withdrawal < world.Date);
        Assert.InRange(result.Chronicle!.CostUsd, .001, 1);
        Assert.True(result.Chronicle.Agreement is { Observers: true, Payer: null, ReparationsUsd: 0 });
        Assert.DoesNotContain(world.Security!.StrategicHistory ?? [], r => r.Incident.DisputeId == id);
        Assert.DoesNotContain(world.Security.Administration ?? [], a => a.RegionId == region.Id && a.Administrator != "VAT");
        Assert.True(world.Countries.Single(c => c.Id == "VAT").Institutions!.HasState);
    }
}
