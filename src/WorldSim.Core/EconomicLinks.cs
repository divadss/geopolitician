using System.Collections.Immutable;

namespace WorldSim.Core;

// Monthly analytical subledgers of EconomicReport. Monetary amounts in millions
// of local units unless marked Usd. Stocks are closing balances, ratios fractions.
public sealed record EconomicLinks(ImmutableArray<Producer> Producers, ImmutableArray<TradePartner> Partners,
    TradeSettlement Trade, CurrencyLedger Fx, ImmutableArray<HouseholdBasket> Baskets,
    ImmutableArray<BankGroup> Banks, CreditCycle Credit, PublicMarket Bonds, DefenceEconomy Defence,
    ImmutableArray<GrowthContribution> Growth, ImmutableList<EconomicSample> Series,
    ImmutableArray<ShockRecord> Shocks, double Bottleneck, double OfferShare, double OrderFactor,
    double ExportFactor, double Integration, double LivingPressure)
{
    public Transmission? Cycle { get; init; }
}

// Monthly expectations are rates, not price levels. Scars, arrears and
// contract shares survive elections. The ledger contains no future outcomes.
public sealed record Transmission(double ExpectedPrices, double ExpectedWages, double Velocity, double Distrust,
    double CreditScar, double RateLag, double Standards, double SalesPressure, double PartnerGap,
    double Slack, double SkillLoss, double Investment, double ForcedSales, double ForeignCapital,
    double ContractLoss, double Markup, double Exposure, double InsuranceCost, double HouseholdStress);

public sealed record Producer(string Name, double Installed, double Operable, double Used, double Inputs,
    double Orders, double Delivered, double Backlog, double ImportShare, double Substitution, double LeadMonths,
    double Cash, double Receivable, double Payable, double Loans, double Loss, double Risk, long Mergers,
    double SmallEfficiency, double MediumEfficiency, double LargeEfficiency, double Management,
    double AgeYears, double Renewal, double Expansion, double Technology, double Scarring, double Efficiency,
    double EquityIndex, double Drafted, double Priority);
public sealed record TradePartner(string Country, double ExportsUsd, double ImportsUsd, double Reliability,
    int Months, double Stress);
public sealed record TradeSettlement(double ReExportUsd, double ItUsd, double FinanceUsd, double TransportUsd,
    double InsuranceUsd, double LicencesUsd, double AdvanceUsd, double DueUsd, double InsuredUsd, double CreditUsd);
public sealed record CurrencyWeight(string Currency, double Invoices, double Reserves);
public sealed record CurrencyLedger(double Quote, double ReceiptsUsd, double PaymentsUsd, double OpeningUsd,
    double LiquidUsd, double PledgedUsd, double FrozenUsd, double BanksUsd, double FirmsUsd, double HouseholdsUsd,
    double Dollarization, double RealChange, double LaggedChange, double Shortage, double ParallelPremium,
    string Reason, ImmutableArray<CurrencyWeight> Weights);
public sealed record HouseholdBasket(int Fifth, double Essential, double Regular, double Luxury,
    double PriceIndex, double MonthlyInflation, double RealIncome, double Property, double Deposits,
    double Securities, double OwnerShare, double TenantBurden, double OwnerBurden, double Defaults,
    double Confidence, double Deferred, double Consumption);
public sealed record BankGroup(string Name, double Business, double Consumer, double Mortgages,
    double InterbankAssets, double InterbankDebt, double ParentStress, double Stress);
public sealed record CreditCycle(double MortgageRate, double Speculation, double Collateral,
    double Run, double Insured, double Rescue, double EquityIndex, double WealthEffect)
{
    public double? FixedCoupon { get; init; }
}
public sealed record PublicMarket(double ShortRate, double MediumRate, double LongRate, double Due,
    double DomesticDemand, double ForeignDemand, double Access, double Evasion, double Pensions,
    double Transfers, double FiscalImpulse, double Crowding, double Conflict);
public sealed record DefenceEconomy(double Conversion, double Mobilized, double Released, double WarBonds,
    double ExtraTax, double Rationing, double BlackMarket, double ShippingPremium, double Relocated,
    double SkillLoss, long Deaths, ImmutableArray<WarCost> Wars);
public sealed record WarCost(string Id, double Spending, double Workers, double CivilCapacityLost);
public sealed record EconomicSample(DateOnly Month, double Output, double Price, double ExportsUsd,
    double ImportsUsd, double ReservesUsd, double Income);
public sealed record ShockRecord(DateOnly Month, string Cause, double OutputChange, double Inflation,
    double ReserveChangeUsd);
