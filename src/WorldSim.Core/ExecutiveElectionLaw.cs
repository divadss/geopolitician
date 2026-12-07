namespace WorldSim.Core;

public sealed record ExecutiveElectionLaw(string Office, int TermYears, int MaximumConsecutiveTerms,
    DateOnly PreviousElection, DateOnly FirstElection, DateOnly FirstInauguration,
    DayOfWeek PollingWeekday, int PollingWeek, ExecutiveOfficeholder OpeningOfficeholder,
    string LawSource, string PollingSource, string ElectionSource, string OfficeholderSource, int PollingStartDay = 1);

public sealed record ExecutiveOfficeholder(string? Name, DateOnly TermStarted, int ConsecutiveTerms);

public sealed record ExecutiveCycle(ExecutiveOfficeholder Officeholder, DateOnly LastElection,
    DateOnly NextElection, ExecutiveTransition? PendingTransition = null);

public sealed record ExecutiveTransition(DateOnly Inauguration, bool IncumbentReelected);
