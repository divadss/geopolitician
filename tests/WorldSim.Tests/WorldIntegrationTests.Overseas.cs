using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OverseasCommandStartsWithTheWarAndAddsPartnersOnlyOnTheirEntryDate()
    {
        var world = February.Value;
        var date = world.Date;
        var calendar = new OverseasCalendar(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = new DisputeState("joint", "Joint", "USA", "BRA", "", "", 0, 0,
            date, null, null, "", [], Initiator: "USA",
            Partners: [new("GBR", "USA", "USA", date.AddDays(1), "test", true)]);
        DisputeState Link(DisputeState current, int offset) =>
            Assert.Single(calendar.Link([current], world.Security!, date.AddDays(offset), events));
        Assert.Null(Link(war, -1).Campaign);
        var today = Link(war, 0);
        Assert.Equal("USA", Assert.Single(today.Campaign!.Initiators));
        var tomorrow = Link(today, 1);
        Assert.Collection(tomorrow.Campaign!.Initiators, first => Assert.Equal("USA", first),
            second => Assert.Equal("GBR", second));
        var withdrawn = tomorrow with { Partners = [tomorrow.Partners!.Value[0] with { LeftOn = date.AddDays(2) }] };
        Assert.Equal("USA", Assert.Single(Link(withdrawn, 2).Campaign!.Initiators));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AShipEncounterNeedsTwoAvailableCrewsAndExcludesAnAirliftedAlly(bool crewAvailable)
    {
        var world = February.Value;
        var date = world.Date;
        var id = Enumerable.Range(0, 1000).Select(i => "landing-" + i).First(key =>
            RandomEventCalendar.Sample(Scenario.EventSeed, date, "overseas-contact", key) < .16);
        var campaign = new OverseasCampaign(id, "BRA", ["USA"], ["GBR"], []);
        var war = new DisputeState("joint", "Joint", "USA", "BRA", "", "", 0, 0, date.AddDays(-1), null, null,
            "", [], Initiator: "USA", Campaign: campaign, Partners: [new("GBR", "BRA", "BRA", date, "test", true)]);
        var forces = world.Security!.Defense.Where(f => f.CountryId is "USA" or "BRA" or "GBR").ToDictionary(f => f.CountryId);
        foreach (var (country, force) in forces.ToArray())
        {
            var group = new ArmyFormation("column", "front", MilitaryBranch.Land, 1000,
                Mission: new(id, "front", true, new(country == "GBR" ? "airport" : "port", "base", 0, 1000, 0)));
            var crew = new ArmyFormation("crew", "home", MilitaryBranch.Navy, 1000,
                RestUntil: country == "BRA" && !crewAvailable ? date.AddDays(1) : null);
            forces[country] = force with
            {
                Governance = null,
                DeploymentSupply = null,
                Composition = force.Composition! with { Formations = [crew, group] }
            };
        }
        var active = new HashSet<string>();
        var next = new OverseasCalendar(Scenario).Contact([war], forces, date, active, ImmutableArray.CreateBuilder<WorldEvent>());
        var encounter = Assert.Single(next).Campaign!;
        Assert.Equal(crewAvailable ? 1 : 0, encounter.MaritimeDays);
        Assert.Equal(crewAvailable ? 0 : 1, encounter.ExpeditionGroundDays);
        Assert.Equal(0, encounter.AirDays);
        Assert.Contains("USA", encounter.Engaged);
        Assert.Contains("BRA", encounter.Engaged);
        Assert.Equal(!crewAvailable, encounter.Engaged.Contains("GBR"));
        Assert.True(active.SetEquals(encounter.Engaged));
    }

    [Fact]
    public void TransportedInfantryFightingOnLandLeavesTheAirWingFreeForAnotherWar()
    {
        var world = February.Value;
        var date = world.Date;
        var forces = world.Security!.Defense.Where(f => f.CountryId is "FRA" or "DEU" or "USA").ToDictionary(f => f.CountryId);
        double Roll(string key, string kind) => RandomEventCalendar.Sample(Scenario.EventSeed, date, kind, key);
        var land = Enumerable.Range(0, 1000).Select(i => "army-" + i).First(key =>
            Roll(key, "overseas-contact") < .16 && Roll(key, "patrol-priority") < .5);
        var air = Enumerable.Range(0, 1000).Select(i => "flight-" + i).First(key =>
            Roll(key, "remote-engagement") > .88 && Roll(key, "patrol-priority") > .5);
        foreach (var country in new[] { "USA", "FRA" })
        {
            var force = forces[country];
            var roster = force.Composition!;
            var column = new ArmyFormation("column", "front", MilitaryBranch.Land, 1000,
                Mission: new(land, "front", true, new("airport", "departure", 0, 1000, 0)));
            forces[country] = force with
            {
                Governance = null,
                Composition = roster with { Formations = [.. ArmyFormations.For(roster), column] }
            };
        }
        var first = new DisputeState("army", "Army", "USA", "FRA", "", "", 0, 0, date.AddDays(-1), null, null,
            "", [], Initiator: "USA", Campaign: new(land, "FRA", ["USA"], [], []));
        var second = new DisputeState("flight", "Flight", "FRA", "DEU", "", "", 0, 0, date.AddDays(-1), null, null,
            "", [], Initiator: "FRA", Campaign: new(air, "DEU", ["FRA"], [], []) { Destination = "DE-BW" });
        var next = new OverseasCalendar(Scenario).Contact([first, second], forces, date, [], ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal(1, next[0].Campaign!.ExpeditionGroundDays);
        Assert.Equal(0, next[0].Campaign!.AirDays);
        Assert.Equal(1, next[1].Campaign!.AirDays);
    }

    [Fact]
    public void JointOverseasWarUsesRealTransportAndOneRegionalLedger()
    {
        var scenario = Scenario with { EventSeed = 17 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        DisputeState War() => WorldEngine.Pair(scenario, world.Security!, "RUS", "USA")!;
        var start = War();
        // This draw puts the initiator below the threshold for a major objective.
        var assessment = new WarStrategyCalendar(scenario).Assessment("RUS", "USA",
            OverseasCalendar.CanLift(scenario, "RUS"), world.Security!,
            world.Security!.Defense.ToDictionary(f => f.CountryId), world.Date);
        Assert.True(assessment < 22);
        Assert.Equal("Limited action", start.Chronicle!.Strategy!.Members.Single(m => m.Country == "RUS").Primary.Goal);
        var joined = start with { Partners = [new("CHN", "RUS", "RUS", world.Date, "Diplomatic agreement", true)] };
        world = world with
        {
            Security = IntelligenceCalendar.OnDeclaration(world.Security! with
            { Disputes = world.Security.Disputes.Replace(start, joined) }, world.Date)
        };
        var opposed = false;
        var landingDays = 0;
        for (var i = 0; i < 80; i++)
        {
            world = engine.Advance(world, true);
            var war = War();
            var campaign = war.Campaign!;
            Assert.Contains("CHN", campaign.Initiators);
            Assert.NotNull(campaign.Theatre);
            if (i == 0)
            {
                var joint = Assert.Single(campaign.Commands ?? []);
                Assert.Equal("CHN", joint.Country);
                Assert.NotEqual(campaign.Theatre.Coast, joint.Theatre.Coast);
                Assert.DoesNotContain("CHN", campaign.ForMember("RUS").Initiators);
                Assert.Equal(campaign.Id, campaign.ForMember("CHN").Id);
            }
            var defenders = campaign.Allies.Append(campaign.Defender).ToHashSet();
            // The first opposed landing can be led by a partner on a separate coast.
            foreach (var operation in campaign.Initiators.SelectMany(campaign.Operations)
                .Where(o => o.LandingBattle != null).DistinctBy(o => o.LandingBattle))
            {
                landingDays = Math.Max(landingDays, operation.LandingDays);
                var beach = war.Battles.Single(b => b.Id == operation.LandingBattle);
                Assert.Equal(operation.Theatre!.Coast, beach.RegionId);
                var landed = world.Security!.Defense.SelectMany(f => (f.Composition?.Formations ?? [])
                    .Where(g => g.Mission?.Lift?.LandingBattle == beach.Id).Select(g => (f.CountryId, Group: g))).ToArray();
                Assert.All(landed, x =>
                {
                    var lift = x.Group.Mission!.Lift!;
                    Assert.False(lift.Returning);
                    if (lift.Mode == "port")
                    {
                        // Island relief knows its destination before embarkation. It must not fight in transit.
                        if (lift.Arrived) return;
                        Assert.Equal("USA", x.CountryId);
                        Assert.Equal("relief/" + beach.Id, x.Group.Mission.BattleId);
                        Assert.DoesNotContain(beach.Line?.Right.Report?.Units ?? [],
                            u => u.Formation == x.Group.Id && u.Present > 0);
                    }
                    else
                    {
                        Assert.Contains(x.CountryId, defenders);
                        Assert.Equal("airport", lift.Mode);
                        Assert.Contains(scenario.CivilTransport!.Terminals, t => t.Id == lift.ReceivingTerminal &&
                            t.Mode == "airport" && t.RegionId == (lift.Onward is { IsEmpty: false } route ? route[0] : beach.RegionId));
                    }
                });
                var cap = Microstates.Capacity(scenario.Countries.Single(c => c.Id == "USA").Regions.Single(r => r.Id == beach.RegionId));
                var maximum = OverseasCalendar.Perimeter(cap, operation.LandingDays - operation.Theatre!.PriorLandingDays, 1, 1, false);
                var ashore = landed.Where(x => campaign.Initiators.Contains(x.CountryId) && x.Group.Mission!.Lift!.Arrived);
                Assert.InRange(ashore.Sum(x => x.Group.Personnel), 1, maximum);
                opposed |= beach.Line is { Unopposed: false, Left.Engaged: > 0, Right.Engaged: > 0 };
            }
        }
        var ledger = War().Chronicle!.Strategy!;
        Assert.Contains(ledger.Members, m => m.Country == "RUS" && m.Primary.Goal == "Limited action" && m.Revisions == 0);
        Assert.Contains(ledger.Members, m => m.Country == "CHN" && m.Primary.Goal == "Maritime dominance");
        Assert.Contains(ledger.Members, m => m.Country == "USA" && m.Primary.Goal == "Defend territory");
        Assert.False(ledger.Accepted);
        Assert.Equal(War().Chronicle!.ServiceDeaths, ledger.Members.Sum(m => m.Killed));
        Assert.Equal(War().Chronicle!.CostUsd, ledger.Members.Sum(m => m.CostUsd), 6);
        Assert.True(ledger.Members.Sum(m => m.ShipsSunk) > 0);
        Assert.True(ledger.Members.Sum(m => m.AircraftLost) > 0);
        Assert.All(ledger.Members, m => Assert.InRange(m.NavyDeaths + m.AirDeaths, 0, m.Killed));
        Assert.True(opposed);
        Assert.True(landingDays > 0);
        // Long-range raids and carrier strikes are recorded below. In this
        // theatre the two sides lack overlapping land-based fighter patrols.
        Assert.True(War().Campaign!.MaritimeDays > 0);
        Assert.Equal(0, War().Campaign!.AirDays);
        Assert.True(War().Chronicle is { ServiceDeaths: > 0, FrontDays: > 0 });
        var raids = (world.Security!.StrategicHistory ?? []).Where(r => r.Incident.DisputeId == War().Id).ToArray();
        Assert.Contains(raids, r => r.Incident.CountryId == "USA");
        Assert.Contains(raids, r => r.AirRaid != null);
        Assert.Contains(raids, r => (r.AirRaid ?? r.MissileFlight)?.Engagements?.Any(e =>
            e.Source == InterceptionSource.AirDefense) == true);
        Assert.All(raids, r =>
        {
            var flight = r.AirRaid ?? r.MissileFlight!;
            Assert.Equal(flight.Committed, flight.Intercepted + flight.Reached);
        });
        Assert.Contains(raids, r => r.MissileFlight != null && r.Incident.ReserveRegionId == null);
    }

    [Fact]
    public void OverseasLossesNeverConsumeTheSameLandingPartyOrPassengersInTransit()
    {
        ArmyFormation Unit(string id, int remaining, string? battle = null) =>
            new(id, "home", MilitaryBranch.Land, 100,
                Mission: new("joint", battle == null ? "home" : "coast", false,
                    new("port", "dock", 25, 125, remaining) { LandingBattle = battle }));
        var units = ImmutableArray.Create(Unit("escort", 0), Unit("landed", 0, "beach"), Unit("outbound", 5)).ToBuilder();
        Assert.Equal(100, ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land, "", 500, false, campaign: "joint"));
        Assert.Equal(100, ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land, "coast", 500, false,
            fieldBattles: ["beach"]));
        Assert.Equal("outbound", Assert.Single(units).Id);
    }

    [Fact]
    public void OverseasContactAloneDoesNotDamageResidentsAndAConfirmedRaidIsLocal()
    {
        var world = February.Value;
        var date = world.Date.AddDays(1);
        var region = Scenario.Countries.Single(c => c.Id == "USA").Regions.MaxBy(r => r.Population)!.Id;
        var campaign = new OverseasCampaign("joint", "USA", ["RUS"], [], ["USA", "RUS"]) { Theatre = new(region), AirDays = 1 };
        var war = new DisputeState("joint", "Joint", "RUS", "USA", "", "", 0, 0,
            world.Date, null, null, "", [], Initiator: "RUS", Campaign: campaign);
        var state = world.Security! with
        {
            Disputes = [war],
            CivilConflicts = [],
            BattleUpdates = [],
            CivilianImpacts = [],
            CivilianCasualties = [],
            Displacement = [],
            StrategicHistory = []
        };
        var impacts = new ConflictImpacts(Scenario, Scenario.Security!.CivilianImpacts!.Value);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        Assert.Empty(impacts.Accumulate(state, date, null, events, state).CivilianImpacts!.Value);
        var incident = new StrategicIncident("naval", date, war.Id, "RUS", region, StrategicIncidentKind.Bombardment);
        SecurityState Strike(int hits) => impacts.Accumulate(state with
        {
            StrategicHistory = [new(incident, incident.Id, MissileFlight: new(1, 1 - hits, 35))]
        }, date, null, events, state);
        Assert.DoesNotContain(Strike(0).CivilianImpacts!.Value, x => x.WeightedDays > 0);
        var result = Assert.Single(Strike(1).CivilianImpacts!.Value);
        Assert.Equal(region, result.RegionId);
        Assert.Equal("sea", Assert.Single(result.Reports!.Value).Source);
    }
}
