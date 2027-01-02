using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FinancialCrises
{
    // Three closed calendar years, no forecast of future exports or policy.
    // The local budget is converted at the same quote as the opening stock.
    internal static double Workout(CountryState country, double debtRatio, double dollarPrices = 1)
    {
        if (country.Progress?.Review is not
            {
                Annual: { Months: 12, Population: > 0 } year,
                PriorExports: { } prior, EarlierExports: { } earlier
            } ||
            country.PublicAccounts is not { Months.Length: 12 } book ||
            country.Maturities?.Official is not { Total: > 0 } loans ||
            country.ForeignPrincipal is not { ExchangeRate: > 0 } fx ||
            year.WarMonths > 0 || country.Society?.Administration is not >= 20 || debtRatio < .4)
            return 0;
        double output = 0, revenue = 0, grants = 0, interest = 0;
        foreach (var m in book.Months)
        {
            output += m.NominalOutput;
            revenue += m.Charges.Revenue.Total - m.Charges.Revenue.Grants;
            grants += m.Charges.Revenue.Grants;
            interest += m.Charges.Amount(BudgetChapter.Interest);
        }
        var exports = (earlier + prior + year.Exports) / 3 * fx.ExchangeRate;
        var income = output / fx.ExchangeRate * 1_000_000 / year.Population / dollarPrices;
        // Disbursed grants ease immediate payment pressure but do not
        // demonstrate a permanent domestic revenue base.
        if (income > 1000 || output <= 0 || revenue < .05 * output) return 0;
        // Do not start a ten-year cooldown on a rounding remainder from
        // summing twelve invoices at the exact qualification threshold.
        var serviceRatio = Math.Round(interest / (revenue + grants), 12);
        if (serviceRatio <= .15) return 0;
        var burden = Math.Min(1, (serviceRatio - .15) / .15);
        return burden * WorkoutRate(loans.Total, exports, revenue, output, interest);
    }

    internal static double WorkoutRate(double official, double exports, double revenue, double output, double interest)
    {
        if (official <= 0 || output <= 0 || revenue <= 0) return 0;
        // The historical export and fiscal windows are guides. Use the
        // surviving official book as a conservative proxy for eligible debt.
        var excess = Math.Max(0, official - 1.5 * exports);
        if (exports >= .3 * output && revenue >= .15 * output)
            excess = Math.Max(excess, official - 2.5 * revenue);
        // An extreme interest burden may also trigger a negotiated standstill
        // even in a trade surplus. Debt cancellation never creates revenue.
        var pressure = Math.Clamp((interest / revenue - .4) / .6, 0, 1);
        return Math.Min(.5, Math.Max(.5 * pressure, .4 * excess / official));
    }

    internal static CountryState Relieve(CountryState opening, CountryState settled, bool annualReview = false, double dollarPrices = 1)
    {
        if (opening.EconomyReport is not { } prior || prior.Crisis?.ReliefCooldown > 0 ||
            opening.ForeignPrincipal is not { } old || settled.ForeignPrincipal is not { } fx ||
            settled.Budget is not { DebtRelief: 0 } budget || settled.Assembly?.Caretaker == true ||
            settled.Institutions is { HasState: false } or { UsesMoney: false }) return settled;
        var debtRatio = prior.Treasury.DebtRatio;
        // Unallocated external creditors vote as a pool. A workout must beat expected recovery in default.
        var months = prior.Treasury.DistressMonths;
        var consent = Math.Clamp(.06 * months + .35 * (prior.Funding?.Stress ?? 0) +
            .25 * (settled.Society?.Administration ?? 50) / 100, 0, 1);
        if (prior.Links is { } market)
            consent = Math.Clamp(consent + .1 * (1 - market.Bonds.Access) -
                .06 * market.Bonds.ForeignDemand, 0, 1);
        var program = annualReview ? Workout(opening, debtRatio, dollarPrices) : 0;
        if (program == 0 && (months < 6 || debtRatio < .8 || consent < .66)) return settled;

        // Same redemption order as Revalue. Neither the new issuance nor stabilization loans are eligible.
        var protectedDebt = old.FundPrincipal * old.ExchangeRate;
        var paid = Math.Max(0, budget.PrincipalRepaid - protectedDebt);
        var retained = 1 - Math.Clamp(paid / Math.Max(1e-8, opening.Debt - protectedDebt), 0, 1);
        var eligible = Math.Min((old.Principal - old.FundPrincipal) * retained, fx.Principal - fx.FundPrincipal);
        if (program > 0)
        {
            // Only the overlapping dollar principal of the surviving
            // official book is eligible. Keep the old ceiling for legacy
            // schedules with no information on currency composition.
            var official = opening.Maturities!.Official!;
            var dollars = official.Total * (official.DollarShare ?? 1) / old.ExchangeRate;
            eligible = Math.Min(eligible, dollars * retained);
        }
        var fraction = program > 0 ? program : Math.Clamp(.20 + .10 * (debtRatio - .8), .20, .50);
        var reduction = Math.Min(eligible * fraction, settled.Debt / fx.ExchangeRate);
        if (reduction <= 0) return settled;
        var relief = reduction * fx.ExchangeRate;
        return settled with
        {
            ForeignPrincipal = fx with { Principal = fx.Principal - reduction },
            Budget = budget with { DebtRelief = relief, OfficialRelief = program > 0 ? relief : 0 },
            Debt = settled.Debt - relief
        };
    }

    internal static FinancialCrisis? Close(CountryState country, TreasuryReport treasury,
        FinancialSystem finance, ExternalAccounts external, FundingConditions funding, double quote,
        double monthlyInflation, bool ownCurrency)
    {
        var old = country.EconomyReport?.Crisis;
        var balance = country.Banking?.Balance;
        var npl = balance?.NonperformingShare ?? 0;
        var defaulted = treasury.DistressMonths >= 3;
        var bank = .80 * (old?.BankingStress ?? 0);
        if (balance != null && (balance.Assets > 0 || balance.Equity < 0))
        {
            // Lending limits, new capital and emergency borrowing all use
            // equity over total assets. Selling loans for other assets cannot
            // by itself restore capital or make an insolvent bank disappear.
            var shortfall = Math.Clamp(1 - balance.CapitalRatio / .08, 0, 1);
            var banking = country.Banking!;
            var liquidity = banking.LiquidityConstrained ? 1 : 0;
            var strain = .32 * shortfall + .23 * liquidity + .55 * npl + .15 * funding.Stress +
                .22 * finance.ForeignRisk + .08 * funding.Vulnerability;
            if (strain > .36) bank = Math.Max(bank, Math.Min(1, (strain - .36) * 1.65));
            // At the reserve floor the bank cannot expand credit, even
            // when the liquidity facility has covered every withdrawal.
            // Keep the lending constraint in strain. Escalate impaired
            // loans to a payment crisis only for a remaining shortfall.
            if (balance.Equity < 0 || (npl > .20 && banking.Flows?.UnpaidWithdrawals > 0))
                bank = Math.Max(bank, .5 + npl);
        }
        bank = bank < .02 ? 0 : Math.Min(1, bank);

        var scarcity = external.ImportsUsd > 0 ? Math.Max(0, 1 - external.LiquidUsd / (2 * external.ImportsUsd)) : 0;
        var pressure = .78 * (old?.CurrencyStress ?? 0);
        var financing = Math.Max(0, monthlyInflation) * (1 - external.Independence);
        var run = .32 * scarcity + .22 * bank + .13 * (1 - external.Credibility) + .18 * funding.Stress +
            Math.Clamp(external.ExchangePressure + financing, 0, .45);
        // A reserve run can precede default. Require both a vulnerable balance sheet
        // and a drain on liquidity. A lower exit threshold prevents monthly re-entry.
        if (run > .48) pressure = Math.Max(pressure, 1.8 * (run - .48));
        if (scarcity > .5 && external.ExchangePressure > .035 &&
            run >= (old?.CurrencyStress >= .5 ? .43 : .54))
            pressure = Math.Max(pressure, .50 + .45 * (run - .43));
        if (scarcity > .75 && external.ExchangePressure > .10 && (defaulted || bank > .45))
            pressure = Math.Max(pressure, .45 + .35 * scarcity + .20 * bank);
        var collapse = defaulted && scarcity > .8 && external.Credibility < .35 && funding.Stress > .65;
        collapse |= financing > .12 && scarcity > .65 && funding.Stress > .5;
        if (collapse) pressure = 1;
        pressure = !ownCurrency || pressure < .02 ? 0 : Math.Min(1, pressure);
        var controls = Math.Max(0, (country.Access?.ExchangePremium ?? 1) - 1);
        var premium = Math.Max(controls, pressure * (.08 + scarcity + .55 * (1 - external.Credibility)));
        var multiplier = (old?.PriceMultiplier ?? 1) * (1 + (old?.PriceImpulse ?? 0));
        // A guarded nominal level keeps very long games finite without reversing prior price rises.
        var impulse = ownCurrency && collapse ? Math.Clamp(10_000 / multiplier - 1, 0, .66) : 0;
        if (ownCurrency && country.EconomyReport?.Petroleum is { } oil)
        {
            premium = Math.Max(premium, oil.ExchangeControls * (.19 + scarcity + oil.Stress + oil.Leakage));
            var passThrough = oil.MoneyPressure * (.045 + .81 * Math.Pow(oil.Stress, 4)) * (1 - .35 * oil.Dollarization);
            impulse = Math.Max(impulse, Math.Clamp(Math.Min(passThrough, 10_000 / multiplier - 1), 0, .66));
        }
        // One price level cannot identify a trend. Require two actual closes.
        if (country.EconomyReport is { History.Length: >= 2, Links.Cycle: { } cycle } && !collapse)
        {
            // Reserve money grows only with funded purchases. Substitution
            // into foreign money initially accelerates spending, then weakens
            // pass-through once most payments use a different unit.
            var printed = (country.EconomyReport.BalanceSheet?.Purchases ?? 0) /
                Math.Max(.001, treasury.AnnualNominal ?? 12 * country.EconomyReport.History[^1].Nominal);
            var unanchored = cycle.Distrust * (1 - external.Independence);
            var spiral = .16 * cycle.ExpectedPrices + .11 * cycle.ExpectedWages
                + .026 * (cycle.Velocity - 1) + Math.Clamp(printed, 0, .04) * unanchored;
            var deflation = .003 * cycle.Slack * (1 - cycle.Distrust);
            var monthly = Math.Clamp(spiral * (ownCurrency ? 1 : .25) - deflation, -.005, .07);
            if (impulse == 0 || monthly > impulse)
                impulse = Math.Clamp(monthly, Math.Min(0, .65 / multiplier - 1), Math.Max(0, 10000 / multiplier - 1));
        }
        var relief = country.Budget?.DebtRelief ?? 0;
        var cooldown = relief > 0 ? 120 : Math.Max(0, (old?.ReliefCooldown ?? 0) - 1);
        var hyper = monthlyInflation >= .50;
        if (bank == 0 && pressure == 0 && premium == 0 && impulse == 0 && multiplier == 1 && cooldown == 0 &&
            treasury.Restructured == 0 && !hyper) return null;
        return new(bank, pressure, premium, quote * (1 + premium), monthlyInflation, hyper,
            relief, treasury.Restructured, cooldown, multiplier, impulse);
    }
}
