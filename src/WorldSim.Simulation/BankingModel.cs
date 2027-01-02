using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct InvestmentCredit(double Share, double Limit, double InternalFunds, double LendingRate,
    double ReferenceRate, double DebtService, double HouseholdDepositIncome, double PrincipalPaid = 0)
{
    internal double TaxBase(double surplus) => Math.Max(0, surplus - Math.Max(0, DebtService - PrincipalPaid));
}

internal sealed class BankingModel(BankingDefinition definition, double referencePolicyRate, bool calibrated = false)
{
    public BankingState Open() => Describe(definition.ObservedOn, definition.Opening, definition.ReferenceLoanRate,
        definition.OpeningPortfolioRate, definition.ReferenceDepositRate);

    public BankingMonth Prepare(BankingState state, DateOnly month, double policyRate, double privateSurplus,
        double proportionOfOutputLost, double? openingTreasuryCash, double? sovereignBorrowingLimit = null,
        double creditFactor = 1, double? businessOutput = null, double sovereignInterest = 0, double privateCapitalBudget = 0, FinancialSystem? exposure = null, double riskPremium = 0, BalanceSheet? cycle = null, BankRecapitalization? rescue = null)
    {
        var old = state.Balance;
        var transfer = (definition.LoanTransfers ?? []).FirstOrDefault(item => item.Month == month);
        var transferred = Math.Min(old.NonperformingLoans, transfer?.CarryingAmount ?? 0);
        old = old with
        {
            Loans = old.Loans - transferred,
            NonperformingLoans = old.NonperformingLoans - transferred,
            OtherAssets = old.OtherAssets + transferred,
        };
        var shock = (definition.Shocks ?? []).FirstOrDefault(item => item.Month == month);
        var requested = Math.Min(old.Deposits, (state.Flows?.UnpaidWithdrawals ?? 0) +
            old.Deposits * ((shock?.DepositWithdrawalShare ?? 0) + (exposure?.RunShare ?? 0)) + (shock?.DepositWithdrawalAmount ?? 0));
        var sale = (definition.AssetSales ?? []).FirstOrDefault(item => item.Month == month);
        // Sell only enough unencumbered assets to meet an actual cash shortfall.
        if (calibrated && sale == null && requested > old.LiquidAssets && old.OtherAssets > 0)
        {
            var discount = Math.Clamp(.04 + .4 * requested / Math.Max(1, old.Deposits), .04, .25);
            var needed = (requested - old.LiquidAssets) / (1 - discount);
            sale = new(month, Math.Min(.25, needed / old.OtherAssets), discount);
        }
        // Rebalance liquid reserves gradually before the next lending round.
        // The proceeds and discount pass through the same balance sheet as emergency sales.
        if (calibrated && sale == null && old.OtherAssets > 0 && definition.MinimumLiquidityRatio > 0 &&
            EconomicHistory.Development(definition.CountryId) != null)
        {
            var gap = 1.08 * definition.MinimumLiquidityRatio * old.Deposits - old.LiquidAssets;
            if (gap > 0) sale = new(month, Math.Min(.012, gap / old.OtherAssets), .01);
        }
        var assetsSold = Math.Min(old.OtherAssets * (sale?.ShareOfOtherAssets ?? 0),
            BankInterventions.SaleCapacity(old, definition.LiquidityFacility));
        var saleLoss = assetsSold * (sale?.Discount ?? 0);
        var saleProceeds = assetsSold - saleLoss;
        var paidWithdrawals = Math.Min(requested, old.LiquidAssets + saleProceeds);
        var deposits = old.Deposits - paidWithdrawals;
        var performing = old.Loans - old.NonperformingLoans;
        var uncommittedDeposits = Math.Max(0, deposits - (requested - paidWithdrawals));
        var fundsForPayments = Math.Min(uncommittedDeposits, privateSurplus * (calibrated ? 0.55 : 0.37));
        var interestDue = performing * MonthlyRate(state.PortfolioRate);
        var interestPaid = Math.Min(interestDue, fundsForPayments);
        var principalDue = performing * definition.MonthlyPrincipalShare;
        var principalPaid = Math.Min(principalDue, fundsForPayments - interestPaid);
        var depositRate = Math.Clamp(definition.ReferenceDepositRate + 0.5 * (policyRate - referencePolicyRate), 0, 1);
        var depositInterest = deposits * (definition.InterestBearingDepositShare ?? 1) * MonthlyRate(depositRate);
        var newlyNonperforming = Math.Min(performing - principalPaid,
            (performing - principalPaid) * (definition.MonthlyDefaultShare + 0.03 * proportionOfOutputLost +
                (shock?.ExtraDefaultShare ?? 0) + (exposure?.DefaultPremium ?? 0)) + (principalDue - principalPaid) * (calibrated ? 0.18 : 1));
        // Restructure impaired loans as liabilities are worked down, subject to bank capital.
        var repair = cycle == null ? 0 : cycle.Deleveraging * Math.Clamp(12 * old.NonperformingShare, 0, 1)
            * Math.Clamp(18 * old.Equity / Math.Max(.001, old.Assets), 0, 1);
        var writtenOff = old.NonperformingLoans * Math.Min(1, definition.MonthlyWriteOffShare + .013 * repair);
        var cured = calibrated ? (old.NonperformingLoans - writtenOff) * (.02 + .015 * repair) * (1 - proportionOfOutputLost) : 0;
        var securitiesInterest = calibrated ? Math.Min(Math.Max(0, sovereignInterest) * 0.45,
            old.OtherAssets * 0.5 * MonthlyRate(Math.Max(0, policyRate))) : 0;
        var settled = old with
        {
            Loans = old.Loans - principalPaid - writtenOff,
            NonperformingLoans = old.NonperformingLoans + newlyNonperforming - writtenOff - cured,
            LiquidAssets = old.LiquidAssets + saleProceeds - paidWithdrawals + securitiesInterest,
            OtherAssets = old.OtherAssets - assetsSold,
            Deposits = deposits - interestPaid - principalPaid + depositInterest,
            Equity = old.Equity + interestPaid - depositInterest - writtenOff - saleLoss + securitiesInterest
        };
        var mandate = rescue?.Month == month && settled.CapitalRatio < definition.MinimumCapitalRatio
            ? definition with { Recapitalizations = [rescue with { TargetCapitalRatio = Math.Min(.5, definition.MinimumCapitalRatio * 1.1) }] }
            : definition;
        var intervention = BankInterventions.Apply(mandate, settled, month, openingTreasuryCash,
            policyRate, requested - paidWithdrawals, state.Facility, sovereignBorrowingLimit);
        settled = intervention.Balance;
        paidWithdrawals += intervention.WithdrawalsPaid;
        var lendingTarget = calibrated ? Math.Min(0.99, definition.MinimumCapitalRatio * 1.18) : definition.MinimumCapitalRatio;
        var privateEquity = privateCapitalBudget > 0 && settled.CapitalRatio < definition.MinimumCapitalRatio
            ? Math.Min(privateCapitalBudget, Math.Max(0, (settled.Assets * lendingTarget - settled.Equity) / (1 - lendingTarget))) : 0;
        settled = settled with { LiquidAssets = settled.LiquidAssets + privateEquity, Equity = settled.Equity + privateEquity };
        var capitalRoom = settled.Equity / lendingTarget - settled.Assets;
        var liquidityRoom = settled.LiquidAssets / definition.MinimumLiquidityRatio - settled.Deposits;
        var credit = Math.Max(0, Math.Min(capitalRoom, liquidityRoom)) * Math.Min(1, creditFactor);
        // A bank funds only part of its loan book at the policy rate.
        // The remainder reprices with deposits, whose pass-through is one half.
        var fundingChange = policyRate - referencePolicyRate;
        if (calibrated && settled.LiabilitiesAndEquity > 0)
        {
            var depositsShare = Math.Clamp(settled.Deposits / settled.LiabilitiesAndEquity, 0, 1);
            fundingChange += depositsShare * (depositRate - definition.ReferenceDepositRate - fundingChange);
        }
        var newRate = Math.Clamp(definition.ReferenceLoanRate + fundingChange + riskPremium +
            0.10 * (settled.NonperformingShare - definition.Opening.NonperformingShare) +
            0.5 * Math.Max(0, definition.MinimumCapitalRatio - settled.CapitalRatio) +
            0.08 * Math.Max(0, definition.MinimumLiquidityRatio - (settled.LiquidityRatio ?? 0)), 0, 1);
        var relief = cycle is { Easing: true } ? Math.Min(.002, Math.Max(0, cycle.Purchases) /
            Math.Max(1, old.Loans) * .35) : 0;
        newRate = Math.Clamp(newRate / creditFactor - relief, 0, 1);
        var flows = new BankingFlows(month, credit, 0, principalPaid, interestPaid, depositInterest,
            newlyNonperforming, writtenOff, paidWithdrawals, Math.Max(0, requested - paidWithdrawals), saleProceeds, saleLoss,
            intervention.Flows, cured, securitiesInterest, transferred, privateEquity);
        var reference = businessOutput is { } output ? Economy.Adjust(state.ReferenceBusinessOutput ?? output, output, 0.15) : (double?)null;
        return new(this, settled, flows, newRate, state.PortfolioRate, depositRate, intervention.Facility, reference);
    }

