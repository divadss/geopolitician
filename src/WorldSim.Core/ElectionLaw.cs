namespace WorldSim.Core;

public sealed record ElectionLaw(string Chamber, int TermYears, DateOnly PreviousElection, DateOnly FirstElection,
    DayOfWeek PollingWeekday, int PollingWeek, string? LawSource, string? ElectionSource,
    IReadOnlyList<ElectionLawAmendment>? Amendments = null, int PollingStartDay = 1, bool FormsGovernment = true,
    int? PollingMonth = null, bool TermIsMaximum = false,
    ElectionSchedule? SharedSchedule = null, bool HasObservedFirstPoll = true,
    IReadOnlyList<DateOnly>? ObservedFollowingPolls = null)
{
    public DateOnly? NextObservedPoll(DateOnly lastPoll)
    {
        var previous = FirstElection;
        foreach (var poll in ObservedFollowingPolls ?? [])
        {
            if (previous == lastPoll) return poll;
            previous = poll;
        }
        return null;
    }

    public bool IsObservedPoll(DateOnly lastPoll, DateOnly nextPoll) =>
        (HasObservedFirstPoll && lastPoll == PreviousElection && nextPoll == FirstElection) ||
        NextObservedPoll(lastPoll) == nextPoll;
}

public sealed record ElectionSchedule(int TermYears, bool FormsGovernment, bool TermIsMaximum = false,
    bool TermIsEstimated = false, bool RenewsInParts = false, int? PollingMonth = null,
    DayOfWeek PollingWeekday = DayOfWeek.Sunday, int PollingWeek = 1);

public sealed record ElectionLawAmendment(DateOnly EffectiveDate, int TermYears, bool AppliesToSittingTerm = true,
    int? PollingMonth = null, int? PollingWeek = null);

public sealed record ElectionCycle(DateOnly LastElection, int TermYears, DateOnly? EarlyElectionCalledOn = null,
    DateOnly? RerunOrderedOn = null, DateOnly? ReviewOn = null, DateOnly? SuspendedOn = null);
