using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BWA")]
    [InlineData("NAM")]
    [InlineData("ZAF")]
    public void CentralReceiptsExcludeGrantsAndRetainedTaxBeforeSharingStarts(string country)
    {
        var world = February.Value;
        var current = world.Countries.Single(c => c.Id == country).Budget!;
        Assert.Equal(0, current.CustomsSettlement);
        var separate = current with { CustomsSettlement = 0, Local = null, Revenue = 20, Cash = 3, DevelopmentAid = 50 };
        Assert.Equal(20, FiscalPolicy.OwnReceipts(separate));
        var delegated = separate with
        {
            Local = new(world.Date, [new("district", LocalRule.Rival, "local", 10, 7, 5)]),
            CustomsSettlement = -2
        };
        Assert.Equal(13, FiscalPolicy.OwnReceipts(delegated));
        Assert.Equal(16, FiscalPolicy.OperatingRoom(delegated, null));
        Assert.Equal(0, FiscalPolicy.OwnReceipts(delegated with { CustomsSettlement = -25 }));
        Assert.Equal(0, FiscalPolicy.OperatingRoom(delegated with { CustomsSettlement = -25 }, null));
    }

    [Theory]
    [InlineData("GHA")]
    [InlineData("MOZ")]
    public void AuctionUsesTheFullBookWhenThereIsNoSeparateInvestorForecast(string id)
    {
        var c = February.Value.Countries.Single(c => c.Id == id);
        Assert.Null(EconomicHistory.Advanced(id));
        var report = c.EconomyReport!;
        var orders = report.Links!.Bonds;
        Assert.True(orders.ForeignDemand > 0);
        Assert.Equal(orders.ForeignDemand, report.Treasury.ForeignBidShare);
        var credit = new SovereignCredit(.05, .06, 10, 0);
        var neutral = report.Links with
        {
            Bonds = orders with { Access = 1 },
            Defence = report.Links.Defence with { Conversion = 0 }
        };
        double Limit(double share, bool auction = true) => EconomicFinance.Review(default, credit, report with
        {
            Treasury = report.Treasury with { ForeignBidShare = share },
            Links = auction ? neutral : null
        }, 100).Credit!.Value.Limit;
        Assert.Equal(Limit(.2), Limit(0, auction: false), 12);
        Assert.True(Limit(0) < Limit(.01));
        Assert.True(Limit(.01) < Limit(.2));
    }

    [Theory]
    [InlineData("QAT")]
    [InlineData("ARE")]
    public void IncomeFloorFundsTravelOnlyForEligibleResidentsAndProtectsPensions(string id)
    {
        var world = February.Value;
        var state = world.Countries.Single(c => c.Id == id);
        var groups = Assert.IsType<ResidentLabour>(state.EconomyReport!.Labour.Residents);
        var country = Scenario.Countries.Single(c => c.Id == id);
        var rate = Scenario.Currencies.Single(c => c.Id == country.CurrencyId).UnitsPerDollar;
        var district = country.Regions.MaxBy(r => r.Population)!;
        var region = world.Regions.Single(r => r.Id == district.Id);
        var economy = new RegionalEconomy(district, rate, district.Opening ?? country.Opening,
            Scenario.SeasonalHouseholdEnergy, country.Fiscal!.PayrollContributionRate, true,
            country.Fiscal.CivilPurchasesShare, Scenario.Start, country.OpeningDemand, country.Historical);
        double Budget(double flexible, double pensions = 0) => economy.AssessTravel(region, world.Date,
            new(0, economy.IndustrialDemand(region), 0), rate, state.IncomeTaxRate, 1, null,
            flexibleTransfers: flexible, authority: state, pensionPayments: pensions).Funding;
        var full = district.MonthlyOutputMillions * .03;
        Assert.True(Budget(0) > 0);
        Assert.True(ResidentWorkforce.CitizenShare(groups) < 1);
        Assert.Equal(full * (.55 + .45 * ResidentWorkforce.CitizenShare(groups)), Budget(1) - Budget(0), 7);
        Assert.Equal(Budget(0, full * 2), Budget(1, full * 2), 7);
    }

    [Theory]
    [InlineData("BGR")]
    [InlineData("STP")]
    public void BudgetCeilingUsesAnnualReceiptsAndAnOutputWeightedBalance(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        var month = book.Months[^1];
        FiscalPeriod Period(double balance, double output) => month with
        {
            NominalOutput = output,
            Charges = month.Charges with
            {
                Revenue = new PublicReceipts { Income = month.Charges.Spending + balance }
            }
        };
        var first = Period(5, 150);
        var last = Period(-9, 50);
        var blank = Period(-10, 0);
        double Deficit(FiscalPeriod[] entries, double slack = 0) =>
            FiscalPolicy.SettledDeficit(book with { Months = [.. entries] }, slack)!.Value;
        Assert.Equal(.02, Deficit([first, last]), 9);
        Assert.Equal(.02, Deficit([blank, last, first]), 9);
        var income = first.Charges.Revenue.Total + last.Charges.Revenue.Total;
        Assert.Equal((4 - .03 * income) / 200, Deficit([first, last], .03), 9);
        Assert.Null(FiscalPolicy.SettledDeficit(book with { Months = [] }, 0));
        Assert.Null(FiscalPolicy.SettledDeficit(book with { Months = [blank] }, 0));
        var neutral = Period(0, 100);
        Assert.Equal(0, Deficit([last, .. Enumerable.Repeat(neutral, 12)]), 9);
        Assert.Null(FiscalPolicy.SettledDeficit(book with { Months = [.. Enumerable.Repeat(neutral, 12)] }, 0, fullYear: true));
    }

    [Theory]
    [InlineData("LSO")]
    [InlineData("MWI")]
    public void BudgetPressureUsesQuarterlyNetIssuesAndWeightsActualOutput(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        var last = book.Months[^1];
        var bill = c.Budget! with { NewBorrowing = 6, PrincipalRepaid = 1 };
        c = c with { Budget = bill };
        Assert.Equal(.05, FiscalPolicy.NetBorrowingShare(c with { PublicAccounts = null }, 100), 12);
        Assert.Equal(.05, FiscalPolicy.NetBorrowingShare(c with { PublicAccounts = book with { Months = [] } }, 100), 12);
        var outside = last with { NominalOutput = 100, Borrowing = 75, Redemption = 0 };
        var first = last with { NominalOutput = 150, Borrowing = 0, Redemption = 2 };
        var middle = last with { NominalOutput = 50, Borrowing = 0, Redemption = 0 };
        var closing = last with { NominalOutput = 100, Borrowing = 6, Redemption = 1 };
        double Share(FiscalPeriod a, FiscalPeriod b, FiscalPeriod d) =>
            FiscalPolicy.NetBorrowingShare(c with { PublicAccounts = book with { Months = [outside, a, b, d] } }, 100);
        Assert.Equal(.01, Share(first, middle, closing), 12);
        Assert.Equal(.01, Share(first, closing, middle), 12);
        Assert.Equal(0, Share(first, middle, closing with { Redemption = 4 }), 12);
        Assert.Equal(.03, Share(first, middle with { Borrowing = 6 }, closing), 12);
    }

    [Theory]
    [InlineData("BWA")]
    [InlineData("KOR")]
    public void IncomeFloorIncreasesRequireSustainedRoomAndABudget(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        var month = book.Months[^1];
        var law = book.Law with { Status = "Enacted", ProvisionalMonths = 0 };
        FiscalPeriod Period(double balance, double output) => month with
        {
            NominalOutput = output,
            Charges = month.Charges with
            {
                Revenue = new PublicReceipts { Income = month.Charges.Spending + balance }
            }
        };
        CountryState Months(params FiscalPeriod[] entries) => c with
        {
            Assembly = null,
            PublicAccounts = book with { Law = law, Months = [.. entries] }
        };
        var closed = Months(Period(-18, 100), Period(4, 100), Period(5, 100));
        Assert.Equal(0, FundingCycle.SupportRoom(c, 5, 100, 0));
        Assert.Equal(0, FundingCycle.SupportRoom(Months(Period(4, 100), Period(5, 100)), 5, 100, 0));
        Assert.Equal(0, FundingCycle.SupportRoom(closed, 5, 100, -.01));
        var sound = Months(Period(4, 150), Period(-2, 50), Period(4, 100));
        Assert.Equal(.02, FundingCycle.SupportRoom(sound, 4, 100, 0), 9);
        Assert.Equal(.005, FundingCycle.SupportRoom(sound, .5, 100, 0), 9);
        Assert.Equal(-1d / 300, FundingCycle.SupportRoom(sound, -3, 100, 0), 9);
        Assert.Equal(0, FundingCycle.SupportRoom(sound, -1, 100, 0), 9);
        Assert.Equal(-.03, FundingCycle.SupportRoom(closed, -3, 100, 0), 9);
        foreach (var stopped in new[] { law with { ProvisionalMonths = 1 }, law with { Status = "Shutdown" } })
        {
            var paused = sound with { PublicAccounts = sound.PublicAccounts! with { Law = stopped } };
            Assert.Equal(0, FundingCycle.SupportRoom(paused, 4, 100, 0));
            Assert.Equal(-.02, FundingCycle.SupportRoom(paused, -2, 100, 0), 9);
        }
        var caretaker = February.Value.Countries.First(x => x.Assembly != null).Assembly! with { Caretaker = true };
        Assert.Equal(0, FundingCycle.SupportRoom(sound with { Assembly = caretaker }, 4, 100, 0));
    }
}
