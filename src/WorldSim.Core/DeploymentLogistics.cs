using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DeploymentLogisticsPolicy(double DailyTransportCapacity, double DailyCostMillionsPerThousand,
    double OperationsBudgetShare, double MinimumCoverage, int ShortfallDays, int ReviewDays);

public sealed record RegionalDeploymentSupply(string RegionId, int Personnel, double Coverage,
    int ConsecutiveShortfallDays, DateOnly? WithdrawUntil)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Depot { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RegionalWarehouse? Warehouse { get; init; }
}

public sealed record DeploymentSupply(ImmutableArray<RegionalDeploymentSupply> Regions, double AccruedCost,
    double LastMonthSpending = 0)
{
    public RegionalDeploymentSupply? At(string region)
    {
        foreach (var row in Regions)
            if (row.RegionId == region) return row;
        return null;
    }
}

public sealed record AssemblyPlan(string Opponent, DateOnly Since, ImmutableArray<string> Sites,
    int Stores, int Equipment, int Ammunition);

public sealed record ForceBudget(int Home, int Strategic, int OtherMissions, int CommandLimit,
    ImmutableArray<TheatreBudget> Theatres, int MovementCapacity = 0, int MovementUsed = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int SharedMovement { get; init; }
}

public sealed record RegionalCommand(string Headquarters, string MainBattle, string Objective,
    ImmutableArray<string> Regions, int Personnel, int Fronts, double WidthKm, double Dispersion, double DailyTons);

public sealed record TheatreBudget(string War, string Scale, int Requested, int Allocated, double Exhaustion,
    ImmutableArray<SectorBudget> Sectors, int WithoutFront, string? Interruption, int Assigned = 0,
    int Waiting = 0, int Travelling = 0, int Front = 0, int Second = 0, int Reserve = 0,
    int Rear = 0, string? Constraint = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<RegionalCommand>? Commands { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CampaignOrder? Order { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int LogisticsDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DeploymentBlock>? Blocks { get; init; }
}
public sealed record DeploymentBlock(string Target, string Reason);
public sealed record SectorBudget(string Battle, int Personnel);

// Physical freight in metric tonnes. Food stays a single aggregate in the economy.
public readonly record struct FieldCargo(double Fuel, double Ammunition, double Food, double Parts)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public double Tons => Fuel + Ammunition + Food + Parts;
    public FieldCargo Scale(double factor) => new(Fuel * factor, Ammunition * factor, Food * factor, Parts * factor);
    public FieldCargo Plus(FieldCargo other) => new(Fuel + other.Fuel, Ammunition + other.Ammunition,
        Food + other.Food, Parts + other.Parts);
    public FieldCargo Minimum(FieldCargo other) => new(Math.Min(Fuel, other.Fuel), Math.Min(Ammunition, other.Ammunition),
        Math.Min(Food, other.Food), Math.Min(Parts, other.Parts));
    public FieldCargo ShortOf(FieldCargo target) => new(Math.Max(0, target.Fuel - Fuel),
        Math.Max(0, target.Ammunition - Ammunition), Math.Max(0, target.Food - Food), Math.Max(0, target.Parts - Parts));
}

public sealed record RegionalWarehouse(FieldCargo Stock, FieldCargo Demand, FieldCargo Incoming,
    FieldCargo Local, FieldCargo Forwarded, FieldCargo Received, double Coverage, double Repairs)
{
    public FieldCargo Used { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ShoreTons { get; init; }
    public ImmutableArray<FreightShipment> OnRoute { get; init; } = [];
}
public sealed record FreightShipment(DateOnly Due, FieldCargo Cargo)
{
    // The unloading site can be different from the inland receiving depot.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Shore { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Sea { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FreightLeg? Leg { get; init; }

    public bool Afloat(DateOnly date) => (Sea || Shore != null) && Due > date && Cargo.Tons > 0 &&
        (Leg == null || date >= Leg.Departure && date.DayNumber - Leg.Departure.DayNumber < Leg.SailingDays);
}
public sealed record ReturnLift(string Mode, DateOnly Available, int Seats, int Freight, string Terminal)
{
    // Older rotations used one slot per passenger or cargo unit.
    public int? AircraftSlots { get; init; }
    // Included in Seats + Freight. An unmarked rotation in an older save
    // continues to tie up military decks until its recorded return date.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int CharteredSlots { get; init; }
}
public sealed record RecruitingState(int Establishment, int Level, int TrainingCapacity, int NewClass, int ReturningWorkers);
public sealed record CampaignOrder(DateOnly Approved, DateOnly Reviewed, string Phase, int Shortfall,
    int ExpectedArrivals, int Equipment, double DailyTons, int BlockedDays, string? Alternative);
