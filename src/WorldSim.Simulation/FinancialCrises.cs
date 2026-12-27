using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FinancialCrises
{
    internal static CountryState Relieve(CountryState opening, CountryState settled)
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
        if (months < 6 || debtRatio < .8 || consent < .66) return settled;

        // Same redemption order as Revalue. Neither the new issuance nor stabilization loans are eligible.
        var protectedDebt = old.FundPrincipal * old.ExchangeRate;
        var paid = Math.Max(0, budget.PrincipalRepaid - protectedDebt);
        var retained = 1 - Math.Clamp(paid / Math.Max(1e-8, opening.Debt - protectedDebt), 0, 1);
        var eligible = Math.Min((old.Principal - old.FundPrincipal) * retained, fx.Principal - fx.FundPrincipal);
        var fraction = Math.Clamp(.20 + .10 * (debtRatio - .8), .20, .50);
        var reduction = Math.Min(eligible * fraction, settled.Debt / fx.ExchangeRate);
        if (reduction <= 0) return settled;
        var relief = reduction * fx.ExchangeRate;
        return settled with
        {
            ForeignPrincipal = fx with { Principal = fx.Principal - reduction },
            Budget = budget with { DebtRelief = relief },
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
        var relief = country.Budget?.DebtRelief ?? 0;
        var cooldown = relief > 0 ? 120 : Math.Max(0, (old?.ReliefCooldown ?? 0) - 1);
        var hyper = monthlyInflation >= .50;
        if (bank == 0 && pressure == 0 && premium == 0 && impulse == 0 && multiplier == 1 && cooldown == 0 &&
            treasury.Restructured == 0 && !hyper) return null;
        return new(bank, pressure, premium, quote * (1 + premium), monthlyInflation, hyper,
            relief, treasury.Restructured, cooldown, multiplier, impulse);
    }
}
