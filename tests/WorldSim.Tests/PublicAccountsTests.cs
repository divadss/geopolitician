using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("GHA")]
    [InlineData("MOZ")]
    public void OfficialWorkoutUsesClosedYearsAndExcludesTheStabilizationLine(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var book = country.PublicAccounts!;
        var month = book.Months[^1];
        var charges = new Appropriation(new PublicReceipts { Income = 10, Grants = 2 },
            month.Charges.Chapters.SetItem((int)Interest, new(0, 0, 0, 3.6)));
        var months = Enumerable.Range(0, 12).Select(i => month with
        {
            First = new(2002, i + 1, 1),
            Last = new(2002, i + 1, 1),
            Charges = charges,
            NominalOutput = 100
        }).ToImmutableArray();
        var report = country.EconomyReport!;
        var review = country.Progress!.Review!;
        var year = review.Period with { Months = 12, Population = 3_000_000, Exports = 100, WarMonths = 0 };
        var program = review with { Annual = year, PriorExports = 100, EarlierExports = 100 };
        var entry = country with
        {
            PublicAccounts = book with { Months = months },
            Assembly = null,
            Debt = 900,
            ForeignPrincipal = new("USD", 550, 50, 1, 0),
            Maturities = country.Maturities! with { Official = new(0, 0, 600) },
            EconomyReport = report with { Treasury = report.Treasury with { DebtRatio = .75, DistressMonths = 0 }, Crisis = null },
            Progress = country.Progress with { Review = program },
            Society = country.Society! with { Administration = 45 },
            Budget = new(0, 0, 0, 0, 0, 0, 20)
        };
        var rate = FinancialCrises.Workout(entry, .75);
        Assert.Equal(.30, rate, 8);
        Assert.Same(entry, FinancialCrises.Relieve(entry, entry));
        var accepted = FinancialCrises.Relieve(entry, entry, true);
        Assert.Equal(150, accepted.Budget!.OfficialRelief, 8);
        Assert.Equal(accepted.Budget.OfficialRelief, accepted.Budget.DebtRelief);
        Assert.Equal(750, accepted.Debt, 8);
        Assert.Equal(400, accepted.ForeignPrincipal!.Principal, 8);
        Assert.Equal(50, accepted.ForeignPrincipal.FundPrincipal);
        Assert.Equal(entry.Budget!.Cash, accepted.Budget.Cash);
        Assert.Same(accepted, FinancialCrises.Relieve(entry, accepted, true));
        // Of the 600 in official debt, only 240 is in dollars. The private
        // dollar claims and the stabilization facility are both ineligible.
        var loans = entry.Maturities.Official! with { DollarShare = .4 };
        var partialBook = entry with { Maturities = entry.Maturities with { Official = loans } };
        var limited = FinancialCrises.Relieve(partialBook, partialBook, true);
        Assert.Equal(72, limited.Budget!.OfficialRelief, 8);
        Assert.Equal(828, limited.Debt, 8);
        Assert.Equal(478, limited.ForeignPrincipal!.Principal, 8);
        Assert.Equal(50, limited.ForeignPrincipal.FundPrincipal);
        Assert.Equal(20, limited.Budget.Cash);
        var domestic = entry with { Maturities = entry.Maturities with { Official = loans with { DollarShare = 0 } } };
        Assert.Same(domestic, FinancialCrises.Relieve(domestic, domestic, true));
        Assert.Equal(.4, loans.Portion(.3).DollarShare);
        Assert.Equal(.4, loans.Roll(1, 0, 900)!.DollarShare);
        var remaining = loans.Roll(.8, 0, 900, 72)!;
        Assert.Equal(.4 * (remaining.Total + 72) - 72, remaining.Total * remaining.DollarShare!.Value, 8);
        Assert.Equal(0, loans.Roll(.01, 0, 900, 72)!.DollarShare);
        Assert.Equal(remaining.DollarShare, remaining.Portion(.5).DollarShare);

        var aided = months.Select(m => m with
        {
            Charges = charges with { Revenue = charges.Revenue with { Grants = 14 } }
        }).ToImmutableArray();
        Assert.Equal(0, FinancialCrises.Workout(entry with { PublicAccounts = book with { Months = aided } }, .75));
        var partial = months.Select(m => m with
        {
            Charges = charges with { Revenue = charges.Revenue with { Grants = 6 } }
        }).ToImmutableArray();
        Assert.Equal(.15, FinancialCrises.Workout(entry with { PublicAccounts = book with { Months = partial } }, .75), 8);
        Assert.Equal(0, FinancialCrises.Workout(entry with { Maturities = null }, .75));
        Assert.Equal(0, FinancialCrises.Workout(entry, .35));
        // With a high three-year export average only the exceptional
        // interest window can trigger a write-down.
        Assert.Equal(0, FinancialCrises.WorkoutRate(600, 500, 120, 1200, 48));
        Assert.Equal(1d / 24, FinancialCrises.WorkoutRate(600, 500, 120, 1200, 54), 8);
        foreach (var missing in new[]
        {
            program with { EarlierExports = null },
            program with { EarlierExports = 1200 },
            program with { Annual = year with { WarMonths = 3 } },
            program with { Annual = year with { Population = 1_000 } }
        })
            Assert.Equal(0, FinancialCrises.Workout(entry with { Progress = entry.Progress with { Review = missing } }, .75));
        var factor = EconomicFinance.OfficialCarry(accepted, entry.Maturities, 750d / 900, 900);
        var original = entry.Maturities.Official.Roll(1, 1000, 1000)!.Total;
        Assert.Equal(original - 150, entry.Maturities.Official.Roll(factor, 1000, 1000)!.Total, 8);
        Assert.Equal(.9, EconomicFinance.OfficialCarry(entry, entry.Maturities, .9, 900), 9);
        var recorded = FiscalEntries.Confirm(entry.PublicAccounts with { ToDate = null }, accepted);
        Assert.Equal(150, recorded.Months[^1].OfficialRelief, 8);
        Assert.Equal(150, recorded.ToDate!.OfficialRelief, 8);
    }

    [Theory]
    [InlineData("GNB")]
    [InlineData("CZE")]
    public void OperatingSupportPreservesServicesButDoesNotGuaranteeCredit(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var book = country.PublicAccounts!;
        var plan = book.Law.Original;
        var law = book.Law with
        {
            Original = plan with { Revenue = plan.Revenue with { Grants = 120 } },
            Revised = null
        };
        var prior = new BudgetAccounts(20, 7, 1, 1, 0, 0, 30)
        {
            StabilizationFund = 28,
            Local = new(law.Start, [new("local", LocalRule.Council, id, 100, 4, 4)]),
            EuropeanGrants = 6,
            CompactProjects = 5,
            CompactLocal = new(7, 4),
            CompactMaterials = 12
        };
        Assert.Equal(18, FiscalPolicy.OperatingRoom(prior, law));
        Assert.Equal(28, FiscalPolicy.OperatingRoom(prior with { DevelopmentAid = 100 }, law));
        Assert.Equal(25, FiscalPolicy.OperatingRoom(prior with { DevelopmentAid = 5, CompactGrants = 2 }, law));
        Assert.Equal(8, FiscalPolicy.OperatingRoom(prior with
        {
            DevelopmentAid = -4,
            CompactContribution = 2,
            EuropeanContribution = 1,
            CustomsSettlement = -3
        }, law));
        var state = country with
        {
            Debt = 3000,
            PublicAccounts = book with { Law = law },
            Budget = new(8, 4, 3, 3, 0, 0, 0, DebtCoupon: .012, BorrowingLimit: 0)
        };
        FiscalPolicy Policy(CountryState payer) => FiscalPolicy.For(Scenario.Countries.Single(c => c.Id == id),
            payer, law.Start, 100, 100, payer.Institutions!.Practice.Financing.Tax, .04, .04);
        var cut = Policy(state);
        var aided = Policy(state with { Budget = state.Budget! with { DevelopmentAid = 10 } });
        Assert.True(aided.CivilFunding > cut.CivilFunding);
        Assert.Equal(0, aided.Credit!.Value.Limit);
        Assert.Equal(cut.Credit, aided.Credit);
    }

    [Fact]
    public void MaturingPrincipalChangesCouponOnlyAfterRedemptionsAndTheCurrentInterestBill()
    {
        var report = February.Value.Countries.Single(c => c.Id == "CZE").EconomyReport!;
        var treasury = report.Treasury with
        {
            ShortBonds = 120,
            MediumBonds = 0,
            LongBonds = 0,
            Restructured = 0,
            ProgramMonths = 0
        };
        var terms = EconomicFinance.Review(new(0, 1, 1), new(.02, .10, 100, 0),
            report with { Treasury = treasury }, 100).Credit!.Value;
        Assert.Equal(.02, terms.OutstandingCoupon, 9);
        Assert.Equal(10, terms.Due, 9);
        Assert.Equal(1, terms.MarketAccess, 9);
        var bill = 120 * (Math.Pow(1.02, 1d / 12) - 1);
        BudgetAccounts Settle(double cash, SovereignCredit credit) =>
            WorldSim.Simulation.Economy.SettleBudget(bill, 0, 0, bill, 120, cash, 0, credit, 0, principalDue: 10);
        var partial = Settle(4, terms);
        Assert.Equal(bill, partial.Interest, 9);
        Assert.Equal(4, partial.PrincipalRepaid, 9);
        Assert.Equal((110 * .02 + 6 * terms.NewRate) / 116, partial.DebtCoupon!.Value, 9);
        Assert.Equal(.02, Settle(10, terms).DebtCoupon!.Value, 9);
        Assert.Equal(.02, Settle(0, terms with { MarketAccess = 0 }).DebtCoupon!.Value, 9);
        Assert.Equal((115 * .02 + 5 * terms.NewRate) / 120,
            Settle(0, terms with { MarketAccess = .5 }).DebtCoupon!.Value, 9);
    }

    [Fact]
    public void FiscalWindowRequiresBothOpenTradeAndDomesticRevenue()
    {
        Assert.Equal(0, FinancialCrises.WorkoutRate(45, 50, 14, 100, 4));
        Assert.Equal(0, FinancialCrises.WorkoutRate(40, 29, 15, 100, 4));
        Assert.Equal(.04, FinancialCrises.WorkoutRate(50, 50, 18, 100, 4), 8);
        Assert.Equal(.5, FinancialCrises.WorkoutRate(50, 50, 6, 100, 7), 8);
        Assert.Equal(0, FinancialCrises.WorkoutRate(0, 0, 6, 100, 7));
    }

    [Fact]
    public void DollarExposureOpensOnceAndDoesNotAddToOutstandingPrincipal()
    {
        var world = new WorldEngine(Scenario).Create();
        foreach (var id in new[] { "BEN", "VUT", "TCD" })
        {
            var definition = Scenario.Countries.Single(c => c.Id == id);
            var position = world.Countries.Single(c => c.Id == id);
            var profile = definition.Fiscal!.Treasury!.Issues!;
            var rate = Scenario.Currencies.Single(c => c.Id == definition.CurrencyId);
            Assert.InRange(profile.OfficialDollarShare!.Value, 0, 1);
            Assert.Equal(profile.OfficialDollarShare, OfficialCredit.Open(profile, position.Debt)!.DollarShare);
            Assert.InRange(profile.OfficialDollarShare.Value * profile.Official, 0, profile.DollarShare!.Value + 2e-8);
            Assert.Equal(definition.OpeningDebtMillions, position.Debt, 7);
            Assert.Equal(position.Debt * profile.DollarShare!.Value / rate.UnitsPerDollar,
                position.ForeignPrincipal!.Principal, 8);
            Assert.Null(OfficialCredit.Dollars(profile, 0, rate));
            Assert.Null(OfficialCredit.Dollars(profile with { DollarShare = null }, position.Debt, rate));
            Assert.Null(OfficialCredit.Dollars(profile, position.Debt, rate with { Id = "USD" }));
            var closed = February.Value.Countries.Single(c => c.Id == id);
            var treasury = closed.EconomyReport!.Treasury;
            Assert.Equal(closed.ForeignPrincipal!.Principal * closed.ForeignPrincipal.ExchangeRate, treasury.ForeignCurrency, 7);
            Assert.InRange(treasury.ForeignCurrency, 0, closed.Debt);
        }
    }

    [Fact]
    public void UnsettledClaimsRetainPrincipalAndTheGracePeriodCannotRestartOnTransfer()
    {
        var report = February.Value.Countries.Single(c => c.Id == "CZE").EconomyReport!.Treasury with
        {
            ShortBonds = 12,
            MediumBonds = 60,
            LongBonds = 300
        };
        var book = BondMaturities.Close(null, report, 1, disputed: 120);
        Assert.Equal(3, book.Due, 9);
        Assert.Equal(300, book.LongTerm.Sum(), 9);
        Assert.Equal(1, book.LongTerm[59], 9);
        Assert.Equal(2, book.LongTerm[60], 9);
        Assert.Equal(2, book.LongTerm[^1], 9);
        var successor = book.Portion(.5);
        var inherited = report with { ShortBonds = 5.5, MediumBonds = 29.5, LongBonds = 149.5 };
        var next = BondMaturities.Close(successor, inherited, 1, disputed: 120);
        Assert.Equal(.5, next.LongTerm[58], 9);
        Assert.Equal(1, next.LongTerm[59], 9);
        Assert.Equal(149.5, next.LongTerm.Sum(), 9);
        var ordinary = BondMaturities.Close(null, report, 1);
        Assert.Equal(300d / 180, ordinary.LongTerm[0], 9);
        Assert.Equal(ordinary, BondMaturities.Reconcile(ordinary, report));
    }

    [Fact]
    public void OpeningOfficialLoansUseTheSameStockAndMaturityBookAsTheTreasury()
    {
        var world = February.Value;
        foreach (var id in new[] { "TCD", "BEN", "VUT", "PRK", "SRB", "SYR" })
        {
            var country = world.Countries.Single(c => c.Id == id);
            var profile = Scenario.Countries.Single(c => c.Id == id).Fiscal!.Treasury!.Issues!;
            var report = country.EconomyReport!.Treasury;
            var older = Math.Max(0, country.Debt - country.Budget!.NewBorrowing);
            var loans = EconomicFinance.OpeningLoans(profile, older);
            Assert.True(loans.Long > 0);
            Assert.True(report.LongBonds + .000001 >= loans.Long, id);
            var expected = (report.LongBonds - profile.Unsettled * older) / 180;
            Assert.Equal(expected, country.Maturities!.LongTerm[0], 1e-8 * Math.Max(1, country.Debt));
            Assert.Equal(country.Debt, report.ShortBonds + report.MediumBonds + report.LongBonds,
                1e-8 * Math.Max(1, country.Debt));
            Assert.Equal(report.LongBonds, country.Maturities!.LongTerm.Sum(),
                1e-8 * Math.Max(1, country.Debt));
        }
    }

    [Fact]
    public void BilateralCouponsArePaidOnceExpireAndFollowTheDebtorAfterDivision()
    {
        foreach (var id in new[] { "BEN", "BOL" })
        {
            var country = February.Value.Countries.Single(c => c.Id == id);
            var paid = country.Budget!;
            var profile = Scenario.Countries.Single(c => c.Id == id).Fiscal!.Treasury!.Issues!;
            var schedule = country.Maturities!;
            var book = schedule.Official!;
            Assert.True(paid.BilateralInterest > 0);
            Assert.True(paid.BilateralInterest <= paid.InterestPaid);
            Assert.Equal(paid.BilateralInterest, country.PublicAccounts!.ToDate!.BilateralInterest, 8);
            Assert.True(country.EconomyReport!.Treasury.ForeignHeld + .000001 >= book.Total);
            var first = schedule.Portion(.3).Official!;
            var second = schedule.Portion(.7).Official!;
            Assert.Equal(book.Total, first.Total + second.Total, 7);
            Assert.Equal(0, OfficialCredit.Payment(profile, 0, paid));
            Assert.Equal(0, OfficialCredit.Payment(profile, book.Total, paid with { InterestPaid = 0 }));
            var due = OfficialCredit.Payment(profile, book.Total, paid);
            Assert.Equal(due / 2, OfficialCredit.Payment(profile, book.Total,
                paid with { InterestPaid = paid.InterestPaid / 2 }), 7);
            Assert.Equal(due, OfficialCredit.Payment(profile, first.Total, paid with { Interest = paid.Interest * .3, InterestPaid = paid.InterestPaid * .3 })
                + OfficialCredit.Payment(profile, second.Total, paid with { Interest = paid.Interest * .7, InterestPaid = paid.InterestPaid * .7 }), 7);
        }

        var loans = new OfficialInstalments(0, 60, 180);
        var retained = loans.Roll(.8, 1000, 1000)!;
        Assert.Equal(59 * .8, retained.Medium, 8);
        Assert.Equal(179 * .8, retained.LongTerm, 8);
        Assert.Equal(4, loans.Roll(1, 0, 4)!.Total);
        Assert.Null(loans.Roll(0, 200, 200));
        for (var month = 1; month < 180; month++)
        {
            loans = loans.Roll(1, 1000, 1000)!;
            Assert.Equal(Math.Max(0, 60 - month), loans.Medium, 8);
            Assert.Equal(180 - month, loans.LongTerm, 8);
        }
        Assert.Null(loans.Roll(1, 1000, 1000));
    }

    [Fact]
    public void EveryOpeningTreasuryHasACompleteBudgetAndReconcilesItsFirstMonthlyStatement()
    {
        var world = February.Value;
        var profiles = Scenario.Countries.ToDictionary(d => d.Id);
        Assert.Equal(198, profiles.Count);
        foreach (var c in world.Countries)
        {
            var definition = profiles[c.Id];
            var profile = Assert.IsType<OpeningTreasury>(definition.Fiscal!.Treasury);
            var b = Assert.IsType<BudgetAccounts>(c.Budget);
            var ledger = Assert.IsType<PublicAccounts>(c.PublicAccounts);
            var law = ledger.Law;
            var plan = law.Original;
            Assert.Equal(profile.FirstMonth, law.Start.Month);
            var tolerance = Math.Max(1, law.ReferenceOutput) * 1e-10;
            Assert.Equal(profile.Revenue * law.ReferenceOutput, plan.Revenue.Total, tolerance);
            Assert.Equal(profile.Spending * law.ReferenceOutput, plan.Spending, tolerance);
            Assert.Equal(Appropriation.Count, plan.Chapters.Length);
            Assert.All(plan.Chapters, chapter => Assert.True(chapter.Total >= 0));
            var month = Assert.Single(ledger.Months);
            Assert.Equal(month, ledger.ToDate);
            Assert.Empty(ledger.Archive);
            Assert.Equal(Scenario.Start, month.First);
            Assert.Equal(world.Date.AddDays(-1), month.Last);
            Assert.Equal(b.Balance, month.Balance, tolerance);
            Assert.Equal(c.BudgetBalance, month.Balance, tolerance);
            Assert.Equal(b.Cash, month.OpeningCash + month.Charges.Revenue.Total - month.Paid +
                month.Borrowing - month.Redemption - month.AssetPurchases, tolerance);
            Assert.Equal(c.Debt, month.OpeningDebt + month.Borrowing - month.Redemption +
                month.Revaluation - month.Relief, tolerance);
            Assert.Equal(b.PaymentArrears, ledger.Invoices?.Sum(a => a.Total) ?? 0, tolerance);
            Assert.Equal(b.PayrollContributions, month.Charges.Revenue.Social + month.Charges.Revenue.Health, tolerance);
            Assert.Equal(b.PublicInvestment, month.Charges.Amount(Construction), tolerance);
            var income = month.Charges.Revenue;
            Assert.Equal(b.Revenue, ledger.Taxes!.Collected + ledger.Taxes.Recovered +
                income.Extraction + income.Dividends + income.Fees, tolerance);
            Assert.Equal(ledger.Taxes.Assessed - ledger.Taxes.Collected, ledger.Taxes.Outstanding, tolerance);
            Assert.Equal(5, ledger.Taxes.ByFifth.Length);
            Assert.All(ledger.Taxes.ByFifth, f => Assert.InRange(f, 0, 1));
        }
        var czech = world.Countries.Single(c => c.Id == "CZE").PublicAccounts!.Law;
        Assert.Equal(592156, czech.Original.Revenue.Total, .001);
        Assert.Equal(627336, czech.Original.Spending, .001);
        Assert.Equal(.22, czech.Taxes.Standard);
        Assert.Equal(.05, czech.Taxes.Reduced);
        var himalayan = world.Countries.Single(c => c.Id == "BTN").PublicAccounts!.Law;
        Assert.Equal(new DateOnly(1999, 7, 1), himalayan.Start);
        Assert.Equal(7486.373, himalayan.Original.Revenue.Total, .001);
        Assert.Equal(3616.582, himalayan.Original.Revenue.Grants, .002);
        Assert.Equal(7994.423, himalayan.Original.Spending, .001);
        Assert.Equal(new DateOnly(1999, 10, 1), world.Countries.Single(c => c.Id == "USA").PublicAccounts!.Law.Start);
        foreach (var id in new[] { "COK", "MWI" })
            Assert.Equal(new DateOnly(1999, 7, 1), world.Countries.Single(c => c.Id == id).PublicAccounts!.Law.Start);
        foreach (var id in new[] { "JPN", "IND", "GBR" })
            Assert.Equal(new DateOnly(1999, 4, 1), world.Countries.Single(c => c.Id == id).PublicAccounts!.Law.Start);
    }

    [Theory]
    [InlineData("AND", 36267.183567, 39194.852986)]
    [InlineData("MCO", 3686.51, 3966.71639)]
    [InlineData("LIE", 659.385, 651.937)]
    [InlineData("CUB", 14915.2, 15587.4)]
    [InlineData("ZWE", 87800, 155600)]
    [InlineData("BRA", 236516, 260828)]
    [InlineData("MRT", 57900, 47970)]
    public void VotedAndReportedTotalsKeepTheOpeningAccountingCurrency(string id, double receipts, double spending)
    {
        var law = February.Value.Countries.Single(c => c.Id == id).PublicAccounts!.Law;
        Assert.Equal(new DateOnly(2000, 1, 1), law.Start);
        Assert.Equal(receipts, law.Original.Revenue.Total, .001);
        Assert.Equal(spending, law.Original.Spending, .001);
    }

    [Fact]
    public void ProductionReceiptsStopAtZeroAndNeverTaxDownstreamFuelsAgain()
    {
        var world = February.Value;
        var power = world.Power!;
        foreach (var id in new[] { "AZE", "KAZ", "NOR", "RUS" })
        {
            var country = world.Countries.Single(c => c.Id == id);
            var rate = country.PublicAccounts!.Law.Taxes.ResourceRate;
            Assert.InRange(rate!.Value, .001, .82);
            var book = power.Countries[id];
            var collection = ResourceFinance.Assessment(power, book, id, null, rate);
            var gross = Enumerable.Range(0, 3).Sum(i => book.Fuels[i].Production * PowerMarket.FuelValue(i, power.Prices[i]));
            Assert.Equal(gross * rate.Value, collection, 6);
            var empty = book with { Fuels = [.. book.Fuels.Select((f, index) => index < 3 ? f with { Production = 0 } : f)] };
            Assert.Equal(0, ResourceFinance.Assessment(power, empty, id, null, rate));
        }
        var state = world.Countries.Single(c => c.Id == "BWA");
        var profile = state.Progress!;
        var output = ResourceFinance.Mining(state).Assessed;
        Assert.True(output > 0);
        var shut = profile with { Minerals = [.. profile.Minerals.Select(m => m with { Extracted = 0 })] };
        Assert.Equal(default, ResourceFinance.Mining(state with { Progress = shut }));
        var other = world.Countries.Single(c => c.Id == "CZE");
        Assert.Equal(output, ResourceFinance.Mining(other with { PublicAccounts = state.PublicAccounts, Progress = profile }).Assessed);
        Assert.Equal(default, ResourceFinance.Mining(state with { PublicAccounts = other.PublicAccounts }));
    }

    [Fact]
    public void MineralWithholdingRequiresBothNewOutputAndSettledSales()
    {
        var world = February.Value;
        var state = world.Countries.Single(c => c.Id == "BWA");
        var diamonds = state.Progress!.Minerals.Single(m => m.Mineral == "Diamonds");
        Assert.True(diamonds.DocumentedOutput);
        Assert.Equal(24_635_000, diamonds.Deposit!.AnnualTonnes * 5e6, 5);
        Assert.Equal(2236, diamonds.Deposit.AnnualTonnes * diamonds.MinePrice / 1e6, 5);
        Assert.Equal(23, EconomicHistory.RoughDiamonds.Count);
        Assert.Equal(111_535_859, EconomicHistory.RoughDiamonds.Values.Sum(x => x.Carats));
        Assert.False(world.Countries.Single(c => c.Id == "BRA").Progress!.Minerals.Single(m => m.Mineral == "Diamonds").DocumentedOutput);
        foreach (var country in world.Countries.Where(c => c.Id is "BWA" or "CHL" or "NAM" or "ZAF" or "COD"))
        {
            var book = country.PublicAccounts!;
            var rate = book.Law.Taxes.MineralTake;
            Assert.InRange(rate, 1e-8, .70);
            var report = country.EconomyReport!;
            MiningClaim Settle(double mined, double sold, double paid) => ResourceFinance.Mining(country with
            {
                Progress = country.Progress! with
                {
                    Minerals = [diamonds with { WorldPrice = 1e6 / diamonds.Deposit.Quality, Extracted = mined, Exported = sold }]
                },
                EconomyReport = report with { External = report.External with { Other = new(0, 0, 0, 0, paid) } }
            });
            Assert.Equal(0, Settle(0, 7, 7).Assessed);
            Assert.Equal(0, Settle(5, 0, 7).Withheld);
            Assert.Equal(0, Settle(5, 7, 0).Withheld);
            Assert.Equal(3 * rate, Settle(5, 3, 7).Withheld, 9);
            Assert.Equal(5 * rate, Settle(5, 8, 7).Withheld, 9);
            Assert.Equal(2 * rate, Settle(5, 5, 2).Withheld, 9);
            Assert.Equal(5 * rate, Settle(5, 5, 2).Assessed, 9);
        }
    }

    [Fact]
    public void MarginalTaxIsContinuousAndReliefCannotMakeTheBillNegative()
    {
        var countries = February.Value.Countries;
        var cz = countries.Single(c => c.Id == "CZE").PublicAccounts!.Law.Taxes.PersonalScale!;
        var pl = countries.Single(c => c.Id == "POL").PublicAccounts!.Law.Taxes.PersonalScale!;
        Assert.Equal(0, PublicRevenue.Liability(cz, 34920, 1, out var saved));
        Assert.Equal(.15 * 34920, saved, 6);
        Assert.Equal(15300, PublicRevenue.Liability(cz, 34920 + 102000, 1, out _), 6);
        Assert.Equal(15302, PublicRevenue.Liability(cz, 34920 + 102010, 1, out _), 6);
        Assert.Equal(62703.2, PublicRevenue.Liability(cz, 34920 + 312010, 1, out _), 6);
        Assert.Equal(0, PublicRevenue.Liability(pl, pl.Exemption + 10, 1, out _));
        Assert.Equal(5786.64, PublicRevenue.Liability(pl, pl.Exemption + 32746, 1, out _), 6);
        var flat = pl with { Bands = [new(0, .1)], Exemption = 0, Credit = 0 };
        Assert.Equal(5000, PublicRevenue.Liability(flat, 50000, 1, out _));
        Assert.Equal(0, PublicRevenue.Liability(flat, 50000, 0, out _));
        foreach (var c in countries.Where(c => c.PublicAccounts?.Law.Taxes.PersonalScale != null))
        {
            var profile = c.PublicAccounts!.Law.Taxes.PersonalScale!;
            foreach (var band in profile.Bands)
            {
                var boundary = profile.Exemption + band.Floor;
                var before = PublicRevenue.Liability(profile, boundary, 1, out _);
                var after = PublicRevenue.Liability(profile, boundary + 1, 1, out _);
                Assert.InRange(after - before, -1e-5, band.Rate + 1e-5);
            }
        }
    }

    [Fact]
    public void PrincipalAffectsLiquidityWhileOnlyInterestReducesTaxableIncome()
    {
        var credit = new InvestmentCredit(0, 0, 0, .05, .05, 32, 0, 30);
        var interestOnly = credit with { DebtService = 2, PrincipalPaid = 0 };
        Assert.Equal(98, credit.TaxBase(100));
        Assert.Equal(credit.TaxBase(100), interestOnly.TaxBase(100));
        Assert.Equal(0, credit.TaxBase(1));
        foreach (var country in February.Value.Countries.Where(c => c.Id is "CZE" or "DNK"))
        {
            TaxReceipts Bill(InvestmentCredit debt) => MarketDynamics.Collect(100 - debt.DebtService,
                0, 0, 0, country, out _, operatingProfit: debt.TaxBase(100));
            Assert.True(Bill(credit).Corporation > 0);
            Assert.Equal(Bill(interestOnly).Corporation, Bill(credit).Corporation, 8);
            var depleted = credit with { DebtService = 100, PrincipalPaid = 98 };
            Assert.Equal(0, Bill(depleted).Corporation);
            Assert.True(Bill(depleted).Uncollected > Bill(credit).Uncollected);
        }
    }

    [Theory]
    [InlineData("PRK")]
    [InlineData("CZE")]
    public void ProducerLevyIsNeitherTaxableProfitNorDistributableCash(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        TaxReceipts Bill(double rate, double sales, double earnings, double taxable, double? wholesale = null, double retail = .20)
        {
            var taxes = book.Law.Taxes with
            {
                Company = .15,
                TaxableProfit = 1,
                Deductions = 0,
                ProductionRate = rate,
                DividendRate = .2,
                Fees = 0,
                Standard = retail,
                Reduced = retail / 2
            };
            var country = c with { PublicAccounts = book with { Law = book.Law with { Taxes = taxes } } };
            return MarketDynamics.Collect(earnings, 0, 0, 0, country, out _,
                activity: sales, cash: 100, operatingProfit: taxable, wholesaleOutput: wholesale);
        }
        var normal = Bill(0, 100, 50, 60);
        var levy = Bill(.1, 100, 50, 60);
        Assert.True(normal.Corporation > 0);
        Assert.True(levy.Production > 0);
        Assert.Equal(normal.Corporation * 50 / 60, levy.Corporation, 8);
        Assert.Equal(normal.StateDividends * 40 / 50, levy.StateDividends, 8);
        Assert.Equal(normal, Bill(.1, 0, 50, 60));
        Assert.Equal(levy, Bill(.1, 100, 50, 60, 25));
        Assert.Equal(normal, Bill(.1, 100, 50, 60, 0, 0));
        Assert.Equal(levy.Production / 4, Bill(.1, 100, 50, 60, 25, 0).Production, 9);
        var loss = Bill(.1, 100, 5, 8);
        Assert.Equal(0, loss.Corporation);
        Assert.Equal(0, loss.StateDividends);
        Assert.True(loss.Production > 0);
    }

    [Fact]
    public void ProductionLevyExcludesPublicServicesDefenseAndFinalTax()
    {
        var sales = new ProductionAccounts(new(1, 1, 1, 50, 20, 15), new(1, 1, 1, 20, 0, 10),
            8, 2, 45, 4, 12, 3);
        Assert.Equal(80, MarketDynamics.WholesaleOutput(null, 100));
        Assert.Equal(60, MarketDynamics.WholesaleOutput(sales, 100));
        Assert.Equal(60, MarketDynamics.WholesaleOutput(sales with
        {
            PublicServices = 400,
            Defense = 100,
            ProductTaxes = 200
        }, 100));
        Assert.Equal(0, MarketDynamics.WholesaleOutput(sales with { Agriculture = -100 }, 100));
    }

    [Theory]
    [InlineData("PRK")]
    [InlineData("CZE")]
    public void OpeningProfitBaseExcludesProducerTaxBeforeEstimatingTheTaxableShare(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var d = Scenario.Countries.Single(x => x.Id == id);
        var fiscal = d.Fiscal!;
        var plan = fiscal.Treasury! with { Standard = 0, Reduced = 0, Company = .25 };
        var definition = d with { Fiscal = fiscal with { Treasury = plan } };
        TaxSchedule Schedule(double levy, double profitTax) => PublicRevenue.Open(definition, c,
            new PublicReceipts { Standard = levy, Company = profitTax }, 600, 1000);

        var without = Schedule(0, 5);
        var withLevy = Schedule(50, 5);
        Assert.True(withLevy.TaxableProfit > without.TaxableProfit);
        Assert.InRange(withLevy.TaxableProfit, 0, 1);
        Assert.Equal(0, Schedule(50, 0).TaxableProfit);
        Assert.Equal(1, Schedule(250, 5).TaxableProfit);
        Assert.Equal(0, Schedule(250, 0).TaxableProfit);
    }

    [Fact]
    public void PublicProducersShareOperatingMarginsBeforeReducingPay()
    {
        var account = February.Value.Regions.First(r => r.Accounts != null).Accounts!;
        MonthlyAccounts Output(double sales) => account with
        {
            Production = new(new(1, 1, 1, sales, 0, 100), new(0, 0, 0, 0, 0, 0), 0, 0, 0, 0)
        };
        Assert.Equal(0, RevenuePlan.PayrollDeduction(0, 100, 100, Output(80)));
        Assert.Equal(0, RevenuePlan.PayrollDeduction(.55, 0, 100, Output(80)));
        Assert.Equal(.55, RevenuePlan.PayrollDeduction(.55, 100, 100, Output(80)));
        Assert.Equal(.35, RevenuePlan.PayrollDeduction(.55, 100, 100, Output(120)), 9);
        Assert.Equal(0, RevenuePlan.PayrollDeduction(.55, 100, 100, Output(180)));
        Assert.Equal(.55 - PublicRevenue.MarginShare, RevenuePlan.PayrollDeduction(.55, 100, 100, null), 9);
        Assert.Equal(.175, RevenuePlan.PayrollDeduction(.275, 100, 100, Output(120)), 9);
    }

    [Theory]
    [InlineData("PRK")]
    [InlineData("CZE")]
    public void ProducerTurnoverDoesNotCreateRetailTaxAndEndsWithTheSchedule(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var definition = Scenario.Countries.Single(c => c.Id == id);
        var fiscal = definition.Fiscal!;
        var plan = fiscal.Treasury! with
        {
            Revenue = .5,
            Income = new(0, 0, .60, .40, 0, 0, 0, 0),
            Excise = .10,
            MineralShare = 0,
            ResourceShare = null
        };
        FiscalMandate Open(double retail) => BudgetProcess.Open(definition with
        {
            Fiscal = fiscal with { Treasury = plan with { Standard = retail, Reduced = retail / 2 } }
        }, country, Scenario.Start, 1000, 0, 0, 0).Law;

        var wholesale = Open(0);
        var budget = wholesale.Original.Revenue;
        Assert.Equal(0, budget.Standard);
        Assert.Equal(0, budget.Reduced);
        Assert.Equal(270, budget.Production, 9);
        Assert.Equal(30, budget.Excise, 9);
        Assert.Equal(500, budget.Total, 9);
        Assert.Equal(270d / 800, wholesale.Taxes.ProductionRate, 9);
        var mixed = Open(.20);
        Assert.True(mixed.Original.Revenue.Standard > 0);
        Assert.True(mixed.Original.Revenue.Reduced > 0);
        Assert.InRange(mixed.Taxes.ProductionRate, 0, .07);
        Assert.Equal(budget.Total, mixed.Original.Revenue.Total, 9);
    }

    [Fact]
    public void ResidualDutyExcludesPrimaryChargesAndDoesNotExceedTheTariffLimit()
    {
        Assert.Equal(0, PublicRevenue.ImportLevy(2, 0, 1000));
        Assert.Equal(0, PublicRevenue.ImportLevy(2, 500, 1000));
        Assert.Equal(.1, PublicRevenue.ImportLevy(29.25, 500, 1000), 8);
        Assert.Equal(.42, PublicRevenue.ImportLevy(50, 1, 1000), 8);
        foreach (var id in new[] { "VUT", "BEN", "CZE" })
        {
            var country = February.Value.Countries.Single(c => c.Id == id);
            var law = country.PublicAccounts!.Law;
            var imports = Scenario.Countries.Single(c => c.Id == id).Fiscal!.Treasury!.Imports;
            var levy = PublicRevenue.ImportLevy(law.Original.Revenue.Customs, imports * law.ReferenceOutput, law.ReferenceOutput);
            Assert.Equal(levy, law.Taxes.ImportLevy, 8);
        }
    }

    [Theory]
    [InlineData("BTN", 4424.273)]
    [InlineData("KIR", 25.5)]
    [InlineData("STP", 159298)]
    [InlineData("TCD", 103300)]
    public void MatchedInvestmentLinesSurviveTheFirstMonthlyClose(string id, double voted)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var law = c.PublicAccounts!.Law;
        var source = Scenario.Countries.Single(x => x.Id == id).Fiscal!.Treasury!;
        Assert.True(source.HasCapitalLine);
        Assert.Equal(voted, law.Original.Amount(Construction), 4);
        Assert.Equal(source.Spending * law.ReferenceOutput, law.Original.Spending, 4);
        Assert.True(law.Original.Amount(Maintenance) > 0);
        Assert.True(BudgetProcess.Civil(law.Original) > 0);
        Assert.All(law.Original.Chapters, chapter => Assert.True(chapter.Total >= 0));
    }

    [Theory]
    [InlineData("ARM")]
    [InlineData("CZE")]
    public void ReportedInvestmentStillLeavesRoomForPayAndCurrentServices(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var definition = Scenario.Countries.Single(c => c.Id == id);
        var fiscal = definition.Fiscal!;
        var plan = fiscal.Treasury! with
        {
            Spending = .4,
            Interest = 0,
            PublicPay = .3,
            Protection = .3,
            PensionShare = null,
            HasPayrollLine = true,
            Capital = .35
        };
        Appropriation Enact(bool explicitLine) => BudgetProcess.Open(definition with
        {
            Fiscal = fiscal with { Treasury = plan with { HasCapitalLine = explicitLine } }
        }, country, Scenario.Start, 1000, 0, 0, 0).Law.Original;

        var budget = Enact(true);
        Assert.Equal(400, budget.Spending, 8);
        Assert.Equal(120, budget.Chapters.Sum(c => c.Wages), 8);
        Assert.True(BudgetProcess.Civil(budget) >= 120 / .85 - 1e-8);
        Assert.Equal(120, Enact(false).Amount(Construction), 8);
        // The protected civil account covers payroll at most 85% of
        // operating costs, before 3.5% transfers and 4.5% maintenance.
        Assert.Equal(400 - 120 / .85 / .92, budget.Amount(Construction), 8);
        Assert.True(budget.Amount(Benefits) > 0);
        Assert.True(budget.Amount(Maintenance) > 0);
    }

    [Theory]
    [InlineData("UGA")]
    [InlineData("CZE")]
    public void RolloverCoverUsesOnlyRecordedDollarPrincipalDueWithinAYear(string id)
    {
        var treasury = February.Value.Countries.Single(c => c.Id == id).EconomyReport!.Treasury with
        {
            ShortBonds = 200,
            MediumBonds = 300,
            LongBonds = 500,
            ExternalPrincipal = new("USD", 400, 0, 2, 0)
        };
        var schedule = new BondMaturities(
            [.. Enumerable.Range(1, 12).Select(i => i == 3 ? 200d : 0)],
            [.. Enumerable.Range(1, 60).Select(i => i == 12 ? 300d : 0)],
            [.. Enumerable.Range(1, 180).Select(i => i == 13 ? 500d : 0)]);
        // Half of the outstanding 400 dollars falls due this year.
        double Cover(bool completeYear, double access, double imports = 100) =>
            EconomicFinance.RedemptionCover(treasury, schedule, imports, completeYear, access);

        Assert.Equal(0, Cover(false, 0));
        Assert.Equal(.6, Cover(true, 0), 8);
        Assert.Equal(1.3, Cover(true, .5), 8);
        Assert.Equal(2, Cover(true, 1), 8);
        Assert.Equal(2, Cover(false, 1), 8);
        Assert.Equal(3, Cover(true, 1, 20));
        Assert.Equal(0, Cover(true, 1, 0));
        Assert.Equal(0, EconomicFinance.RedemptionCover(treasury with { ExternalPrincipal = null }, schedule, 100, true, 1));
    }

    [Fact]
    public void FundingShortfallsCannotConsumeEarmarkedReserveCover()
    {
        Assert.Equal(3, EconomicFinance.FundedCover(7, 3, 0));
        Assert.Equal(5, EconomicFinance.FundedCover(7, 3, .50));
        Assert.Equal(7, EconomicFinance.FundedCover(7, 3, 1));
        Assert.Equal(7, EconomicFinance.FundedCover(7, 3, 3));
        Assert.Equal(2, EconomicFinance.FundedCover(2, 3, 0));
    }

    [Fact]
    public void ImportGapsOnlyReduceDiscretionaryReservesAfterAYear()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var progress = country.Progress!;
        var review = progress.Review!;
        var report = country.EconomyReport!;
        double Target(int months, double exports) =>
            EconomicFinance.External(country with
            {
                EconomyReport = report with { External = report.External with { ImportsUsd = 100 } },
                Progress = progress with
                {
                    Review = review with
                    {
                        Annual = review.Period with { Months = months, Imports = 1200, Exports = exports }
                    }
                }
            }, 1000, 100, 100, 0, 0, 0, 0, .02, .02, false, 1, integration: 1).BufferMonths;

        var normal = Target(12, 1200);
        var constrained = Target(12, 600);
        Assert.True(normal > constrained);
        Assert.Equal(normal, Target(11, 0), 8);
        Assert.Equal(constrained, Target(12, 0), 8);
        Assert.Equal((normal + constrained) / 2, Target(12, 900), 8);
    }

    [Fact]
    public void CurrencyWindowProtectsContractsAndUsesOnlyFinancedOrdersForCover()
    {
        Assert.Equal(0, WorldEngine.ImportWindow(20, 200, -2, 0));
        Assert.Equal(0, WorldEngine.ImportWindow(20, 0, 100, 400));
        Assert.Equal(10, WorldEngine.ImportWindow(20, 10, 100, 400));
        Assert.Equal(80, WorldEngine.ImportWindow(20, 200, 100, 300));
        foreach (var liquid in new[] { 0, 120, 310, 540 })
        {
            var paid = WorldEngine.ImportWindow(20, 200, 100, liquid);
            var buffer = liquid - 3 * (20 + paid);
            Assert.Equal(100 + buffer / (buffer > 0 ? 4 : 12), 20 + paid, 9);
            Assert.Equal(paid, WorldEngine.ImportWindow(20, 1000, 100, liquid), 9);
            Assert.Equal(paid, WorldEngine.ImportWindow(20, paid, 100, liquid), 9);
        }
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("JPN")]
    public void ImportAllowanceUsesRecentInvoicesOnlyForTheRegularBasket(string id)
    {
        var previous = February.Value.Countries.Single(c => c.Id == id).EconomyReport!.Merchandise!;
        var shipment = previous.Products[0] with { Imports = 100, Freight = 6, Duty = 4 };
        var book = previous with { Products = [shipment] };
        var estimated = WorldEngine.ImportAllowance(100, 100, .07, .03);
        var adjusted = WorldEngine.ImportAllowance(100, 100, .07, .03, book);
        Assert.InRange(adjusted, estimated + .01, 9.99);
        Assert.Equal(adjusted, WorldEngine.ImportAllowance(100, 150, .07, .03, book), 10);
        Assert.Equal(adjusted / 2, WorldEngine.ImportAllowance(100, 50, .07, .03, book), 10);
        Assert.Equal(0, WorldEngine.ImportAllowance(0, 100, .07, .03, book));
        Assert.Equal(estimated, WorldEngine.ImportAllowance(100, 100, .07, .03, book with { Products = [] }));
        var spike = book with { Products = [shipment with { Freight = 99 }] };
        Assert.Equal(WorldEngine.ImportAllowance(100, 100, .07, .03, spike),
            WorldEngine.ImportAllowance(100, 100, .07, .03, book with { Products = [shipment with { Freight = 31 }] }));
    }

    [Fact]
    public void AdditionalBuyersReserveCashForCustomsWithoutRepricingTheOpeningBasket()
    {
        Assert.Equal(75, WorldEngine.LandedOrders(75, 100, .25));
        Assert.Equal(100, WorldEngine.LandedOrders(100, 100, .25));
        Assert.Equal(125, WorldEngine.LandedOrders(125, 100, 0));
        Assert.Equal(120, WorldEngine.LandedOrders(125, 100, .25));
        Assert.Equal(100, WorldEngine.LandedOrders(125, 0, .25));
    }

    [Fact]
    public void MerchantMarginRequiresSettledOrdersAndCannotDuplicateReportedEarnings()
    {
        var country = February.Value.Countries.Single(c => c.Id == "DNK");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var account = February.Value.Regions.First(r => r.Id == definition.Regions[0].Id).Accounts!;
        var report = country.EconomyReport!;
        RevenuePlan Plan(double sales) => PublicRevenue.Assess(definition, country with
        {
            EconomyReport = report with { External = report.External with { Other = new(0, 0, 0, 0, sales) } }
        }, country.PublicAccounts!, 100, 2);
        Assert.Equal(0, Plan(0).MerchantIncome(account, 100));
        Assert.Equal(0, Plan(20).MerchantIncome(null, 100));
        Assert.Equal(40 * PublicRevenue.MarginShare, Plan(20).ExportMargin * 100, 8);
        var extra = Plan(1000).MerchantIncome(account, 100);
        Assert.InRange(extra, 0, 2000 * PublicRevenue.MarginShare);
        Assert.True(extra <= Math.Max(0, PublicRevenue.MarginShare * account.Production.Gdp -
            account.BusinessOperatingSurplus - account.ProductionEntitlement));
    }

    [Fact]
    public void JointProductionAllocatesOnlyCurrentSalesAndPreservesBothSidesOfIncome()
    {
        var world = February.Value;
        var positions = world.Countries.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var holder = world.Countries[positions["BHR"]];
        var producer = world.Countries[positions["SAU"]];
        var monthly = holder.PublicAccounts!.Months.Single();
        var rate = Scenario.Currencies.Single(x => x.Id == Scenario.Countries[positions["BHR"]].CurrencyId).UnitsPerDollar;
        Assert.True(monthly.SharedRoyalties > 0);
        Assert.True(monthly.SharedRoyalties <= monthly.Charges.Revenue.Extraction);
        Assert.Equal(monthly.SharedRoyalties, holder.Budget!.SharedRoyalties);
        Assert.Equal(producer.Budget!.OutwardRoyaltiesUsd, monthly.SharedRoyalties / rate, 8);
        var power = world.Power!;
        var actual = power.Countries[producer.Id];
        var right = holder.PublicAccounts.Law.Taxes.SharedOil!.Value.Single();
        var partial = right.Portion(.4);
        var balance = right.Portion(.6);
        Assert.Equal(right.Fraction, partial.Fraction + balance.Fraction, 12);
        var second = world.Countries[positions["OMN"]];
        CountryState Claim(CountryState c, OilRight? share)
        {
            var book = c.PublicAccounts!;
            var taxes = book.Law.Taxes with { SharedOil = share == null ? null : [share], ResourceRate = .5 };
            return c with { PublicAccounts = book with { Law = book.Law with { Taxes = taxes } } };
        }
        var joint = world with
        {
            Countries = world.Countries.SetItem(positions[holder.Id], Claim(holder, partial))
                .SetItem(positions[second.Id], Claim(second, balance))
        };
        PowerSystem Market(double production, double sales)
        {
            var oil = actual.Fuels[0] with { Production = production, Exports = 10 };
            var book = actual with { Fuels = [oil], Trade = new(0, sales, 0) };
            return power with { Countries = new() { [producer.Id] = book }, Prices = [1] };
        }
        var scarce = Market(10, .01);
        var paid = ResourceFinance.SharedOil(joint, positions, scarce)!;
        Assert.Equal(.01, paid[positions[producer.Id]].OutwardUsd, 9);
        Assert.Equal(.004, paid[positions[holder.Id]].InwardUsd, 9);
        Assert.Equal(.006, paid[positions[second.Id]].InwardUsd, 9);
        Assert.Null(ResourceFinance.SharedOil(joint, positions, Market(0, 100)));
        Assert.Null(ResourceFinance.SharedOil(joint, positions, Market(10, 0)));
        var terminated = world with { Countries = world.Countries.SetItem(positions[holder.Id], Claim(holder, null)) };
        Assert.Null(ResourceFinance.SharedOil(terminated, positions, scarce));
        var stopped = producer with { Exposure = new(PaymentBlock: 1) };
        Assert.Null(ResourceFinance.SharedOil(joint with
        {
            Countries = joint.Countries.SetItem(positions[producer.Id], stopped)
        }, positions, scarce));
    }

    [Fact]
    public void OffshoreRentIsPaidOnceByParticipatingFleetsAndCannotOutliveAccess()
    {
        var world = February.Value;
        var index = world.Countries.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var fees = LicenceIncome.Settle(world, index)!;
        Assert.Equal(fees.Sum(x => x.InwardUsd), fees.Sum(x => x.OutwardUsd), 8);
        var paid = world.Countries.Sum(c => c.Budget!.FleetPaymentsUsd);
        var received = 0d;
        var issuers = Scenario.Countries.Where(c => c.Fiscal?.Treasury?.Concession is { Fleets.Length: > 0 })
            .Select(c => c.Id).ToArray();
        foreach (var required in new[] { "KIR", "MRT", "STP", "TUV" }) Assert.Contains(required, issuers);
        foreach (var id in issuers)
        {
            var c = world.Countries[index[id]];
            var monthly = c.PublicAccounts!.Months.Single();
            var contract = c.PublicAccounts.Law.Taxes.Concession!;
            var rate = Scenario.Currencies.Single(x => x.Id == Scenario.Countries[index[id]].CurrencyId).UnitsPerDollar;
            Assert.True(monthly.FishingFees > 0);
            Assert.True(monthly.FishingFees <= monthly.Charges.Revenue.Fees + .000001);
            Assert.Equal(monthly.FishingFees, c.Budget!.FishingFees, 8);
            received += monthly.FishingFees / rate;
            var smaller = contract.Portion(.3);
            Assert.Equal(contract.MonthlyUsd, smaller.MonthlyUsd + contract.Portion(.7).MonthlyUsd, 9);
            var closed = c with
            {
                PublicAccounts = c.PublicAccounts with
                {
                    Law = c.PublicAccounts.Law with { Taxes = c.PublicAccounts.Law.Taxes with { Concession = null } }
                }
            };
            var reduced = LicenceIncome.Settle(world with { Countries = world.Countries.SetItem(index[id], closed) }, index)!;
            Assert.Equal(0, reduced[index[id]].InwardUsd);
            Assert.True(reduced.Sum(x => x.OutwardUsd) < fees.Sum(x => x.OutwardUsd));
        }
        Assert.Equal(received, paid, 8);
        var landlord = world.Countries[index["MDV"]];
        Assert.Equal(0, LicenceIncome.ResortRent(landlord, 0));
        Assert.Equal(.2, LicenceIncome.ResortRent(landlord, 1), 8);
        Assert.Equal(landlord.PublicAccounts!.Law.Taxes.Concession!.MonthlyUsd, LicenceIncome.ResortRent(landlord, 1e5), 8);
        Assert.Equal(0, LicenceIncome.ResortRent(world.Countries[index["KIR"]], 1e5));
    }

    [Theory]
    [InlineData("CZE", 1, 1)]
    [InlineData("VUT", 1.7, .4)]
    [InlineData("HRV", .8, .75)]
    public void NominalAppropriationsSurvivePriceChangesAndTerritorialDivision(string id, double price, double fraction)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        var book = c.PublicAccounts!;
        var month = book.Law.Start;
        var law = book.Law with
        {
            ReferenceOutput = 2400 * fraction,
            Supplement = new(month, "test", 51, 51, 100, [], true),
            Revised = book.Law.Original.Scale(fraction),
            RevisedOn = month,
            Reason = "Health",
            MonthlyRelease = 5 * fraction,
            MonthlyDiversion = 2 * fraction,
            EmergencyUntil = month.AddMonths(1)
        };
        var policy = new FiscalPolicy(0, .3, 0, ExtraTransfers: .08, Renewal: .04) { VotedBenefits = .06 };
        var raw = 100 * fraction;
        var indexed = raw * WorldSim.Simulation.Economy.ProcurementIndex(price);
        var accounts = book with { Law = law, MonthsLate = 0, Invoices = null };
        FiscalPolicy Orders(FiscalMandate mandate, DateOnly at) =>
            BudgetProcess.Execute(policy, c with { Budget = null }, accounts with { Law = mandate }, at, raw, indexed);
        var normal = Orders(law, month.AddMonths(1));
        Assert.Equal(8 * fraction, indexed * normal.Renewal, 8);
        Assert.Equal(14 * fraction, raw * normal.ExtraTransfers, 8);
        var health = Orders(law, month);
        Assert.Equal(6 * fraction, indexed * health.Renewal, 8);
        Assert.Equal(5 * fraction, .20 * indexed * (health.CivilFunding - normal.CivilFunding), 8);
        Assert.Equal(normal.ExtraTransfers, health.ExtraTransfers);
        var relief = Orders(law with { Reason = "Recession" }, month);
        Assert.Equal(5 * fraction, raw * (relief.ExtraTransfers - normal.ExtraTransfers), 8);
        Assert.Equal(normal.CivilFunding, relief.CivilFunding);
    }

    [Theory]
    [InlineData("CZE", 1.4, .6)]
    [InlineData("PLW", .9, .4)]
    public void PublicPayIsCappedWithoutIndexingEveryPurchaseAsAWage(string id, double price, double pay)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        var book = c.PublicAccounts!;
        var month = book.Law.Start;
        var law = book.Law with
        {
            ReferenceOutput = 1440,
            WageShare = pay,
            ProvisionalMonths = 0,
            Revised = null
        };
        var policy = new FiscalPolicy(0, .8, 0);
        var indexed = 100 * WorldSim.Simulation.Economy.ProcurementIndex(price);
        var plan = BudgetProcess.Execute(policy, c with { Budget = null }, book with { Law = law }, month, 100, indexed);
        var bill = plan.CivilFunding * indexed * .2;
        Assert.Equal(Math.Min(120, indexed) * .2 * .8 * pay, bill * plan.PayShare!.Value, 8);
        Assert.Equal(indexed * .2 * .8 * (1 - pay), bill * (1 - plan.PayShare.Value), 8);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("BHR")]
    public void RatifyingPermanentBenefitsReplacesTheOverlappingTemporarySupport(string id)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        var prior = c.PublicAccounts!.Law with { BenefitShare = .05 };
        var law = prior with { Status = "Enacted", BenefitShare = .064, ProvisionalMonths = 0 };
        Assert.Equal(.006, BudgetProcess.CarrySupport(.02, prior, law), 10);
        Assert.Equal(.02, BudgetProcess.CarrySupport(.02, prior, law with { ProvisionalMonths = 1 }));
        Assert.Equal(.02, BudgetProcess.CarrySupport(.02, prior, law with { BenefitShare = .03 }));
        Assert.Equal(0, BudgetProcess.CarrySupport(.01, prior, law));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("OMN")]
    public void OperatingCashIsLiquidAndCannotBeBorrowedOrProtectedAheadOfArrears(string id)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        var book = c.PublicAccounts!;
        var last = book.Months[^1].Charges;
        var open = new SovereignCredit(.04, .05, 100, 0) { MarketAccess = 1 };
        var buffer = FiscalPolicy.CashBuffer(book, open);
        Assert.True(buffer > 0);
        Assert.Equal(last.Chapters.Sum(x => x.Wages) + last.Amount(Pensions) +
            last.Amount(Benefits) + last.Amount(Interest), buffer, 8);
        var baseYear = book.Law.ReferenceOutput;
        PublicAccounts Indebted(double ratio) => book with
        {
            Months = [book.Months[^1] with { Debt = ratio * baseYear }]
        };
        Assert.Equal(.5 * buffer, FiscalPolicy.CashBuffer(Indebted(.675), open), 8);
        Assert.Equal(0, FiscalPolicy.CashBuffer(Indebted(.95), open));
        Assert.Equal(.2 * buffer, FiscalPolicy.CashBuffer(book, open with { MarketAccess = .2 }), 8);
        Assert.Equal(0, FiscalPolicy.CashBuffer(book, open with { MarketAccess = 0 }));
        Assert.Equal(0, FiscalPolicy.CashBuffer(book, open with { OpeningArrears = 1 }));
        Assert.Equal(0, FiscalPolicy.CashBuffer(book with { MonthsLate = 1 }, open));
        Assert.Equal(0, FiscalPolicy.CashBuffer(book with { Months = [] }, open));
        Assert.Equal(0, FiscalPolicy.CashBuffer(null, open));
        var paid = WorldSim.Simulation.Economy.SettleBudget(8, 6, 0, 0, 45, 0, 0, open, 0, 3, 5);
        Assert.Equal(0, paid.NewBorrowing);
        Assert.Equal(2, paid.Cash);
        var drawn = WorldSim.Simulation.Economy.SettleBudget(5, 6, 0, 0, 45, paid.Cash, 0, open, 0, 3, 5);
        Assert.Equal(0, drawn.NewBorrowing);
        Assert.Equal(1, drawn.Cash);
    }

    [Fact]
    public void BudgetAdjustmentRequiresACompletedExerciseAndStopsDuringEmergency()
    {
        var report = February.Value.Countries.Single(c => c.Id == "CZE").PublicAccounts!.Months.Single();
        var stress = report with { Months = 12, Charges = report.Charges with { Revenue = report.Charges.Revenue.Scale(.10) } };
        Assert.InRange(BudgetProcess.Adjustment(stress, false), -.085, -.001);
        Assert.Equal(0, BudgetProcess.Adjustment(stress with { Months = 11 }, false));
        Assert.Equal(0, BudgetProcess.Adjustment(stress, true));
        var boom = report with { Months = 12, Charges = report.Charges with { Revenue = report.Charges.Revenue.Scale(2) }, Cash = 100000 };
        Assert.InRange(BudgetProcess.Adjustment(boom, false), .001, .04);
        Assert.Equal(0, BudgetProcess.Adjustment(boom with { Cash = 0 }, false));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("TUR")]
    public void NearBalancedStatementAllowsOnlyRoundingOfTheGrossFlows(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var month = country.PublicAccounts!.Months[^1];
        Assert.True(month.MatchesBalance(country.Budget!.Balance));

        // Reproduce cancellation between the two gross flows in the audit.
        var rows = new Ministry[Appropriation.Count];
        rows[(int)Construction] = new(0, 0, 7_477_330_664.317806, 0);
        var large = month with { Charges = new(new PublicReceipts { Income = 7_477_330_578.74154 }, [.. rows]) };
        Assert.True(large.MatchesBalance(-85.57626390457153));
        Assert.False(large.MatchesBalance(large.Balance + .001));
        Assert.False(large.MatchesBalance(double.NaN));
        Assert.False(large.MatchesBalance(double.PositiveInfinity));

        rows[(int)Construction] = new(0, 0, 110, 0);
        var small = month with { Charges = new(new PublicReceipts { Income = 110 }, [.. rows]) };
        Assert.True(small.MatchesBalance(0));
        Assert.False(small.MatchesBalance(.000001));
    }

    [Fact]
    public void WorkingCapitalIsNotTaxRevenueAndLateCashGrantsAreBookedExactlyOnce()
    {
        var c = February.Value.Countries.Single(c => c.Id == "CZE");
        var book = c.PublicAccounts!;
        var month = book.Months[^1];
        var budget = c.Budget! with { Cash = 100, StabilizationFund = 75, ExternalGrantsPaid = 0 };
        c = c with { Budget = budget };
        Assert.Throws<ArgumentOutOfRangeException>(() => c.PayGrant(26));
        var paid = c.PayGrant(25);
        var settled = FiscalEntries.Confirm(book with { ToDate = null }, paid);
        Assert.Equal(75, paid.Budget!.Cash);
        Assert.Equal(budget.Balance - 25, paid.BudgetBalance, 7);
        Assert.Equal(month.Charges.Amount(International) + 25, settled.ToDate!.Charges.Amount(International), 7);
        Assert.Equal(month.Charges.Revenue, settled.ToDate.Charges.Revenue);
        Assert.Equal(25, settled.ToDate.Paid - month.Paid, 7);
        Assert.Equal(0, paid.Budget.GrantCapacity);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(100, 25, 16, 20)]
    public void InheritedClaimsAndInvoicesNeverBecomeCollectionsOrNewBills(double priorCash, double priorAssets,
        double priorBills, double priorClaims)
    {
        var c = February.Value.Countries.Single(c => c.Id == "CZE");
        var book = c.PublicAccounts!;
        var plan = new RevenuePlan(.1, .05, .9, .2, .07, 0, 100, default, [], 0);
        var invoices = new Ministry[Appropriation.Count];
        var old = new double[Appropriation.Count];
        invoices[(int)Construction] = new(0, 0, 8, 0);
        old[(int)Construction] = priorBills;
        var before = c with
        {
            PublicAccounts = book with
            {
                Taxes = book.Taxes! with { Claims = [new(5, 5)], Outstanding = 10 },
                Invoices = [.. invoices],
                BeforeTransfer = new(priorCash, 0, 0, priorAssets, priorClaims, [.. old])
            },
            Budget = c.Budget! with { ForeignFundUsd = 15, Cash = 40, PaymentArrears = 8 }
        };
        var closed = before with
        {
            Budget = before.Budget! with
            {
                PublicInvestment = 5,
                ForeignFundUsd = 16,
                ForeignFundPurchase = 0,
                PaymentArrears = 0
            }
        };
        var settled = new FiscalEntries().Settle(before, closed, February.Value.Date, 100, 0, plan, 1, out _);
        var period = settled.Months[^1];
        Assert.Null(settled.BeforeTransfer);
        Assert.Equal(priorClaims - 10, period.ClaimsTransferred);
        Assert.Equal(priorBills - 8, period.ArrearsTransferred);
        Assert.Equal(8, period.InheritedDue((int)Construction));
        Assert.Equal(period.Charges.Spending + 8, period.Paid, 7);
        Assert.Equal(priorCash - 40, period.CashTransferred);
        Assert.Equal(priorAssets - 15, period.Fund!.TransferredUsd);
        Assert.Equal(1, period.Fund.ReturnUsd);
        Assert.Equal(13, BudgetCooperation.ProjectPayments(closed with { PublicAccounts = settled }));
    }

    [Fact]
    public void ConservationOfClaimsIncludesRecoveryBeforeExpirationAndSeparatesDebtors()
    {
        var c = February.Value.Countries.Single(c => c.Id == "CZE");
        var book = c.PublicAccounts!;
        var law = book.Law;
        var tax = book.Taxes! with { Claims = [new(50, 20), new(10, 10)], Outstanding = 90 };
        var policy = law.Taxes with { LimitationMonths = 2 };
        c = c with { PublicAccounts = book with { Law = law with { Taxes = policy }, Taxes = tax } };
        var plan = new RevenuePlan(.1, .05, .9, .2, .07, 0, 100, new(5, 28), [], 0);
        var settled = PublicRevenue.Close(February.Value.Date, c, plan, 72, 8, new(6, 9), new(5, 28));
        Assert.Equal(45, settled.WrittenOff);
        Assert.Equal(33, settled.Recovered);
        Assert.Equal(27, settled.Outstanding);
        Assert.Equal(new TaxClaim(10, 2), settled.Claims[0]);
        Assert.Equal(new TaxClaim(6, 9), settled.Claims[1]);
        Assert.Equal(tax.Outstanding + settled.Assessed - settled.Collected - settled.Recovered - settled.WrittenOff,
            settled.Outstanding);
    }

    [Fact]
    public void ArrearsDeferInvestmentBeforePayAndHonourOldInvoicesWithoutChargingThemTwice()
    {
        var rows = new Ministry[Appropriation.Count];
        rows[(int)Construction] = new(0, 0, 20, 0);
        rows[(int)Healthcare] = new(6, 2, 0, 0);
        rows[(int)Pensions] = new(0, 0, 0, 9);
        rows[(int)Interest] = new(0, 0, 0, 1);
        var start = February.Value.Date;
        var due = PaymentGaps.Allocate([.. rows], null, 24)!.Value;
        Assert.Equal(20, due[(int)Construction].Capital);
        Assert.Equal(2, due[(int)Healthcare].Operations);
        Assert.Equal(2, due[(int)Healthcare].Wages);
        Assert.Equal(0, due[(int)Pensions].Other);
        Assert.Null(PaymentGaps.Allocate([.. rows], due, 0));
        var period = new FiscalPeriod(start, start.AddMonths(1).AddDays(-1), 1, new(default, [.. rows]),
            16, 2, 45, 45, 0, 0, 0, 0, 0, 100, null, [.. due.Select(a => a.Total)]);
        Assert.Equal(14, period.Paid);
        var next = period with
        {
            First = start.AddMonths(1),
            Last = start.AddMonths(2).AddDays(-1),
            OpeningCash = 2,
            OpeningOverdue = period.Overdue,
            Overdue = null,
            Borrowing = 60,
            Debt = 105,
            Cash = 0
        };
        var total = period.Append(next);
        Assert.Equal(62, next.Paid);
        Assert.Equal(76, total.Paid);
        Assert.Equal(-76, total.Balance);
        Assert.Equal(16, total.OpeningCash);
        Assert.Equal(0, total.Cash);
        Assert.Equal(105, total.Debt);
        Assert.Equal(60, total.Borrowing);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("POL")]
    public void BudgetVotesAndTemporaryFundingFollowInstitutionsRatherThanCountry(string id)
    {
        var c = February.Value.Countries.Single(c => c.Id == id);
        var book = c.PublicAccounts!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = book.Law.Start.AddYears(1);
        var weak = c with { Assembly = c.Assembly! with { Caretaker = true }, Politics = null };
        var proposed = new TaxDecision(.17, "Test");
        var stop = BudgetProcess.Advance(weak, book, next, false, proposed, events);
        var provisional = stop.PublicAccounts!;
        Assert.Single(provisional.Archive);
        Assert.Equal(0, provisional.Archive[0].PromiseGap);
        Assert.Null(provisional.ToDate);
        Assert.Equal(1, provisional.Law.ProvisionalMonths);
        Assert.False(provisional.Law.Vote!.Passed);
        Assert.Equal(c.IncomeTaxRate, stop.IncomeTaxRate);
        var changed = stop with { Assembly = null };
        var enacted = BudgetProcess.Advance(changed, provisional, next.AddMonths(1), false, proposed, events);
        Assert.Equal(.17, enacted.IncomeTaxRate);
        var account = enacted.PublicAccounts!;
        Assert.True(account.Law.Vote!.Passed);
        Assert.Equal(0, account.Law.ProvisionalMonths);
        Assert.Single(account.Law.Rejections!.Value);
        Assert.Single(account.Archive);
        Assert.Equal("Executive", account.Law.Vote.Procedure);
        var approved = next.AddMonths(2);
        var mobilized = BudgetProcess.Advance(enacted, account, approved, true, null, events);
        var act = mobilized.PublicAccounts!.Law;
        var extra = act.Current.Amount(Defence) - act.Original.Amount(Defence);
        Assert.True(extra > 0);
        Assert.Equal(extra / 3, act.Authorized(approved, "Conflict"), 7);
        Assert.Equal(0, act.Authorized(approved, "Health"));
        Assert.Equal(0, act.Authorized(approved.AddMonths(3), "Conflict"));
        var renewal = BudgetProcess.Advance(mobilized, mobilized.PublicAccounts, approved.AddMonths(3), true, null, events);
        var renewed = renewal.PublicAccounts!.Law;
        Assert.Equal(renewed.Current.Amount(Defence) - act.Current.Amount(Defence), renewed.MonthlyRelease * 3, 7);
        Assert.Equal(0, renewed.Authorized(approved.AddMonths(2), "Conflict"));
        Assert.Equal(act.Original, renewed.Original);
    }

    [Fact]
    public void AnnualStatementCarriesAssetTransfersAndDoesNotStackStocks()
    {
        var a = February.Value.Countries.Single(c => c.Id == "CZE").PublicAccounts!.Months[0] with
        { Cash = 100, Debt = 300, Overdue = [10] };
        var b = a with { OpeningCash = 70, OpeningDebt = 210, OpeningOverdue = [7], Overdue = [8], Cash = 75, Debt = 212 };
        var year = a.Append(b);
        Assert.Equal(30, year.CashTransferred);
        Assert.Equal(90, year.DebtTransferred);
        Assert.Equal(3, year.ArrearsTransferred);
        Assert.Equal(a.Paid + b.Paid, year.Paid, 7);
        Assert.Equal(75, year.Cash);
        Assert.Equal(212, year.Debt);
    }
}
