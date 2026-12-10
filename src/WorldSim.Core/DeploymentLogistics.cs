using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DeploymentLogisticsPolicy(double DailyTransportCapacity, double DailyCostMillionsPerThousand,
    double OperationsBudgetShare, double MinimumCoverage, int ShortfallDays, int ReviewDays);

public sealed record RegionalDeploymentSupply(string RegionId, int Personnel, double Coverage,
    int ConsecutiveShortfallDays, DateOnly? WithdrawUntil);

public sealed record DeploymentSupply(ImmutableArray<RegionalDeploymentSupply> Regions, double AccruedCost,
    double LastMonthSpending = 0);
