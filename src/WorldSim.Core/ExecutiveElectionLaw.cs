namespace WorldSim.Core;

public sealed record ExecutiveElectionLaw(string Office, int TermYears, int MaximumConsecutiveTerms,
    DateOnly PreviousElection, DateOnly FirstElection, DateOnly FirstInauguration,
    DayOfWeek PollingWeekday, int PollingWeek, ExecutiveOfficeholder OpeningOfficeholder,
    string LawSource, string PollingSource, string ElectionSource, string OfficeholderSource, int PollingStartDay = 1,
    bool ProjectByAnniversary = false, bool LifetimeLimit = false, IReadOnlyList<ExecutiveElectionAmendment>? Amendments = null,
    int? RunoffDelayDays = null, bool Estimated = false)
{
    public ExecutiveElectionRules RulesFor(DateOnly knownOn, DateOnly election)
    {
        var rules = new ExecutiveElectionRules(TermYears, MaximumConsecutiveTerms, LifetimeLimit,
            new(FirstInauguration.Month, FirstInauguration.Day));
        foreach (var amendment in Amendments ?? [])
        {
            if (amendment.EffectiveDate > knownOn) break;
            if (amendment.ElectionsFrom > election) continue;
            rules = rules with
            {
                TermYears = amendment.TermYears ?? rules.TermYears,
                MaximumTerms = amendment.MaximumConsecutiveTerms ?? rules.MaximumTerms,
                Inauguration = amendment.Inauguration ?? rules.Inauguration,
            };
        }
        return rules;
    }
}

public sealed record ExecutiveElectionAmendment(DateOnly EffectiveDate, string Source, string Description,
    int? TermYears = null, int? MaximumConsecutiveTerms = null, ExecutiveInauguration? Inauguration = null,
    DateOnly? ElectionsFrom = null, bool AppliesToSittingTerm = false);

public readonly record struct ExecutiveInauguration(int Month, int Day);

public readonly record struct ExecutiveElectionRules(int TermYears, int MaximumTerms, bool LifetimeLimit,
    ExecutiveInauguration Inauguration)
{
    public bool CanStand(ExecutiveCycle cycle, string? name)
    {
        var terms = name == cycle.Officeholder.Name ? cycle.Officeholder.ConsecutiveTerms : 0;
        if (LifetimeLimit && name is not null) terms += cycle.EarlierTerms?.GetValueOrDefault(name) ?? 0;
        return terms < MaximumTerms;
    }
}

public sealed record ExecutiveOfficeholder(string? Name, DateOnly TermStarted, int ConsecutiveTerms, string? PartyId = null, string? Party = null,
    bool Acting = false);

public sealed record ExecutiveCycle(ExecutiveOfficeholder Officeholder, DateOnly LastElection,
    DateOnly NextElection, ExecutiveTransition? PendingTransition = null,
    IReadOnlyDictionary<string, int>? EarlierTerms = null, int? CurrentTermYears = null, ExecutiveRunoff? Runoff = null,
    IReadOnlyList<string>? DeceasedOfficeholders = null, PresidentialResult? Result = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DelegationVote? Delegation { get; init; }
}

public sealed record DelegationVote(DateOnly Next, DateOnly Inauguration, ElectionCandidate[] Finalists, int TermYears);

public sealed record ExecutiveRunoff(DateOnly Poll, DateOnly FirstRound, ElectionCandidate First, ElectionCandidate Second,
    double FirstShare, double SecondShare);

public sealed record ExecutiveTransition(DateOnly Inauguration, bool IncumbentReelected, ElectionCandidate? Winner = null,
    int? TermYears = null);
