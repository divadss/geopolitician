using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record SafetyCalibration(double Property, double Violence, double Fraud, double Corruption,
    double Reporting, double Recording, double PoliceFtePer100k, double CourtCasesPer100k,
    double? IntentionalHomicideVictimsPer100k = null);

public sealed record CrimeMonth(string Category, long Incidents, long Reports, long Recorded, double Risk);

public sealed record CaseCohort(DateOnly Month, long Intake, long Open, long Cleared);

public sealed record SafetyMonth(DateOnly Month, DateOnly Published, ImmutableArray<CrimeMonth> Crime,
    double PoliceFte, long PoliceCapacity, long PoliceClosed, long PoliceCleared, long PoliceOpen, long CourtReferred,
    long CourtClosed, long CourtOpen, double PoliceTrust, double CourtTrust, double SenseOfSafety,
    double Reporting, double Recording, long? CohortIntake, long? CohortCleared, double Funding,
    long CourtOtherIntake = 0, long CourtCapacity = 0, long CourtConvictions = 0, long CourtAcceptedReferrals = 0,
    long? Population = null, long? IntentionalHomicideVictims = null);

public sealed record SafetyState(double PoliceFte, double PoliceTrust, double CourtTrust, double SenseOfSafety,
    double Reporting, long OlderPoliceCases, long OpenCourtCases, long PendingReferrals,
    ImmutableArray<CaseCohort> PoliceCohorts, ImmutableArray<SafetyMonth> Months,
    ImmutableArray<CivicIssue> Issues, double ReportingReform = 0);

public sealed record CivicInput(string Id, string RegionId, DateOnly Date, string Kind, string Topic,
    string? ConfirmedCause = null, int PlannedHours = 0, int OtherAbsences = 0, int InterruptedHours = 0, int Overlap = 0);

public sealed record CivicEpisode(DateOnly Date, string Kind, string Detail, string? CauseId = null,
    int InterruptedHours = 0, int? LowAttendance = null, int? HighAttendance = null);

public sealed record CivicIssue(string Id, string RegionId, string Request, string Authority, string Status, DateOnly ReviewOn,
    ImmutableArray<CivicEpisode> Timeline, double CommittedFunding = 0, double FulfilledFunding = 0);
