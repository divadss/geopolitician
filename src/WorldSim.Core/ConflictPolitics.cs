using System.Collections.Immutable;

namespace WorldSim.Core;

// The monthly ledger holds observations, never a forecast of the next cabinet decision.
public sealed record ServiceMonth(int Regulars, int Mobilized, int Recruits, int Graduates, int Departures,
    double Professionalism, double Experience, double Morale, double Weariness, double RecoveryBurden,
    string ReserveStatus, double Output, double SpendingShare, int ActiveDays, long Deaths, long Displaced,
    double ExtraCost, double PriceIndex, int Training = 0);

public sealed record ConflictPolitics(string Cause, double Pressure, int Months, string GoalA, string GoalB,
    ImmutableArray<ForeignResponse> Responses, ImmutableArray<ConflictMilestone> Timeline, double RegionalStrain = 0);

public sealed record ForeignResponse(string CountryId, string Partner, string Decision, string Basis, DateOnly On, double Mediation);
public sealed record ConflictMilestone(DateOnly On, string Decision);
