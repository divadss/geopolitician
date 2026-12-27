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
    int? PollingMonth = null, int? PollingWeek = null, DateOnly? AdoptedOn = null);

public sealed record ElectionCycle(DateOnly LastElection, int TermYears, DateOnly? EarlyElectionCalledOn = null,
    DateOnly? RerunOrderedOn = null, DateOnly? ReviewOn = null, DateOnly? SuspendedOn = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastEarlyPoll { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastDissolution { get; init; }

    // Some extraordinary polls fill only the remainder of an ordinary term.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? OrdinaryPoll { get; init; }

    public ElectionCycle Call(DateOnly on, DateOnly ordinary, ConstitutionalRules? rules) => this with
    {
        EarlyElectionCalledOn = on,
        OrdinaryPoll = rules?.Articles?.Limits?.RetainCalendar == true
            ? OrdinaryPoll > on ? OrdinaryPoll : ordinary
            : null
    };

    public static ElectionCycle Renew(ElectionCycle? previous, DateOnly poll, int term, bool review)
    {
        var early = previous is { EarlyElectionCalledOn: not null } ||
            previous is { RerunOrderedOn: not null } && previous.LastEarlyPoll == previous.LastElection;
        return new(poll, term, ReviewOn: review ? poll.AddDays(Math.Min(7, DateOnly.MaxValue.DayNumber - poll.DayNumber)) : null)
        {
            LastDissolution = previous?.EarlyElectionCalledOn ?? previous?.LastDissolution,
            LastEarlyPoll = early ? poll : previous?.LastEarlyPoll,
            OrdinaryPoll = previous?.OrdinaryPoll > poll ? previous.OrdinaryPoll : null
        };
    }
}
