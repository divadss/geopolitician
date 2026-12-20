using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record GeopoliticalState(DateOnly ReviewedOn, ImmutableArray<ForeignPolicy> Policies,
    ImmutableArray<RegionalRivalry> Rivalries)
{
    public ImmutableArray<RegionalIncident> Incidents { get; init; } = [];
    public ImmutableArray<ArmedOrganization> Organizations { get; init; } = [];
    public ImmutableArray<ProtectionCrisis> Protection { get; init; } = [];
    public ImmutableArray<LocalDispute> Areas { get; init; } = [];
}

public sealed record ForeignPolicy(string Country, double Revisionism, double Orientation, bool MajorPower,
    string? Partner, double Influence);

// Directional. Durations count consecutive monthly reviews, never future decisions.
public sealed record RegionalRivalry(string Actor, string Target, string? Region, double Claim,
    double MinorityGrievance, double BaseValue, double AccessLoss, double AlliancePressure,
    double Realignment, double Pressure, int HybridMonths, bool Exposed, bool Sponsoring);

public sealed record HistoricalInterest(string Actor, string Region, double Claim, double Community = 0,
    double Language = 0, double Memory = 0)
{
    // Relative historical salience, not legal title. Cultural ties can exist with no active claim.
    public static readonly ImmutableArray<HistoricalInterest> World2000 =
    [
        new("RUS", "UA-43", 0, .58, .77, .70), new("RUS", "UA-40", 0, .72, .91, .70),
        new("RUS", "UA-14", 0, .38, .75, .32), new("RUS", "UA-09", 0, .39, .69, .32),
        new("RUS", "GE-AB", 0), new("TUR", "CYN", 0),
        new("PAK", "IN-JK", .95), new("PAK", "IN-LA", .55),
        new("IND", "PK-JK", .95), new("IND", "PK-GB", .80),
        new("CHN", "IN-AR", .75), new("CHN", "TWN", 1),
        new("VEN", "GY-BA", .75), new("VEN", "GY-CU", .75), new("VEN", "GY-PM", .75),
        new("GTM", "BZ-TOL", .55), new("MAR", "ES-CE", .65), new("MAR", "ES-ML", .65),
        new("SOM", "ET-SO", .35, .9, .9, .62)
    ];
}
