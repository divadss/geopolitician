using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record MigrationDefinition(ImmutableArray<MigrationRegion> Regions, ImmutableArray<MigrationRoute> Routes,
    ImmutableArray<MigrationEntryRule>? EntryRules = null);

public sealed record MigrationRegion(string RegionId, long HousingCapacity, double MonthlyDepartureShare, double AnnualHousingGrowth = 0,
    bool EstimatedCapacity = false);

public sealed record MigrationRoute(string Id, string FromRegionId, string ToRegionId, int MonthlyCapacity,
    int BaseMonthlyDemand = 0);

public sealed record MigrationEntryRule(string CountryId, DateOnly From, DateOnly? Until, int MonthlyAdmissions);

public sealed record RegionalMigration(string RegionId, long TotalArrivals, long TotalDepartures,
    long Arrivals, long Departures);

public sealed record MigrationFlow(string Id, string FromRegionId, string ToRegionId, string FromCountryId, string ToCountryId,
    int Requested, int Moved, string? CauseId);

public sealed record RefugeeGroup(string Origin, string Shelter, int Away, int Arrived, int Returned);
public sealed record MigrationState(DateOnly Month, ImmutableArray<RegionalMigration> Regions, ImmutableArray<MigrationFlow> Flows,
    ImmutableArray<RefugeeGroup>? Refugees = null, ImmutableDictionary<string, long>? AdmissionLimits = null);
