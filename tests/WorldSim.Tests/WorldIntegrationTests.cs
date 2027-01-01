using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static Scenario Scenario => WorldTestData.Opening;
    private static readonly Lazy<WorldState> February = new(() =>
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Create();
        while (world.Date.Month == 1) world = engine.Advance(world, true);
        return world;
    });

    [Fact]
    public void ConcurrentAccountsAreIndependentOfOrderingAndUsePublishedRates()
    {
        var world = February.Value;
        var state = world.Security!;
        const string country = "USA";
        var date = world.Date;
        var definition = Scenario.Countries.Single(c => c.Id == country);
        var force = state.Defense.Single(f => f.CountryId == country);
        DisputeState Episode(int i) => new($"d{i}", "Concurrent", country, $"other{i}", "", "", 0, 0, date, null,
            null, "", [new($"b{i}", definition.Regions[i].Id, country, date, 0, 0, 0, 0, [])], ActiveWarId: $"opinion-{i}");
        BattleDay Day(int i) => new($"b{i}", date, "Active", 0, 0, 1, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), Intensity: BattleIntensity.Low,
            Participation: [new(country, ConflictSide.A, .5, 50, 50)], RegionId: definition.Regions[i].Id);
        var before = state with { Disputes = [Episode(0), Episode(1)], ServiceLosses = [] };
        var after = before with
        {
            BattleUpdates = [Day(0), Day(1)],
            ServiceLosses = [new(country, MilitaryBranch.Land, 10, date, Deaths: 2, Injuries: 8)]
        };
        var rates = world.Currencies.Select(c => c with { UnitsPerDollar = 2 }).ToImmutableArray();
        foreach (var current in new[] { after, after with { Disputes = [.. after.Disputes.Reverse()] } })
        {
            var output = new ConflictEvolution(Scenario).Record(before, current, date,
                ImmutableArray.CreateBuilder<WorldEvent>(), rates);
            Assert.All(output.Disputes, d =>
            {
                var history = d.Chronicle!;
                Assert.Equal(1, history.ServiceDeaths);
                Assert.Equal(4, history.Injured);
                Assert.Equal(.25 * force.ApprovedMonthlyBudget!.Value / 2 / 29 / 2, history.CostUsd, 7);
                Assert.Contains(country, history.Participants!.Value);
            });
            var located = new ConflictEvolution(Scenario).Record(before, current, date,
                ImmutableArray.CreateBuilder<WorldEvent>(), rates, [new(country, definition.Regions[1].Id, null, 2, 8)]);
            Assert.Equal(2, located.Disputes.Single(d => d.Id == "d1").Chronicle!.ServiceDeaths);
            Assert.Equal(0, located.Disputes.Single(d => d.Id == "d0").Chronicle!.ServiceDeaths);
        }
    }

    [Fact]
    public void AffectedResidentsAreCountedOnceInOverseasHistoryWithoutALocalFront()
    {
        var w = February.Value;
        var r = w.Regions[0].Id;
        var d = w.Security!.Disputes.First() with
        {
            WarSince = w.Date,
            PeaceOn = null,
            Battles = [],
            Chronicle = null,
            Campaign = new("civil", "B", ["A"], [], [])
        };
        var before = w.Security with { Disputes = [d], BattleUpdates = [], Displacement = [], CivilianImpacts = [] };
        var after = before with
        {
            Displacement = [new(r, w.Regions[1].Id, 73)],
            CivilianImpacts = [new(r, 1.5, [], Reports: [new(w.Date, d.Id, "air", "one"), new(w.Date, d.Id, "sea", "two")])]
        };
        var result = new ConflictEvolution(Scenario).Record(before, after, w.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal(73, result.Disputes.Single().Chronicle!.Displaced);
    }

    [Fact]
    public void PersonnelStatusesCloseWithoutDoubleCounting()
    {
        var w = February.Value;
        var c = w.Countries.Single(x => x.Id == "USA");
        var r = Scenario.Countries.Single(x => x.Id == c.Id).Regions[0];
        var s = w.Security! with
        {
            ServiceRecovery = [new("a", c.Id, r.Id, MilitaryBranch.Land, w.Date, 3, 3, 0, 0, "missing"),
                new("b", c.Id, r.Id, MilitaryBranch.Land, w.Date, 2, 2, 0, 0, "captive"),
                new("c", c.Id, r.Id, MilitaryBranch.Land, w.Date, 5, 2, 0, 0, DisabilityCases: 1)],
            ServiceLosses = [new(c.Id, MilitaryBranch.Land, 10, w.Date, 0, 5, 5, 0, 0, Missing: 3, Captive: 2)]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ConflictRecoveryCalendar.AdvanceServiceRecovery(s, w.Countries.ToDictionary(x => x.Id), w.Date, events);
        var row = Assert.Single(next.ServiceLosses!.Value);
        Assert.Equal(0, row.Missing + row.Captive + row.Recovering);
        Assert.Equal(3, row.Located);
        Assert.Equal(2, row.Released);
        Assert.Equal(1, row.Disabled);
        Assert.Equal(10, row.ReturnedToCivilianLife + row.ReturnedToService);
        Assert.Equal(3, events.Select(e => e.Id).Distinct().Count());
        Assert.Empty(next.ServiceRecovery!.Value);
    }

    [Fact]
    public void OffshoreReportsNeedCombatAndOnlyCurrentMaritimeContactCanProduceSeaNews()
    {
        var world = February.Value;
        var state = world.Security!;
        var news = new CivilDamageNews(Scenario);
        var a = Scenario.Countries[0];
        var b = Scenario.Countries[1];
        var campaign = new OverseasCampaign("sample", b.Id, [a.Id], [], [a.Id, b.Id], 3);
        var dispute = state.Disputes.First() with
        {
            SideA = a.Id,
            SideB = b.Id,
            Initiator = a.Id,
            Campaign = campaign,
            WarSince = world.Date,
            PeaceOn = null,
            Battles = []
        };
        var current = state with { Disputes = [dispute], BattleUpdates = [] };
        var prior = current with { Disputes = [dispute with { Campaign = campaign with { MaritimeDays = 2 } }] };
        var quiet = current with { Disputes = [dispute with { Campaign = campaign with { Engaged = [] } }] };
        var peace = current with { Disputes = [dispute with { PeaceOn = world.Date }] };
        var channels = new HashSet<string>();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var i = 0; i < 365; i++)
        {
            var date = world.Date.AddDays(i);
            events.Clear();
            Assert.Empty(news.Read(quiet, prior, date, events));
            Assert.Empty(news.Read(peace, prior, date, events));
            Assert.Empty(events);
            var results = news.Read(current, prior, date, events).ToArray();
            Assert.Equal(results.Select(r => r.Notice.EventId).Distinct().Count(), events.Count);
            Assert.Equal(results, news.Read(current, prior, date, events).ToArray());
            Assert.DoesNotContain(news.Read(current, current, date, events), r => r.Notice.Source == "sea");
            foreach (var row in results) channels.Add(row.Notice.Source);
        }
        Assert.True(channels.SetEquals(["air", "sea"]));
    }

    [Fact]
    public void SectorLossesReconcileWithSettledCapitalAndNeverChargeGrantsTwice()
    {
        var w = February.Value;
        var def = Scenario.Countries[0].Regions[0];
        var r = w.Regions[0] with
        {
            Infrastructure = null,
            Accounts = w.Regions[0].Accounts! with
            { ConflictCapitalLoss = 0, CapitalRecovery = new(8, 0, 0) }
        };
        var accounts = r.Accounts! with
        {
            ProductiveCapital = 90,
            ConflictCapitalLoss = 4,
            CapitalRecovery = new(10, 2, 3, 1)
        };
        var ledger = InfrastructureLedger.Settle(def, r, accounts, w.Date, [new(w.Date, "d", "sea", "id")], "id")!;
        Assert.Equal(12, ledger.TotalLoss);
        Assert.Equal(2, ledger.TotalRestored);
        Assert.Equal(10, ledger.Power + ledger.Industry + ledger.Transport + ledger.Services, 9);
        Assert.Equal(.1, ledger.CapitalShare, 9);
        Assert.Equal(1, Assert.Single(ledger.History).SeaReports);
        var damaged = r with { Accounts = accounts, Infrastructure = ledger };
        Assert.True(InfrastructureLedger.Power(damaged) > 0 && RegionalDisruption.Travel(damaged) > 0);
        Assert.True(InfrastructureLedger.Industry(damaged) > 0 && InfrastructureLedger.Services(damaged) > 0);
        var paid = accounts with { ConflictCapitalLoss = 0, CapitalRecovery = new(0, 10, 13, 2) };
        var done = InfrastructureLedger.Settle(def, damaged, paid, w.Date.AddMonths(1), [], null)!;
        Assert.Equal(0, done.CapitalShare);
        Assert.Equal(done.TotalLoss, done.TotalRestored);
        Assert.Equal(16, done.TotalSpending);
        Assert.Equal(3, done.TotalGrants);
        Assert.Equal(2, done.History.Length);
        Assert.Equal(0, InfrastructureLedger.Relief(r with { Infrastructure = done }));
        Assert.Same(done, InfrastructureLedger.Settle(def, r with { Infrastructure = done },
            paid with { CapitalRecovery = null }, w.Date.AddMonths(2), [], null));
    }

    [Fact]
    public void MonthlySettlementSupportsAllCountriesAndRestoresNewDecisions()
    {
        var w = February.Value;
        Assert.Equal(198, w.Countries.Length);
        Assert.Equal(w.Regions.Length, Scenario.Security!.CivilianImpacts!.Value.Length);
        var damage = w.Regions.Where(r => r.Accounts!.ConflictCapitalLoss > 0).ToArray();
        Assert.NotEmpty(damage);
        Assert.All(damage, r =>
        {
            var ledger = Assert.IsType<InfrastructureRecovery>(r.Infrastructure);
            Assert.Equal(r.Accounts!.ConflictCapitalLoss + r.Accounts.DisasterCapitalLoss, Assert.Single(ledger.History).Loss);
            Assert.Equal(r.Accounts.CapitalRecovery!.Unrestored, ledger.TotalLoss - ledger.TotalRestored, 7);
        });
        Assert.All(Scenario.Banking!.Value, b =>
        {
            Assert.True(b.AutomaticCapitalSupport);
            Assert.NotNull(b.LiquidityFacility);
        });
        var migration = w.Migration!;
        Assert.Equal(w.Countries.Length, migration.AdmissionLimits!.Count);
        Assert.Equal(migration.Regions.Sum(x => x.Arrivals), migration.Regions.Sum(x => x.Departures));
        foreach (var group in migration.Flows.Where(x => x.FromCountryId != x.ToCountryId).GroupBy(x => x.ToCountryId))
            Assert.True(group.Sum(x => (long)x.Moved) <= migration.AdmissionLimits[group.Key]);
        Assert.True(MigrationMarket.AdmissionLimit(100000, 0, .95, 80, 0) >
            MigrationMarket.AdmissionLimit(100000, 0, .70, 20, .1));
        Assert.NotEmpty(w.Security!.Stations!.Sites);
        Assert.NotEmpty(Scenario.Security!.EquipmentEstimates!);
        Assert.NotNull(Scenario.HarvestWeather);
        Assert.NotEmpty(w.Security.Measures!.Value);
        var reload = new WorldEngine(Scenario);
        var approved = reload.Advance(w, true);
        Assert.True(reload.CanRestore(approved));
        foreach (var measure in w.Security.Measures.Value)
            Assert.Single(approved.Security!.Sanctions!.Value, s => s.Id == measure.Restriction.Id);
        Assert.True(reload.CanRestore(w with { Security = w.Security with { Measures = null } }));
    }

    [Fact]
    public void WithdrawalsSellOnlyUnpledgedAssetsAndRecognizeTheLossOnce()
    {
        var input = Scenario.Banking!.Value.First(x => x.Opening.OtherAssets > 0 && x.Opening.Deposits > x.Opening.LiquidAssets);
        var month = Scenario.Start;
        var model = new BankingModel(input with
        {
            Shocks = [new(month, .99)],
            LoanTransfers = [],
            AssetSales = [],
            LiquidityFacility = null
        }, .04, true);
        var opening = model.Open();
        var end = model.Prepare(opening, month, .04, 0, 0, null, null).Close(month.AddMonths(1), 0);
        var flows = end.Flows!;
        Assert.True(flows.AssetSaleLoss > 0 && flows.AssetSaleProceeds > 0);
        Assert.Equal(opening.Balance.OtherAssets - flows.AssetSaleProceeds - flows.AssetSaleLoss,
            end.Balance.OtherAssets, 5);
        Assert.Equal(end.Balance.Assets, end.Balance.LiabilitiesAndEquity, 4);
    }

    [Fact]
    public void PanelRemovesAnImplementedRestrictionThenVerifiesCompliance()
    {
        var world = February.Value;
        var s = world.Security!;
        var forum = Scenario.Security!.VotingBodies!.Value.Single(b => b.Id == "WTO");
        var members = forum.EligibleSeats(world.Date, s.Memberships ?? []).Select(x => x.CountryId).ToHashSet();
        var owners = ArmyFormations.RegionOwners(Scenario);
        var link = Scenario.FoodMarket!.Links.First(l => owners[l.FromRegionId] != owners[l.ToRegionId] &&
            members.Contains(owners[l.FromRegionId]) && members.Contains(owners[l.ToRegionId]));
        var d = s.Disputes[0] with
        {
            SideA = owners[link.FromRegionId],
            SideB = owners[link.ToRegionId],
            WarSince = Scenario.Start,
            PeaceOn = null,
            DomesticOpposition = null,
            Politics = null,
            Chronicle = new(Scenario.Start, world.Date, "Conflict", 31, 31, 0, 0, 0, 0, 0, [], [])
        };
        world = new TradePolicy(Scenario).Review(world with { Security = s with { Disputes = [d], Measures = null } });
        var applied = Scenario.At(world);
        var rules = applied.Security!;
        var trade = new TradeCaseCalendar(rules, true);
        var measures = new EnergySanctions(applied, rules.Sanctions!.Value);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var current = world.Security!;
        var measure = current.Measures!.Value.First(x => x.Restriction.Issuer == d.SideA);
        Assert.NotNull(measure.Challenge);
        for (var i = 1; i <= 460; i++)
        {
            var date = world.Date.AddDays(i);
            current = trade.Advance(current, date, events, world.Countries);
            current = measures.Advance(current, date, governments, events);
            if (i == 35)
            {
                Assert.DoesNotContain(current.TradeCases ?? [], c => c.CaseId == measure.Challenge.Id);
                var links = Scenario.FoodMarket.Links;
                var flows = links.Select(x => x.MonthlyCapacity).ToArray();
                current = measures.Settle(current, world.Date, flows, out _, SanctionInstrument.Staples);
                Assert.InRange(flows[links.IndexOf(link)], .8 * link.MonthlyCapacity, .99 * link.MonthlyCapacity);
                current = current with { TradeImpacts = [new(measure.Challenge.Id, world.Date, 80, 80, 100, 100, 20, 2)] };
            }
        }
        var final = current.Sanctions!.Value.Single(x => x.Id == measure.Restriction.Id);
        var panel = current.TradeCases!.Value.Single(x => x.CaseId == measure.Challenge.Id).Panel!;
        Assert.NotNull(final.ReviewedOn);
        Assert.NotNull(panel.ImplementedOn);
        Assert.Equal(panel.ImplementedOn, final.EndedOn);
        Assert.True(Assert.Single(panel.Reviews!.Value).Compliant);
        Assert.True(panel.ClosedOn > final.EndedOn);
    }

    [Fact]
    public void RepairGrantsOnlyReimburseUnfundedCompletedWork()
    {
        var w = February.Value;
        var regions = w.Regions.ToBuilder();
        var r = regions[0];
        regions[0] = r with { Accounts = r.Accounts! with { CapitalRecovery = new(20, 10, 10, 8), InvestmentBorrowing = 3 } };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var repair = new RepairFunding(w.Security, events, w.Date);
        Assert.Equal(1, repair.Pay(w.Countries[0].Id, [0], regions, 100, _ => 2));
        Assert.Equal(0, repair.Pay(w.Countries[0].Id, [0], regions, 100, _ => 2));
        Assert.Equal(10, regions[0].Accounts!.CapitalRecovery!.ExternalGrantSpending);
        Assert.Equal(1, regions[0].Accounts!.InvestmentBorrowing);
        Assert.Contains(repair.Settle()!.ReconstructionGrants!.Value, g => g.Id.EndsWith(r.Id, StringComparison.Ordinal));
        Assert.Single(events);
    }
    [Fact]
    public void AdministrativeReviewsAreSpreadAcrossOpeningTerms()
    {
        var dates = Scenario.Countries.Select(c => Enumerable.Range(1, 60).Select(i => Scenario.Start.AddMonths(i))
            .First(d => MilitaryGovernance.ReviewDue(c.Id, Scenario.Start, Scenario.Start, d)));
        Assert.True(dates.Distinct().Count() >= 36);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(80)]
    public void AMonthWithoutStateAuthoritySuspendsTaxCollectionInTheFullWorld(int market)
    {
        var c = Crisis();
        var s = c.Institutions!;
        c = c with
        {
            Institutions = s with
            {
                Practice = s.Practice with
                { Axes = s.Practice.Axes with { MarketCoordination = market } }
            }
        };
        var original = February.Value;
        var country = CivicContinuity.Authority(c, original.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        var world = original with { Countries = original.Countries.Replace(original.Countries.Single(x => x.Id == c.Id), country) };
        var engine = new WorldEngine(Scenario);
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var current = world.Countries.Single(x => x.Id == c.Id);
        Assert.False(current.Institutions!.HasState);
        Assert.Equal(0, current.IncomeTaxCollected);
        Assert.Equal(0, current.SalesTaxCollected);
        Assert.True(engine.CanRestore(world));
    }

    private static CountryState Crisis()
    {
        var c = February.Value.Countries.First(c => c.Assembly?.Cabinet?.Count > 0 && c.Politics != null &&
            c.Society != null && c.Safety != null && c.ElectionCycle != null &&
            Scenario.Countries.Single(d => d.Id == c.Id).ModeledPolitics);
        var s = c.Institutions!;
        return c with
        {
            Institutions = s with { Practice = s.Practice with { Axes = s.Practice.Axes with { ExecutiveChecks = 15 } }, Transition = null },
            Politics = c.Politics! with { Power = c.Politics.Power with { Stability = 10, CrisisMonths = 8, Corruption = 90 } },
            GovernmentSupport = 10,
            Safety = c.Safety! with { CourtTrust = 20, SenseOfSafety = 20 },
            Society = c.Society! with { Administration = 18 }
        };
    }

    [Fact]
    public void ElectionReviewDoesNotRepeatAndInterimAssemblySurvivesRestore()
    {
        var c = Crisis();
        var definition = Scenario.Countries.Single(x => x.Id == c.Id);
        var first = February.Value.Date;
        var poll = Enumerable.Range(1, 200).Select(i => first.AddDays(i))
            .First(d => d.Day > 1 && CivicContinuity.ReviewPoll(c, definition, d));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(c with { NextElection = poll }, definition, poll, events);
        Assert.True(vote.Assembly!.Provisional);
        Assert.Null(vote.Assembly.Pending);
        var review = poll.AddDays(7);
        Assert.True(ElectionCalendar.IsDue(vote, definition, review));
        vote = ElectionCalendar.Advance(vote, definition, review, events);
        Assert.Equal(review.AddDays(60), vote.NextElection);
        vote = ElectionCalendar.Advance(vote, definition, vote.NextElection, events);
        Assert.False(vote.Assembly!.Provisional);
        Assert.Single(events, e => e.Type == "poll_annulled");

        var chamber = c.Assembly! with { Election = first.AddYears(-2), Pending = null };
        c = c with { Assembly = chamber, NextElection = first.AddYears(2) };
        var paused = ElectionCalendar.Advance(c, definition, first, events);
        Assert.Null(paused.Assembly);
        Assert.Null(ElectionCalendar.Restore(paused, definition, first.AddDays(2), null).Assembly);
        var renewed = ElectionCalendar.Advance(paused, definition, paused.NextElection, events);
        Assert.NotNull(renewed.Assembly);
        Assert.Null(renewed.ElectionCycle!.SuspendedOn);
        var pact = chamber with { Confidence = new([chamber.Seats.Keys.First()], "Model") };
        var minority = CivicContinuity.Review(c with { Assembly = pact, GovernmentSupport = 22 }, definition, first, events);
        Assert.Equal(first, minority.Assembly!.LastConfidenceWithdrawal);
        Assert.Null(minority.Assembly.Confidence);
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(80, true)]
    public void InterimFinancingAndRestorationPreserveDebt(int market, bool usesMoney)
    {
        var c = Crisis();
        var s = c.Institutions!;
        var practice = s.Practice with { Axes = s.Practice.Axes with { MarketCoordination = market } };
        c = c with { Institutions = s with { Practice = practice } };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = February.Value.Date;
        var interim = CivicContinuity.Authority(c, date, events);
        Assert.False(interim.Institutions!.HasState);
        Assert.Equal(usesMoney, interim.Institutions.UsesMoney);
        Assert.Equal(0, interim.Institutions.Practice.Financing.Tax);
        interim = interim with { Safety = interim.Safety! with { SenseOfSafety = 60 } };
        Assert.False(CivicContinuity.Authority(interim, date.AddMonths(5), events).Institutions!.HasState);
        var recovered = CivicContinuity.Authority(interim, date.AddMonths(6), events);
        Assert.Equal(practice, recovered.Institutions!.Practice);
        Assert.Equal(c.Debt, recovered.Debt);
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void ServiceDisruptionsUsePublishedLocalConditions()
    {
        var w = February.Value;
        var indexes = w.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var tourism = new TourismMarket(Scenario, Scenario.Tourism!, indexes);
        var services = Scenario.PublicServices!;
        var link = Scenario.Tourism!.Links.First(l => l.MonthlyCapacity > 0);
        var region = w.Regions[indexes[link.ToRegionId]];
        var second = Scenario.Tourism.Links.First(l => l.MonthlyCapacity > 0 && l.ToRegionId != region.Id);
        var other = w.Regions[indexes[second.ToRegionId]];
        var distressed = region with { District = region.District! with { HealthBurden = .75 } };
        var changed = w with
        {
            Regions = w.Regions.Replace(region, distressed)
            .Replace(other, other with { District = other.District! with { Damage = .08 } })
        };
        Assert.Contains(tourism.Restrictions(changed, w.Date), x => x.ToRegionId == other.Id);
        Assert.True(RegionalDisruption.Travel(distressed) > 0);
        Assert.Contains(tourism.Restrictions(changed, w.Date), x => x.ToRegionId == distressed.Id);
        var schools = new PublicServiceModel(Scenario, services, indexes);
        var intake = services.Regions.First(r => r.RegionId == distressed.Id);
        var month = new DateOnly(2000, intake.AdmissionMonth ?? services.AdmissionMonth, 1);
        var report = schools.Close(changed, month, true, true);
        Assert.Contains(report.Events, e => e.RegionId == distressed.Id && e.Type == "teacher_shortage");
    }

    [Theory]
    [InlineData("FJI", "CZE", "natoTreaty", 18)]
    [InlineData("FJI", "ARM", "tashkentTreaty", 5)]
    [InlineData("FJI", "JPN", "japanTreaty", 1)]
    [InlineData("FJI", "KOR", "koreaTreaty", 1)]
    [InlineData("FJI", "AUS", "anzusTreaty", 1)]
    [InlineData("FJI", "PHL", "philippinesTreaty", 1)]
    [InlineData("CZE", "FJI", null, 0)]
    [InlineData("FJI", "UKR", null, 0)]
    public void OnlyTheDefendersPactsRespondOnce(string attacker, string defender, string? treaty, int votes)
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(February.Value, attacker, defender, null);
        var next = engine.Advance(world, true);
        var war = next.Security!.Disputes.Single(d => d.Initiator == attacker &&
            (d.SideA == defender || d.SideB == defender) && d.WarSince == world.Date);
        if (treaty == null)
        {
            Assert.Empty(war.Councils!.Value);
            return;
        }
        var consultation = Assert.Single(war.Councils!.Value);
        Assert.True(consultation.Consulting);
        Assert.False(consultation.Activated);
        Assert.Empty(consultation.Decisions);
        Assert.DoesNotContain(next.Events, e => e.Type == "collective_defense");
        // Trigger the treaty review with recorded contact, without depending on the random campaign date.
        war = war with { Chronicle = war.Chronicle! with { FirstContact = next.Date } };
        next = engine.Advance(next with
        {
            Security = next.Security with
            {
                Disputes = [.. next.Security.Disputes.Select(d => d.Id == war.Id ? war : d)]
            }
        }, true);
        war = next.Security!.Disputes.Single(d => d.Id == war.Id);
        Assert.Single(next.Events, e => e.Type == "defense_requested");
        var council = Assert.Single(war.Councils!.Value);
        Assert.True(council.Activated);
        Assert.Equal(defender, council.Defender);
        Assert.Equal(next.Security.DefensePacts!.Value.Single(p => p.Id == treaty).Name, council.Treaty);
        Assert.Equal(votes, council.Decisions.Length);
        Assert.All(council.Decisions, r => Assert.Equal(r.Decision == "Economic sanctions" ? attacker : defender, r.Partner));
        Assert.Single(next.Events, e => e.Type == "collective_defense" && e.CountryId == defender);
        var reload = new WorldEngine(Scenario);
        Assert.True(reload.CanRestore(next));
        Assert.DoesNotContain(reload.Advance(next, true).Events, e => e.Type == "collective_defense" && e.CountryId == defender);
    }

    [Fact]
    public void CouncilsMediateInternalWarsAndOnlyMandateWillingGovernmentsForAnExternalAttack()
    {
        var w = February.Value;
        var state = w.Security!;
        var allies = new CollectiveDefense(Scenario);
        var countries = w.Countries.ToDictionary(c => c.Id);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = state.Disputes.First(d => !d.Battles.IsEmpty) with
        {
            SideA = "CZE",
            SideB = "POL",
            Initiator = "POL",
            WarSince = w.Date,
            PeaceOn = null,
            DomesticOpposition = null,
            Politics = null,
            Councils = null
        };
        var internalWar = allies.Review(state with { Disputes = [war] }, countries, forces, w.Date, events);
        var mediation = Assert.Single(internalWar.Disputes[0].Councils!.Value);
        Assert.False(mediation.Activated);
        Assert.All(mediation.Decisions, v => Assert.Equal("Offered mediation", v.Decision));
        Assert.DoesNotContain(events, e => e.Type == "collective_defense");
        Assert.Null(allies.Review(state with { Disputes = [war with { Initiator = null }] },
            countries, forces, w.Date, events).Disputes[0].Councils);

        countries["DEU"] = countries["DEU"] with { GovernmentSupport = 100 };
        countries["CAN"] = countries["CAN"] with { GovernmentSupport = 12 };
        forces["DEU"] = forces["DEU"] with { Governance = null, Service = null };
        war = war with
        {
            SideB = "FJI",
            Initiator = "FJI",
            Chronicle = new(w.Date, w.Date, "Open conflict", 1, 1, 1, 0, 0, 0, 0, [], [])
        };
        var outside = allies.Review(state with
        {
            Disputes = [war],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty.Add("CZE+DEU", new(90, 90))
        },
            countries, forces, w.Date, events);
        var result = outside.Disputes[0];
        var front = CollectiveDefense.IncludeAllies(result, new("test", .1, .1));
        Assert.Contains(front.Coalition!.Value, m => m.CountryId == "DEU" && m.Side == ConflictSide.A);
        Assert.DoesNotContain(front.Coalition.Value, m => m.CountryId == "CAN");
        Assert.Contains(events, e => e.Type == "allied_refusal" && e.CountryId == "CAN");
        var after = CollectiveDefense.ApplyPoliticalCosts(w with { Countries = [.. countries.Values], Events = events.ToImmutable() });
        Assert.Equal(10, after.Countries.Single(c => c.Id == "CAN").GovernmentSupport);
        Assert.True(outside.DefensePacts!.Value.Single(p => p.Id == "natoTreaty").Credibility < 78);
    }

    [Fact]
    public void NewPactsAdmitMembersAndSurviveWithdrawalAndReload()
    {
        var w = February.Value;
        var countries = w.Countries.Where(c => c.Id is "CZE" or "FJI" or "SVK")
            .ToDictionary(c => c.Id, c => c with { GovernmentSupport = 80 });
        var friends = ImmutableDictionary<string, BilateralScore>.Empty.Add("CZE+FJI", new(80, 80))
            .Add("CZE+SVK", new(80, 80)).Add("FJI+SVK", new(80, 80));
        var state = w.Security! with { DefensePacts = [], Disputes = [], DiplomaticRelations = friends };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = new DateOnly(2001, 1, 1);
        SecurityState Review(SecurityState previous, string channel, string key, double chance)
        {
            var seed = Enumerable.Range(0, 100000).First(i => RandomEventCalendar.Sample(i, date, channel, key) < chance);
            return new CollectiveDefense(Scenario with { EventSeed = seed }).Review(previous, countries, new(), date, events);
        }
        var formed = Review(state, "defense-pact", "CZE/FJI", .002);
        var founding = Assert.Single(formed.DefensePacts!.Value);
        Assert.Collection(founding.Members, a => Assert.Equal("CZE", a), b => Assert.Equal("FJI", b));
        date = date.AddYears(1);
        var admitted = Review(formed, "treaty-review", founding.Id + "/SVK", .025);
        var pact = Assert.Single(admitted.DefensePacts!.Value);
        Assert.Contains("SVK", pact.Members);
        var json = System.Text.Json.JsonSerializer.Serialize(pact);
        var restored = System.Text.Json.JsonSerializer.Deserialize<DefensePact>(json)!;
        date = date.AddYears(6);
        var strained = admitted with
        {
            DefensePacts = [restored],
            DiplomaticRelations = friends.SetItem("CZE+SVK", new(80, -80)).SetItem("FJI+SVK", new(80, -80))
        };
        var left = Review(strained, "treaty-review", founding.Id + "/SVK", .15);
        Assert.DoesNotContain("SVK", Assert.Single(left.DefensePacts!.Value).Members);
        Assert.False(left.DefensePacts.Value[0].Changes[^1].Joined);
        Assert.Contains(events, e => e.Type == "defense_founded");
    }

    [Fact]
    public void AnAdHocPactProtectsItsMemberAndSettlesAidOnlyOnce()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var pact = new DefensePact("pact-test", "Test pact", world.Date, true, ["FJI", "CZE"], 70, []);
        world = engine.Declare(world with { Security = world.Security! with { DefensePacts = [pact] } },
            "SVK", "FJI", null);
        world = engine.Advance(world, true);
        var security = world.Security!;
        var d = security.Disputes.Single(d => d.Initiator == "SVK" && d.WarSince == February.Value.Date);
        var session = Assert.Single(d.Councils!.Value);
        Assert.Equal(pact.Name, session.Treaty);
        Assert.True(session.Consulting);
        Assert.Empty(session.Decisions);
        var payment = new ForeignResponse("CZE", "FJI", CollectiveDefense.Finance, pact.Name, world.Date, 0);
        var updated = d with { Councils = [session with { Consulting = false, Activated = true, Decisions = [payment] }] };
        world = world with { Security = security with { Disputes = security.Disputes.Replace(d, updated) } };
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var accounts = world.Security!.Defense.ToDictionary(f => f.CountryId, f => f.Burden!.AidUsd);
        Assert.True(accounts["FJI"] > 0);
        Assert.Equal(-accounts["CZE"], accounts["FJI"], 8);
        Assert.Equal(0, accounts.Values.Sum(), 7);
    }

    [Fact]
    public void DiplomaticBulletinIsNotRecordedAsPhysicalDamageAndDoesNotRepeat()
    {
        var world = February.Value;
        var state = world.Security!;
        var month = world.Date;
        var date = month.AddMonths(1);
        var dispute = state.Disputes[0] with
        {
            Id = "consultations",
            SideA = "CZE",
            SideB = "USA",
            WarSince = month,
            PeaceOn = null,
            DomesticOpposition = null,
            Battles = [],
            Escalation = null
        };
        var baseline = state.NuclearAffairs! with
        {
            Crises = [new(dispute.Id, "session", month, "Consultations")],
            Reports = null,
            MarketShock = 0,
            Emergencies = []
        };
        state = state with { Disputes = [dispute], NuclearAffairs = baseline, StrategicHistory = [] };
        var seed = Enumerable.Range(0, 100000).First(i =>
            RandomEventCalendar.Sample(i, date, "diplomatic-bulletin", dispute.Id) < .01);
        var model = new NuclearDiplomacy(Scenario with { EventSeed = seed }, Scenario.Security!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var result = model.Close(state, governments, month, events);
        var bulletin = Assert.Single(result.Reports!.Value);
        Assert.True(bulletin.DiplomaticAlert);
        Assert.Equal("session", Assert.Single(events, e => e.Type == "strategic_crisis_report").CauseId);
        Assert.True(result.MarketShock > 0);
        Assert.Equal(.005, bulletin.CarePressure(date));
        Assert.Equal(0, bulletin.CarePressure(date.AddMonths(1)));
        Assert.Empty(result.Emergencies);
        Assert.DoesNotContain(events, e => e.Type == "nuclear_crisis_report");
        Assert.Same(result, model.Close(state with { NuclearAffairs = result }, governments, month, events));
        Assert.Null(model.Close(state with { Disputes = [dispute with { PeaceOn = month }] }, governments, month, events).Reports);
    }

    [Fact]
    public void HumanitarianReportRequiresSustainedDomesticCrisisInTheNuclearParticipant()
    {
        var world = February.Value;
        var month = world.Date;
        var date = month.AddMonths(1);
        var security = world.Security!;
        var dispute = security.Disputes[0] with
        {
            Id = "news",
            SideA = "CZE",
            SideB = "USA",
            DomesticOpposition = null,
            WarSince = month,
            PeaceOn = null,
            Battles = [],
            Politics = null,
            Escalation = null
        };
        var baseline = security.NuclearAffairs! with { Crises = [], Emergencies = [], Reports = null, MarketShock = 0 };
        var state = security with { Disputes = [dispute], NuclearAffairs = baseline };
        var governments = world.Countries.ToDictionary(c => c.Id);
        var ordinary = governments[dispute.SideB];
        static CountryState Crisis(CountryState c, int months) => c with
        {
            Politics = c.Politics! with { Power = c.Politics.Power with { CrisisMonths = months, Stability = 15 } },
            GovernmentSupport = 15,
            Safety = c.Safety! with { SenseOfSafety = 15 }
        };

        // Hold the draw fixed while varying the domestic and diplomatic conditions.
        var key = FormattableString.Invariant($"{dispute.Id}/{month:yyyyMMdd}");
        var seed = Enumerable.Range(0, 1000000).First(i =>
            RandomEventCalendar.Sample(i, date, "humanitarian-news", key) < NuclearDiplomacy.MonthlyReportChance);
        var model = new NuclearDiplomacy(Scenario with { EventSeed = seed }, Scenario.Security!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        governments[dispute.SideA] = Crisis(governments[dispute.SideA], 4);
        Assert.Null(model.Close(state, governments, month, events).Reports);
        governments[dispute.SideB] = Crisis(ordinary, 2);
        Assert.Null(model.Close(state, governments, month, events).Reports);
        var severe = Crisis(ordinary, 3);
        governments[dispute.SideB] = ordinary with { Politics = severe.Politics };
        Assert.Null(model.Close(state, governments, month, events).Reports);
        governments[dispute.SideB] = severe;
        foreach (var closed in new[] { dispute with { PeaceOn = month }, dispute with { WarSince = null } })
            Assert.Null(model.Close(state with { Disputes = [closed] }, governments, month, events).Reports);
        Assert.DoesNotContain(events, e => e.Type == "nuclear_crisis_report");

        var result = model.Close(state, governments, month, events);
        var note = Assert.Single(result.Reports!.Value);
        var news = Assert.Single(events, e => e.Type == "nuclear_crisis_report");
        Assert.Equal(date, note.On);
        Assert.Equal(note.EventId, news.Id);
        Assert.Equal(dispute.SideB, news.PartnerCountryId);
        Assert.Null(news.RegionId);
        Assert.Equal(note.EventId, result.MarketCause);
        Assert.Equal(.045, result.MarketShock);
        Assert.Null(note.Action);
        Assert.Null(note.UsedBy);
        Assert.DoesNotContain(result.Emergencies, e => e.Aftermath != null);
        Assert.Equal(0, note.CarePressure(month));
        Assert.Equal(.015, note.CarePressure(date));
        Assert.Equal(0, note.CarePressure(date.AddMonths(1)));
        Assert.Equal(0, note.CarePressure(date.AddMonths(6)));
        Assert.Equal(0, note.CarePressure(date.AddMonths(12)));
        var json = System.Text.Json.JsonSerializer.Serialize(result);
        var restored = System.Text.Json.JsonSerializer.Deserialize<NuclearAffairs>(json)!;
        Assert.Equal(note, Assert.Single(restored.Reports!.Value));
        var repeat = state with { NuclearAffairs = baseline with { Reports = restored.Reports } };
        Assert.Single(model.Close(repeat, governments, month, events).Reports!.Value);
        Assert.Single(events, e => e.Type == "nuclear_crisis_report");

        var indexes = world.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var services = new PublicServiceModel(Scenario, Scenario.PublicServices!, indexes);
        var normal = services.Close(world, month, true, true);
        var after = services.Close(world with { Security = state with { NuclearAffairs = result } }, month, true, true);
        long Demand(PublicServiceSettlement settlement, string id) => Scenario.Countries.Single(c => c.Id == id)
            .Regions.Sum(r => (long)(settlement.Reports[indexes[r.Id]]?.Healthcare?.Capacity.Demand ?? 0));
        Assert.True(Demand(after, dispute.SideA) > Demand(normal, dispute.SideA));
        Assert.True(Demand(after, dispute.SideB) > Demand(normal, dispute.SideB));
        Assert.Equal(Demand(normal, "DEU"), Demand(after, "DEU"));
    }

    [Fact]
    public void ReliefRequiresRecordedNeedAndDoesNotInventNewVictims()
    {
        var w = February.Value;
        var s = w.Security!;
        var conflict = s.Disputes.First(d => d.PeaceOn == null && d.Battles.Length > 0);
        var region = conflict.Battles[0].RegionId;
        var diplomacy = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = w.Countries.ToDictionary(c => c.Id);
        var crisis = new DiplomaticCrisis(conflict.Id, "consultation", w.Date, "Talks");
        var state = s with { NuclearAffairs = s.NuclearAffairs! with { Crises = [crisis] }, CivilianCasualties = [] };
        Assert.Empty(diplomacy.Close(state, governments, w.Date, events).Emergencies);
        state = state with { CivilianCasualties = [new(region, AwaitingCare: 100000)] };
        var response = diplomacy.Close(state, governments, w.Date, events);
        Assert.Equal(region, Assert.Single(response.Emergencies).RegionId);
        Assert.Single(events, e => e.Type == "civil_emergency");
        Assert.True(response.MarketShock > .018);
        Assert.Equal(0, state.CivilianCasualties.Value.Single().Deaths);
    }
}
