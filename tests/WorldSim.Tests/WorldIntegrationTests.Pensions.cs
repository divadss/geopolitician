using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BHR", 60, 55)]
    [InlineData("GEO", 65, 60)]
    [InlineData("HRV", 61, 56)]
    [InlineData("KWT", 50, 50)]
    [InlineData("MHL", 55, 55)]
    [InlineData("FSM", 60, 60)]
    [InlineData("OMN", 60, 55)]
    [InlineData("PLW", 60, 60)]
    [InlineData("PHL", 60, 60)]
    [InlineData("TKM", 62, 57)]
    public void NormalPensionAgesReachTheLabourMarketAndTheFirstClosedRoll(string id, double men, double women)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var labour = country.EconomyReport!.Labour;
        var book = country.PublicAccounts!;
        Assert.Equal(men, labour.RetirementMen ?? labour.RetirementAge);
        Assert.Equal(women, labour.RetirementWomen ?? labour.RetirementAge);
        var scheme = Scenario.Pensions!.Value.Single(p => p.CountryId == id);
        var first = book.Months[^1];
        Assert.Equal(scheme.OpeningBeneficiaries, first.PensionRoll!.Recipients);
        Assert.Equal(scheme.AnnualSpendingMillions / 12,
            first.Charges.Amount(BudgetChapter.Pensions) + first.InsuredPensions, 7);
    }

    [Fact]
    public void ObservedZeroCoverageStillClosesAnEmptyRoll()
    {
        var country = February.Value.Countries.Single(c => c.Id == "LBN");
        Assert.Equal(0, Scenario.Countries.Single(c => c.Id == country.Id).Fiscal!.Treasury!.BeneficiaryShare);
        Assert.Equal(0, country.Budget!.Pensions!.Payments);
        Assert.Equal(0, country.Budget.Pensions.Beneficiaries);
        var period = country.PublicAccounts!.ToDate!;
        Assert.Equal(new PensionRoll(0, 0, 0), period.PensionRoll);
        Assert.Equal(0, period.Append(period).PensionRoll!.RecipientMonths);
    }

    [Theory]
    [InlineData("ESP")]
    [InlineData("SVN")]
    [InlineData("POL")]
    [InlineData("SVK")]
    public void SocialInsuranceDoesNotReappearInTreasuryTransfers(string id)
    {
        var world = February.Value;
        var state = world.Countries.Single(c => c.Id == id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var scheme = Scenario.Pensions!.Value.Single(p => p.CountryId == id);
        var nominal = scheme.AnnualSpendingMillions / 12;
        var period = state.PublicAccounts!.ToDate!;
        var central = period.Charges.Amount(Pensions);
        var insured = period.InsuredPensions;
        Assert.True(central > 0 && insured > 0);
        Assert.Equal(nominal, central + insured, 7);
        Assert.Equal(state.Budget!.Pensions!.Payments, central);
        Assert.Equal(scheme.OpeningBeneficiaries, period.PensionRoll!.Recipients);
        Assert.Equal(scheme.OpeningBeneficiaries, period.PensionRoll.RecipientMonths);
        var regions = definition.Regions.Select(r => world.Regions.Single(x => x.Id == r.Id).Accounts!).ToArray();
        Assert.Equal(insured, regions.Sum(r => r.InsuredPensions), 8);
        Assert.Equal(central, regions.Sum(r => r.PensionPayments), 8);
        Assert.Equal(period.PensionRoll.Paid,
            regions.Sum(r => r.InsuredPensions + r.PensionPayments - r.PensionArrearsChange), 7);
        Assert.Equal(period.Charges.Revenue.Social + period.Charges.Revenue.Health,
            regions.Sum(r => r.PayrollContributions), 7);
        Assert.InRange(period.InsuredHealth, 0, period.LocalServices);
        Assert.InRange(insured / nominal, 0, state.PublicAccounts.Law.Insurance!.PensionCover + 1e-10);
    }

    [Fact]
    public void HealthPurchasesAreInsideSeparateServicesAndNeverAddedAsPensionContributions()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var book = country.PublicAccounts!;
        var period = book.ToDate!;
        Assert.InRange(period.InsuredHealth, 1, period.LocalServices);
        Assert.Equal(0, period.InsuredPensions);
        Assert.Equal(0, period.Charges.Revenue.Health);
        Assert.Equal(221599.881, book.Law.Original.Revenue.Social, .1);
        Assert.Equal(123700d / 12, period.PensionRoll!.Paid, 6);
        Assert.Equal(0, BudgetProcess.InsuredPensions(country, 1000, 40, 0, 0));

        var next = period with { PensionRoll = new(420, 420, 21), InsuredPensions = 5, InsuredHealth = 1 };
        var total = period.Append(next);
        Assert.Equal(420, total.PensionRoll!.Recipients);
        Assert.Equal(period.PensionRoll.Recipients + 420, total.PensionRoll.RecipientMonths);
        Assert.Equal(period.PensionRoll.Paid + 21, total.PensionRoll.Paid);
        Assert.Equal(5, total.InsuredPensions);
        Assert.Equal(period.InsuredHealth + 1, total.InsuredHealth);
        Assert.Null((period with { PensionRoll = null }).Append(next).PensionRoll);
    }

    [Theory]
    [InlineData("ESP")]
    [InlineData("SVN")]
    public void PayrollShockLeavesResidualAwardsWithTheState(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var account = country.PublicAccounts!;
        var law = account.Law with { Insurance = new(.7, .15, .2) };
        country = country with { PublicAccounts = account with { Law = law } };
        Assert.Equal(70, BudgetProcess.InsuredPensions(country, 1000, 100, 0, 0), 8);
        Assert.Equal(15, BudgetProcess.InsuredPensions(country, 100, 100, 0, 0), 8);
        Assert.Equal(3.75, BudgetProcess.InsuredPensions(country, 100, 100, .5, .5), 8);
        Assert.Equal(0, BudgetProcess.InsuredPensions(country, 100, 100, 0, 1));
        Assert.Equal(0, BudgetProcess.InsuredPensions(country, 0, 100, 0, 0));
        Assert.Equal(0, BudgetProcess.InsuredPensions(country, 500, 100, 1, 0));
        Assert.Equal(0, BudgetProcess.InsuredPensions(country with
        {
            PublicAccounts = account with
            {
                Law = law with { Insurance = null }
            }
        }, 500, 100, 0, 0));
    }

    [Theory]
    [InlineData("POL")]
    [InlineData("CZE")]
    public void RaisingThePensionAgeRequiresFullAccountsAndConsent(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        var plan = new PensionAge(63, 62);
        var prior = book.Law with { Retirement = plan };
        var first = prior.Start;
        var date = first.AddYears(1);
        var last = book.ToDate! with
        {
            First = first,
            Last = date.AddDays(-1),
            Months = 12,
            NominalOutput = book.ToDate.Charges.Amount(Pensions) * 10,
            Debt = book.ToDate.Charges.Amount(Pensions) * 11
        };
        var ages = c.Development!.Ages with { WorkingAge = 6000, Seniors = 1800 };
        c = c with
        {
            GovernmentSupport = 75,
            Politics = null,
            EconomyReport = null,
            Development = c.Development with { Ages = ages }
        };
        Assert.Same(plan, RetirementRules.Review(c, plan, last with { Months = 11 }, date, false));
        Assert.Same(plan, RetirementRules.Review(c, plan, last, date, true));
        Assert.Same(plan, RetirementRules.Review(c with { GovernmentSupport = 25 }, plan, last, date, false));
        Assert.Same(plan, RetirementRules.Review(c with
        {
            Development = c.Development with { Ages = ages with { Seniors = 650 } }
        }, plan, last, date, false));
        var pending = plan with { Schedule = [new(date.Year + 1, 64, 64)] };
        Assert.Same(pending, RetirementRules.Review(c, pending, last, date, false));

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var caretaker = c with { Assembly = c.Assembly! with { Caretaker = true } };
        var rejected = BudgetProcess.Advance(caretaker, book with { Law = prior, ToDate = last }, date, false, null, events);
        Assert.Same(plan, rejected.PublicAccounts!.Law.Retirement);
        Assert.DoesNotContain(events, e => e.Type == "pension_age_reform");
        date = date.AddMonths(1);
        var enacted = BudgetProcess.Advance(rejected with { Assembly = null }, rejected.PublicAccounts, date, false, null, events);
        var approved = enacted.PublicAccounts!.Law.Retirement!;
        Assert.Equal(date, approved.LastReform);
        Assert.Single(events, e => e.Type == "pension_age_reform");
        Assert.Equal((63d, 62d), RetirementRules.Ages(approved, date.AddMonths(6)));
        var full = RetirementRules.Ages(approved, date.AddMonths(30));
        var half = RetirementRules.Ages(approved, date.AddMonths(18));
        Assert.Equal(63 + approved.PhasedMonths / 12d, full.Men);
        Assert.Equal((62 + full.Women) / 2, half.Women);
        Assert.Same(approved, RetirementRules.Review(c, approved, last, date.AddYears(3), false));
        Assert.Equal(1, RetirementRules.Ages(approved, date.AddYears(60)).Men - full.Women);
    }

    [Fact]
    public void PensionEligibilityUsesTheActualCohortAndOnlyOnce()
    {
        var c = February.Value.Countries.Single(x => x.Id == "POL");
        var book = c.PublicAccounts!;
        var bands = new double[18];
        bands[12] = 100;
        bands[13] = 200;
        bands[14] = 300;
        c = c with
        {
            Development = c.Development! with { Ages = c.Development.Ages with { Bands = [.. bands] } },
            PublicAccounts = book with { Law = book.Law with { Retirement = new(65, 60) } },
            EconomyReport = c.EconomyReport! with
            {
                Labour = c.EconomyReport.Labour with { RetirementMen = 66, RetirementWomen = 61, RetirementAge = 63.5 }
            }
        };
        // One fifth of the male 65-69 and female 60-64 bands is affected.
        // Equal sex weights cancel in the ratio of the two rolls.
        Assert.Equal(1 - 60d / 1100, RetirementRules.Eligible(c), 10);
        Assert.Equal(1, RetirementRules.Eligible(c with { EconomyReport = null }));
        var enacted = Scenario.Countries.Single(n => n.Id == "USA").Fiscal!.Treasury!.Retirement!;
        Assert.Equal((65d, 65d), RetirementRules.Ages(enacted, Scenario.Start));
        Assert.Equal((67d, 67d), RetirementRules.Ages(enacted, new(2031, 1, 1)));
    }

    [Fact]
    public void TheCurrentServiceAuthorityHonoursTheHealthFundWithoutBuyingDuplicateCapacity()
    {
        var world = February.Value;
        var indexes = world.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var model = new PublicServiceModel(Scenario, Scenario.PublicServices!, indexes);
        var first = Scenario.Countries.Single(c => c.Id == "CZE").Regions[0];
        var index = indexes[first.Id];
        var budgets = new double[world.Regions.Length];
        var owners = Scenario.Countries.SelectMany((c, i) => c.Regions.Select(_ => i)).ToArray();
        var original = owners[index];
        var funds = world.Countries[original];
        var before = funds.PublicAccounts!;
        var law = before.Law with { Insurance = new(0, 0, 1), LocalServiceShare = .05 };
        var premium = funds with { PublicAccounts = before with { Law = law } };
        var successor = world.Countries.First(c => c.Id == "POL");
        var next = successor.PublicAccounts!;
        var without = successor with { PublicAccounts = next with { Law = next.Law with { LocalServiceShare = 0 } } };
        world = world with { Countries = world.Countries.Replace(funds, premium).Replace(successor, without) };
        double Care() => model.Close(world, world.Date, false, false, fiscalFunding: budgets, accountingOwners: owners)
            .Reports[index]!.Healthcare!.Capacity.MonthlyAppropriation;
        var paid = BudgetProcess.LocalServices(premium, first, world.Regions[index]);
        Assert.True(paid > 0);
        Assert.Equal(paid, Care(), 7);
        owners[index] = world.Countries.IndexOf(without);
        Assert.Equal(0, Care(), 8);
        owners[index] = original;
        Assert.Equal(paid, Care(), 7);
    }
}
