using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record BankingDefinition(string CountryId, DateOnly ObservedOn, BankingBalance Opening,
    double ReferenceLoanRate, double OpeningPortfolioRate, double ReferenceDepositRate, double InvestmentCreditShare,
    double MinimumCapitalRatio, double MinimumLiquidityRatio, double MonthlyPrincipalShare,
    double MonthlyDefaultShare, double MonthlyWriteOffShare, string? Source = null,
    ImmutableArray<BankingShock>? Shocks = null, ImmutableArray<BankAssetSale>? AssetSales = null,
    BankLiquidityFacility? LiquidityFacility = null, ImmutableArray<BankRecapitalization>? Recapitalizations = null,
    ImmutableArray<BankingEvidence>? Evidence = null, bool AutomaticCapitalSupport = false, double? InterestBearingDepositShare = null,
    ImmutableArray<BankLoanTransfer>? LoanTransfers = null);

public sealed record BankingEvidence(DateOnly On, string Title, string Detail, string Source);

public sealed record BankingShock(DateOnly Month, double DepositWithdrawalShare = 0, double ExtraDefaultShare = 0,
    double DepositWithdrawalAmount = 0);

public sealed record BankAssetSale(DateOnly Month, double ShareOfOtherAssets, double Discount);
public sealed record BankLoanTransfer(DateOnly Month, double CarryingAmount);

public sealed record BankLiquidityFacility(DateOnly From, DateOnly Until, double MaximumOutstanding,
    double CollateralShare, double RateSpread, double MonthlyRepaymentShare);

public sealed record BankRecapitalization(DateOnly Month, double TargetCapitalRatio, double CashLimit, double DebtLimit);

public sealed record BankingBalance(double Loans, double NonperformingLoans, double LiquidAssets,
    double OtherAssets, double Deposits, double OtherFunding, double Equity, double CentralBankBorrowing = 0,
    double CentralBankInterestPayable = 0)
{
    public double Assets => Loans + LiquidAssets + OtherAssets;
    public double LiabilitiesAndEquity => Deposits + OtherFunding + Equity + CentralBankBorrowing + CentralBankInterestPayable;
    public double NonperformingShare => Loans > 0 ? NonperformingLoans / Loans : 0;
    public double CapitalRatio => Assets > 0 ? Equity / Assets : 0;
    public double? LiquidityRatio => Deposits > 0 ? LiquidAssets / Deposits : null;
}

public sealed record BankingFlows(DateOnly Month, double CreditAvailable, double NewLoans, double PrincipalPaid,
    double LoanInterestPaid, double DepositInterest, double NewNonperforming, double WrittenOff,
    double Withdrawals, double UnpaidWithdrawals, double AssetSaleProceeds = 0, double AssetSaleLoss = 0,
    BankInterventionFlows? Intervention = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double CuredLoans = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double SecuritiesInterest = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ImpairedLoansTransferred = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PrivateEquityRaised = 0);

public sealed record BankInterventionFlows(double LiquidityDrawn, double LiquidityRepaid, double FacilityInterestAccrued,
    double FacilityInterestPaid, double TreasuryCashUsed, double TreasuryDebtIssued)
{
    public double PublicEquityPurchase => TreasuryCashUsed + TreasuryDebtIssued;
}

public sealed record BankFacilityState(double InterestPaid);

public sealed record MonetaryFacilityAccounts(double LoansToBanks, double InterestReceivable, double NetMonetaryLiabilities,
    double InterestIncome);

public sealed record BankingState(DateOnly BalanceOn, BankingBalance Balance, double NewLoanRate, double PortfolioRate,
    double DepositRate, bool CapitalConstrained, bool LiquidityConstrained, BankingFlows? Flows = null,
    BankFacilityState? Facility = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ReferenceBusinessOutput = null);
