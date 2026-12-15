using System.Collections.Immutable;

namespace WorldSim.Core;

// Public positions and recorded civilian consequences only. Historical catalogs remain unchanged.
public sealed record TreatyParticipation(string Id, string Name, string Status, DateOnly? ChangedOn = null);

public sealed record NuclearPosition(string CountryId, string Posture, double Concern, double DisarmamentSupport,
    double AssuranceConfidence, double ApprovalChange, bool Demonstrations, ImmutableArray<TreatyParticipation> Treaties,
    int GovernmentTerm, double PolicySpending = 0, DateOnly? LastDecision = null, double ReliefContribution = 0);

public sealed record DiplomaticCrisis(string DisputeId, string EventId, DateOnly OpenedOn, string Response,
    DateOnly? ResolvedOn = null);

public sealed record CivilEmergency(string RegionId, string CountryId, string CauseId, DateOnly On, double Burden,
    long LastMonthReliefTreatments = 0);

// A published humanitarian report links both societies to one episode.
// The order of the countries carries no attribution.
public sealed record NuclearCrisisReport(string EventId, string DisputeId, DateOnly WarSince, DateOnly On,
    string CountryA, string CountryB, bool DiplomaticAlert = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? UsedBy = null)
{
    public bool Concerns(string country) => country == CountryA || country == CountryB;
    public double CarePressure(DateOnly date)
    {
        if (date < On) return 0;
        var months = (date.Year - On.Year) * 12 + date.Month - On.Month;
        return DiplomaticAlert ? (months == 0 ? .005 : 0) : .10 * Math.Max(0, 1 - months / 12d);
    }
}

public sealed record NuclearAffairs(ImmutableDictionary<string, NuclearPosition> Countries,
    ImmutableArray<DiplomaticCrisis> Crises, ImmutableArray<CivilEmergency> Emergencies,
    DateOnly? SettledMonth = null, double MarketShock = 0, string? MarketCause = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<NuclearCrisisReport>? Reports = null);
