using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class BankInterventions
{
    internal static double SaleCapacity(BankingBalance balance, BankLiquidityFacility? policy)
    {
        var pledged = policy is null ? 0 : balance.CentralBankBorrowing / policy.CollateralShare;
        return Math.Max(0, balance.OtherAssets - pledged);
    }

    internal static BankInterventionResult Apply(BankingDefinition definition, BankingBalance balance, DateOnly month,
        double? openingTreasuryCash, double policyRate, double unpaidWithdrawals, BankFacilityState? previous,
        double? sovereignBorrowingLimit = null)
    {
        var facility = definition.LiquidityFacility;
        var accrued = facility is null ? 0 : balance.CentralBankBorrowing *
            (Math.Pow(1 + Math.Clamp(policyRate + facility.RateSpread, 0, 1), 1.0 / 12) - 1);
        balance = balance with
        {
            CentralBankInterestPayable = balance.CentralBankInterestPayable + accrued,
            Equity = balance.Equity - accrued
        };

        var authorization = openingTreasuryCash.HasValue
            ? (definition.Recapitalizations ?? []).FirstOrDefault(item => item.Month == month) : null;
        if (authorization is null && definition.AutomaticCapitalSupport && openingTreasuryCash > 0 &&
            balance.CapitalRatio < definition.MinimumCapitalRatio)
        {
            authorization = new(month, Math.Min(0.5, definition.MinimumCapitalRatio * 1.15),
                openingTreasuryCash.Value * 0.15, 0);
        }
        double cash = 0, debt = 0;
        if (authorization is not null)
        {
            var target = authorization.TargetCapitalRatio;
            var needed = Math.Max(0, (balance.Assets * target - balance.Equity) / (1 - target));
            cash = Math.Min(needed, Math.Min(Math.Max(0, openingTreasuryCash.GetValueOrDefault()), authorization.CashLimit));
            debt = Math.Min(needed - cash, Math.Min(authorization.DebtLimit, sovereignBorrowingLimit ?? authorization.DebtLimit));
            balance = balance with { LiquidAssets = balance.LiquidAssets + cash + debt, Equity = balance.Equity + cash + debt };
        }

        double drawn = 0, repaid = 0, interest = 0;
        if (facility is not null && facility.From <= month && month < facility.Until &&
            balance.CapitalRatio >= definition.MinimumCapitalRatio)
        {
            var room = Math.Min(facility.MaximumOutstanding, balance.OtherAssets * facility.CollateralShare) -
                balance.CentralBankBorrowing;
            var capitalRoom = balance.Equity / definition.MinimumCapitalRatio - balance.Assets;
            var projectedDeposits = Math.Max(0, balance.Deposits - unpaidWithdrawals);
            var requiredCash = unpaidWithdrawals + projectedDeposits * definition.MinimumLiquidityRatio;
            drawn = Math.Max(0, Math.Min(requiredCash - balance.LiquidAssets, Math.Min(room, capitalRoom)));
            balance = balance with
            {
                LiquidAssets = balance.LiquidAssets + drawn,
                CentralBankBorrowing = balance.CentralBankBorrowing + drawn
            };
        }

        var withdrawalsPaid = Math.Min(balance.LiquidAssets, Math.Min(balance.Deposits, unpaidWithdrawals));
        balance = balance with { LiquidAssets = balance.LiquidAssets - withdrawalsPaid, Deposits = balance.Deposits - withdrawalsPaid };
        if (facility is not null && drawn == 0 && withdrawalsPaid >= unpaidWithdrawals)
        {
            var freeLiquidity = Math.Max(0, balance.LiquidAssets - balance.Deposits * definition.MinimumLiquidityRatio);
            interest = Math.Min(balance.CentralBankInterestPayable, freeLiquidity);
            repaid = Math.Min(balance.CentralBankBorrowing * facility.MonthlyRepaymentShare, freeLiquidity - interest);
            balance = balance with
            {
                LiquidAssets = balance.LiquidAssets - interest - repaid,
                CentralBankBorrowing = balance.CentralBankBorrowing - repaid,
                CentralBankInterestPayable = balance.CentralBankInterestPayable - interest
            };
        }

        var state = facility is null ? null : new BankFacilityState((previous?.InterestPaid ?? 0) + interest);
        var flows = drawn + repaid + accrued + interest + cash + debt > 0
            ? new BankInterventionFlows(drawn, repaid, accrued, interest, cash, debt) : null;
        return new(balance, withdrawalsPaid, state, flows);
    }
}

internal sealed record BankInterventionResult(BankingBalance Balance, double WithdrawalsPaid,
    BankFacilityState? Facility, BankInterventionFlows? Flows);
