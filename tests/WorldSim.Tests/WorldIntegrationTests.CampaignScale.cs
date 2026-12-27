using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("KWT", "IRQ", "KW-JA", "KW-KU", MilitaryBranch.Land, null)]
    [InlineData("CZE", "DEU", "CZ-32", "CZ-20", MilitaryBranch.Joint, null)]
    [InlineData("KWT", "IRQ", "IQ-BA", "KW-JA", MilitaryBranch.Land, "IRQ")]
    [InlineData("KWT", "IRN", "IQ-BA", "KW-JA", MilitaryBranch.Land, "IRQ")]
    public void GarrisonsRetreatOrEnterCaptivityOnceAfterLosingTheirPost(
        string country, string opponent, string origin, string refuge, MilitaryBranch branch, string? host)
    {
        var date = Scenario.Start.AddDays(10);
        var definition = Scenario.Security! with { FormationNetwork = new([new(origin, refuge)]) };
        var calendar = new ConflictRecoveryCalendar(Scenario, definition);
        var idle = new ArmyFormation(host == null ? "post" : "exchange-" + host, origin, branch, 320);
        var fighting = idle with { Id = "holding", DetachmentOf = idle.Id, Personnel = 90, Mission = new("other", origin, true) };
        var moving = idle with
        {
            Id = "leaving",
            DetachmentOf = idle.Id,
            Personnel = 10,
            Movement = new(refuge, date.AddDays(1), "withdrawal", Route: [origin, refuge])
        };
        var force = new DefenseState(country, 420, 0, 10, 70)
        {
            Composition = new([], [new(origin, branch, 420)], 0, "test", default, Formations: [idle, fighting, moving])
        };
        var war = new DisputeState("war", "War", country, opponent, "", "", 0, 0,
            Scenario.Start, null, null, "", [], ActiveWarId: "episode");
        var zone = new RegionalOccupation(origin, host ?? country, opponent, war.Id, "episode", "fallen", date.AddDays(-1));
        var state = new SecurityState([force], [war], [], Occupations: host == opponent ? null : [zone],
            Stations: host == null ? null : new([], [new(country, host, origin, Scenario.Start,
                date.AddYears(1), "exchange", null, 60, 0, Ended: date)], []));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        SecurityState Review(SecurityState current) =>
            calendar.CountServiceLosses(current, date, events, null, [], current);

        var safe = Review(state);
        var roster = ArmyFormations.For(Assert.Single(safe.Defense).Composition!);
        var withdrawal = roster.Single(g => g.Id == idle.Id);
        Assert.Equal(origin, withdrawal.RegionId);
        Assert.Equal(refuge, withdrawal.Home);
        Assert.Equal(MarchPurpose.Return, withdrawal.Movement!.Purpose);
        Assert.True(withdrawal.Movement.ArrivesOn > date);
        Assert.Equal([origin, refuge], withdrawal.Movement.Route!.Value.ToArray());
        Assert.Contains(fighting, roster);
        Assert.Contains(moving, roster);
        Assert.Equal(420, roster.Sum(g => g.Personnel));
        Assert.Empty(safe.ServiceRecovery ?? []);
        Assert.Same(safe, Review(safe));

        var cut = state with { BufferRegions = [refuge] };
        var paused = cut with
        {
            CeasefireOffers = [new(Guid.Empty, war.Id, Scenario.Start, country, opponent, 7, date.AddDays(-2),
                date.AddDays(1), date.AddDays(-1), true, date, date.AddDays(7), date)]
        };
        Assert.Same(paused, Review(paused));
        var contested = cut with { Disputes = [war with { Battles = [new("sector", origin, opponent, date, 0, 0, 0, 0, [0])] }] };
        Assert.Same(contested, Review(contested));
        var captured = Review(cut);
        Assert.Equal(100, Assert.Single(captured.Defense).ActivePersonnel);
        var prisoners = Assert.Single(captured.ServiceRecovery!.Value);
        Assert.Equal("captive", prisoners.Status);
        Assert.Equal(war.ActiveWarId, prisoners.WarId);
        Assert.Equal(idle.Personnel, prisoners.Personnel);
        Assert.Equal(idle.Personnel, Assert.Single(captured.ServiceLosses!.Value).Captive);
        Assert.Same(captured, Review(captured));
        var peace = cut with { Disputes = [war with { PeaceOn = date }] };
        Assert.Same(peace, Review(peace));
        var former = cut with { Occupations = [zone with { WarId = "earlier", Controller = host == null ? opponent : country }] };
        Assert.Same(former, Review(former));
    }

    [Theory]
    [InlineData("USA", "US-CA", "US-NY")]
    [InlineData("IND", "IN-PB", "IN-RJ")]
    public void GraduatesFillVacantPostsBeforeExpandingTheGarrison(string id, string home, string other)
    {
        var source = February.Value.Security!.Defense.Single(f => f.CountryId == id).Composition!;
        var date = February.Value.Date;
        var first = new ArmyFormation("first", home, MilitaryBranch.Land, 1000) { Establishment = 1000 };
        var veterans = new ArmyFormation("second", other, MilitaryBranch.Land, 80, Fatigue: 50)
        { Establishment = 100, Experience = .75 };
        var deployed = veterans with { Id = "deployed", Mission = new("battle", other, true) };
        var reserve = veterans with { Id = "reserve", ServiceType = "Reserve" };
        var crew = veterans with { Id = "crew", EquipmentPurchaseId = Guid.Empty };
        var land = source.Services.Single(s => s.Plan.Branch == MilitaryBranch.Land);
        var roster = ArmyFormations.Apply(source, [first, deployed, reserve, crew, veterans], date) with
        {
            Services = [land with { Plan = land.Plan with { Personnel = 8000 } }],
            UnassignedPersonnel = 135
        };
        var state = MilitaryAccounting.Replenish(roster, date, 100, 240);
        var groups = ArmyFormations.For(state);
        Assert.Equal(100, state.UnassignedPersonnel);
        Assert.Equal(first with { Personnel = 1015, Establishment = 1015 }, groups[0]);
        Assert.Equal(deployed, groups[1]);
        Assert.Equal(reserve, groups[2]);
        Assert.Equal(crew, groups[3]);
        Assert.Equal(veterans with { Personnel = 100, Experience = .6, Fatigue = 40 }, groups[4]);
        var rotation = MilitaryAccounting.RotateHome(veterans, 20, 20);
        Assert.Equal(veterans with { Experience = .5625, Fatigue = 37.5 }, rotation);
    }

    [Fact]
    public void CampaignScaleNeverUsesAFallbackCrewQuotaToGeneratePrisoners()
    {
        Assert.Equal(0, ConflictRecoveryCalendar.CapturedOnSurrender(230, 1, 0));
        Assert.Equal(80, ConflictRecoveryCalendar.CapturedOnSurrender(120, 40, 100));
        Assert.Equal(0, ConflictRecoveryCalendar.CapturedOnSurrender(30, 40, 100));
    }

    [Fact]
    public void CampaignScaleRebuildsAHomeFormationOnlyWithActualReplacements()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "USA");
        var source = force.Composition!;
        var roster = ArmyFormations.For(source).Where(g => g.Branch != MilitaryBranch.Land);
        var reserve = ArmyFormations.Apply(source, roster, Scenario.Start) with { UnassignedPersonnel = 800 };
        var trained = MilitaryAccounting.Replenish(reserve, Scenario.Start, 300, 240, "US-CA");
        var unit = Assert.Single(ArmyFormations.For(trained), g => g.Branch == MilitaryBranch.Land);
        Assert.Equal("US-CA", unit.RegionId);
        Assert.Equal(500, unit.Personnel);
        Assert.Equal(300, trained.UnassignedPersonnel);
        Assert.Equal(0, unit.Experience);
        Assert.Equal(reserve.Services, trained.Services);
        var untrained = MilitaryAccounting.Replenish(reserve, Scenario.Start, 800, 240, "US-CA");
        Assert.DoesNotContain(ArmyFormations.For(untrained), g => g.Branch == MilitaryBranch.Land);
    }

    [Fact]
    public void CampaignScaleRepeatedAssaultRequiresRegroupingButHasNoAttemptCap()
    {
        var date = Scenario.Start.AddYears(2);
        var last = CampaignAfterBattle(date, false, 180).Battles.Single();
        var previous = Enumerable.Range(0, 5).Select(i => last with
        { Id = $"attempt-{i}", ClosedOn = date.AddDays(-180 - 90 * i) }).ToArray();
        Assert.True(FieldOperations.Regrouped(previous, date, 20));
        Assert.False(FieldOperations.Regrouped(previous, date.AddDays(-90), 20));
        Assert.False(FieldOperations.Regrouped(previous.Append(last with { ClosedOn = null }), date, 20));
        var limited = last.Line!;
        Assert.True(ConflictImpacts.CivilReach(limited, 100000) < ConflictImpacts.CivilReach(limited, 500));
    }

    [Fact]
    public void CampaignScaleReflectsGeographyAndMobilization()
    {
        var links = Scenario.Security!.FormationNetwork!.Links;
        Assert.True(links.Count(l => l.BorderKm > 0) > 8000);
        Assert.DoesNotContain(links, l => l.SeaCrossing && l.BorderKm.HasValue);
        Assert.Equal(100, FieldOperations.Frontage(100, 0, 130, 0, 1));
        Assert.Equal(600, FieldOperations.Frontage(800, 1000, 180, 0, 1));
        Assert.True(FieldOperations.TheatreFrontage(800, 1000, 180, 0, 1) > 800);
        var wide = FieldOperations.Frontage(100, 250, 180, 0, 1);
        Assert.True(wide > FieldOperations.Frontage(100, 250, 12, 0, 1));
        Assert.True(wide > FieldOperations.Frontage(100, 250, 180, 1, 1));
        Assert.True(wide > FieldOperations.Frontage(100, 25, 180, 0, 1));
    }

    [Fact]
    public void CampaignScaleCombinesThreatAndAttritionAndRelaxesAfterPeace()
    {
        var war = CampaignAfterBattle(Scenario.Start.AddYears(1), false, 75);
        var history = war.Chronicle! with { FrontDays = 220 };
        var strategy = history.Strategy!;
        var m = strategy.Members[0] with { StalledMonths = 4, Threat = .9 };
        var changed = strategy with { Members = [m, strategy.Members[1]], Scale = "Total war" };
        var mode = WarDynamics.Character(war, changed, history);
        Assert.True(mode.HasFlag(WarCharacter.Attrition | WarCharacter.Existential | WarCharacter.Total | WarCharacter.Territorial));
        Assert.False(WarDynamics.Character(war, changed, history with { QuietDays = 60 }).HasFlag(WarCharacter.Attrition));
        var effort = WarDynamics.Conversion(m, .9, history, 1, 0, 60);
        Assert.True(effort > 0);
        Assert.True(WarDynamics.Conversion(m with { WarEconomy = effort }, .9,
            history with { QuietDays = 90 }, 1, 0, 65) < effort);
        Assert.True(WarDynamics.Messaging(m, .8, 1, 25) > WarDynamics.Messaging(m, 0, 1, 85));
        Assert.True(WarDynamics.Shortage(m with { Killed = 10000 }, null, 90) > WarDynamics.Shortage(m, null, 90));
        Assert.True(WarDynamics.HoldOut(m.Primary, true, 55, .1, 30, 65, history, 1));
        Assert.False(WarDynamics.HoldOut(m.Primary, true, 55, .1, 75, 65, history, 1));
        Assert.False(WarDynamics.HoldOut(m.Primary, true, 95, .1, 20, 65, history, 1));
    }

    [Fact]
    public void CampaignScaleSurrenderExcludesUnopposedAndOnlyCountsThePartnersShareOnce()
    {
        var force = SuppliedLine() with { Engaged = 10000, Committed = 12000, CutOffDays = 14, Ammunition = .1, Delivery = .1 };
        var front = new FieldFront(Scenario.Start, "Encirclement", 0, 100, .4, 1, .2, .55, force, force,
            [new(.3, .7, .1, .1) { PocketA = 14, EngagedA = 4000 }], 0, 0, 0);
        var member = new BattleParticipation("IRQ", ConflictSide.A, 1, 50, 50, DeployedPersonnel: 6000);
        int Captured(FieldFront line) => ConflictRecoveryCalendar.Surrendered(line, member);
        Assert.InRange(Captured(front), 500, 5000);
        Assert.Equal(0, Captured(front with { Phase = "Unopposed" }));
        Assert.Equal(0, Captured(front with { Left = force with { CutOffDays = 15 } }));
        Assert.InRange(Captured(front with { Left = force with { CutOffDays = 0 } }), 200, 2000);
    }

    [Fact]
    public void CampaignLossesFollowTheParticipatingFrontWhenTwoWarsShareARegion()
    {
        var world = February.Value;
        var date = world.Date;
        var war = CampaignAfterBattle(date, false, 0);
        var force = SuppliedLine() with { Engaged = 10000, Committed = 12000, CutOffDays = 14, Ammunition = .1, Delivery = .1 };
        var line = new FieldFront(date, "Encirclement", 0, 100, .4, 1, .2, .55, force, force,
            [new(.3, .7, .1, .1) { PocketA = 14, EngagedA = 4000 }], 0, 0, 0);
        var front = war.Battles.Single() with { ClosedOn = null, Line = line };
        var other = war with { Id = "other", Battles = [front with { Id = "other-front" }] };
        var army = world.Security!.Defense.Single(f => f.CountryId == "IRQ");
        var roster = ArmyFormations.For(army.Composition!);
        var unit = roster.Where(g => g.Branch == MilitaryBranch.Land).MaxBy(g => g.Personnel)!;
        var deployed = unit with { RegionId = front.RegionId, Mission = new(front.Id, front.RegionId, false), Movement = null };
        var day = new BattleDay(front.Id, date, "Active", 0, 0, 1, null, "", Calculation: new(0, 0, 0, 0, 0, 0, 0, 0),
            RegionId: front.RegionId, Participation: [new("IRQ", ConflictSide.A, 1, 50, 50, DeployedPersonnel: 6000)])
        { Line = line };
        var state = world.Security with
        {
            Defense = [army with { Composition = ArmyFormations.Apply(army.Composition!, roster.Replace(unit, deployed), date) }],
            Disputes = [other, war with { Battles = [front] }],
            BattleUpdates = [day with { BattleId = "other-front", Participation = [] }, day],
            ServiceLosses = [],
            ServiceRecovery = [],
            StrategicHistory = []
        };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var changes = new List<ServiceChange>();
        var after = calendar.CountServiceLosses(state, date, ImmutableArray.CreateBuilder<WorldEvent>(), null, changes, state);
        var report = Assert.Single(changes, c => c.Battle != null);
        Assert.Equal(war.Id, report.Dispute);
        Assert.Equal(front.Id, report.Battle);
        var captive = Assert.Single(after.ServiceRecovery!.Value, c => c.Status == "captive");
        Assert.Equal(war.Id, captive.WarId);
        Assert.Equal(front.Id, captive.Battle);
    }

    [Theory]
    [InlineData("IRQ", ConflictSide.A)]
    [InlineData("KWT", ConflictSide.B)]
    public void EncirclementOnlyRemovesSoldiersAndCaptivesFromTheAffectedBattle(string country, ConflictSide side)
    {
        var world = February.Value;
        var date = world.Date;
        var war = CampaignAfterBattle(date, false, 0);
        var cut = SuppliedLine() with { Engaged = 6000, Committed = 6000, CutOffDays = 14, Ammunition = .1, Delivery = .1 };
        var line = new FieldFront(date, "Encirclement", 0, 100, .4, 1, .2, .55, cut, cut, [new(.3, .7, .1, .1)], 0, 0, 0);
        var report = Kit([]) with
        {
            Units = [new(country, "trapped", 6000, 0, 0, "land", 0, 0),
                new(country, "reserve", 0, 6000, 0, "land", 2, 0),
                new("ally", "reserve", 6000, 0, 0, "land", 0, 0)]
        };
        var reported = cut with { Report = report };
        var main = line with { Left = reported, Right = reported };
        var front = war.Battles.Single() with { ClosedOn = null, Line = main };
        var other = front with { Id = "other-front" };
        var army = world.Security!.Defense.Single(f => f.CountryId == country);
        var trapped = new ArmyFormation("trapped", front.RegionId, MilitaryBranch.Land, 6000,
            Mission: new(front.Id, front.RegionId, false));
        var reserve = trapped with { Id = "reserve" };
        var guard = trapped with { Id = "guard", Mission = new(other.Id, other.RegionId, false) };
        var day = new BattleDay(front.Id, date, "Active", 0, 0, 1, null, "", Calculation: new(0, 0, 0, 0, 0, 0, 0, 0),
            RegionId: front.RegionId, Participation: [new(country, side, 1, 50, 50, DeployedPersonnel: 6000)])
        { Line = main };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        foreach (var both in new[] { false, true })
        {
            var adjacent = other with { Line = both ? line : line with { Phase = "Unopposed", Intensity = 0 } };
            var state = world.Security with
            {
                Defense = [army with
                {
                    ActivePersonnel = 18000,
                    Composition = ArmyFormations.Apply(army.Composition!, [guard, trapped, reserve], date)
                }],
                Disputes = [war with { Id = "second", Battles = [adjacent] }, war with { Battles = [front] }],
                BattleUpdates = [day with { BattleId = other.Id, Line = adjacent.Line }, day],
                ServiceLosses = [],
                ServiceRecovery = [],
                StrategicHistory = []
            };
            var changes = new List<ServiceChange>();
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var after = calendar.CountServiceLosses(state, date, events, null, changes, state);
            var survivors = Assert.Single(after.Defense);
            var units = ArmyFormations.For(survivors.Composition!);
            Assert.Equal(units.Sum(g => g.Personnel), survivors.ActivePersonnel);
            Assert.True(units.Single(g => g.Id == trapped.Id).Personnel < trapped.Personnel);
            Assert.Equal(reserve.Personnel, units.Single(g => g.Id == reserve.Id).Personnel);
            Assert.Equal(both, units.Single(g => g.Id == guard.Id).Personnel < guard.Personnel);
            var prisoners = after.ServiceRecovery!.Value.Where(r => r.Status == "captive").ToArray();
            Assert.Equal(war.Id, Assert.Single(prisoners, r => r.Battle == front.Id).WarId);
            Assert.Equal(both, prisoners.Any(r => r.Battle == other.Id && r.WarId == "second"));
            Assert.Equal(prisoners.Sum(r => r.Personnel), changes.Sum(r => r.Captured));
            Assert.Equal(18000 - units.Sum(g => g.Personnel), changes.Sum(r => r.Captured + r.Missing + r.Dead + r.Injured));
            Assert.Equal(events.Count, events.Select(e => e.Id).Distinct().Count());
        }
    }

    [Fact]
    public void CampaignScaleMarchAndGarrisonRiskRequireActualPresence()
    {
        var move = new FormationMovement("B", Scenario.Start.AddDays(10), "move", MarchPurpose.Deployment);
        var group = new ArmyFormation("column", "A", MilitaryBranch.Land, 90, move);
        var roster = ImmutableArray.Create(group, group with { Id = "home", Movement = null }).ToBuilder();
        var claim = new ConflictRecoveryCalendar.CrewClaim("conflict", "IRQ", MilitaryBranch.Land, 12,
            .06, "A", Cause: "march", Formation: "column");
        Assert.Equal(0, ConflictRecoveryCalendar.RemoveCrew(roster, claim with { Formation = "home" }));
        Assert.Equal(12, ConflictRecoveryCalendar.RemoveCrew(roster, claim));
        Assert.Equal(78, roster[0].Personnel);
        Assert.Equal(90, roster[1].Personnel);
        Assert.Equal(0, ConflictRecoveryCalendar.GuerrillaRisk(0, true, 70, 100));
        Assert.True(ConflictRecoveryCalendar.GuerrillaRisk(.8, true, 70, 100) >
            ConflictRecoveryCalendar.GuerrillaRisk(.8, false, 70, 10));
    }

    [Fact]
    public void CampaignScaleOccupationDebitsOnlyTheActualGarrisonWithoutAnOpenBattle()
    {
        var world = February.Value;
        var date = world.Date.AddDays(364 - world.Date.DayNumber % 7);
        var war = CampaignAfterBattle(date, true, 120);
        var front = war.Battles.Single();
        var force = world.Security!.Defense.Single(f => f.CountryId == "IRQ");
        var roster = ArmyFormations.For(force.Composition!);
        var field = roster.Where(g => g.Branch == MilitaryBranch.Land).MaxBy(g => g.Personnel)!;
        var assigned = field with { RegionId = front.RegionId, Mission = new(front.Id, front.RegionId, false) };
        var occupied = new RegionalOccupation(front.RegionId, "KWT", "IRQ", war.Id, war.Id, front.Id,
            front.ClosedOn!.Value)
        { Resistance = .95, Disrupted = true };
        var state = world.Security with
        {
            Defense = [force with { Composition = ArmyFormations.Apply(force.Composition!, roster.Replace(field, assigned), date) }],
            Disputes = [war],
            Occupations = [occupied],
            BattleUpdates = [],
            ServiceLosses = [],
            ServiceRecovery = [],
            StrategicHistory = []
        };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var changes = new List<ServiceChange>();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var after = calendar.CountServiceLosses(state, date, events, null, changes, state);
        var report = Assert.Single(changes, c => c.Cause == "occupation");
        Assert.Equal(war.Id, report.Dispute);
        var loss = Assert.Single(after.ServiceLosses!.Value);
        Assert.True(loss.PersonnelUnavailable > 0);
        Assert.Equal(0, loss.Captive);
        Assert.Equal(force.ActivePersonnel - loss.PersonnelUnavailable, after.Defense[0].ActivePersonnel);
        Assert.Equal(assigned.Personnel - loss.PersonnelUnavailable,
            ArmyFormations.For(after.Defense[0].Composition!).Single(g => g.Id == field.Id).Personnel);
        var released = state with { Occupations = [occupied with { WithdrawalOn = date }] };
        Assert.Same(released, calendar.CountServiceLosses(released, date, events, null, [], released));
    }

    [Fact]
    public void CampaignScaleCivilMortalityIsPartOfOrdinaryDeathsAndAssignedOnce()
    {
        var world = February.Value;
        var date = world.Date;
        var war = CampaignAfterBattle(date, false, 65);
        var region = war.Battles[0].RegionId;
        var state = world.Security! with
        {
            Disputes = [war],
            CivilianImpacts = [new(region, 28, [], 1, ServiceDisruption: .75, CareCollapse: .7,
                WarExposure: ImmutableDictionary<string, double>.Empty.Add(war.Id, 1))],
            VitalBalances = null
        };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var next = calendar.SettleVitalBalances(state, date, null);
        var normal = calendar.SettleVitalBalances(state with { CivilianImpacts = [] }, date, null);
        var local = next.VitalBalances!.Value.Single(b => b.RegionId == region);
        var peaceful = normal.VitalBalances!.Value.Single(b => b.RegionId == region);
        Assert.True(local.IndirectDeaths > 0);
        Assert.Equal(local.LastMonthDeaths - peaceful.LastMonthDeaths, local.IndirectDeaths);
        Assert.Equal(local.IndirectDeaths, next.Disputes[0].Chronicle!.IndirectDeaths);
        Assert.Equal(war.Chronicle!.CivilDeaths, next.Disputes[0].Chronicle!.CivilDeaths);
        var saved = JsonSerializer.Deserialize<RegionalVitalBalance>(JsonSerializer.Serialize(local))!;
        Assert.True(ConflictRecoveryCalendar.GenerationGap(saved.DeferredBirths, date.Year + 25) > 0);
        Assert.Equal(0, ConflictRecoveryCalendar.GenerationGap(saved.DeferredBirths, date.Year + 42));
        var shares = new Dictionary<string, long>();
        ConflictRecoveryCalendar.ShareIndirect(shares, ImmutableDictionary<string, double>.Empty.Add("A", 3).Add("B", 2), 17);
        Assert.Equal(17, shares.Values.Sum());
        Assert.True(shares["A"] > shares["B"]);
    }

    [Fact]
    public void CampaignScaleHungerRequiresDisruptionAndDiseaseRespondsToCare()
    {
        var impact = new ConflictImpactState("A", 30, [], 1, ServiceDisruption: .9);
        var well = ConflictRecoveryCalendar.CivilCrisis(impact, null, 0, 1);
        var bad = ConflictRecoveryCalendar.CivilCrisis(impact, null, .9, .1);
        Assert.Equal(0, well.Hunger);
        Assert.Equal(0, well.Outbreak);
        Assert.True(bad.Hunger > .5 && bad.Outbreak > 0 && bad.Mortality > well.Mortality);
        Assert.Equal(0, ConflictRecoveryCalendar.CivilCrisis(null, null, 1, 0).Mortality);
    }
}
