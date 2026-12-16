namespace WorldSim.Core;

// Monthly upstream account. Volumes in TWh, monetary amounts in million USD.
// The public claim and financed deficit are components of existing flows.
public sealed record PetroleumAccount(double Light, double Heavy, double ExtraHeavy, double DiluentCoverage,
    double RefineryYield, double UnitCost, double RevenueUsd, double CostsUsd, double PublicClaimUsd,
    double InvestmentUsd, double RetainedUsd, double Maintenance, double Expertise, double Ownership,
    double InvestorRisk, double Stress, double Polarization, double Control, int StrikeMonths, int TruceMonths,
    double Scarring, double FuelGap, double GridStress, double PriceCap, double SubsidyShare, double Informal,
    double MoneyFinanceUsd, double MoneyPressure, double Dollarization, double ExchangeControls,
    double Leakage, double Medicine, double DeparturePressure, double DutchDisease, int RemovedZeros);
