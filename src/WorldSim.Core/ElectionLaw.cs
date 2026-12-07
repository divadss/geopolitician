namespace WorldSim.Core;

public sealed record ElectionLaw(string Chamber, int TermYears, DateOnly PreviousElection, DateOnly FirstElection,
    DayOfWeek PollingWeekday, int PollingWeek, string LawSource, string ElectionSource,
    IReadOnlyList<ElectionLawAmendment>? Amendments = null, int PollingStartDay = 1, bool FormsGovernment = true,
    int? PollingMonth = null, bool TermIsMaximum = false);

public sealed record ElectionLawAmendment(DateOnly EffectiveDate, int TermYears);

public sealed record ElectionCycle(DateOnly LastElection, int TermYears);
