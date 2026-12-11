using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<PublicCapacityKind>))]
public enum PublicCapacityKind { Education, Healthcare, Passengers, Energy, Food }

public sealed record PublicInvestmentDefinition(double RevenueShare, double DebtToAnnualOutputLimit,
    ImmutableArray<PublicProjectDefinition> Projects, ImmutableArray<PublicMaintenanceDefinition>? Maintenance = null);

public sealed record PublicProjectDefinition(string Id, string Name, string TargetId, PublicCapacityKind Kind,
    double AddedCapacity, double CostMillionsUsd, int ConstructionMonths, double MonthlyOperatingCostMillionsUsd = 0);

public sealed record PublicProjectAccount(string ProjectId, DateOnly StartedOn, double SpentMillionsUsd,
    double LastSpendMillionsUsd, DateOnly? CompletedOn = null);

public sealed record PublicMaintenanceDefinition(string TargetId, PublicCapacityKind Kind, double MonthlyCostMillionsUsd);

public sealed record PublicMaintenanceAccount(string TargetId, PublicCapacityKind Kind, string CountryId, DateOnly Month,
    double Condition, double RequiredMillionsUsd, double SpentMillionsUsd);
