using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Server;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ItalianSenateChangesSizeAtTheFirstElectionUnderTheNewRules()
    {
        var country = February.Value.Countries.Single(c => c.Id == "ITA");
        var definition = Scenario.Countries.Single(c => c.Id == "ITA");
        var unchanged = ClosePoliticalMonth(country, definition, new(2022, 1, 1));
        Assert.Equal(315, unchanged.Politics!.Senate!.Values.Sum());
        var next = ClosePoliticalMonth(unchanged with
        {
            Institutions = unchanged.Institutions! with
            {
                Statutes = unchanged.Institutions!.Statutes! with
                {
                    Ballot = unchanged.Institutions.Statutes!.Ballot! with { Upper = 200, EffectiveFrom = new(2022, 9, 25) }
                }
            },
            Assembly = unchanged.Assembly! with { Election = new(2022, 9, 25) }
        }, definition, new(2022, 10, 1));
        Assert.Equal(200, next.Politics!.Senate!.Values.Sum());
        Assert.Equal(next.Politics.System.UpperSeats, next.Politics.Senate.Values.Sum());
    }

    [Fact]
    public void PlanningUsesCurrentParentCohortsAndAgeSpecificSurvivalAfterObservationsEnd()
    {
        var current = February.Value.Countries.Single(c => c.Id == "IND").Development!;
        var original = PopulationDynamics.CohortRates(current);
        var ages = current.Ages;
        var moved = ages.Bands!.Value[5];
        var older = ages with
        {
            WorkingAge = ages.WorkingAge - (long)moved,
            Seniors = ages.Seniors + (long)moved,
            Bands = ages.Bands.Value.SetItem(5, 0).SetItem(14, ages.Bands.Value[14] + moved)
        };
        var changed = PopulationDynamics.CohortRates(current with { Ages = older });
        Assert.True(changed.Births < original.Births);
        Assert.True(changed.Deaths > original.Deaths);
        Assert.InRange(PopulationDynamics.CohortWeight(new(2025, 12, 1), 2000), .90, .99);
        Assert.Equal(0, PopulationDynamics.CohortWeight(new(2034, 12, 1), 2034));
        Assert.InRange(PopulationDynamics.CohortWeight(new(2026, 1, 1), 2025), .001, .01);
        Assert.InRange(PopulationDynamics.CohortWeight(new(2099, 12, 1), 2000), .99, 1);
    }

    [Fact]
    public void PlanningMaintainsBirthYearsAcrossCalendarAndMigration()
    {
        var country = February.Value.Countries.Single(c => c.Id == "UGA");
        var age = country.Development!.Ages;
        Assert.Equal(102, age.YearCohorts!.Value.Length);
        var sample = country.Development.Observation;
        for (var m = 1; m < 26; m++)
        {
            var migration = m % 2 == 0 ? 321 : -300;
            sample = sample with
            {
                Published = sample.Published.AddMonths(1),
                Births = 101,
                Deaths = 20,
                NetMigration = migration,
                Population = sample.Population + 81 + migration
            };
            age = PopulationDynamics.Advance("UGA", age, age, sample);
            Assert.Equal(sample.Population, age.Children + age.WorkingAge + age.Seniors);
            for (var i = 0; i < 17; i++)
                Assert.Equal(age.Bands!.Value[i], age.YearCohorts!.Value.Skip(i * 6).Take(6).Sum(), 6);
        }
    }

    [Fact]
    public void PlanningConservesStoresAndReturnsToCivilianProduction()
    {
        var force = new DefenseState("TST", 9000, 1000, 10, 70);
        for (var i = 0; i < 10; i++)
        {
            var stores = CampaignEconomy.Stores(force, 1, .6, .5, .5, .3, 0);
            Assert.Equal(stores.Opening + stores.Produced, stores.Used + stores.Closing, 9);
            force = force with { Stores = stores };
        }
        var depleted = force.Stores!;
        Assert.True(depleted.Availability < .5);
        var peace = CampaignEconomy.Stores(force, 0, 1, 1, 0, 0, 0);
        Assert.True(peace.Closing > depleted.Closing);
        Assert.True(peace.Conversion < depleted.Conversion);
        Assert.True(CampaignEconomy.Effectiveness(peace) > CampaignEconomy.Effectiveness(depleted));
        Assert.True(CampaignEconomy.Resistance(.4, 20, .2, 0) > CampaignEconomy.Resistance(.4, 80, .9, .7));
    }

    [Fact]
    public void PlanningJudgesEachPartyAgainstItsAdoptedProgramme()
    {
        var p = new MandateRecord("P", 1, new(2000, 1, 1), .2, -.01, .3, .02, 0, 0);
        Assert.Equal(1, NationalPlanning.Delivery(p, .19, .32), 6);
        Assert.Equal(.5, NationalPlanning.Delivery(p, .19, .28), 6);
        Assert.Equal(0, NationalPlanning.Delivery(p, .21, .29));
        var country = February.Value.Countries.First(c => c.Progress?.Course?.Mandate != null);
        var plan = country.Progress!.Course!;
        var promise = plan.Mandate! with
        {
            InitialTax = country.IncomeTaxRate,
            TaxChange = .01,
            InitialTransfers = 1,
            WelfareChange = .01
        };
        var current = country with { Progress = country.Progress with { Course = plan with { Mandate = promise } } };
        for (var year = 1; year <= 2; year++)
        {
            var next = NationalPlanning.Close(current, current, promise.Started.AddYears(year), false, 0,
                new Dictionary<string, double>(), new Dictionary<string, CountryState>(), ImmutableArray.CreateBuilder<WorldEvent>());
            Assert.Equal(year, next.TrackRecord.Single().Missed);
            Assert.True(next.TrackRecord.Single().Confidence <= -year * .9);
            current = current with { Progress = current.Progress! with { Course = next } };
        }
    }

    [Fact]
    public void PlanningLinksOnlyPersistentCrisesAndClosesThemWhenSupplyReturns()
    {
        var c = February.Value.Countries.Single(c => c.Id == "KEN");
        var d = c.Development!;
        var troubled = c with { GovernmentSupport = 30, Development = d with { Observation = d.Observation with { Shortfall = .18 } } };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        CrisisSequence? sequence = null;
        for (var i = 1; i <= 6; i++)
            sequence = NationalPlanning.Chain(troubled, new(2001, i, 1), sequence, 0, events);
        Assert.Equal(3, sequence!.Stage);
        Assert.Equal(3, events.Count);
        Assert.Equal(events[0].Id, events[1].CauseId);
        Assert.Equal(events[1].Id, events[2].CauseId);
        var stable = c with { Development = d with { Observation = d.Observation with { Shortfall = 0, EnergyCoverage = 1 } } };
        Assert.Null(NationalPlanning.Chain(stable, new(2001, 7, 1), sequence, 0, events));
        Assert.Equal(events[2].Id, events[3].CauseId);
    }

    [Fact]
    public void PlanningRetainsAidAndWarMemoriesAndEvaluatesPeaceTerms()
    {
        var date = new DateOnly(2001, 2, 1);
        var c = February.Value.Countries.Single(c => c.Id == "USA");
        var b = February.Value.Countries.Single(c => c.Id == "CAN");
        var aid = new WorldEvent("a", "aid_delivered", date, "CAN", null, "Aid", "", null, PartnerCountryId: "USA");
        var helped = NationalPlanning.Remember("CAN", [], date, null, [aid]);
        Assert.True(helped.Single().Trust > 50);
        var battle = new BattleState("front", "test", "CAN", date, 80, 31, 5, 65, []);
        var war = new DisputeState("w", "test", "USA", "CAN", "Advance", "Defend", -80, -70, date, null,
            null, "", [battle], Initiator: "USA");
        var hurt = NationalPlanning.Remember("CAN", helped, date, new([], [war]), []);
        Assert.True(hurt.Single().Trust < 50);
        var history = new ConflictHistory(date, date, "Active", 32, 32, 1, 1, 20, 20, 55, [], [], CostUsd: 200);
        var proposal = CampaignEconomy.Terms(war, history, c, b);
        Assert.Equal("CAN", proposal.Payer);
        Assert.Equal(24, proposal.ReparationsUsd, 6);
        Assert.Equal("test", proposal.SideA.Region);
        Assert.True(proposal.SideA.Fulfilment > proposal.SideB.Fulfilment);
        Assert.True(proposal.SideA.Acceptance > proposal.SideB.Acceptance);
    }

    [Fact]
    public void PlanningDiffusionRequiresInvestmentAndFallsAsTheProductivityGapCloses()
    {
        static double Rate(double income, double equipment = .22, double power = 1, double inputs = 1,
            double isolation = 0, double stress = 0) =>
            DevelopmentModel.Diffusion(income, equipment, .75, power, inputs, isolation, stress);

        Assert.InRange(Rate(0), 0, .035);
        Assert.True(Rate(500) > Rate(2500));
        Assert.True(Rate(2500) > Rate(10000));
        Assert.Equal(0, Rate(500, equipment: .04));
        Assert.Equal(0, Rate(500, power: 0));
        Assert.Equal(0, Rate(500, inputs: 0));
        Assert.True(Rate(500, isolation: .8) < Rate(500));
        Assert.True(Rate(500, stress: .75) < Rate(500));
    }

    [Fact]
    public void PlanningPropagatesSupplierDistressInProportionToDeliveries()
    {
        var date = new DateOnly(2000, 3, 1);
        var consumer = February.Value.Countries.Single(c => c.Id == "UGA");
        var supplier = February.Value.Countries.Single(c => c.Id == "KEN");
        var partners = new Dictionary<string, CountryState>
        {
            ["KEN"] = supplier with
            {
                EconomyReport = supplier.EconomyReport! with { Funding = new(0, .9, 0, 0) }
            }
        };
        NationalCourse Settle(double imports)
        {
            var report = consumer.EconomyReport!;
            var buyer = consumer with
            {
                EconomyReport = report with
                {
                    External = report.External with { ImportsUsd = 100 },
                    Suppliers = [new("KEN", 100, imports, 0, 0, 0, true, date)]
                }
            };
            return NationalPlanning.Close(consumer, buyer, date, false, 0, new Dictionary<string, double>(),
                partners, ImmutableArray.CreateBuilder<WorldEvent>());
        }
        var stable = Settle(0);
        var exposed = Settle(90);
        Assert.True(exposed.ImportStress > Settle(20).ImportStress);
        Assert.True(exposed.Flight > stable.Flight);
        Assert.True(exposed.Sectors.Sum(s => s.Orders) < stable.Sectors.Sum(s => s.Orders));
        // The political calendar can independently trigger a review in March.
        // Compare both import volumes on the same day under the same government.
        Assert.Equal(stable.Adopted, exposed.Adopted);
        Assert.Equal(stable.Reviews, exposed.Reviews);
        var armed = NationalPlanning.Close(consumer, consumer, date, true, .5, new Dictionary<string, double>(),
            partners, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal("Security", armed.Priority);
    }

    [Fact]
    public void PlanningProtectsOperatingReservesUntilASevereRun()
    {
        var country = February.Value.Countries.Single(c => c.Id == "UGA");
        var report = country.EconomyReport!;
        var plan = country.Progress!.Course!;
        ExternalAccounts Settle(double flight, bool union = false) => EconomicFinance.External(country with
        {
            Progress = country.Progress with { Course = plan with { Flight = flight } },
            EconomyReport = report with { External = report.External with { ReservesUsd = 10, Credibility = 1 } }
        }, 1000, 0, 100, 0, 0, 0, 0, .02, .02, false, 0, euroMember: union);
        var calm = Settle(0);
        var run = Settle(.9);
        Assert.True(calm.ReservesUsd >= 9.95);
        Assert.True(run.ReservesUsd < calm.ReservesUsd);
        Assert.Equal(10, run.ReservesUsd + run.InterventionUsd, 9);
        Assert.Equal(100, run.PortfolioUsd + run.InterventionUsd, 9);
        Assert.Equal(0, Settle(.9, true).InterventionUsd);
    }

    [Theory]
    [InlineData("ZWD", "ZWN", 2006, 8, 1, 1000)]
    [InlineData("ZMK", "ZMW", 2013, 1, 1, 1000)]
    [InlineData("MZM", "MZN", 2006, 7, 1, 1000)]
    [InlineData("TRL", "TRY", 2005, 1, 1, 1000000)]
    public void PlanningRebasesLocalQuotesAndAmountsTogether(string from, string to, int year, int month, int day, int factor)
    {
        var date = new DateOnly(year, month, day);
        Assert.Null(CurrencyScale.On(from, date.AddDays(-1)));
        var scale = CurrencyScale.On(from, date)!;
        Assert.Equal(to, scale.Code);
        Assert.Equal(factor, scale.Divisor);
        Assert.Null(CurrencyScale.On(scale.Code, date));
        var issuer = Scenario.Countries.First(c => c.CurrencyId == from);
        var snapshot = February.Value with { Date = date };
        var profile = JsonSerializer.SerializeToElement(HistoricalViews.Find(Scenario, snapshot, issuer.Id));
        Assert.Equal(to, profile.GetProperty("Currency").GetProperty("DisplayUnit").GetProperty("Code").GetString());
        var quote = Scenario.Currencies.Single(c => c.Id == from).UnitsPerDollar;
        Assert.Equal(10000 / quote, (10000d / scale.Divisor) / (quote / scale.Divisor), 8);
    }
}
