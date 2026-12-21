using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DeploymentLogisticsPolicy(double DailyTransportCapacity, double DailyCostMillionsPerThousand,
    double OperationsBudgetShare, double MinimumCoverage, int ShortfallDays, int ReviewDays);

public sealed record RegionalDeploymentSupply(string RegionId, int Personnel, double Coverage,
    int ConsecutiveShortfallDays, DateOnly? WithdrawUntil)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Depot { get; init; }
}

public sealed record DeploymentSupply(ImmutableArray<RegionalDeploymentSupply> Regions, double AccruedCost,
    double LastMonthSpending = 0);

public sealed record AssemblyPlan(string Opponent, DateOnly Since, ImmutableArray<string> Sites,
    int Stores, int Equipment, int Ammunition);

public sealed record ForceBudget(int Home, int Strategic, int OtherMissions, int CommandLimit,
    ImmutableArray<TheatreBudget> Theatres, int MovementCapacity = 0, int MovementUsed = 0);

public sealed record TheatreBudget(string War, string Scale, int Requested, int Allocated, double Exhaustion,
    ImmutableArray<SectorBudget> Sectors, int WithoutFront, string? Interruption, int Assigned = 0,
    int Waiting = 0, int Travelling = 0, int Front = 0, int Second = 0, int Reserve = 0,
    int Rear = 0, string? Constraint = null);
public sealed record SectorBudget(string Battle, int Personnel);
