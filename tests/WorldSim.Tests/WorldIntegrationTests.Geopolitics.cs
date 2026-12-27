using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OnlyUsableOccupiedPostsGiveTheirGuestPoliticalInfluence()
    {
        var date = Scenario.Start.AddMonths(1);
        var calendar = new GeopoliticalCalendar(Scenario, Scenario.Security!);
        var first = new Station("north", "USA", "DE-NW", "DEU", MilitaryBranch.Land,
            300, 100, 0, .5, "Active", true, 0, 0, 0, 60, []);
        var second = first with { Id = "south", Region = "DE-BY", Branch = MilitaryBranch.Air };
        var permit = new StationAgreement(first.Country, first.Host, first.Region, Scenario.Start,
            date.AddYears(1), "test", null, 60, 0);
        var air = permit with { Region = second.Region };
        var book = new StationRegister([first, second], [permit, air], []);
        var state = new SecurityState([], [], Stations: book);
        var key = (permit.Guest, permit.Host);
        var full = calendar.BaseValues(state, date)[key];
        Assert.Equal([first.Region, second.Region], full.Regions);
        var limited = state with { Stations = book with { Agreements = [permit with { Until = date }, air, air] } };
        var remaining = calendar.BaseValues(limited, date)[key];
        Assert.Equal([second.Region], remaining.Regions);
        Assert.True(remaining.Influence > 0 && remaining.Influence < full.Influence);
        Assert.Equal(remaining.Influence,
            calendar.BaseValues(state with { Stations = book with { Agreements = [air] } }, date)[key].Influence);
        Assert.Empty(calendar.BaseValues(limited with
        {
            Occupations = [new(second.Region, first.Host, "FRA", "war", "episode", "battle", date)]
        }, date));
        Assert.Empty(calendar.BaseValues(state with
        {
            Stations = book with { Agreements = [permit with { Ended = date }, air with { Air = false }] }
        }, date));
        Assert.Empty(calendar.BaseValues(state with
        {
            Disputes = [new("war", "War", first.Country, first.Host, "", "", 0, 0, date, null, null, "", [])]
        }, date));
    }

    [Fact]
    public void LocalControlFollowsTheFightingPairInsideACoalition()
    {
        var date = new DateOnly(2000, 3, 1);
        var area = new ConflictArea("C", "D", "border", "Valley", "Territory", .4);
        var guard = SuppliedLine();
        var line = new FieldFront(date, "Holding", 0, 100, .1, 1, .2, .8, guard, guard,
            [new(.25, .5, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", area.Region, "D", date, 12, 1, 0, 0, [0],
            LocalParties: new("D", "C"))
        { Line = line };
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "",
            [battle, battle with { Id = "other", LocalParties = new("A", "C"), Line = null }],
            Partners: [new("C", "B", "B", date, "", true), new("D", "A", "A", date, "", true)]);
        double? Control(DisputeState conflict, ConflictArea claim) =>
            RegionalConflictCalendar.FieldControl(claim, [conflict], date, 60);
        Assert.Equal(50d, Control(war, area));
        Assert.Equal(25d, Control(war, area with { First = "D", Second = "C" }));
        Assert.Equal(48d, Control(war with { Battles = [battle with { Line = null }] }, area));
        Assert.Null(Control(war, area with { First = "A", Second = "B" }));
        Assert.Null(Control(war with { PeaceOn = date }, area));
        Assert.Null(Control(war with { Battles = [battle with { ActiveDays = 0 }] }, area));
        Assert.Null(Control(war with { Battles = [battle with { OpenedOn = date.AddDays(1) }] }, area));
    }

    [Fact]
    public void GeopoliticsUsesWorldInterestsWithoutSchedulingWars()
    {
        var world = February.Value;
        var security = world.Security!;
        var geo = security.Geopolitics!;
        Assert.Equal(world.Date, geo.ReviewedOn);
        Assert.True(geo.Policies.Length >= 185);
        Assert.Contains(geo.Policies, p => p.Country == "USA" && p.MajorPower);
        Assert.Contains(geo.Policies, p => p.Country == "PLW" && p.Partner == "USA");
        Assert.All(geo.Policies, p => Assert.NotEqual(p.Country, p.Partner));
        Assert.All(HistoricalInterest.World2000, h =>
        {
            var owner = Scenario.Countries.Single(c => c.Regions.Any(r => r.Id == h.Region));
            Assert.Contains(security.Disputes, d => BilateralDiplomacy.Key(d.SideA, d.SideB) == BilateralDiplomacy.Key(h.Actor, owner.Id));
        });
        foreach (var (a, b) in new[] { ("CHN", "TWN"), ("VEN", "GUY"), ("MAR", "ESP"), ("IND", "PAK") })
            Assert.Contains(geo.Rivalries, r => r.Actor == a && r.Target == b && r.Claim > 0);
        var blackSea = geo.Rivalries.Single(r => r.Actor == "RUS" && r.Target == "UKR");
        Assert.Equal(0, blackSea.Claim);
        Assert.True(blackSea.BaseValue > 0);
        Assert.Equal(0, blackSea.HybridMonths);
        Assert.DoesNotContain(security.Disputes, d => d.Involves("RUS") && d.Involves("UKR") && d.WarSince != null);
        var replay = JsonSerializer.Deserialize<GeopoliticalState>(JsonSerializer.Serialize(geo))!;
        Assert.Equal(geo.Policies.ToArray(), replay.Policies.ToArray());
        Assert.Equal(geo.Rivalries.ToArray(), replay.Rivalries.ToArray());
    }

    [Fact]
    public void GeopoliticsSeparatesHostileEnlargementFromExistingAlliesAndFadesAfterWithdrawal()
    {
        var world = February.Value;
        var calendar = new GeopoliticalCalendar(Scenario, Scenario.Security!);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var date = world.Date.AddMonths(1);
        var original = world.Security;
        var prior = original.Geopolitics!;
        var pact = new DefensePact("test", "Test pact", Scenario.Start, true, ["UKR", "USA"], 90, [new(date, "UKR", true)]);
        var state = original with
        {
            Geopolitics = prior with
            {
                Policies = [.. prior.Policies.Select(p => p.Country == "UKR" ?
                p with { Partner = "RUS", Influence = 80 } : p)]
            },
            DefensePacts = [pact],
            Stations = original.Stations! with { Agreements = [] },
            Disputes = [.. original.Disputes.Where(d => BilateralDiplomacy.Key(d.SideA, d.SideB) != "RUS+USA")
                .Select(d => BilateralDiplomacy.Key(d.SideA, d.SideB) == "RUS+UKR"
                    ? d with { AttitudeA = -25, AttitudeB = -25 } : d)],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                .Add(BilateralDiplomacy.Key("RUS", "USA"), new(-80, -60))
        };
        GeopoliticalState Review(SecurityState s, DateOnly on) => calendar.Review(s, countries, forces, on,
            world.Constitution, [.. world.Regions], ImmutableArray.CreateBuilder<WorldEvent>());
        RegionalRivalry Pair(GeopoliticalState g) => g.Rivalries.Single(r => r.Actor == "RUS" && r.Target == "UKR");
        var next = Review(state, date);
        Assert.Same(next, Review(state with { Geopolitics = next }, date));
        var crisis = Pair(next);
        Assert.True(crisis.AccessLoss > 0);
        Assert.True(crisis.AlliancePressure > 40);
        Assert.True(crisis.Realignment > 0);
        Assert.Equal(0, Pair(Review(state with { DefensePacts = [pact with { Changes = [] }] }, date)).AlliancePressure);
        var ended = state with { Geopolitics = next, DefensePacts = [pact with { DissolvedOn = date }] };
        var later = Pair(Review(ended, date.AddMonths(1)));
        Assert.Equal(0, later.AlliancePressure);
        Assert.True(later.AccessLoss < crisis.AccessLoss && later.Realignment < crisis.Realignment);
        var ally = Pair(Review(state with { DefensePacts = [pact with { Members = ["RUS", "UKR", "USA"] }] }, date));
        Assert.Equal(0, ally.Pressure);
        Assert.Equal(0, ally.HybridMonths);
        var friendly = state with
        {
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
            .Add("RUS+USA", new(65, 75))
        };
        Assert.Equal(0, Pair(Review(friendly, date)).AlliancePressure);
    }

    [Fact]
    public void GeopoliticsCivilRightsAndAutonomyReduceMinorityPressure()
    {
        var world = February.Value;
        var geo = new GeopoliticalCalendar(Scenario, Scenario.Security!);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var host = countries["UKR"];
        var practice = host.Institutions!.Practice;
        var services = world.Security!.Defense.ToDictionary(f => f.CountryId);
        double Stress(double rights)
        {
            var rules = practice with { Axes = practice.Axes with { CivilLiberties = rights, Decentralization = rights } };
            countries["UKR"] = host with { Institutions = host.Institutions with { Practice = rules } };
            var review = geo.Review(world.Security, countries, services, world.Date.AddMonths(1), world.Constitution,
                [.. world.Regions.Select(r => r.Id == "UA-43" ? r with { Satisfaction = 10 } : r)],
                ImmutableArray.CreateBuilder<WorldEvent>());
            return review.Rivalries.Single(r => r.Actor == "RUS" && r.Target == "UKR").MinorityGrievance;
        }
        Assert.True(Stress(5) > Stress(85));
        Assert.True(GeopoliticalCalendar.Doctrine(host, true).Revisionism > GeopoliticalCalendar.Doctrine(host, false).Revisionism);
    }

    [Fact]
    public void GeopoliticsHybridFundingIsDebitedOnceAndAnnexationLeavesDisputedTitle()
    {
        var world = February.Value;
        var state = world.Security!;
        var geo = state.Geopolitics!;
        var date = world.Date.AddMonths(1);
        var movement = new RegionalMovement("local", "UKR", "UA-40", "Local movement", .8, .91, .72,
            .7, .3, 80, 0, 80, 3, "Frozen", "RUS", 0, 0, 0);
        var constitution = new ConstitutionalState([], [], []) { Order = new([], [movement], []) };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var guest = countries["RUS"];
        var host = countries["UKR"];
        countries["RUS"] = guest with { GovernmentSupport = 75, Budget = guest.Budget! with { Cash = 100000 } };
        countries["UKR"] = host with { Politics = host.Politics! with { Power = host.Politics.Power with { Stability = 12 } } };
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        forces["RUS"] = forces["RUS"] with { Governance = null };
        var past = geo.Rivalries.Single(r => r.Actor == "RUS" && r.Target == "UKR") with
        {
            HybridMonths = 5,
            Region = movement.Region,
            Realignment = 85,
            Exposed = true
        };
        state = state with
        {
            Defense = [.. forces.Values],
            DefensePacts = [],
            Disputes = [.. state.Disputes.Where(d => d.WarSince == null).Select(d =>
                BilateralDiplomacy.Key(d.SideA, d.SideB) == "RUS+UKR" ? d with { AttitudeA = -65, AttitudeB = -55 } : d)],
            Geopolitics = geo with
            {
                Policies = [.. geo.Policies.Select(p => p.Country == "RUS" ? p with { Revisionism = 95 } : p)],
                Rivalries = [past]
            }
        };
        var calendar = new GeopoliticalCalendar(Scenario, Scenario.Security!);
        // A fresh campaign must also be reachable without injecting any past campaign.
        var startSeed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "hybrid-campaign", "RUS/UKR") < .03);
        var fresh = state with
        {
            Geopolitics = state.Geopolitics! with
            { Rivalries = [past with { HybridMonths = 0, Exposed = false }] }
        };
        var first = new GeopoliticalCalendar(Scenario with { EventSeed = startSeed }, Scenario.Security!).Review(
            fresh, countries, forces, date, constitution, [.. world.Regions], ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Contains(first.Rivalries, r => r.Actor == "RUS" && r.Target == "UKR" && r.HybridMonths == 1);
        var review = calendar.Review(state, countries, forces, date, constitution, [.. world.Regions],
            ImmutableArray.CreateBuilder<WorldEvent>());
        var active = review.Rivalries.Single(r => r.Actor == "RUS" && r.Target == "UKR");
        Assert.Equal(6, active.HybridMonths);
        Assert.True(active.Sponsoring && active.Exposed);
        state = state with { Geopolitics = review };
        var issues = new BilateralIssues(Scenario.Security!, state, date);
        Assert.True(issues.Pressure("UKR", "RUS") >= 8 && issues.Pressure("RUS", "UKR") >= 25);
        var dispute = state.Disputes.First(d => BilateralDiplomacy.Key(d.SideA, d.SideB) == "RUS+UKR") with
        { Politics = null, AttitudeA = 5, AttitudeB = 5 };
        var calendarOfCrises = new ConflictCalendar(Scenario, Scenario.Security!);
        var incidents = ImmutableArray.CreateBuilder<WorldEvent>();
        var crisisReview = Enumerable.Range(0, 360).Select(i => calendarOfCrises.Review(dispute, state,
            countries, forces, issues, date.AddMonths(i), incidents)).First(d => d.Politics != null);
        Assert.Equal("Foreign interference exposed", crisisReview.Politics!.Cause);
        Assert.Null(crisisReview.WarSince);
        var crisis = world with { Countries = [.. countries.Values], Date = date, Security = state, Constitution = constitution };
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "unilateral-annexation", movement.Region) < .02);
        var test = Scenario with { EventSeed = seed };
        var weak = crisis with
        {
            Constitution = constitution with
            { Order = new([], [movement with { Control = 25 }], []) }
        };
        var stopped = TerritorialSettlement.Close(test, weak with
        {
            Security = state with
            { Geopolitics = review with { Rivalries = [] } }
        });
        Assert.Null(stopped.Constitution!.Order!.Movements.Single().Sponsor);
        Assert.Equal(100000, stopped.Countries.Single(c => c.Id == "RUS").Budget!.Cash);
        var paid = TerritorialSettlement.Close(test, weak);
        var grant = paid.Constitution!.Order!.Movements.Single().FundingUsd;
        Assert.True(grant > 0);
        var rate = world.Currencies.Single(u => u.Id == Scenario.Countries.Single(c => c.Id == "RUS").CurrencyId);
        Assert.Equal(100000 - grant * rate.UnitsPerDollar, paid.Countries.Single(c => c.Id == "RUS").Budget!.Cash, 6);
        Assert.DoesNotContain(paid.Security!.Administration ?? [], a => a.RegionId == movement.Region);
        var annexed = TerritorialSettlement.Close(test, crisis);
        var transfer = annexed.Security!.Administration!.Value.Single(a => a.RegionId == movement.Region);
        Assert.Equal(("UKR", "RUS", "RUS"), (transfer.Sovereign, transfer.Administrator, transfer.AccountingAuthority));
        Assert.Empty(annexed.Constitution!.Order!.Movements);
        var reaction = calendar.Review(annexed.Security, countries, forces, date.AddMonths(1), annexed.Constitution,
            [.. annexed.Regions], ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Contains(reaction.Rivalries, r => r.Actor == "UKR" && r.Target == "RUS" &&
            r.Claim == 100 && r.Region == movement.Region);
        Assert.Equal("Annexation claimed", annexed.Constitution.Order.Zones.Single(z => z.Region == movement.Region).Status);
        Assert.DoesNotContain(annexed.Security.Disputes, d => d.WarSince != null);
        var after = TerritorialSettlement.Close(test, annexed with { Date = date.AddMonths(1) });
        Assert.Equal("Annexation claimed", after.Constitution!.Order!.Zones.Single(z => z.Region == movement.Region).Status);
    }
}
