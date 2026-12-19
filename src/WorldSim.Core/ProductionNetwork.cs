using System.Collections.Immutable;

namespace WorldSim.Core;

// A continuous composition of domestic activity. Opening peer groups remain
// fixed for comparisons even when a country substantially changes its mix.
public sealed record EconomicMix(double Farm, double Industry, double Resources, double Services,
    double Technology, double Finance);

public sealed record SectorPosition(string Sector, double Cash, double Utilization, double InputCoverage,
    double Potential, double Hiring, double CashSaved, double CashUsed);

public sealed record ProductionNetwork(EconomicMix Mix, ImmutableArray<SectorPosition> Sectors,
    double ImportIntensity, double ExportQuality, double OutputEffect, double InformalPressure, double Adjustment);

// Separate from sovereign development loans. Net flow is already included
// in the total portfolio/other investment line of the external accounts.
public sealed record TradeFinance(double OutstandingUsd, double DrawUsd, double RepaidUsd);

public sealed record OrderStages(double RequestedUsd, double FundedUsd, double ApprovedUsd, double MatchedUsd);