    private BankingState Describe(DateOnly date, BankingBalance balance, double newRate, double portfolioRate,
        double depositRate, BankingFlows? flows = null, BankFacilityState? facility = null) =>
        new(date, balance, newRate, portfolioRate, depositRate, balance.CapitalRatio <= definition.MinimumCapitalRatio,
            balance.LiquidAssets <= balance.Deposits * definition.MinimumLiquidityRatio ||
                flows?.UnpaidWithdrawals > 0, flows, facility);

    private static double MonthlyRate(double annual) => Math.Pow(1 + annual, 1.0 / 12) - 1;

    internal sealed class BankingMonth(BankingModel model, BankingBalance beforeCredit, BankingFlows flows,
        double rate, double portfolioRate, double depositRate, BankFacilityState? facility, double? reference)
    {
        public BankInterventionFlows? Intervention => flows.Intervention;

        public InvestmentCredit Terms(double regionShare, double currencyRate, double privateSurplus)
        {
            var service = (flows.PrincipalPaid + flows.LoanInterestPaid) * regionShare / currencyRate;
            var depositIncome = model.Policy.InterestBearingDepositShare.HasValue
                ? 0.65 * flows.DepositInterest * regionShare / currencyRate : 0;
            return new(model.Policy.InvestmentCreditShare, flows.CreditAvailable * regionShare / currencyRate,
                Math.Max(0, 0.37 * privateSurplus - service), rate, model.Policy.ReferenceLoanRate, service,
                depositIncome, flows.PrincipalPaid * regionShare / currencyRate);
        }

        public BankingState Close(DateOnly date, double newLoans)
        {
            var balance = beforeCredit with
            {
                Loans = beforeCredit.Loans + newLoans,
                Deposits = beforeCredit.Deposits + newLoans
            };
            var performing = beforeCredit.Loans - beforeCredit.NonperformingLoans;
            var newPortfolioRate = performing + newLoans > 0
                ? (performing * portfolioRate + newLoans * rate) / (performing + newLoans) : rate;
            return model.Describe(date, balance, rate, newPortfolioRate, depositRate,
                flows with { NewLoans = newLoans }, facility) with
            {
                ReferenceBusinessOutput = reference,
            };
        }
    }

    private BankingDefinition Policy => definition;
}
