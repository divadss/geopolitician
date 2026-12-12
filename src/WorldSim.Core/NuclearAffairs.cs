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

public sealed record NuclearAffairs(ImmutableDictionary<string, NuclearPosition> Countries,
    ImmutableArray<DiplomaticCrisis> Crises, ImmutableArray<CivilEmergency> Emergencies,
    DateOnly? SettledMonth = null, double MarketShock = 0, string? MarketCause = null);
