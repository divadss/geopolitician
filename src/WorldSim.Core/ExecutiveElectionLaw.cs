namespace WorldSim.Core;

public sealed record ExecutiveElectionLaw(string Office, int TermYears, int MaximumConsecutiveTerms,
    DateOnly PreviousElection, DateOnly FirstElection, DateOnly FirstInauguration,
    DayOfWeek PollingWeekday, int PollingWeek, ExecutiveOfficeholder OpeningOfficeholder,
    string LawSource, string PollingSource, string ElectionSource, string OfficeholderSource, int PollingStartDay = 1,
    bool ProjectByAnniversary = false, bool LifetimeLimit = false, IReadOnlyList<ExecutiveElectionAmendment>? Amendments = null,
    int? RunoffDelayDays = null, bool Estimated = false)
{
    public OpeningPoll? Notice { get; init; }
    public int? PollingMonth { get; init; }
    public PollingWindow? Window { get; init; }
    public PresidentialRule? Voting { get; init; }
    public int Interval { get; init; } = 1;
    public bool Nonpartisan { get; init; }
    public OpeningTransfer? Transfer { get; init; }
    public ExecutiveRunoff? OpeningRunoff { get; init; }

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
    DateOnly? ElectionsFrom = null, bool AppliesToSittingTerm = false, DateOnly? AdoptedOn = null);

public readonly record struct ExecutiveInauguration(int Month, int Day);

public readonly record struct ExecutiveElectionRules(int TermYears, int MaximumTerms, bool LifetimeLimit,
    ExecutiveInauguration Inauguration)
{
    public bool CanStand(ExecutiveCycle cycle, string? name)
    {
        if (name != null && MaximumTerms != int.MaxValue &&
            cycle.Waiting?.GetValueOrDefault(name) > 0) return false;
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

    // Only a completed ballot can establish that no other ticket stood.
    // Unknown opening results and older saves carry no such finding.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unopposed { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? Waiting { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RejectedNominee { get; init; }
}

public sealed record DelegationVote(DateOnly Next, DateOnly Inauguration, ElectionCandidate[] Finalists, int TermYears);

public sealed record ExecutiveRunoff(DateOnly Poll, DateOnly FirstRound, ElectionCandidate First, ElectionCandidate Second,
    double FirstShare, double SecondShare)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int Repetitions { get; init; }
}

public sealed record ExecutiveTransition(DateOnly Inauguration, bool IncumbentReelected, ElectionCandidate? Winner = null,
    int? TermYears = null);
