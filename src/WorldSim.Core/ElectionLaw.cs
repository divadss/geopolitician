namespace WorldSim.Core;

public sealed record ElectionLaw(string Chamber, int TermYears, DateOnly PreviousElection, DateOnly FirstElection,
    DayOfWeek PollingWeekday, int PollingWeek, string? LawSource, string? ElectionSource,
    IReadOnlyList<ElectionLawAmendment>? Amendments = null, int PollingStartDay = 1, bool FormsGovernment = true,
    int? PollingMonth = null, bool TermIsMaximum = false,
    ElectionSchedule? SharedSchedule = null, bool HasObservedFirstPoll = true);

public sealed record ElectionSchedule(int TermYears, bool FormsGovernment, bool TermIsMaximum = false,
    bool TermIsEstimated = false, bool RenewsInParts = false, int? PollingMonth = null,
    DayOfWeek PollingWeekday = DayOfWeek.Sunday, int PollingWeek = 1);

public sealed record ElectionLawAmendment(DateOnly EffectiveDate, int TermYears, bool AppliesToSittingTerm = true,
    int? PollingMonth = null, int? PollingWeek = null);

public sealed record ElectionCycle(DateOnly LastElection, int TermYears);
