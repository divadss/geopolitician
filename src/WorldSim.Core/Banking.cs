using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record BankingDefinition(string CountryId, DateOnly ObservedOn, BankingBalance Opening,
    double ReferenceLoanRate, double OpeningPortfolioRate, double ReferenceDepositRate, double InvestmentCreditShare,
    double MinimumCapitalRatio, double MinimumLiquidityRatio, double MonthlyPrincipalShare,
    double MonthlyDefaultShare, double MonthlyWriteOffShare, string? Source = null,
    ImmutableArray<BankingShock>? Shocks = null, ImmutableArray<BankAssetSale>? AssetSales = null);

public sealed record BankingShock(DateOnly Month, double DepositWithdrawalShare, double ExtraDefaultShare);

public sealed record BankAssetSale(DateOnly Month, double ShareOfOtherAssets, double Discount);

public sealed record BankingBalance(double Loans, double NonperformingLoans, double LiquidAssets,
    double OtherAssets, double Deposits, double OtherFunding, double Equity)
{
    public double Assets => Loans + LiquidAssets + OtherAssets;
    public double LiabilitiesAndEquity => Deposits + OtherFunding + Equity;
    public double NonperformingShare => Loans > 0 ? NonperformingLoans / Loans : 0;
    public double CapitalRatio => Assets > 0 ? Equity / Assets : 0;
    public double? LiquidityRatio => Deposits > 0 ? LiquidAssets / Deposits : null;
}

public sealed record BankingFlows(DateOnly Month, double CreditAvailable, double NewLoans, double PrincipalPaid,
    double LoanInterestPaid, double DepositInterest, double NewNonperforming, double WrittenOff,
    double Withdrawals, double UnpaidWithdrawals, double AssetSaleProceeds = 0, double AssetSaleLoss = 0);

public sealed record BankingState(DateOnly BalanceOn, BankingBalance Balance, double NewLoanRate, double PortfolioRate,
    double DepositRate, bool CapitalConstrained, bool LiquidityConstrained, BankingFlows? Flows = null);
