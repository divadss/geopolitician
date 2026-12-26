using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ConflictMechanicsExpiryDoesNotCreateATreatyOrReparations()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "CHN", "PHL", null);
        var state = world.Security!;
        var d = WorldEngine.Pair(Scenario, state, "CHN", "PHL")!;
        var idle = d with
        {
            Chronicle = new(null, null, "Mobilization", 0, 0, 0, 0, 0, 0, 20, [], [],
            QuietDays: 180, LastSeaContact: world.Date.AddDays(181))
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = world.Date.AddDays(182);
        // A lapse needs evidence of failed talks and a week of withdrawal.
        // Advancing the clock alone must never expire a productive deployment.
        var viability = new CampaignViability(Scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var talks = viability.Advance([idle], state, countries, forces, date.AddDays(-90), events).Single();
        Assert.NotNull(talks.Chronicle!.Operation!.Talks);
        var withdrawing = viability.Advance([talks], state, countries, forces, date.AddDays(-7), events).Single();
        var decision = withdrawing.Chronicle!.Operation!;
        Assert.NotNull(decision.StandDown);
        Assert.False(CampaignViability.Expired(decision, date.AddDays(-1)));
        var next = new SecuritySimulation(Scenario, Scenario.Security!).Advance(
            state with { Disputes = state.Disputes.Replace(d, withdrawing) }, world.Countries, date, events);
        var ended = WorldEngine.Pair(Scenario, next, "CHN", "PHL")!;
        Assert.Equal(date, ended.PeaceOn);
        Assert.Equal(SecuritySimulation.ExpiredMandate, ended.Decision);
        Assert.Null(ended.Chronicle?.Agreement);
        Assert.Contains(events, e => e.Type == "war_mandate_expired");
    }

    [Fact]
    public void ConflictMechanicsSaveRegionalStateAndCoverBothDiplomaticDirections()
    {
        var world = new WorldEngine(Scenario).Create();
        var geo = world.Security!.Geopolitics!;
        var saved = JsonSerializer.Deserialize<GeopoliticalState>(JsonSerializer.Serialize(geo))!;
        Assert.Equal(ConflictArea.World2000.Length, geo.Areas.Length);
        Assert.Equal(geo.Areas.ToArray(), saved.Areas.ToArray());
        Assert.Equal(geo.Organizations.ToArray(), saved.Organizations.ToArray());
        Assert.Contains(saved.Areas, a => a.Kind == "EEZ" && a.FirstControl == 50);
        Assert.Contains(saved.Areas, a => a.Kind == "Water" && a.Share < 1);
        Assert.Contains(saved.Areas, a => a.Name == "Gaza");
        Assert.Contains(saved.Organizations, g => g.Id == "hamas" && g.Host == "PSX" &&
            g.Patron == "IRN" && g.FundingUsd == 0);
        Assert.Empty(saved.Incidents);
        var links = Scenario.Security!.OpeningRelationships!;
        foreach (var country in Scenario.Countries)
        {
            var rows = links[country.Id];
            Assert.Equal(Scenario.Countries.Length - 1, rows.DistinctBy(r => r.PartnerId).Count());
            foreach (var row in rows)
            {
                Assert.NotEqual(country.Id, row.PartnerId);
                Assert.InRange(row.TowardPartner, -100, 100);
                Assert.Equal(row.FromPartner, links[row.PartnerId].Single(r => r.PartnerId == country.Id).TowardPartner);
            }
        }
    }

    [Theory]
    [InlineData("CHN", "TWN", "TWN")]
    [InlineData("USA", "IRQ", "IQ-BA")]
    [InlineData("CHN", "IND", "IN-AR")]
    [InlineData("AZE", "ARM", "AZ-XA")]
    public void ConflictMechanicsChooseFrontForTheInitiator(string attacker, string defender, string focus)
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), attacker, defender, null);
        var d = WorldEngine.Pair(Scenario, world.Security!, attacker, defender)!;
        Assert.Equal(focus, Assert.Single(d.Battles).RegionId);
        if (attacker == "AZE") Assert.Equal(focus, WarStrategyCalendar.Target(d, attacker));
    }

    [Theory]
    [InlineData("TWN")]
    [InlineData("PHL")]
    public void ConflictMechanicsRequireTransportBeforeLandingAndKeepMaritimeDisputesAtSea(string other)
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "CHN", other, null);
        var inTransit = false;
        for (int day = 0; day < 110; day++)
        {
            world = engine.Advance(world, true);
            var d = WorldEngine.Pair(Scenario, world.Security!, "CHN", other)!;
            if (other == "PHL")
            {
                Assert.Empty(d.Battles);
                if (d.Campaign is not { MaritimeDays: > 0 } sea) continue;
                Assert.Equal("Maritime", sea.Operation);
                Assert.Equal(0, sea.LandingDays);
                Assert.NotNull(d.Chronicle?.FirstContact);
                return;
            }
            if (d.Campaign is not { LandingBattle: not null } campaign) continue;
            var roster = world.Security!.Defense.Single(f => f.CountryId == "CHN").Composition!;
            var lifts = ArmyFormations.For(roster).Select(g => g.Mission?.Lift)
                .Where(l => l?.LandingBattle == campaign.LandingBattle).ToArray();
            if (lifts.Any(l => l is { Arrived: false, Returning: false })) inTransit = true;
            if (campaign.LandingDays == 0) continue;
            Assert.True(inTransit);
            Assert.Contains(lifts, l => l!.Arrived);
            Assert.Contains(d.Battles, b => b.Id == campaign.LandingBattle && b.ActiveDays > 0);
            return;
        }
        Assert.Fail("No contact in the controlled campaign.");
    }

    [Fact]
    public void ConflictMechanicsTransitDependsOnAnActiveNeighbouringStationAgreement()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "USA", "IRQ", null);
        var state = world.Security!;
        var d = WorldEngine.Pair(Scenario, state, "USA", "IRQ")!;
        var battle = Assert.Single(d.Battles) with { Suspended = true };
        var owners = ArmyFormations.RegionOwners(Scenario);
        var neighbour = Scenario.Security!.FormationNetwork!.Links.Where(l => !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
            .First(l => l.Item1 == battle.RegionId && owners[l.Item2] is not ("USA" or "IRQ")).Item2;
        var date = world.Date.AddDays(15);
        var station = new StationAgreement("USA", owners[neighbour], neighbour, world.Date, date, "Test", null, 80, 0);
        state = state with { Stations = state.Stations! with { Agreements = [station] } };
        var calendar = new OverseasCalendar(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var linked = calendar.Link([d with { Battles = [battle] }], state, date.AddDays(-1), events);
        Assert.Equal(owners[neighbour], linked.Single().Campaign?.StagingCountry);
        Assert.Equal("Transit", linked.Single().Campaign?.Operation);
        var expired = calendar.Link(linked, state, date, events);
        Assert.Null(expired.Single().Campaign?.StagingCountry);
        Assert.NotEqual("Transit", expired.Single().Campaign?.Operation);
    }

    [Fact]
    public void ConflictMechanicsDoNotOccupyAnEntireRegionForAPartialClaim()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "ARM", "AZE", null);
        var state = world.Security!;
        var d = WorldEngine.Pair(Scenario, state, "ARM", "AZE")!;
        var closed = d with
        {
            Battles = [Assert.Single(d.Battles) with {
            Score = d.SideA == "ARM" ? 100 : -100, ActiveDays = 30, ClosedOn = world.Date.AddDays(30) }]
        };
        state = state with { Disputes = state.Disputes.Replace(d, closed) };
        var control = new TerritorialControl(ArmyFormations.RegionOwners(Scenario),
            Scenario.Security!.Disputes.ToDictionary(x => x.Id));
        var after = control.Advance(state, world.Date.AddDays(31), ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.DoesNotContain(after.Occupations ?? [], o => o.RegionId == "AZ-XA");
        Assert.DoesNotContain(after.Administration ?? [], a => a.RegionId == "AZ-XA" && a.Administrator == "ARM");
    }

    [Fact]
    public void ConflictMechanicsFaithAloneIsNeutralAndEmergencyCareIsFundedOnce()
    {
        var world = February.Value;
        var calendar = new RegionalConflictCalendar(Scenario);
        var india = world.Countries.Single(c => c.Id == "IND");
        var practice = india.Institutions!.Practice;
        CountryState Rights(double rights) => india with
        {
            Institutions = india.Institutions with
            {
                Practice = practice with { Axes = practice.Axes with { CivilLiberties = rights } }
            }
        };
        Assert.Equal(0, calendar.ReligiousRightsPressure(Rights(10), "PAK", 0));
        Assert.Equal(0, calendar.ReligiousRightsPressure(Rights(70), "PAK", 1));
        Assert.True(calendar.ReligiousRightsPressure(Rights(10), "PAK", 1) > 0);

        var engine = new WorldEngine(Scenario);
        var geo = world.Security!.Geopolitics! with
        {
            Organizations = [],
            Protection = [new("LKA", "LK-41", 4, "Civilian protection crisis", "USA", world.Date, 500)]
        };
        world = world with
        {
            Security = world.Security with { Geopolitics = geo },
            Countries = [.. world.Countries
            .Select(c => c.Id == "USA" ? c with { Budget = c.Budget! with { Cash = 100000 } } : c)]
        };
        var closed = engine.CloseRegionalIncidents(world);
        Assert.Equal(1, Assert.Single(closed.Security!.Geopolitics!.Protection).ReliefUsd);
        Assert.Equal(99999, engine.CloseRegionalIncidents(closed).Countries.Single(c => c.Id == "USA").Budget!.Cash);
    }

    [Fact]
    public void ConflictMechanicsOnlyAttributeProxyActivityToAnActualPayer()
    {
        var world = February.Value;
        var geo = world.Security!.Geopolitics!;
        var g = geo.Organizations.Single(o => o.Id == "hezbollah") with
        { Patron = "IRN", QuietMonths = 4, Strength = 80, FundingUsd = 0 };
        var engine = new WorldEngine(Scenario);
        world = world with
        {
            Countries = [.. world.Countries.Select(c => c.Id == "IRN"
            ? c with { Budget = c.Budget! with { Cash = 10000000 } } : c)],
            Security = world.Security with { Geopolitics = geo with { Organizations = [g], Incidents = [] } }
        };
        var paid = engine.CloseRegionalIncidents(world);
        Assert.True(paid.Countries.Single(c => c.Id == "IRN").Budget!.Cash < 10000000);
        Assert.True(paid.Security!.Geopolitics!.Organizations.Single().FundingUsd > 0);
        var date = world.Date.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "armed-incident", g.Id) < .005);
        var calendar = new RegionalConflictCalendar(Scenario with { EventSeed = seed });
        GeopoliticalState Review(WorldState state) => calendar.Review(geo, state.Security!,
            state.Countries.ToDictionary(c => c.Id), state.Security!.Defense.ToDictionary(f => f.CountryId),
            date, TerritorialOrder.Empty, null, [], (_, _) => -50, (_, _) => false,
            ImmutableArray.CreateBuilder<WorldEvent>());
        var unpaid = Review(world);
        Assert.Contains(unpaid.Incidents, i => i.Cause == "Terrorist incident");
        Assert.DoesNotContain(unpaid.Incidents, i => i.Cause == "Proxy conflict");
        Assert.Contains(Review(paid).Incidents, i => i.Cause == "Proxy conflict" && i.Second == "IRN");
    }

    [Fact]
    public void ConflictMechanicsCivilianLossesRequireDeliberatePersecutionToChangeStage()
    {
        var world = February.Value;
        var date = world.Date.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "persecution-policy", "LK-41") < .025);
        var calendar = new RegionalConflictCalendar(Scenario with { EventSeed = seed });
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var host = countries["LKA"];
        var practice = host.Institutions!.Practice;
        var geo = world.Security.Geopolitics! with
        {
            Protection =
            [new("LKA", "LK-41", 5, "Targeted persecution", "USA", date.AddMonths(-5), 500)]
        };
        var civil = new DisputeState("local", "Local", "LKA", "LKA", "", "", 0, 0, date.AddMonths(-6),
            null, null, "", [new("test", "LK-41", "LKA", date.AddMonths(-6), 0, 45, 0, 0, [])],
            DomesticOpposition: new("test", "Local", 50, 50, ""),
            Chronicle: new(date.AddMonths(-6), date, "Active", 180, 45, 50, 1, 0, 0, 0, [], [], CivilDeaths: 600));
        var state = world.Security with { Geopolitics = geo, Disputes = [civil] };
        var order = TerritorialOrder.Empty with
        {
            Movements = [new("local", "LKA", "LK-41", "Local",
            .8, .91, .72, .7, .3, 80, 0, 80, 3, "Insurgency", null, 0, 0, 0)]
        };
        GeopoliticalState Review(double rights)
        {
            countries["LKA"] = host with
            {
                Institutions = host.Institutions with
                {
                    Practice = practice with { Axes = practice.Axes with { CivilLiberties = rights } }
                }
            };
            return calendar.Review(geo, state, countries, forces, date, order, null, [],
                (_, _) => 0, (_, _) => false, ImmutableArray.CreateBuilder<WorldEvent>());
        }
        Assert.Equal("Civilian protection crisis", Assert.Single(Review(80).Protection).Stage);
        var targeted = Review(10);
        Assert.Equal("Genocidal campaign", Assert.Single(targeted.Protection).Stage);
        Assert.Contains(targeted.Incidents, i => i.Cause == "Humanitarian intervention" && i.Second == "LKA");
    }
}
