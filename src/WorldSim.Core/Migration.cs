using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record MigrationDefinition(ImmutableArray<MigrationRegion> Regions, ImmutableArray<MigrationRoute> Routes,
    ImmutableArray<MigrationEntryRule>? EntryRules = null,
    ImmutableArray<MigrantStock>? OpeningCommunities = null);

public sealed record MigrantStock(string Home, string Host, long Residents);

public sealed record MigrationRegion(string RegionId, long HousingCapacity, double MonthlyDepartureShare, double AnnualHousingGrowth = 0,
    bool EstimatedCapacity = false);

public sealed record MigrationRoute(string Id, string FromRegionId, string ToRegionId, int MonthlyCapacity,
    int BaseMonthlyDemand = 0);

public sealed record MigrationEntryRule(string CountryId, DateOnly From, DateOnly? Until, int MonthlyAdmissions);

public sealed record RegionalMigration(string RegionId, long TotalArrivals, long TotalDepartures,
    long Arrivals, long Departures);

public sealed record MigrationFlow(string Id, string FromRegionId, string ToRegionId, string FromCountryId, string ToCountryId,
    int Requested, int Moved, string? CauseId);

public sealed record RefugeeGroup(string Origin, string Shelter, int Away, int Arrived, int Returned,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int QuietMonths = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ReturnRemainder = 0);
public sealed record MigrationState(DateOnly Month, ImmutableArray<RegionalMigration> Regions, ImmutableArray<MigrationFlow> Flows,
    ImmutableArray<RefugeeGroup>? Refugees = null, ImmutableDictionary<string, long>? AdmissionLimits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableDictionary<string, int>? MonthlyReturnLimits = null);
