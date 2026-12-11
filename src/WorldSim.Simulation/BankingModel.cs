using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct InvestmentCredit(double Share, double Limit, double InternalFunds, double LendingRate,
    double ReferenceRate);

internal sealed class BankingModel(BankingDefinition definition, double referencePolicyRate)
{
    public BankingState Open() => Describe(definition.ObservedOn, definition.Opening, definition.ReferenceLoanRate,
        definition.OpeningPortfolioRate, definition.ReferenceDepositRate);

    public BankingMonth Prepare(BankingState state, DateOnly month, double policyRate, double privateSurplus,
        double proportionOfOutputLost, double? openingTreasuryCash, double? sovereignBorrowingLimit = null)
    {
        var old = state.Balance;
        var shock = (definition.Shocks ?? []).FirstOrDefault(item => item.Month == month);
        var requested = Math.Min(old.Deposits, (state.Flows?.UnpaidWithdrawals ?? 0) +
            old.Deposits * (shock?.DepositWithdrawalShare ?? 0) + (shock?.DepositWithdrawalAmount ?? 0));
        var sale = (definition.AssetSales ?? []).FirstOrDefault(item => item.Month == month);
        var assetsSold = Math.Min(old.OtherAssets * (sale?.ShareOfOtherAssets ?? 0),
            BankInterventions.SaleCapacity(old, definition.LiquidityFacility));
        var saleLoss = assetsSold * (sale?.Discount ?? 0);
        var saleProceeds = assetsSold - saleLoss;
        var paidWithdrawals = Math.Min(requested, old.LiquidAssets + saleProceeds);
        var deposits = old.Deposits - paidWithdrawals;
        var performing = old.Loans - old.NonperformingLoans;
        var uncommittedDeposits = Math.Max(0, deposits - (requested - paidWithdrawals));
        var fundsForPayments = Math.Min(uncommittedDeposits, privateSurplus * 0.37);
        var interestDue = performing * MonthlyRate(state.PortfolioRate);
        var interestPaid = Math.Min(interestDue, fundsForPayments);
        var principalDue = performing * definition.MonthlyPrincipalShare;
        var principalPaid = Math.Min(principalDue, fundsForPayments - interestPaid);
        var depositRate = Math.Clamp(definition.ReferenceDepositRate + 0.5 * (policyRate - referencePolicyRate), 0, 1);
        var depositInterest = deposits * MonthlyRate(depositRate);
        var newlyNonperforming = Math.Min(performing - principalPaid,
            (performing - principalPaid) * (definition.MonthlyDefaultShare + 0.03 * proportionOfOutputLost +
                (shock?.ExtraDefaultShare ?? 0)) + principalDue - principalPaid);
        var writtenOff = old.NonperformingLoans * definition.MonthlyWriteOffShare;
        var settled = old with
        {
            Loans = old.Loans - principalPaid - writtenOff,
            NonperformingLoans = old.NonperformingLoans + newlyNonperforming - writtenOff,
            LiquidAssets = old.LiquidAssets + saleProceeds - paidWithdrawals,
            OtherAssets = old.OtherAssets - assetsSold,
            Deposits = deposits - interestPaid - principalPaid + depositInterest,
            Equity = old.Equity + interestPaid - depositInterest - writtenOff - saleLoss
        };
        var intervention = BankInterventions.Apply(definition, settled, month, openingTreasuryCash,
            policyRate, requested - paidWithdrawals, state.Facility, sovereignBorrowingLimit);
        settled = intervention.Balance;
        paidWithdrawals += intervention.WithdrawalsPaid;
        var capitalRoom = settled.Equity / definition.MinimumCapitalRatio - settled.Assets;
        var liquidityRoom = settled.LiquidAssets / definition.MinimumLiquidityRatio - settled.Deposits;
        var credit = Math.Max(0, Math.Min(capitalRoom, liquidityRoom));
        var newRate = Math.Clamp(definition.ReferenceLoanRate + policyRate - referencePolicyRate +
            0.10 * (settled.NonperformingShare - definition.Opening.NonperformingShare) +
            0.5 * Math.Max(0, definition.MinimumCapitalRatio - settled.CapitalRatio) +
            0.08 * Math.Max(0, definition.MinimumLiquidityRatio - (settled.LiquidityRatio ?? 0)), 0, 1);
        var flows = new BankingFlows(month, credit, 0, principalPaid, interestPaid, depositInterest,
            newlyNonperforming, writtenOff, paidWithdrawals, Math.Max(0, requested - paidWithdrawals), saleProceeds, saleLoss,
            intervention.Flows);
        return new(this, settled, flows, newRate, state.PortfolioRate, depositRate, intervention.Facility);
    }

    private BankingState Describe(DateOnly date, BankingBalance balance, double newRate, double portfolioRate,
        double depositRate, BankingFlows? flows = null, BankFacilityState? facility = null) =>
        new(date, balance, newRate, portfolioRate, depositRate, balance.CapitalRatio <= definition.MinimumCapitalRatio,
            balance.LiquidAssets <= balance.Deposits * definition.MinimumLiquidityRatio ||
                flows?.UnpaidWithdrawals > 0, flows, facility);

    private static double MonthlyRate(double annual) => Math.Pow(1 + annual, 1.0 / 12) - 1;

    internal sealed class BankingMonth(BankingModel model, BankingBalance beforeCredit, BankingFlows flows,
        double rate, double portfolioRate, double depositRate, BankFacilityState? facility)
    {
        public BankInterventionFlows? Intervention => flows.Intervention;

        public InvestmentCredit Terms(double regionShare, double currencyRate, double privateSurplus) =>
            new(model.Policy.InvestmentCreditShare, flows.CreditAvailable * regionShare / currencyRate,
                Math.Max(0, 0.37 * privateSurplus - (flows.PrincipalPaid + flows.LoanInterestPaid) * regionShare / currencyRate),
                rate, model.Policy.ReferenceLoanRate);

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
            return model.Describe(date, balance, rate, newPortfolioRate, depositRate, flows with { NewLoans = newLoans }, facility);
        }
    }

    private BankingDefinition Policy => definition;
}
