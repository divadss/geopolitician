using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("A", false, true, "Already controlled")]
    [InlineData("A", true, false, "Already controlled")]
    [InlineData("B", false, false, "Home defence only")]
    [InlineData("B", true, false, null)]
    [InlineData("B", false, true, null)]
    public void BorderReviewDistinguishesRecoveryFromAnAttackAbroad(string controller, bool reclaim, bool offensive,
        string? reason) =>
        Assert.Equal(reason, SecuritySimulation.BorderRestriction("A", controller, reclaim, offensive));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BorderPrioritiesRespondToActualOpeningsRegardlessOfInputOrder(bool reverse)
    {
        List<SecuritySimulation.BorderTarget> options =
        [
            new("A", "north", false, 0, true), new("B", "north", true, 1, false),
            new("C", "north", false, 3, false), new("D", "west", false, 0, false),
            new("E", "east", false, 0, true), new("F", "east", false, 1, true)
        ];
        if (reverse) options.Reverse();
        var fronts = new Dictionary<string, int> { ["north"] = 3 };
        Assert.Equal(3, SecuritySimulation.PrioritizeBorders(options, 0, "C", fronts));
        Assert.Equal(["C", "B", "E", "F", "D", "A"], options.Select(o => o.Region));
        // An unsuccessful first attempt leaves the next local crossing viable.
        // Once the eastern operation starts, the west becomes the open flank.
        fronts["east"] = 1;
        Assert.Equal(1, SecuritySimulation.PrioritizeBorders(options, 3, "C", fronts));
        Assert.Equal(["C", "B", "E", "D", "F", "A"], options.Select(o => o.Region));
        // The bilateral planner still favours an untried approach.
        var bilateral = options.Where(o => o.Host == "north").Select(o => o with { Staged = false }).ToList();
        Assert.Equal(0, SecuritySimulation.PrioritizeBorders(bilateral, 0, null, null));
        Assert.Equal(["A", "B", "C"], bilateral.Select(o => o.Region));
    }

    [Theory]
    [InlineData("C", "D")]
    [InlineData("D", "C")]
    public void LocalCeasefiresBindBothDirectionsWithoutFreezingUnrelatedCoalitionBorders(string a, string b)
    {
        var date = Scenario.Start;
        var front = new BattleState("regional", "area", b, date, 0, 20, 0, 0, [0],
            CeasefireUntil: date.AddDays(30), LocalParties: new(a, b));
        var history = new ConflictHistory(date, date, "War", 20, 20, 1, 0, 20, 20, 40, [], []);
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, date, null, null, "", [front],
            Initiator: "A", Chronicle: history, Partners: [
                new(a, "A", "A", date, "Agreement", true), new(b, "B", "B", date, "Agreement", true)]);
        var held = SecuritySimulation.RestrictedBorders(war, true, false);
        Assert.NotNull(held);
        Assert.Equal(BilateralDiplomacy.Key(b, a), Assert.Single(held));
        Assert.DoesNotContain(BilateralDiplomacy.Key("A", "B"), held);
        Assert.DoesNotContain(BilateralDiplomacy.Key("A", b), held);
        Assert.Null(SecuritySimulation.RestrictedBorders(war, false, false));
        Assert.True(CeasefireNegotiations.Between(war, a, b));
        Assert.True(CeasefireNegotiations.Between(war, b, a));
        Assert.False(CeasefireNegotiations.Between(war, "A", b));
        var own = front with { Id = "own", LocalParties = null, Administrator = "B", CeasefireUntil = null };
        var mixed = war with { Battles = [front, own] };
        Assert.False(CeasefireNegotiations.CoversFronts(mixed));
        Assert.False(CeasefireNegotiations.CoversFronts(mixed, "A"));
        Assert.True(CeasefireNegotiations.CoversFronts(mixed, b));
        Assert.True(CeasefireNegotiations.CoversFronts(mixed with { Battles = [front, own with { ClosedOn = date }] }));
        var closed = war with { Battles = [front with { ClosedOn = date }] };
        Assert.False(CeasefireNegotiations.CoversFronts(closed));
        Assert.False(CeasefireNegotiations.Between(closed, a, b));
        var resumed = war with { Battles = [front with { CeasefireUntil = null }] };
        Assert.False(CeasefireNegotiations.Between(resumed, b, a));
        Assert.Empty(SecuritySimulation.RestrictedBorders(resumed, true, false)!);
        Assert.Equal(BilateralDiplomacy.Key("A", "B"), Assert.Single(SecuritySimulation.RestrictedBorders(resumed, true, true)!));
        var frozen = history with { Strategy = new(date, [], [], FrozenSince: date) };
        Assert.Null(SecuritySimulation.RestrictedBorders(war with { Chronicle = frozen }, true, false));
        Assert.Null(SecuritySimulation.RestrictedBorders(war with { PeaceOn = date }, true, false));
    }

    [Theory]
    [InlineData("C", "D")]
    [InlineData("D", "C")]
    public void GovernmentsReactOnlyToRecentFightingOnTheirOwnSoil(string host, string enemy)
    {
        var date = Scenario.Start.AddDays(40);
        var start = date.AddDays(-35);
        var side = new FieldForce(100, 100, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 1, 50, .5, 0, 0, 0, 0, 0, 0);
        var line = new FieldFront(date, "Advance", 20, 100, .4, .8, .1, .6, side, side,
            [new(.4, .5, 0, 0) { Hours = 4 }], .4, .1, .2);
        var contact = new BattleState("front", "area", host, start, 0, 22, 0, 0, [0],
            LocalParties: new("C", "D"))
        { Line = line };
        var first = new WarPartner("C", "A", "A", start, "Agreement", false);
        var second = new WarPartner("D", "B", "B", start, "Agreement", false);
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, start, null, null, "", [contact],
            Initiator: "A", Chronicle: new(start, date, "War", 35, 35, 1, 0, 20, 20, 40, [], []), Partners: [first, second]);
        var local = Assert.Single(WorldEngine.LocalInvasions(war, date, _ => host));
        Assert.Equal((host, enemy, 22), local);
        Assert.Empty(WorldEngine.LocalInvasions(war, date, _ => "neutral"));
        Assert.Empty(WorldEngine.LocalInvasions(war with { PeaceOn = date }, date, _ => host));
        Assert.Empty(WorldEngine.LocalInvasions(war with { Partners = [first, second with { LeftOn = date }] }, date, _ => host));
        foreach (var quiet in new[]
        {
            contact with { ClosedOn = date }, contact with { CeasefireUntil = date }, contact with { Suspended = true },
            contact with { Line = line with { On = date.AddDays(-8) } },
            contact with { Line = line with { Sectors = [new(.4, .5, 0, 0)] } }
        })
            Assert.Empty(WorldEngine.LocalInvasions(war with { Battles = [quiet] }, date, _ => host));
        var counterattack = contact with { LocalParties = null, Administrator = "A", Line = null };
        var original = war with { Battles = [counterattack] };
        Assert.Equal(("A", "B", 22), Assert.Single(WorldEngine.LocalInvasions(original, date, _ => "A")));
        Assert.Empty(WorldEngine.LocalInvasions(original, date.AddDays(8), _ => "A"));
    }

    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public void ALimitedOpeningObjectiveDoesNotBindAnEscalatedCoalition(string attacker, string defender)
    {
        var date = Scenario.Start;
        var lead = DelegateFor(attacker, attacker) with { Primary = new("Limited action", null, 36, 0) };
        var ally = DelegateFor("partner", attacker) with { Primary = new("Regional influence", null, 57, 0) };
        var partner = new WarPartner(ally.Country, attacker, attacker, date, "Agreement", false);
        var history = new ConflictHistory(date, date, "Escalation", 35, 35, 1, 0, 20, 20, 40, [], []);
        DisputeState War(WarMandate member, string scale = "Major war") =>
            new("war", "War", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: attacker,
                Chronicle: history with { Strategy = new(date, [lead, DelegateFor(defender, defender), member], [], Scale: scale) },
                Partners: [partner]);

        var extended = War(ally);
        Assert.False(WarEffort.LocalObjective(extended));
        Assert.True(WarEffort.Pressure(extended) >= .6);
        var escort = ally with { Primary = new("Protect ally", null, 57, 0) };
        Assert.Equal(.15, WarEffort.Pressure(War(escort)));
        Assert.True(WarEffort.LocalObjective(War(ally, "Regional war")));
        Assert.True(WarEffort.LocalObjective(War(ally with { Support = 20 })));
        Assert.True(WarEffort.LocalObjective(War(ally with { Left = date, Threat = .9 })));
        Assert.True(WarEffort.LocalObjective(extended with { Partners = [partner with { LeftOn = date }] }));
        Assert.True(WarEffort.LocalObjective(extended with { Partners = [partner with { On = date.AddDays(1) }] }));
        Assert.False(WarEffort.LocalObjective(War(escort, "Total war")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(148)]
    [InlineData(196)]
    public void OpeningReviewIsMeasuredFromDeclarationEvenWithoutContact(int allies)
    {
        var start = new DateOnly(2000, 2, 26);
        var strategy = new WarStrategy(start, [], [], Scale: "Major war");
        var history = new ConflictHistory(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []) { Strategy = strategy };
        var members = Enumerable.Range(0, allies).Select(i =>
            new WarPartner($"p{i}", i % 2 == 0 ? "A" : "B", "A", start, "Agreement", true)).ToImmutableArray();
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, start, null, null, "", [],
            Partners: members, Chronicle: history, Initiator: "A");
        Assert.Equal([3, 10, 17, 24], Enumerable.Range(0, 45).Where(i =>
            SecuritySimulation.OpeningBorderReview(war, start.AddDays(i))).ToArray());
        var first = start.AddDays(3);
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { PeaceOn = first }, first));
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Partners = null }, first));
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Partners = [.. members.Select(m => m with { LeftOn = first })] }, first));
        var limited = war with { Chronicle = history with { Strategy = strategy with { Scale = "Limited war" } } };
        Assert.False(SecuritySimulation.OpeningBorderReview(limited, first));
    }

    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public void MobilizedSignatoriesCanOpenAFirstAxisWithoutStartingAWarEconomy(string attacker, string defender)
    {
        var date = Scenario.Start;
        WarMandate Member(string id, string side, int strength)
        {
            var m = DelegateFor(id, side);
            return m with { Entry = m.Entry with { Personnel = strength } };
        }
        var coalition = Member("partner", attacker, 4000);
        var strategy = new WarStrategy(date,
            [Member(attacker, attacker, 399000), Member(defender, defender, 400000), coalition], [], Scale: "Limited war");
        var history = new ConflictHistory(null, null, "Mobilization", 0, 0, 0, 0, 24, 24, 35, [], []) { Strategy = strategy };
        var ally = new WarPartner("partner", attacker, attacker, date, "Agreement", true);
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, date, null, null, "", [],
            Partners: [ally], Chronicle: history, Initiator: attacker);
        var review = date.AddDays(3);
        Assert.True(SecuritySimulation.OpeningBorderReview(war, review));
        Assert.Equal(0, WarEffort.Pressure(war));
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Partners = [ally with { JointDeclaration = false }] }, review));
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Partners = [ally with { LeftOn = review }] }, review));
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Partners = [ally with { On = review.AddDays(1) }] }, review));
        var shortfall = strategy with { Members = strategy.Members.SetItem(2, Member("partner", attacker, 3999)) };
        Assert.False(SecuritySimulation.OpeningBorderReview(war with { Chronicle = history with { Strategy = shortfall } }, review));
    }

    [Theory]
    [InlineData("IRQ", "IQ-BA", "KW-JA")]
    [InlineData("CZE", "CZ-32", "DE-BY")]
    public void BorderOrdersReserveFundingOnlyAfterFindingASuppliedCrossing(string id, string origin, string goal)
    {
        var world = February.Value;
        var state = world.Security!;
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var field = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var source = state.Defense.Single(d => d.CountryId == id);
        var policy = new DeploymentLogisticsPolicy(10000, .1, .5, .8, 7, 7);
        var lift = new OverseasLift("port", "dock", 0, 1000, 2) { Returning = true };
        ArmyFormation returning = new("returning", origin, MilitaryBranch.Land, 1000,
            Mission: new("old", goal, false, lift));
        var force = source with
        {
            Operations = null,
            ApprovedMonthlyBudget = 1,
            Composition = source.Composition! with
            {
                Formations = [
                    new("first", origin, MilitaryBranch.Land, 2000),
                    new("second", origin, MilitaryBranch.Land, 6000), returning]
            }
        };
        var rate = DeploymentLogistics.FundedStrength(force, policy, day.Date);
        FieldOperations.BorderReserve Pool(int supported) => new(field,
            force with { ApprovedMonthlyBudget = (supported + .5) / rate }, day, null, policy);

        var shortfall = Pool(3999);
        Assert.True(shortfall.Ready() >= 6000);
        Assert.False(shortfall.TryAssign(goal, 3000));
        var funded = Pool(4500);
        Assert.False(funded.TryAssign(goal, 3000, new HashSet<string> { goal }));
        Assert.True(funded.TryAssign(goal, 3000));
        Assert.True(funded.Ready() >= 3000);
        Assert.False(funded.TryAssign(goal, 501));
        Assert.True(funded.TryAssign(goal, 500));
        Assert.False(funded.CanSustain(1));
    }

    [Theory]
    [InlineData("IRQ", "IQ-BA", "KW-JA")]
    [InlineData("CZE", "CZ-32", "DE-BY")]
    public void NewFrontNeedsAnAvailableReserveWithASuppliedCrossing(string id, string origin, string goal)
    {
        var world = February.Value;
        var field = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var source = world.Security!.Defense.Single(d => d.CountryId == id);
        var governments = world.Countries.ToDictionary(c => c.Id);
        var battalion = new ArmyFormation("garrison", origin, MilitaryBranch.Land, 3600);
        var company = battalion with { Id = "reserve", Personnel = 400 };
        var threatened = new HashSet<string>();
        FieldOperations.BorderReserve Pool(ArmyFormation reserve, params string[] blocked)
        {
            var state = world.Security with { BufferRegions = [.. blocked] };
            var day = new MovementDay(Scenario, state, governments, world.Date, null, null);
            var force = source with { Operations = null, Composition = source.Composition! with { Formations = [battalion, reserve] } };
            return new(field, force, day, threatened);
        }
        bool CanOpen(ArmyFormation reserve, params string[] blocked) => Pool(reserve, blocked).TryAssign(goal, 3000);
        Assert.True(CanOpen(company));
        Assert.False(CanOpen(company with { Personnel = 399 }));
        Assert.False(CanOpen(company with { RestUntil = world.Date.AddDays(1) }));
        Assert.False(CanOpen(company with { SuppressedUntil = world.Date }));
        Assert.False(CanOpen(company with { DispersedUntil = world.Date }));
        Assert.True(CanOpen(company with { RestUntil = world.Date, DispersedUntil = world.Date.AddDays(-1) }));
        Assert.False(CanOpen(company with { Movement = new(goal, world.Date.AddDays(1), "deploy") }));
        Assert.False(CanOpen(company with { Mission = new("other", origin, true) }));
        Assert.False(CanOpen(company with { DetachmentOf = "garrison" }));
        Assert.False(CanOpen(company, origin));
        Assert.False(CanOpen(company, goal));
        Assert.True(CanOpen(company with { RestUntil = world.Date }));
        var pool = Pool(company);
        Assert.Equal(3000, pool.Ready());
        Assert.Equal(3000, pool.ReadyAt(origin));
        Assert.Equal(0, pool.ReadyAt(goal));
        Assert.False(pool.TryAssign(goal, 3001));
        Assert.False(pool.TryAssign(goal, 3000, new HashSet<string> { goal }));
        threatened.Add(origin);
        Assert.Equal(0, pool.ReadyAt(origin));
        Assert.False(pool.TryAssign(goal, 1));
        threatened.Clear();
        Assert.True(pool.TryAssign(goal, 2800));
        Assert.Equal(200, pool.ReadyAt(origin));
        Assert.Equal(200, pool.Ready());
        Assert.False(pool.TryAssign(goal, 201));
        Assert.True(pool.TryAssign(goal, 200));
        Assert.Equal(0, pool.Ready());
        Assert.False(pool.TryAssign(goal, 1));
        Assert.Equal(2600, Pool(company with { DetachmentOf = battalion.Id }).Ready());
    }

    private static WorldState CoalitionWorld(string[] participants, params (string First, string Second, int Score)[] ties)
    {
        var world = February.Value;
        var security = world.Security!;
        var relations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty).ToBuilder();
        var disputes = security.Disputes.ToBuilder();
        foreach (var (a, b, score) in ties)
        {
            relations[BilateralDiplomacy.Key(a, b)] = new(score, score);
            foreach (var (index, d) in security.Disputes.Index())
                if (d.SideA == a && d.SideB == b || d.SideA == b && d.SideB == a)
                    disputes[index] = d with { AttitudeA = score, AttitudeB = score };
        }
        return world with
        {
            Countries = [.. world.Countries.Select(c => participants.Contains(c.Id) ? c with { GovernmentSupport = 100 } : c)],
            Security = security with
            {
                DefensePacts = [],
                DiplomaticRelations = relations.ToImmutable(),
                Disputes = disputes.ToImmutable(),
                Defense = [.. security.Defense.Select(f => participants.Contains(f.CountryId)
                    ? f with { Governance = null, Service = null } : f)]
            }
        };
    }

    [Fact]
    public void CoalitionMandatesHaveOneRegionalRuleAndKeepHistoricalExceptions()
    {
        var state = February.Value.Security!;
        var rules = Scenario.Security!;
        var original = rules.ServiceLosses!.Value.First(r => r.CountryId == "CZE");
        var other = state.Defense.First(f => !rules.ServiceLosses.Value.Any(r =>
            r.CountryId == f.CountryId && r.RegionId == original.RegionId)).CountryId;
        BattleDay Day(string id) => new(id, February.Value.Date, "Active", 0, 0, 1, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), RegionId: original.RegionId,
            Participation: [new("CZE", ConflictSide.A, .1, 50, 50), new(other, ConflictSide.B, .1, 50, 50)]);
        var additional = new RegionalServicePolicies(Scenario, rules);
        var policy = Assert.Single(additional.Additional(state with { BattleUpdates = [Day("a"), Day("b")] }));
        Assert.Equal(other, policy.CountryId);
        Assert.Equal(original.RegionId, policy.RegionId);
        Assert.NotNull(policy.Recovery);
        Assert.Empty(additional.Additional(state with { BattleUpdates = [Day("a") with { Calculation = null }] }));
    }

    [Fact]
    public void LargeCoalitionHonoursWithdrawalsAndCouncilVotesInEachSnapshot()
    {
        var date = new DateOnly(2000, 1, 1);
        var members = Enumerable.Range(0, 196).Select(i => new WarPartner($"p{i}", i % 2 == 0 ? "A" : "B",
            "A", date, "Agreement", true)).ToImmutableArray();
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, date, null, null, "", [],
            Partners: members, Councils: [new("Pact", date, "B", true,
                [new("p0", "B", WarCoalition.Military, "Pact", date, 0),
                 new("guest", "B", WarCoalition.Military, "Pact", date, 0)])]);
        Assert.True(war.Opposes("p0", "guest"));
        Assert.True(war.Opposes("p0", "p195"));
        Assert.False(war.Opposes("p0", "p194"));
        var armistice = war with { Partners = members.SetItem(0, members[0] with { LeftOn = date.AddDays(1) }) };
        Assert.False(armistice.Involves("p0"));
        Assert.False(armistice.Opposes("p0", "A"));
        Assert.True(armistice.Involves("guest"));
        Assert.False((armistice with { Councils = null }).Involves("guest"));
        Assert.True(war.Involves("p0"));
        Assert.False((war with { PeaceOn = date }).Involves("guest"));
        Assert.Equal(199, WarProduction.Participants(war).Count());
        var state = new SecurityState([], [war]);
        var embargoes = WarCoalition.HostilePairs(state);
        Assert.Equal(99 * 100, embargoes.Count);
        Assert.Same(embargoes, WarCoalition.HostilePairs(state with { Defense = [] }));
        Assert.True(embargoes.SetEquals(WarCoalition.Hostilities(state)));
        WarCoalition.Hostilities(state).Clear();
        var key = BilateralDiplomacy.Key("p0", "guest");
        Assert.DoesNotContain(key, WarCoalition.HostilePairs(state with { Disputes = [armistice] }));
        Assert.Empty(WarCoalition.HostilePairs(state with { Disputes = [war with { PeaceOn = date }] }));
        Assert.Contains(key, embargoes);
        var mandate = new CoalitionMandate("p1", ConflictSide.A, date, null, .4, "Regional");
        var front = CollectiveDefense.IncludeAllies(armistice, new("region", .1, .1, Coalition: [mandate]));
        var coalition = front.Coalition!.Value;
        Assert.Equal(196, coalition.Length);
        Assert.Equal(mandate, coalition[0]);
        Assert.Equal("guest", coalition[^1].CountryId);
        Assert.DoesNotContain(coalition, x => x.CountryId == "p0");
        var battle = new BattleState("front", "region", "B", date, 0, 0, 0, 0, [0],
            Coalition: [new("guest", ConflictSide.B, date, null, "Pact", date),
                new("p1", ConflictSide.A, date, date, "Old", date),
                new("p1", ConflictSide.A, date, null, "Regional", date),
                new("p2", ConflictSide.A, date.AddDays(1), null, "Future", date)]);
        Assert.Equal(["A", "B", "p1", "guest"], ParticipationCalendar.Requests(armistice, battle, front, date)
            .Select(r => r.CountryId).ToArray());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(196)]
    public void CoalitionTargetsUseTheFirstLiveMandateAfterReentry(int size)
    {
        var date = new DateOnly(2000, 5, 1);
        var departed = DelegateFor("guest", "A") with { Left = date, Primary = new("Territorial control", "old", 90, 0) };
        var returned = departed with { Left = null, Primary = new("Territorial control", "new", 40, 0) };
        var other = Enumerable.Range(0, size).Select(i => DelegateFor($"p{i}", "A"));
        var strategy = new WarStrategy(date, [departed, .. other, returned], []);
        var prior = CampaignAfterBattle(date, false, 60);
        var war = prior with { Initiator = "A", Chronicle = prior.Chronicle! with { Strategy = strategy } };
        Assert.Same(departed, WarStrategyCalendar.Mandate(strategy, "guest"));
        Assert.Equal("new", WarStrategyCalendar.OperationalTarget(war, "guest"));
        var withdrawn = strategy with { Members = strategy.Members.RemoveAt(strategy.Members.Length - 1) };
        Assert.Null(WarStrategyCalendar.Mandate(withdrawn, "guest", active: true));
        Assert.Same(returned, WarStrategyCalendar.Mandate(strategy, "guest", active: true));
    }

    [Fact]
    public void FullCeasefireCoversNewDispatchesAndSeaContactOnlyWithinTheAgreedEpisode()
    {
        var date = Scenario.Start.AddDays(40);
        var start = date.AddDays(-30);
        var campaign = new OverseasCampaign("fleet", "B", ["A", "C"], [], ["A", "B"]) { Destination = "coast" };
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, start, null, null, "", [],
            Initiator: "A", Campaign: campaign);
        var offer = new CeasefireOffer(Guid.Empty, war.Id, start, "A", "B", 7, date.AddDays(-2), date.AddDays(1),
            date.AddDays(-1), true, date, date.AddDays(7), date);
        Assert.False(CeasefireNegotiations.General(war, [offer], date.AddDays(-1)));
        Assert.True(CeasefireNegotiations.General(war, [offer], date));
        Assert.True(CeasefireNegotiations.General(war, [offer], date.AddDays(6)));
        Assert.False(CeasefireNegotiations.General(war, [offer], date.AddDays(7)));
        Assert.False(CeasefireNegotiations.General(war, [offer with { RegionId = "coast" }], date));
        Assert.False(CeasefireNegotiations.General(war, [offer with { VoidedOn = date }], date));
        Assert.False(CeasefireNegotiations.General(war, [offer with { ImplementedOn = null }], date));
        Assert.False(CeasefireNegotiations.General(war with { WarSince = date }, [offer], date));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var calendar = new OverseasCalendar(Scenario);
        var next = calendar.Contact([war], [], date, [], events, [offer]);
        Assert.Empty(next[0].Campaign!.Engaged);
        Assert.Empty(events);

        MovementDay Traffic(params DisputeState[] wars) => new(Scenario, new([], [.. wars], CeasefireOffers: [offer]),
            new Dictionary<string, CountryState>(), date, null, null);
        var paused = Traffic(war);
        Assert.False(paused.CanDispatch(campaign, "A"));
        Assert.False(paused.CanDispatch(campaign, "B"));
        // The same shipping pool also serves a different, continuing war.
        var other = war with { Id = "other", SideA = "C", Initiator = "C" };
        foreach (var day in new[] { Traffic(war, other), Traffic(other, war) })
        {
            Assert.False(day.CanDispatch(campaign, "A"));
            Assert.True(day.CanDispatch(campaign, "C"));
            Assert.True(day.CanDispatch(campaign, "B"));
        }
    }

    [Fact]
    public void SeparateArmisticeEndsOppositionAndPreservesTheOriginalCouncilVote()
    {
        var world = February.Value;
        var date = world.Date;
        var since = date.AddDays(-150);
        var state = world.Security!;
        var war = new DisputeState("settlement", "Settlement", "FJI", "CZE", "", "", 0, 0, since, null, null, "", [],
            Initiator: "FJI", Councils: [new("Pact", since, "CZE", true,
                [new("CAN", "CZE", WarCoalition.Military, "Pact", since, 0)])],
            Partners: [new("CAN", "CZE", "CZE", since, "Pact", false, Consent: 75),
                new("AUS", "FJI", "FJI", since, "Agreement", true, JointPeace: true)],
            Chronicle: new(since, date, "Open conflict", 90, 0, 1, 5, 95, 95, 0, [], []),
            Campaign: new("settlement", "CZE", ["FJI", "AUS"], ["CAN"], []));
        HashSet<string> Blocked(DisputeState d) => WarCoalition.Hostilities(state with { Disputes = [d] });
        Assert.Equal(4, Blocked(war).Count);
        Assert.DoesNotContain("AUS+FJI", Blocked(war));
        Assert.False(CoalitionSettlement.Approved(war));
        var governments = world.Countries.ToDictionary(c => c.Id);
        governments["CAN"] = governments["CAN"] with { GovernmentSupport = 32 };
        var forces = state.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = CoalitionSettlement.Review(war, governments, forces, date, events);
        Assert.Single(events, e => e.Type == "separate_armistice");
        Assert.False(next.Opposes("CAN", "AUS"));
        Assert.DoesNotContain("CAN+FJI", Blocked(next));
        Assert.Contains("AUS+CZE", Blocked(next));
        Assert.Empty(Blocked(next with { PeaceOn = date }));
        var restored = JsonSerializer.Deserialize<DisputeState>(JsonSerializer.Serialize(next))!;
        var linked = new OverseasCalendar(Scenario).Link([restored], state, date, events).Single();
        Assert.Empty(linked.Campaign!.Allies);
        Assert.Single(linked.Members());
        Assert.Equal(date, WarCoalition.Members(linked.Partners, linked.Councils).Single(m => m.CountryId == "CAN").LeftOn);
        Assert.True(CoalitionSettlement.Approved(linked with
        {
            Partners = [.. linked.Partners!.Value.Select(m => m with { Consent = 80 })]
        }));
    }

    [Fact]
    public void RivalInvitationsAreResolvedBySupportAndDeclinesAreRemembered()
    {
        var w = CoalitionWorld(["FJI", "CZE", "AUS", "CAN"],
            ("AUS", "FJI", 50), ("AUS", "CZE", -65), ("CAN", "CZE", 100), ("CAN", "FJI", -100));
        var s = w.Security! with { DefensePacts = [new("allies", "Allies", w.Date, false, ["AUS", "CAN"], 100, [])] };
        var war = new DisputeState("rival", "Rival", "FJI", "CZE", "", "", 0, 0, w.Date, null, null, "", [], Initiator: "FJI");
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = w.Countries.ToDictionary(c => c.Id);
        var forces = s.Defense.ToDictionary(f => f.CountryId);
        DisputeState Review(DisputeState d, int days) => new CoalitionDiplomacy(Scenario, s, null, governments,
            forces, w.Date.AddDays(days), events).Negotiate(d, false);
        var revised = Review(war, 30);
        Assert.Equal("CAN", Assert.Single(revised.Members()).CountryId);
        Assert.Contains(revised.Refusals!.Value, r => r.CountryId == "AUS" && r.Reason == "Conflicting obligations");
        events.Clear();
        var later = Review(revised with { Partners = null }, 60);
        Assert.DoesNotContain(later.Members(), m => m.CountryId == "AUS");
        Assert.DoesNotContain(events, e => e.PartnerCountryId == "AUS");
    }

    [Fact]
    public void InvitationsPrecedeDeclarationAndACabinetCanStillDecline()
    {
        var world = CoalitionWorld(["POL", "CZE", "CAN"], ("POL", "CAN", 100), ("POL", "CZE", -100), ("CAN", "CZE", -100));
        var engine = new WorldEngine(Scenario);
        world = engine.Advance(WorldEngine.BeginCrisis(AllowDeclaration(world, "POL"), "POL", "CZE", null), true);
        var opening = Assert.Single(world.Events, e => e.Type == "coalition_consultation" && e.CountryId == "POL");
        var crisis = Assert.Single(world.Security!.OpinionCrises!.Value, c => c.Country == "POL");
        Assert.Contains("CAN", crisis.Invited!.Value);
        Assert.DoesNotContain(world.Events, e => e.Type == "war_entry");
        world = world with { Countries = [.. world.Countries.Select(c => c.Id == "CAN" ? c with { GovernmentSupport = 5 } : c)] };
        for (var i = 0; i < 5 && world.Security!.OpinionCrises != null; i++) world = engine.Advance(world, true);
        var war = world.Security!.Disputes.Single(d => d.Initiator == "POL");
        Assert.True(war.WarSince > opening.Date);
        Assert.False(war.Involves("CAN"));
    }

    [Fact]
    public void CoalitionTalksTurnConcurrentCrisesIntoOneRegionalWar()
    {
        var engine = new WorldEngine(Scenario);
        var world = CoalitionWorld(["CZE", "SVK", "CAN"], ("CZE", "CAN", 100), ("CZE", "SVK", -100), ("CAN", "SVK", -100));
        world = AllowDeclaration(world, "CZE");
        var since = world.Date.AddDays(-5);
        world = world with
        {
            Security = world.Security! with
            {
                OpinionCrises = [new("CAN", "SVK", since, "second"), new("CZE", "SVK", since, "first")]
            }
        };
        var declared = engine.Advance(world, true);
        Assert.DoesNotContain(declared.Events, e => e.Type == "war_opened");
        var opening = Assert.Single(declared.Events, e => e.Type == "war_declared" && e.PartnerCountryId == "SVK");
        var war = declared.Security!.Disputes.Single(d => d.ActiveWarId == opening.Id);
        Assert.Equal("CZE", war.Initiator);
        Assert.Null(declared.Security.OpinionCrises);
        var partner = Assert.Single(war.Members(), m => m.CountryId == "CAN");
        Assert.True(partner.JointDeclaration);
        Assert.Equal(war.WarSince, partner.On);
        Assert.True(war.Opposes("SVK", "CAN"));
        Assert.Single(declared.Events, e => e.Type == "negotiation" && e.PartnerCountryId == "CAN");
        Assert.Same(declared, engine.Declare(declared, "SVK", "CAN", null));
        var next = engine.Advance(declared, true);
        var front = Assert.Single(next.Security!.Disputes.Single(d => d.Id == war.Id).Battles);
        Assert.Contains(front.Coalition!.Value, m => m.CountryId == "CAN" && m.Side ==
            (war.SideA == "CZE" ? ConflictSide.A : ConflictSide.B));
        Assert.DoesNotContain(next.Events, e => e.Type == "war_entry" && e.CountryId == "CAN");
        var reloaded = JsonSerializer.Deserialize<DisputeState>(JsonSerializer.Serialize(war))!;
        Assert.Equal(war.Partners!.Value.ToArray(), reloaded.Partners!.Value.ToArray());
        var refusal = new CoalitionRefusal("POL", "CZE", 70, declared.Date, "Deployment authorization denied");
        var renewed = engine.Declare(declared with
        {
            Security = declared.Security with
            {
                Disputes = declared.Security.Disputes.Replace(war, war with { PeaceOn = declared.Date, Refusals = [refusal] })
            }
        }, "SVK", "CZE", null);
        var later = renewed.Security!.Disputes.Single(d => d.Id == war.Id);
        Assert.Contains(partner, later.EarlierWars!.Value[^1].Partners!.Value);
        var archived = JsonSerializer.Deserialize<PreviousConflictEpisode>(JsonSerializer.Serialize(later.EarlierWars.Value[^1]))!;
        Assert.Equal(refusal, Assert.Single(archived.Refusals!.Value));
        Assert.DoesNotContain(refusal, later.Refusals ?? []);
        Assert.DoesNotContain(later.Members(), m => m.CountryId == "CAN");
    }

    [Fact]
    public void CoalitionTalksExpandAnExistingCampaignThroughSuccessivePacts()
    {
        var engine = new WorldEngine(Scenario);
        var world = CoalitionWorld(["FJI", "CZE", "CAN", "AUS", "NZL"], ("CZE", "CAN", 100), ("AUS", "CAN", 100),
            ("AUS", "NZL", 100), ("FJI", "CAN", 0), ("FJI", "AUS", 0), ("FJI", "NZL", 0));
        DefensePact Pact(string a, string b) => new(a + b, a + b, world.Date, false, [a, b], 100, []);
        world = engine.Declare(world with
        {
            Security = world.Security! with
            {
                DefensePacts = [Pact("CZE", "CAN"), Pact("CAN", "AUS"), Pact("AUS", "NZL")]
            }
        }, "FJI", "CZE", null);
        var start = world.Date;
        DisputeState War() => world.Security!.Disputes.Single(d => d.Initiator == "FJI" && d.WarSince == start);
        var id = War().ActiveWarId;
        for (var day = 1; day <= 60; day++)
        {
            world = engine.Advance(world, true);
            var war = War();
            Assert.Equal(id, war.Campaign!.Id);
            Assert.Equal(war.Chronicle?.FirstContact < world.Date, war.Campaign.Allies.Contains("CAN"));
            Assert.Equal(day >= 30, war.Campaign.Allies.Contains("AUS"));
            Assert.Equal(day >= 60, war.Campaign.Allies.Contains("NZL"));
            var council = Assert.Single(war.Councils!.Value);
            if (day == 1)
            {
                // Isolate successive treaty rounds from the feasibility of an overseas
                // expedition. A declaration opens consultations but cannot enlist Canada.
                Assert.True(council.Consulting);
                Assert.Empty(war.Members());
                if (war.Chronicle!.FirstContact == null)
                {
                    var history = war.Chronicle with
                    {
                        FirstContact = world.Date,
                        LastContact = world.Date,
                        Days = 1,
                        QuietDays = 0,
                        OpeningActions = ContactKind.Naval
                    };
                    var security = world.Security!;
                    world = world with
                    {
                        Security = security with
                        {
                            Disputes = security.Disputes.Replace(war, war with { Chronicle = history })
                        }
                    };
                }
            }
            if (day == 30)
            {
                Assert.Single(world.Events, e => e.Type == "war_entry" && e.CountryId == "AUS");
                Assert.True(engine.CanRestore(world));
                engine = new WorldEngine(Scenario);
            }
        }
        Assert.Contains(War().Members(), m => m.CountryId == "NZL" && m.Sponsor == "AUS" && m.On == start.AddDays(60));
    }

    [Fact]
    public void CoalitionTalksHaveNoSmallBlocLimitAndRespectRefusals()
    {
        // Keep 64 eligible invitees even when some opening charters prohibit aggression.
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        var ids = February.Value.Security!.Defense.Where(f => f.ActivePersonnel > 0)
            .Select(f => f.CountryId).Except(["FJI", "CZE"])
            .Where(id => !CommandLaw.DefensiveOnly(governments[id]))
            .Order(StringComparer.Ordinal).Take(64).ToArray();
        Assert.Equal(64, ids.Length);
        var defenders = February.Value.Security!.Defense.Where(f => f.ActivePersonnel > 0)
            .Select(f => f.CountryId).Except(["FJI", "CZE", .. ids]).Order(StringComparer.Ordinal).Take(32).ToArray();
        var ties = ids.SelectMany(id => new[] { (id, "FJI", 100), (id, "CZE", -100) })
            .Concat(defenders.SelectMany(id => new[] { (id, "CZE", 100), (id, "FJI", -100) })).ToArray();
        var world = CoalitionWorld([.. ids, .. defenders, "FJI", "CZE"], ties);
        world = world with
        {
            Countries = [.. world.Countries.Select(c => c.Id == ids[0] ? c with { GovernmentSupport = 10 } : c)],
            Security = world.Security! with
            {
                DefensePacts = [new("bloc", "Defense bloc", world.Date, true, ["CZE", .. defenders], 100, [])]
            }
        };
        var engine = new WorldEngine(Scenario);
        var declared = engine.Declare(world, "FJI", "CZE", null);
        var next = engine.Advance(declared, true);
        var war = next.Security!.Disputes.Single(d => d.WarSince == world.Date && d.Initiator == "FJI");
        Assert.Empty(war.Campaign!.Allies);
        for (var i = 0; i < 60 && war.Campaign!.Allies.IsEmpty; i++)
        {
            next = engine.Advance(next, true);
            war = next.Security!.Disputes.Single(d => d.WarSince == world.Date && d.Initiator == "FJI");
        }
        Assert.True(war.Chronicle?.FirstContact < next.Date);
        Assert.True(war.Campaign!.Initiators.Length >= 60);
        Assert.True(war.Campaign.Allies.Length >= 25);
        Assert.DoesNotContain(ids[0], war.Campaign.Initiators);
        Assert.Empty(war.Campaign.Initiators.Intersect(war.Campaign.Allies));
        Assert.Equal(war.Campaign.Initiators.Length, war.Campaign.Initiators.Distinct().Count());
        Assert.Single(declared.Events, e => e.Type == "war_declared" && e.CountryId == "FJI");
        var episode = war.ActiveWarId;
        var activeRegions = new HashSet<string>();
        var alliedDeployments = new HashSet<string>();
        var policies = new RegionalServicePolicies(Scenario, Scenario.Security!);
        var catalog = Scenario.Security!.ServiceLosses!.Value.Select(r => (r.CountryId, r.RegionId)).ToHashSet();
        for (var day = 0; day < 130; day++)
        {
            next = engine.Advance(next, true);
            var state = next.Security!;
            war = state.Disputes.Single(d => d.ActiveWarId == episode);
            var local = war.Battles.Where(b => b.LocalParties != null).ToDictionary(b => b.Id);
            var extra = policies.Additional(state).Select(r => (r.CountryId, r.RegionId)).ToHashSet();
            foreach (var b in state.BattleUpdates.Where(b => local.ContainsKey(b.BattleId) && b.Calculation != null))
            {
                activeRegions.Add(b.RegionId!);
                var pair = local[b.BattleId].LocalParties!;
                Assert.True(war.Opposes(pair.SideA, pair.SideB));
                foreach (var p in b.Participation!.Value)
                {
                    var principal = p.Side == ConflictSide.A ? pair.SideA : pair.SideB;
                    var opponent = p.Side == ConflictSide.A ? pair.SideB : pair.SideA;
                    Assert.True(war.Opposes(p.CountryId, opponent));
                    Assert.False(war.Opposes(p.CountryId, principal));
                    if (p.CountryId != principal)
                    {
                        Assert.True(p.DeployedPersonnel > 0);
                        Assert.Contains(local[b.BattleId].Coalition!.Value, c => c.CountryId == p.CountryId &&
                            c.Side == p.Side && c.JoinedOn <= next.Date && c.LeftOn == null);
                        alliedDeployments.Add(p.CountryId);
                    }
                    Assert.True(catalog.Contains((p.CountryId, b.RegionId!)) || extra.Contains((p.CountryId, b.RegionId!)));
                }
            }
            if (next.Date.Day != 1) continue;
            var blocked = WarCoalition.Hostilities(state);
            foreach (var buyer in next.Countries)
            {
                Assert.DoesNotContain(buyer.EconomyReport!.Suppliers, f => f.DeliveredUsd > 1e-6 &&
                    blocked.Contains(BilateralDiplomacy.Key(buyer.Id, f.Supplier)));
                Assert.DoesNotContain(next.Power!.Countries[buyer.Id].Purchases, f => f.InvoiceUsd > 1e-6 &&
                    blocked.Contains(BilateralDiplomacy.Key(buyer.Id, f.Supplier)));
            }
        }
        var reviews = string.Join(", ", (war.FrontReview ?? []).GroupBy(r => r.Reason).Select(g => $"{g.Key} ({g.Count()})"));
        var battles = string.Join(", ", war.Battles.Select(b => $"{b.RegionId} {b.ActiveDays}d {b.PauseReason ?? b.Outcome}"));
        Assert.True(activeRegions.Count >= 2,
            $"Fought in {activeRegions.Count} regions. {war.Chronicle?.Strategy?.Scale}, {war.Chronicle?.Days} days, " +
            $"pressure {WarEffort.Pressure(war)}, {war.Members().Count()} partners. Reviews [{reviews}]. Fronts [{battles}].");
        Assert.NotEmpty(alliedDeployments);
        Assert.True(engine.CanRestore(next));
    }

    [Fact]
    public void CoalitionTalksRespectConflictingTreatiesAndACabinetCanReconsiderWithoutReplayingTheCouncil()
    {
        var world = CoalitionWorld(["CZE", "FJI", "CAN", "AUS"], ("CAN", "CZE", 100), ("AUS", "CZE", 100),
            ("FJI", "CAN", 0), ("AUS", "FJI", 0));
        var state = world.Security! with
        {
            DefensePacts = [new("first", "First", world.Date, true, ["CZE", "CAN", "AUS"], 100, []),
                new("second", "Second", world.Date, true, ["FJI", "AUS"], 100, [])]
        };
        var engine = new WorldEngine(Scenario);
        var declared = engine.Declare(world with { Security = state }, "FJI", "CZE", null);
        var unwilling = declared with
        {
            Countries = [.. declared.Countries.Select(c => c.Id is "CAN" or "AUS" ? c with { GovernmentSupport = 10 } : c)]
        };
        var next = engine.Advance(unwilling, true);
        var war = next.Security!.Disputes.Single(d => d.Initiator == "FJI" && d.WarSince == world.Date);
        Assert.Empty(war.Members());
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var talks = new CoalitionDiplomacy(Scenario, next.Security, null, world.Countries.ToDictionary(c => c.Id),
            state.Defense.ToDictionary(f => f.CountryId), world.Date.AddDays(30), events);
        Assert.Empty(talks.Negotiate(war, opening: false).Members());
        war = war with
        {
            Chronicle = war.Chronicle! with { FirstContact = next.Date },
            Councils = [new("First", next.Date, "CZE", true, [])]
        };
        var revised = talks.Negotiate(war, opening: false);
        Assert.Equal("CAN", Assert.Single(revised.Members()).CountryId);
        Assert.Equal(war.Councils, revised.Councils);
        Assert.DoesNotContain(events, e => e.Type == "collective_defense");
        Assert.False(CoalitionDiplomacy.Due(revised with { PeaceOn = next.Date }, world.Date.AddDays(30)));
        Assert.False(CoalitionDiplomacy.Due(revised with { DomesticOpposition = new("local", "Local", 50, 50, "test") },
            world.Date.AddDays(30)));
    }
}
