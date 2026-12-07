namespace WorldSim.Core;

public sealed record ElectionLaw(string Chamber, int TermYears, DateOnly PreviousElection, DateOnly FirstElection,
    DayOfWeek PollingWeekday, int PollingWeek, string LawSource, string ElectionSource,
    IReadOnlyList<ElectionLawAmendment>? Amendments = null);

public sealed record ElectionLawAmendment(DateOnly EffectiveDate, int TermYears);

public sealed record ElectionCycle(DateOnly LastElection, int TermYears);
