using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record ServiceCapacityDefinition(int Demand, int FundedUnits, int PhysicalUnits, double StaffFte,
    int UnitsPerFte, double PublicBudgetShare);

public sealed record RegionalServiceDefinition(string RegionId, ServiceCapacityDefinition? Education, ServiceCapacityDefinition? Healthcare,
    int? AdmissionMonth = null);
public sealed record HealthcareLink(string ResidenceRegionId, string ProviderRegionId, int MonthlyCapacity, int TravelMinutes);
public sealed record SchoolStaffShortage(string RegionId, DateOnly Month, double UnavailableFte);
public sealed record HealthcareRestriction(string ResidenceRegionId, string ProviderRegionId, DateOnly Month, double LostShare);

public sealed record PublicServicesDefinition(int AdmissionMonth, ImmutableArray<RegionalServiceDefinition> Regions,
    ImmutableArray<HealthcareLink> HealthcareLinks, SchoolStaffShortage? SchoolStaffShortage,
    HealthcareRestriction? HealthcareRestriction);

public sealed record ServiceCapacity(int Demand, int FundedUnits, int PhysicalUnits, double StaffFte,
    int UnitsPerFte, double MonthlyAppropriation)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double EfficiencyChange { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double EfficiencyRemainder { get; init; }
    public long StaffedUnits
    {
        get
        {
            var slots = (long)Math.Floor(StaffFte * UnitsPerFte);
            return EfficiencyChange == 0 ? slots : slots + (long)Math.Round(slots * EfficiencyChange);
        }
    }
    public long UsableUnits => Math.Min(StaffedUnits, Math.Min(FundedUnits, PhysicalUnits));
}

public sealed record SchoolIntake(DateOnly IntakeMonth, ServiceCapacity Capacity, long Admitted, string? CauseId)
{
    public long UnmetDemand => Capacity.Demand - Admitted;
    public double? Coverage => Capacity.Demand > 0 ? (double)Admitted / Capacity.Demand : null;
}

public sealed record HealthcareMonth(DateOnly Month, ServiceCapacity Capacity, long TreatedLocally,
    long TreatedElsewhere, long IncomingTreatments, string? CauseId)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? InsuredShare { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? CareQuality { get; init; }
    public long ResidentTreatments => TreatedLocally + TreatedElsewhere;
    public long CareProvided => TreatedLocally + IncomingTreatments;
    public long UnmetDemand => Capacity.Demand - ResidentTreatments;
    public long UnusedCapacity => Capacity.UsableUnits - CareProvided;
    public double? Coverage => Capacity.Demand > 0 ? (double)ResidentTreatments / Capacity.Demand : null;
}

public sealed record RegionalPublicServices(SchoolIntake? Education, HealthcareMonth? Healthcare);
public sealed record HealthcareReferral(string ResidenceRegionId, string ProviderRegionId, int Capacity, int TravelMinutes, long Treated);
public sealed record PublicServicesState(ImmutableArray<HealthcareReferral> Referrals);
