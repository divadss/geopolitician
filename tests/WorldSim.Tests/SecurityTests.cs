using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void PublishedPersonnelTotalsReconcileWithEveryRegionalDeploymentAndService()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var defense = opening.Security!.Defense;
        Assert.True(defense.Length >= 165);
        Assert.Equal(59_600, defense.Single(item => item.CountryId == "CZE").ActivePersonnel);
        foreach (var country in defense.Where(item => item.ActivePersonnel > 0))
        {
            var composition = country.Composition!;
            Assert.Equal(country.ActivePersonnel, composition.Presence.Sum(row => row.Personnel));
            Assert.Equal(0, composition.UnassignedPersonnel);
            Assert.All(composition.Services, account => Assert.Equal(account.Plan.Personnel ?? 0,
                composition.Presence.Where(row => row.Branch == account.Plan.Branch).Sum(row => row.Personnel)));
        }

        var old = opening with { Security = opening.Security with
        {
            Defense = [.. defense.Where(item => item.CountryId == "ETH").Select(item => item with { Composition = null })]
        } };
        var resumed = engine.RestoreSecurity(old);
        Assert.Equal(opening.Revision, resumed.Revision);
        Assert.Equal(defense.Length, resumed.Security!.Defense.Length);
        Assert.Equal(325_500, resumed.Security.Defense.Single(item => item.CountryId == "ETH").Composition!.Presence.Sum(row => row.Personnel));
    }

    [Fact]
    public void OverlappingAccessRestrictionsExpireIndependentlyAndKeepPreviousProgress()
    {
        var fixture = Fixture();
        var start = fixture.Start;
        var first = new RegionalAccessRestriction("spring-rain", start.AddDays(2), start.AddDays(4), 0.5, "Fictional heavy rain");
        var second = new RegionalAccessRestriction("route-closure", start.AddDays(3), start.AddDays(5), 0.5, "Fictional access interruption");
        var input = fixture.Security!.Disputes[0];
        var flank = input.Fronts[1] with { Availability = 0.8, AccessRestrictions = [first, second] };
        var security = fixture.Security with { Disputes = [input with { WarSince = start, Fronts = [flank] }] };
        var engine = new WorldEngine(fixture with { Security = security });
        var state = Advance(engine, start.AddDays(3));
        var day = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.2, day.Calculation!.Availability, 8);
        Assert.Equal(2, day.Calculation.AccessRestrictions!.Count);
        Assert.True(day.Change > 0);
        state = engine.Advance(state, false);
        var partial = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.4, partial.Calculation!.Availability, 8);
        Assert.Equal(day.Score, partial.Calculation.PreviousScore, 8);
        state = engine.Advance(state, false);
        var restored = Assert.Single(state.Security!.BattleUpdates);
        Assert.Equal(0.8, restored.Calculation!.Availability, 8);
        Assert.Empty(restored.Calculation.AccessRestrictions!);
        Assert.Equal(partial.Score, restored.Calculation.PreviousScore, 8);
    }

    [Fact]
    public void DocumentedTuvaluAdmissionAddsItsVoteAfterTheRecommendationAndEffectiveDate()
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var world = new WorldEngine(source);
        var opening = Assert.Single(world.Create().Security!.Memberships!.Value);
        Assert.Equal(MembershipStatus.Applicant, opening.Status);
        var body = source.Security!.VotingBodies!.Value.Single(item => item.Id == "UN");
        Assert.DoesNotContain(body.EligibleSeats(source.Start, [opening]), item => item.CountryId == "TUV");
        var before = Advance(world, new(2000, 9, 4));
        Assert.Equal(MembershipStatus.Recommended, before.Security!.Memberships!.Value[^1].Status);
        Assert.DoesNotContain(body.EligibleSeats(before.Date, before.Security.Memberships.Value), item => item.CountryId == "TUV");
        var after = world.Advance(before, false);
        Assert.Equal(MembershipStatus.Member, after.Security!.Memberships!.Value[^1].Status);
        Assert.Contains(body.EligibleSeats(after.Date, after.Security.Memberships.Value), item => item.CountryId == "TUV");
        var resolved = Advance(world, new(2000, 9, 13));
        var ballot = resolved.Security!.InternationalDecisions!.Value.Single(item => item.ProposalId == "recommend-dialogue-sierra-leone");
        Assert.Contains(ballot.Votes, item => item.CountryId == "TUV" && item.Choice != VoteChoice.Absent);
    }

    [Fact]
    public void DomesticOppositionParticipatesWithoutCreatingAnotherStateOrSharingItsDefenseBudget()
    {
        var fixture = Fixture();
        var definition = fixture.Security!.Disputes[0];
        var opposition = new DomesticConflictParty("regional-movement", "Regional Movement", 55, 32, "Fictional control case");
        var input = definition with { SideB = "ARV", WarSince = fixture.Start,
            DomesticOpposition = opposition, Fronts = [new("ARV-01", 0.4, 0.4)] };
        var engine = new WorldEngine(fixture with { Security = fixture.Security with { Disputes = [input] } });
        var opening = engine.Create();
        var observed = engine.Advance(opening, false);
        Assert.Equal(opening.Countries.Length, observed.Countries.Length);
        Assert.Equal(opening.Regions.ToArray(), observed.Regions.ToArray());
        var battle = Assert.Single(observed.Security!.BattleUpdates);
        var actor = Assert.Single(battle.Participation!.Value, item => item.Side == ConflictSide.B);
        Assert.Equal(opposition.Name, actor.ActorName);
        Assert.Equal(opposition.Readiness, actor.Readiness);
        Assert.Equal(0.4, actor.AllocatedShare, 8);
        Assert.DoesNotContain(observed.Security.Defense, item => item.CountryId == opposition.Id);
        Assert.Equal(2, observed.Security.Defense.Single(item => item.CountryId == "ARV").ActiveDaysThisMonth);
        Assert.Equal(0, observed.Security.Defense.Single(item => item.CountryId == "LYD").ActiveDaysThisMonth);
    }

    [Theory]
    [InlineData("north-coast-port", true)]
    [InlineData("north-coast-airport", false)]
    public void SharedMilitaryPortRequiresACivilPortInTheSameRegion(string terminalId, bool valid)
    {
        var fixture = Fixture();
        using var transit = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "demo-civil-transport.json"));
        var catalog = JsonSerializer.Deserialize<CivilTransportDefinition>(transit, ScenarioLoader.JsonOptions)!;
        var transport = catalog with { Connections = [.. catalog.Connections.Where(item => item.Traffic != "passengers")] };
        var military = fixture.Security!.Defense[0] with
        {
            Composition = new([new(MilitaryBranch.Navy, 10_000, null, 0.1)],
                [new("ARV-01", MilitaryBranch.Navy, 2_000, true, terminalId, "Fictional shared port")],
                "Fictional site", EvidenceStatus.Estimated),
        };
        var scenario = fixture with { CivilTransport = transport, Security = fixture.Security with { Defense = [military], Disputes = [] } };
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(scenario, ScenarioLoader.JsonOptions));
            if (!valid)
            {
                var failure = Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
                Assert.Contains("Invalid military presence", failure.Message, StringComparison.Ordinal);
                return;
            }
            var loaded = ScenarioLoader.Load(path);
            var site = Assert.Single(new WorldEngine(loaded).Create().Security!.Defense[0].Composition!.Presence);
            Assert.Equal(terminalId, site.SharedTerminalId);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BranchAppropriationChangesAfterApprovalAndRetainsLastYearsSettlement()
    {
        var fixture = Fixture();
        var active = fixture.Security!.Defense[0];
        var approved = new DateOnly(2000, 1, 15);
        var effective = new DateOnly(2000, 2, 1);
        var composition = new MilitaryComposition(
            [new(MilitaryBranch.Land, 50_000, null, 0.5), new(MilitaryBranch.Air, 20_000, null, 0.25)],
            [], "Fictional control case", EvidenceStatus.Estimated);
        var revision = new DefenseBudgetRevision("new-priorities", approved, effective, "Fictional budget revision",
            0.04, new Dictionary<MilitaryBranch, double> { [MilitaryBranch.Land] = 0.3, [MilitaryBranch.Air] = 0.5 });
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with { Defense = [active with { Composition = composition, BudgetRevisions = [revision] }],
                Disputes = [] }
        });
        var opening = Assert.Single(engine.Create().Security!.Defense);
        var authorized = Assert.Single(Advance(engine, approved).Security!.Defense);
        Assert.Equal(opening.ApprovedMonthlyBudget, authorized.ApprovedMonthlyBudget);
        Assert.Equal(revision.Id, authorized.PendingBudget?.Id);
        var changed = Assert.Single(Advance(engine, effective).Security!.Defense);
        Assert.Null(changed.PendingBudget);
        Assert.Equal(revision.Id, changed.BudgetAuthority?.Id);
        Assert.Equal(opening.ApprovedMonthlyBudget * 0.75, changed.LastMonthlySpending);
        Assert.Equal(opening.ApprovedMonthlyBudget * 2, changed.ApprovedMonthlyBudget);
        Assert.Equal(0.5, changed.Composition!.Services.Single(item => item.Plan.Branch == MilitaryBranch.Air).Plan.BudgetShare);
        Assert.Equal(changed.ApprovedMonthlyBudget!.Value, changed.Composition.Services.Sum(item => item.Approved)!.Value, 8);
        var yearLater = Assert.Single(Advance(engine, effective.AddYears(1)).Security!.Defense);
        Assert.Equal(changed.LastMonthlySpending, yearLater.SpendingYearAgo);
        Assert.Equal(changed.Composition.Services[1].Spent, yearLater.Composition!.Services[1].SpentYearAgo);
    }

    [Fact]
    public void ANewCrisisCanRenewAnOldDisputeWithoutRewritingItsEarlierBattles()
    {
        var fixture = Fixture();
        var definition = fixture.Security!.Disputes[0];
        var trigger = new ConflictRenewal("renewed-mandate", new(2000, 5, 15), "Fictional breakdown in negotiations", 100, 0);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with { Disputes = [definition with { Renewals = [trigger] }] }
        });
        var before = Advance(engine, trigger.ReviewOn.AddDays(-1));
        var settled = Dispute(before);
        Assert.NotNull(settled.PeaceOn);
        Assert.Null(settled.EarlierWars);
        var renewed = engine.Advance(before, false);
        var current = Dispute(renewed);
        Assert.Equal(trigger.ReviewOn, current.WarSince);
        Assert.Null(current.PeaceOn);
        Assert.Equal("border-dispute-renewed-mandate", current.ActiveWarId);
        var earlier = Assert.Single(current.EarlierWars!.Value);
        Assert.Equal(settled.PeaceOn, earlier.EndedOn);
        Assert.Equal(settled.Battles, earlier.Battles);
        Assert.Equal(settled.Battles[0].Id, current.Battles[0].PreviousBattleId);
        Assert.NotEqual(settled.Battles[0].Id, current.Battles[0].Id);
        Assert.Contains(renewed.Events, item => item.Type == "war_renewed");
    }

    [Fact]
    public void ACoalitionMemberSharesAConservedCapacityAndWithdrawalKeepsTheBattleRunning()
    {
        var fixture = Fixture();
        var mandate = new CoalitionMandate("VES", ConflictSide.B, fixture.Start.AddDays(1), fixture.Start.AddDays(3),
            0.8, "Fictional authorization to participate", Morale: 60);
        var original = fixture.Security!.Disputes[0];
        var fronts = original.Fronts.Select(front => front with
        {
            Coalition = [mandate], ExhaustionA = 0, ExhaustionB = 0
        }).ToImmutableArray();
        var composition = new MilitaryComposition([new(MilitaryBranch.Land, 40_000, null, 1)],
            [new("ARV-01", MilitaryBranch.Land, 20_000)], "Fictional opening roster", EvidenceStatus.Estimated);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with
            {
                Defense = fixture.Security.Defense.Add(new("VES", 40_000, null, 0.02, 75, composition)),
                Disputes = [original with { WarSince = fixture.Start, Fronts = fronts }],
            }
        });
        var opening = engine.Create();
        Assert.All(Dispute(opening).Battles, battle => Assert.Empty(battle.Coalition!.Value));
        var joined = engine.Advance(opening, false);
        var journal = joined.Security!.BattleUpdates;
        var northern = journal[0].Participation!.Value.Single(item => item.CountryId == "VES");
        var valley = journal[1].Participation!.Value.Single(item => item.CountryId == "VES");
        Assert.Equal(0.5 / 1.3, northern.AllocatedShare, 8);
        Assert.Equal(1, northern.AllocatedShare + valley.AllocatedShare, 8);
        Assert.Equal(2, joined.Events.Count(item => item.Type == "coalition_joined"));

        var withdrawn = Advance(engine, fixture.Start.AddDays(3));
        Assert.All(withdrawn.Security!.BattleUpdates, entry => Assert.DoesNotContain(entry.Participation!.Value, item => item.CountryId == "VES"));
        Assert.Equal(2, withdrawn.Events.Count(item => item.Type == "coalition_left"));
        Assert.All(Dispute(withdrawn).Battles, battle =>
        {
            Assert.Null(battle.ClosedOn);
            Assert.Equal(3, battle.ActiveDays);
            Assert.Equal(mandate.Until, Assert.Single(battle.Coalition!.Value).LeftOn);
        });
        Assert.All(Dispute(joined).Battles, battle => Assert.Null(Assert.Single(battle.Coalition!.Value).LeftOn));
    }

    [Fact]
    public void AGuaranteeChangesOnlyDirectionalPoliticalRiskAndExpiresOnItsOwnDate()
    {
        var scenario = Fixture();
        var start = scenario.Start;
        var security = scenario.Security! with { Guarantees =
            [new("VES", "LYD", start, start.AddDays(10), 0.9, "Fictional assurance", "Control case")] };
        var protectedEngine = new WorldEngine(scenario with { Security = security });
        var comparison = new WorldEngine(scenario);
        var reference = comparison.Create();
        var opening = protectedEngine.Create();
        Assert.Equal(reference.Security!.Defense, opening.Security!.Defense.ToArray());
        var assessment = Dispute(opening).Escalation!.Value[0];
        var unprotected = Dispute(reference).Escalation!.Value[0];
        Assert.Equal(45, assessment.ViewedByA.Risk - unprotected.ViewedByA.Risk, 7);
        Assert.Equal(unprotected.ViewedByB, assessment.ViewedByB);
        Assert.Null(Dispute(Advance(protectedEngine, start.AddDays(7))).WarSince);
        Assert.NotNull(Dispute(Advance(comparison, start.AddDays(7))).WarSince);
        var expired = Dispute(Advance(protectedEngine, start.AddDays(10))).Escalation!.Value[^1];
        Assert.Equal(0, expired.ViewedByA.PoliticalCost);
        Assert.Equal(start.AddDays(10), expired.On);

        var continuing = security.Guarantees!.Value[0] with { Until = new DateOnly(2000, 3, 10) };
        var longCrisis = new WorldEngine(scenario with { Security = security with { Guarantees = [continuing] } });
        var february = Advance(longCrisis, new(2000, 2, 1));
        Assert.True(february.Countries[0].CrisisInvestmentRisk > 0);
        Assert.Equal(0, february.Countries[1].CrisisInvestmentRisk);
        var april = Advance(longCrisis, new(2000, 4, 1));
        Assert.True(april.Countries[0].CrisisInvestmentRisk < Advance(longCrisis, new(2000, 3, 1)).Countries[0].CrisisInvestmentRisk);
    }

    [Theory]
    [InlineData(VoteRule.CouncilSubstantive, false)]
    [InlineData(VoteRule.CouncilProcedural, true)]
    public void APermanentNegativeVoteBlocksOnlySubstantiveCouncilDecisions(VoteRule rule, bool adopted)
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var original = source.Security!.Proposals!.Value.Single(item => item.Id == "horn-border-mediation");
        var proposal = original with { Rule = rule, BaseSupport = 60,
            SupportAdjustments = new Dictionary<string, double> { ["RUS"] = -100 }, RequirePartiesToAbstain = false };
        var engine = new WorldEngine(source with { Security = source.Security with { Proposals = [proposal] } });
        Assert.Null(Advance(engine, proposal.VoteOn.AddDays(-1)).Security!.InternationalDecisions?.SingleOrDefault());
        var state = Advance(engine, proposal.VoteOn);
        var record = Assert.Single(state.Security!.InternationalDecisions!.Value);
        Assert.Equal(15, record.Votes.Length);
        Assert.Equal(9, record.RequiredFor);
        Assert.Equal(adopted, record.Adopted);
        Assert.Equal(adopted, record.MediationOffered);
        Assert.Equal(VoteChoice.Against, record.Votes.Single(vote => vote.CountryId == "RUS").Choice);
        if (adopted) Assert.Empty(record.Vetoes);
        else Assert.Equal("RUS", Assert.Single(record.Vetoes));
        Assert.Equal(adopted, state.Security.Disputes[0].MediationOfferedOn.HasValue);
    }

    [Fact]
    public void OverlappingContestsShareOneCivilianImpactAndUseTheHigherIntensity()
    {
        var fixture = Fixture();
        var original = fixture.Security!.Disputes[0];
        var first = original with { WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.2, 0.2, OpeningIntensity: BattleIntensity.High)] };
        var second = original with { Id = "second-dispute", SideA = "VES", WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.2, 0.2, OpeningIntensity: BattleIntensity.Low)] };
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security with { Disputes = [first, second], CivilianImpacts =
                [new("LYD-01", 0.2, 0.4, 200, "Fictional disruption model", Casualties: new(4, 130), CapitalDamageSharePerMonth: 0.05)] }
        });
        var oneDay = engine.Advance(engine.Create(), false);
        var impact = Assert.Single(oneDay.Security!.CivilianImpacts!.Value);
        Assert.Equal(1, impact.WeightedDays);
        Assert.Equal(2, impact.BattleIds.Length);
        var initialCasualties = Assert.Single(oneDay.Security.CivilianCasualties!.Value);
        Assert.Equal(4, initialCasualties.Deaths);
        Assert.Equal(130, initialCasualties.Injuries);
        Assert.Equal(-4, DisplacementLedger.PresenceChanges(oneDay.Security)["LYD-01"]);
        Assert.Contains(oneDay.Security.BattleUpdates, item => item.Intensity == BattleIntensity.High);
        var february = Advance(engine, new(2000, 2, 1));
        var stable = Advance(new WorldEngine(fixture), new(2000, 2, 1));
        var observed = february.Regions.Single(item => item.Id == "LYD-01").PublicServices!.Healthcare!;
        var control = stable.Regions.Single(item => item.Id == "LYD-01").PublicServices!.Healthcare!;
        Assert.True(observed.Capacity.Demand > control.Capacity.Demand);
        Assert.True(observed.Capacity.PhysicalUnits < control.Capacity.PhysicalUnits);
        var closingCasualties = Assert.Single(february.Security!.CivilianCasualties!.Value);
        Assert.Equal(closingCasualties.Injuries - closingCasualties.LastMonthTreated, closingCasualties.AwaitingCare);
        Assert.True(closingCasualties.LastMonthTreated > 0);
        var accounts = february.Regions.Single(item => item.Id == "LYD-01").Accounts!;
        Assert.True(accounts.ConflictCapitalLoss > 0);
        Assert.Equal(accounts.ConflictCapitalLoss, accounts.CapitalRecovery!.Unrestored);
        Assert.Equal(0, accounts.CapitalRecovery.Restored);
        Assert.True(accounts.ProductiveCapital < stable.Regions.Single(item => item.Id == "LYD-01").Accounts!.ProductiveCapital);
        Assert.Equal(0, accounts.StatisticalDiscrepancy, 8);
    }

    [Fact]
    public void ReconstructionUsesDeliveredInvestmentAfterCoveringDepreciation()
    {
        var engine = new WorldEngine(Fixture());
        var february = Advance(engine, new(2000, 2, 1));
        var region = february.Regions.Single(item => item.Id == "LYD-01");
        var opening = region.Accounts! with
        {
            ProductiveCapital = region.Accounts.ProductiveCapital * 0.1,
            IndustryInventory = 10 * region.Accounts.Production.Industry.RealOutput,
            ConflictCapitalLoss = 1_000
        };
        var state = february with { Date = new(2000, 2, 29),
            Regions = february.Regions.Replace(region, region with { Accounts = opening }) };
        var march = engine.Advance(state, false).Regions.Single(item => item.Id == region.Id).Accounts!;
        var recovery = march.CapitalRecovery!;
        Assert.True(recovery.Restored > 0);
        Assert.True(recovery.Unrestored > 0);
        Assert.Equal(opening.ConflictCapitalLoss, recovery.Unrestored + recovery.Restored, 8);
        Assert.Equal(recovery.Restored, march.ProductiveCapital - opening.ProductiveCapital, 8);
        Assert.InRange(recovery.SettledSpending, double.Epsilon, march.Expenditure.FixedInvestment);
        Assert.Equal(0, march.StatisticalDiscrepancy, 8);
        Assert.Equal(recovery, System.Text.Json.JsonSerializer.Deserialize<MonthlyAccounts>(
            System.Text.Json.JsonSerializer.Serialize(march))!.CapitalRecovery);
    }

    [Fact]
    public void DisplacedResidentsAddToHostDemandAndReturnAfterTheQuietPeriod()
    {
        var fixture = Fixture();
        var initial = fixture.Security!.Disputes[0];
        var definition = initial with { WarSince = fixture.Start,
            Fronts = [new("LYD-01", 0.3, 0.3, 58, 58, OpeningIntensity: BattleIntensity.High)] };
        var security = fixture.Security with { Disputes = [definition] };
        var impacts = new ConflictImpactPolicy("LYD-01", 0, 0, 0, "Fictional displacement and return inputs",
            new("LYD-02", 1_000, 500, 2_000, 20));
        var engine = new WorldEngine(fixture with { Security = security with { CivilianImpacts = [impacts] } });
        var reference = new WorldEngine(fixture with { Security = security });
        var february = Advance(engine, new(2000, 2, 1));
        var displacement = Assert.Single(february.Security!.Displacement!.Value);
        Assert.Equal(2_000, displacement.Away);
        var presence = DisplacementLedger.PresenceChanges(february.Security);
        Assert.Equal(0, presence.Values.Sum());
        Assert.Equal(-2_000, presence["LYD-01"]);
        Assert.Equal(2_000, presence["LYD-02"]);
        var normal = Advance(reference, february.Date);
        Assert.True(TreatmentDemand(february, "LYD-02") > TreatmentDemand(normal, "LYD-02"));
        Assert.True(TreatmentDemand(february, "LYD-01") < TreatmentDemand(normal, "LYD-01"));
        var march = Advance(engine, new(2000, 3, 1));
        Assert.Empty(DisplacementLedger.PresenceChanges(march.Security));
        Assert.Equal(2_000, Assert.Single(march.Security!.Displacement!.Value).LastMonthReturned);

        static int TreatmentDemand(WorldState state, string region) =>
            state.Regions.Single(item => item.Id == region).PublicServices!.Healthcare!.Capacity.Demand;
    }

    [Fact]
    public void FiscalHandoverAcrossCurrenciesReconcilesLocalBooksAndTheReceivingTreasury()
    {
        var fixture = Fixture();
        var transfer = new AdministrationAgreement("cross-currency", "ARV-02", "ARV", "LYD", new(2000, 3, 1),
            "Fictional revenue and spending agreement");
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security! with { AdministrationAgreements = [transfer] }
        });
        var baseline = new WorldEngine(fixture);
        var beforeClose = Advance(engine, new(2000, 3, 31));
        var openingQuotes = beforeClose.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
        var rate = openingQuotes["CROWN"] / openingQuotes["SOL"];
        var state = engine.Advance(beforeClose, false);
        var tax = state.Countries.Single(item => item.Id == "LYD");
        var defense = state.Security!.Defense.Single(item => item.CountryId == "LYD");
        var arvRegion = state.Regions.Single(item => item.Id == transfer.RegionId);
        var lyd = state.Regions.Where(item => item.Id.StartsWith("LYD-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(lyd.Sum(item => item.Accounts!.IncomeTax) + arvRegion.Accounts!.IncomeTax * rate, tax.IncomeTaxCollected, 8);
        Assert.Equal(lyd.Sum(item => item.Accounts!.Expenditure.GovernmentConsumption) +
            arvRegion.Accounts.Expenditure.GovernmentConsumption * rate, tax.Budget!.PublicConsumption, 8);
        Assert.Equal(defense.LastMonthlySpending!.Value,
            lyd.Sum(item => item.Accounts!.Production.Defense) + arvRegion.Accounts.Production.Defense * rate, 8);
        Assert.All(state.Regions, item => Assert.Equal(0, item.Accounts!.StatisticalDiscrepancy, 8));
        Assert.Equal(Advance(baseline, transfer.EffectiveOn).Regions.ToArray(), Advance(engine, transfer.EffectiveOn).Regions.ToArray());
    }

    [Fact]
    public void DatedAdministrationAgreementMovesFiscalResponsibilityWithoutDuplicatingTheRegion()
    {
        var fixture = Fixture();
        var transfer = new AdministrationAgreement("civil-transfer", "LYD-01", "LYD", "VES",
            new(2000, 3, 1), "Fictional civil administration agreement");
        var conditional = new AdministrationAgreement("unratified", "ARV-01", "ARV", "LYD",
            new(2000, 2, 1), "Requires ratification", "border-dispute", TransferAccounts: false);
        var engine = new WorldEngine(fixture with
        {
            Security = fixture.Security! with { AdministrationAgreements = [conditional, transfer] }
        });
        var comparison = new WorldEngine(fixture);
        var before = Advance(engine, transfer.EffectiveOn.AddDays(-1));
        Assert.Empty(before.Security!.Administration!.Value);
        var changed = engine.Advance(before, false);
        var record = Assert.Single(changed.Security!.Administration!.Value);
        Assert.Equal("LYD", record.RecognizedTerritory);
        Assert.Equal("VES", record.Administrator);
        Assert.Equal("VES", record.AccountingAuthority);
        Assert.Equal(Advance(comparison, changed.Date).Regions.ToArray(), changed.Regions.ToArray());
        var april = Advance(engine, new(2000, 4, 1));
        Assert.Equal(fixture.Countries.SelectMany(item => item.Regions).Select(item => item.Id), april.Regions.Select(item => item.Id));
        var ves = april.Countries.Single(item => item.Id == "VES");
        var lyd = april.Countries.Single(item => item.Id == "LYD");
        var region = april.Regions.ToDictionary(item => item.Id, StringComparer.Ordinal);
        Assert.Equal(region["VES-01"].Accounts!.IncomeTax + region["VES-02"].Accounts!.IncomeTax + region["LYD-01"].Accounts!.IncomeTax,
            ves.IncomeTaxCollected, 8);
        Assert.Equal(region["LYD-02"].Accounts!.IncomeTax, lyd.IncomeTaxCollected, 8);
        Assert.All(april.Regions, item => Assert.Equal(0, item.Accounts!.StatisticalDiscrepancy, 8));
        Assert.Empty(before.Security.Administration.Value);
    }

    [Fact]
    public void SanctionsAffectOnlyImplementedDaysAndLeaveHumanitarianShipmentsExempt()
    {
        var fixture = Fixture();
        var sanction = new EnergySanction("energy", "ARV", "LYD", new(2000, 1, 1), new(2000, 1, 6),
            new(2000, 1, 16), new(2000, 1, 21), 0.5, "Fictional trade restriction");
        var aid = new FoodAidOffer("food", "ARV-02", "LYD-01", new(2000, 1, 7), new(2000, 1, 1),
            new(2000, 1, 1), 0.25, 0.25, true, "Fictional emergency");
        var engine = new WorldEngine(fixture with { Security = fixture.Security! with { Sanctions = [sanction], FoodAid = [aid] } });
        Assert.Null(Assert.Single(engine.Create().Security!.Sanctions!.Value).ImplementedOn);
        var january = Advance(engine, new(2000, 2, 1));
        var record = Assert.Single(january.Security!.Sanctions!.Value);
        var restricted = 60 * 15 / 31d * 0.5;
        Assert.Equal(restricted, record.LastContractUnitsRestricted, 8);
        Assert.Equal(60 - restricted, january.EnergyFlows[0], 8);
        Assert.Equal(16, january.EnergyFlows[1]);
        Assert.Equal(sanction.BackedFrom, record.ImplementedOn);
        Assert.Equal(sanction.ReviewOn, record.ReviewedOn);
        Assert.Equal(sanction.EndsOn, record.EndedOn);
        Assert.Equal(0.25, Assert.Single(january.Security.FoodAid!.Value).Delivered);
        Assert.Equal(60, Advance(engine, new(2000, 3, 1)).EnergyFlows[0]);
    }

    [Fact]
    public void FoodAidSeparatesPledgedAndDeliveredUnitsAndPreservesBothStockLedgers()
    {
        var fixture = Fixture();
        var offer = new FoodAidOffer("food-aid", "ARV-02", "LYD-01", new(2000, 1, 5), new(2000, 1, 1),
            new(2000, 2, 1), 0.5, 0.25, true, "Fictional emergency");
        var engine = new WorldEngine(fixture with { Security = fixture.Security! with { FoodAid = [offer] } });
        var pledged = Advance(engine, offer.PledgedOn);
        Assert.Equal(0, Assert.Single(pledged.Security!.FoodAid!.Value).Delivered);
        Assert.Equal(0, Assert.Single(pledged.Security.FoodAid.Value).RecipientTrustOn(pledged.Date, offer.PledgedUnits));
        var february = Advance(engine, new(2000, 2, 1));
        var program = Assert.Single(february.Security!.FoodAid!.Value);
        Assert.Equal(0.25, program.Delivered);
        Assert.Equal(4, program.RecipientTrustOn(february.Date, offer.PledgedUnits), 8);
        Assert.Equal(2, program.RecipientTrustOn(february.Date.AddYears(1), offer.PledgedUnits), 8);
        Assert.Equal(1, program.RecipientTrustOn(february.Date.AddYears(2), offer.PledgedUnits), 8);
        TestLedger(offer.FromRegion, received: 0, sent: 0.25);
        TestLedger(offer.ToRegion, received: 0.25, sent: 0);
        Assert.Equal(offer.PledgedUnits, Assert.Single(Advance(engine, new(2000, 3, 1)).Security!.FoodAid!.Value).Delivered);

        void TestLedger(string regionId, double received, double sent)
        {
            var old = pledged.Regions.Single(item => item.Id == regionId);
            var current = february.Regions.Single(item => item.Id == regionId);
            var accounts = current.Accounts!;
            var food = accounts.Food!;
            Assert.Equal(received, food.AidReceived);
            Assert.Equal(sent, food.AidSent);
            Assert.Equal(current.FoodStock, old.FoodStock + food.Harvest + food.Imports - food.Exports + received - sent - food.Consumed, 8);
            Assert.Equal(0, accounts.StatisticalDiscrepancy, 8);
        }
    }

    [Fact]
    public void BranchAndRegionalPersonnelReconcileBeforeAndAfterAReassignment()
    {
        var scenario = Fixture();
        var original = scenario.Security!.Defense[0];
        var composition = new MilitaryComposition(
            [new(MilitaryBranch.Land, 60_000, null, 0.4, Infantry: 35_000),
             new(MilitaryBranch.Navy, 15_000, null, 0.2, SubmarinePersonnel: 2_000),
             new(MilitaryBranch.Air, 20_000, null, 0.2), new(MilitaryBranch.Joint, 5_000, null, 0.1)],
            [new("ARV-01", MilitaryBranch.Land, 50_000), new("ARV-02", MilitaryBranch.Land, 10_000),
             new("ARV-02", MilitaryBranch.Air, 20_000), new("LYD-01", MilitaryBranch.Navy, 15_000)],
            "Fictional control case", EvidenceStatus.Estimated,
            [new(new(2000, 1, 2), MilitaryBranch.Land, "ARV-01", "ARV-02", 2_000)]);
        var engine = new WorldEngine(scenario with
        {
            Security = scenario.Security with { Defense = [original with { ActivePersonnel = 100_000, Composition = composition }] }
        });
        var opening = engine.Create();
        var next = engine.Advance(opening, false);
        Assert.Equal(50_000, opening.Security!.Defense[0].Composition!.Presence[0].Personnel);
        Assert.Equal(48_000, next.Security!.Defense[0].Composition!.Presence[0].Personnel);
        Assert.Equal(32_000, next.Security.Defense[0].Composition!.Presence.Where(item => item.RegionId == "ARV-02").Sum(item => item.Personnel));
        var settled = Advance(engine, new(2000, 2, 1)).Security!.Defense[0];
        Assert.Equal(100_000, settled.ActivePersonnel);
        Assert.Equal(5_000, settled.Composition!.UnassignedPersonnel);
        Assert.Equal(100_000, settled.Composition.Services.Sum(item => item.Plan.Personnel));
        Assert.Equal(settled.ApprovedMonthlyBudget!.Value, settled.Composition.Services.Sum(item => item.Approved)!.Value, 8);
        Assert.Equal(settled.LastMonthlySpending!.Value, settled.Composition.Services.Sum(item => item.Spent)!.Value, 8);
        Assert.Equal(settled.LastPayroll!.Value, settled.Composition.Services.Sum(item => item.Payroll)!.Value, 8);
        Assert.All(settled.Composition.Services, item => Assert.Equal(item.Spent!.Value,
            (item.Payroll + item.Operations + item.Investment)!.Value, 8));
    }

    [Fact]
    public void MobilizationReallocatesWorkersThenReturnsThemWhenTheCommitmentEnds()
    {
        var scenario = Fixture();
        var defense = scenario.Security!.Defense[0] with { Mobilization = new(2_000, 30_000, 0.7, CommitmentMonths: 2) };
        var engine = new WorldEngine(scenario with { Security = scenario.Security with { Defense = scenario.Security.Defense.SetItem(0, defense) } });
        var february = Advance(engine, new(2000, 2, 1));
        Assert.Equal(152_000, february.Security!.Defense[0].ActivePersonnel);
        Assert.Equal(28_000, february.Security.Defense[0].Reserves);
        Assert.Equal(150_000, february.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.DefensePersonnel), 7);
        var march = Advance(engine, new(2000, 3, 1));
        Assert.Equal(152_000, march.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.DefensePersonnel), 7);
        var july = Advance(engine, new(2000, 7, 1)).Security!.Defense[0];
        Assert.Equal(150_000, july.ActivePersonnel);
        Assert.Equal(30_000, july.Reserves);
        Assert.Empty(july.ReserveCohorts!.Value);
    }

    [Fact]
    public void GovernmentsOpenWarAndAPartialCeasefireLeavesTheOtherContestRunning()
    {
        var scenario = Fixture();
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        Assert.Null(Dispute(state).WarSince);
        do state = engine.Advance(state, false);
        while (state.Date < new DateOnly(2000, 1, 16));

        var dispute = Dispute(state);
        Assert.Equal(new DateOnly(2000, 1, 8), dispute.WarSince);
        Assert.Equal("Ceasefire", dispute.Battles[0].Status);
        Assert.Equal("Active", dispute.Battles[1].Status);
        var next = engine.Advance(state, false);
        Assert.Equal(dispute.Battles[0].Score, Dispute(next).Battles[0].Score);
        Assert.Equal(dispute.Battles[0].ActiveDays, Dispute(next).Battles[0].ActiveDays);
        Assert.True(Dispute(next).Battles[1].ActiveDays > dispute.Battles[1].ActiveDays);

        var february = Advance(engine, new DateOnly(2000, 2, 1));
        var baseline = Advance(new WorldEngine(scenario with { Security = null }), new DateOnly(2000, 2, 1));
        Assert.All(february.Regions, region => Assert.InRange(Math.Abs(region.Accounts!.StatisticalDiscrepancy), 0, 1e-8));
        var defense = february.Security!.Defense[0];
        Assert.NotNull(defense.LastMonthlySpending);
        Assert.True(defense.LastMonthlySpending < defense.ApprovedMonthlyBudget);
        var military = february.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(defense.LastMonthlySpending.Value, military.Sum(region => region.Accounts!.Production.Defense), 7);
        Assert.Equal(defense.ActivePersonnel!.Value, military.Sum(region => region.Accounts!.DefensePersonnel), 7);
        Assert.Equal(military.Sum(region => region.Accounts!.Expenditure.GovernmentConsumption), february.Countries[0].Budget!.PublicConsumption, 7);
        Assert.True(military.Sum(region => region.Accounts!.Production.Industry.Jobs + region.Accounts.Production.Services.Jobs) <
            baseline.Regions.Where(region => region.Id.StartsWith("ARV-", StringComparison.Ordinal))
                .Sum(region => region.Accounts!.Production.Industry.Jobs + region.Accounts.Production.Services.Jobs));

        var march = Advance(engine, new DateOnly(2000, 3, 1));
        Assert.True(march.Security!.Defense[0].LastMonthlySpending < defense.LastMonthlySpending);
        var april = Advance(engine, new DateOnly(2000, 4, 1));
        Assert.NotNull(Dispute(april).PeaceOn);
        Assert.All(Dispute(april).Battles, battle => Assert.NotNull(battle.ClosedOn));
        Assert.Equal("ARV", Dispute(april).Battles[0].Administrator);
    }

    [Fact]
    public void AnExpiredLocalCeasefireResumesOnlyAtTheGovernmentReview()
    {
        var scenario = Fixture();
        var input = scenario.Security!.Disputes[0];
        var fronts = input.Fronts.SetItem(0, input.Fronts[0] with { ExhaustionA = 0, ExhaustionB = 0 });
        var engine = new WorldEngine(scenario with { Security = scenario.Security with { Disputes = [input with { Fronts = fronts }] } });
        var paused = Advance(engine, new DateOnly(2000, 1, 30));
        var ceasefire = Dispute(paused).Battles[0];
        Assert.NotNull(ceasefire.CeasefireUntil);
        var expiry = Advance(engine, ceasefire.CeasefireUntil.Value);
        Assert.Equal(ceasefire.ActiveDays, Dispute(expiry).Battles[0].ActiveDays);
        var reviewed = Advance(engine, ceasefire.CeasefireUntil.Value.AddDays(7));
        Assert.Null(Dispute(reviewed).Battles[0].CeasefireUntil);
        Assert.True(Dispute(reviewed).Battles[0].ActiveDays > ceasefire.ActiveDays);
    }

    [Fact]
    public void ExpandingTheOpeningCatalogKeepsTheSavedBranchAndReconcilesItsArchive()
    {
        var scenario = Fixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-opening-security-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var before = new WorldRunner(scenario, store, TimeProvider.System).Current;
            var disputes = scenario.Security!.Disputes;
            var newDispute = disputes[0] with { Id = "additional-dispute", OngoingAtOpening = true };
            var updated = scenario with { Security = scenario.Security with { Disputes = disputes.Add(newDispute) } };
            var runner = new WorldRunner(updated, store, TimeProvider.System);
            Assert.Equal(before.BranchId, runner.Current.BranchId);
            Assert.Equal(before.World.Revision, runner.Current.World.Revision);
            Assert.Equal(disputes[0].Id, runner.Current.World.Security!.Disputes[0].Id);
            Assert.Contains(runner.Checkpoint(updated.Start)!.World.Security!.Disputes,
                item => item.Id == newDispute.Id && item.WarSince == updated.Start);
            runner.Execute(new(Guid.NewGuid(), "step", null));
            Assert.Contains(runner.Current.World.Security!.BattleUpdates, item => item.BattleId.StartsWith(newDispute.Id, StringComparison.Ordinal));
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheBattleHistoryIsDurableUniqueAndLimitedByTheReadDate()
    {
        var scenario = Fixture();
        var directory = Directory.CreateTempSubdirectory("worldsim-security-");
        try
        {
            var path = Path.Combine(directory.FullName, "world.db");
            Guid branch;
            string battle;
            using (var store = new SqliteRunStore(path))
            {
                var runner = new WorldRunner(scenario, store, TimeProvider.System);
                var command = new WorldCommand(Guid.NewGuid(), "month", null);
                Assert.Equal(runner.Execute(command), runner.Execute(command));
                branch = runner.Current.BranchId;
                battle = Dispute(runner.Current.World).Battles[0].Id;
            }
            using var reopened = new SqliteRunStore(path);
            var restored = new WorldRunner(scenario, reopened, TimeProvider.System);
            Assert.Equal(branch, restored.Current.BranchId);
            var cutoff = new DateOnly(2000, 1, 20);
            var history = restored.BattleHistory(branch, battle, cutoff, 5);
            Assert.Equal(5, history.Count);
            Assert.Equal(history.Count, history.Select(day => day.Date).Distinct().Count());
            Assert.Equal(cutoff, history[0].Date);
            Assert.All(history, day => Assert.Null(day.Outcome));
            Assert.Empty(restored.Checkpoint(scenario.Start)!.World.Security!.Disputes[0].Battles);
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory.FullName, "world.db"),
                DefaultTimeout = 5
            }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    private static DisputeState Dispute(WorldState state) => Assert.Single(state.Security!.Disputes);

    private static WorldState Advance(WorldEngine engine, DateOnly through)
    {
        var state = engine.Create();
        while (state.Date < through) state = engine.Advance(state, false);
        return state;
    }

    private static Scenario Fixture()
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        return source with
        {
            Id = "security-test",
            Tourism = null,
            Security = new([
                new("ARV", 150_000, 30_000, 0.02, 60), new("LYD", 150_000, null, 0.02, 60)
            ], [new("border-dispute", "Two-region dispute", "ARV", "LYD", "Maintain administration", "Contest administration",
                -80, -70, null, [new("ARV-01", 0.2, 0.2, 58, 58), new("LYD-01", 0.8, 0.05)])], true)
        };
    }
}
