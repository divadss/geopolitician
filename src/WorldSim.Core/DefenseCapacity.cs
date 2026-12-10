using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DefenseReadinessPolicy(int InvestmentLeadMonths, double TrainingShare = 0.4,
    double MonthlyWear = 0.05, double MonthlyAdaptation = 0.2);

public sealed record DefenseInvestment(DateOnly AvailableMonth, double Millions);

public sealed record DefenseCapacity(double EquipmentIndex, double TrainingCoverage, double MaintenanceCoverage,
    double TrainingSpending, double MaintenanceSpending, double InvestmentCommissioned,
    ImmutableArray<DefenseInvestment> PendingInvestments);
