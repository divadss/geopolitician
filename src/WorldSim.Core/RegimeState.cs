using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// The franchise, the constitution and the current holder of power are separate facts.
// Never persist individual names in the constitutional record.
public readonly record struct RegimeWindow(uint Shifts, string ClosingLevel);
public enum InterventionOrigin { Unknown, Command, Dissidents, Security }
public readonly record struct InterventionHistory(DateOnly Latest, DateOnly? Previous = null, DateOnly? Earlier = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public InterventionOrigin Origin { get; init; }
}

// A petition concerns the rules in force when it was filed. Later changes
// to the commission cannot enlarge the scope of the judgment.
public sealed record ElectoralPetition(DateOnly Filed, DateOnly Hearing, double Bias, string? Cabinet);

// Actual changes while a constitutional programme is still under review.
// The law and its implementation can start, and saturate, at different levels.
public readonly record struct ReformDelta(double Competition, double Liberties, double Checks, double Civilian);
public sealed record PendingReform(string? Sponsor, bool Opening, ReformDelta Law, ReformDelta Practice,
    double Bias, string? Ban, bool TermLimitsLifted)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? Hearing { get; init; }
}

// Only the interrupted electoral settlement can be submitted for renewal.
// Neither vote totals nor the identities of officeholders survive a takeover.
public sealed record InterruptedCharter(DateOnly SuspendedOn, DateOnly Expires, ElectionSettlement Elections,
    OpeningRights Rights, double Bias, bool UnlimitedTerms, string? Ban);

public sealed record ElectionSettlement(int TermYears, int HeadYears, int TermLimit, ElectoralAct Ballot)
{
    // A later territorial amendment must not restart or cancel the inaugural term.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? FoundingCharter { get; init; }
}
public sealed record PresidentialMandate(string Party, DateOnly Since, DateOnly Next, int Terms, bool Acting = false)
{
    // Only a completed ballot can establish that no other ticket stood.
    // Unknown opening results and older saves carry no such finding.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unopposed { get; init; }
}
public sealed record IndirectMandate(string? Party, DateOnly Since, DateOnly Next, int Votes, int Round, bool Acting = false)
{
    public int Terms { get; init; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastPoll { get; init; }
}
public sealed record CharterDecision(DateOnly Date, StateStructure Previous, StateStructure Proposed,
    bool Amendment, int Yes, int Delegates, bool Passed, double? Support, double? Turnout,
    double? Quorum, double? Assenting, double? Regions)
{
    public string? Objection { get; init; }
}
public sealed record RegimeChange(DateOnly Date, string Reason, string Level, string Form, string Authority)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CouncilAgreement? CouncilVote { get; init; }
}
public sealed record RegimeState(DateOnly Reviewed, DateOnly Since, string Level, string Form, string System,
    string Authority, double Offset, double ArmyLoyalty, double OfficerAmbition, double Resilience)
{
    public const string Closed = "Closed autocracy";
    public const string Restricted = "Electoral autocracy";
    public const string Electoral = "Electoral democracy";
    public const string Liberal = "Liberal democracy";
    public const string Junta = "Military junta";
    public const string Interim = "Provisional government";
    public const string Occupation = "Occupation administration";
    public const string Collapse = "Fragmented authority";
    public const string Civil = "Civil administration";
    public const string Parliamentary = "Parliamentary system";
    public const string Presidential = "Presidential system";

    public const string Dual = "Semi-presidential system";

    public ImmutableArray<LocalGovernment> Districts { get; init; } = [];
    public CollectivePresidency? College { get; init; }
    public CandidateReview? Vetting { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CandidateReview? Registration { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FoundingApproval { get; init; }
    public ExecutiveCouncil? Committee { get; init; }
    public CrownState? Crown { get; init; }
    public CrownMemory? Restoration { get; init; }
    public LegislativeCrisis? Legislature { get; init; }
    public IndirectMandate? Indirect { get; init; }
    public InstitutionalAuthority? Influence { get; init; }
    public ConstitutionalRules? Charter { get; init; }
    public ElectionSettlement? Elections { get; init; }
    public PresidentialMandate? Presidency { get; init; }
    public int PriorYears { get; init; }
    public int PriorChanges { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegimeWindow? Window { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? CivilianSince { get; init; }
    public double SecurityLoyalty { get; init; } = 60;
    public double Protest { get; init; }
    public double Organization { get; init; }
    public int StrikeMonths { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastStrikeEnd { get; init; }
    public int MobilizedMonths { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProvisionalTerm? TransitionTerm { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BallotAssistance? Polling { get; init; }
    public int CalmMonths { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NegotiationMonths { get; init; }
    public double RivalControl { get; init; }
    public double Recognition { get; init; }
    public string? Rival { get; init; }
    public string? SponsoredParty { get; init; }
    public string? Sponsor { get; init; }
    public string? Exile { get; init; }
    public string? FormerAuthority { get; init; }
    public string? FormerLevel { get; init; }
    public string? ExileHost { get; init; }
    public string? SuppressedParty { get; init; }
    public bool UnlimitedTerms { get; init; }
    public double ElectoralBias { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ElectoralPetition? Petition { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EmergencyDeclaration? Emergency { get; init; }
    public int EmergencyMonths { get; init; }
    public int Cooldown { get; init; }
    public string? Candidate { get; init; }
    public int CandidateMonths { get; init; }
    public int ReformMonths { get; init; }
    public string? Programme { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PendingReform? PendingReform { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterruptedCharter? Interrupted { get; init; }
    public int PartyTerms { get; init; }
    public string? GoverningParty { get; init; }
    public bool NewConstitution { get; init; }
    public DateOnly? LastRevolt { get; init; }
    public DateOnly? LastCoup { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterventionHistory? InterventionAttempts { get; init; }
    public DateOnly? LastFraud { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CharterDecision? LastRatification { get; init; }
    public DateOnly? LastConvention { get; init; }
    public ImmutableArray<RegimeChange> History { get; init; } = [];
    // The contest is cleared on transfer. Only a dated takeover counts, including
    // a second coup inside a junta. Failed attempts never set LastCoup.
    public static bool TookPower(CountryState country, DateOnly on) =>
        country.Institutions?.Government?.LastCoup == on;

    public bool Suspended => Authority is Junta or Interim or Occupation or Collapse;
    // Rights measure how competitive the vote is. An enacted voting law
    // survives a downgrade unless a new authority actually suspends it.
    public bool PermitsElections(CountryState? country = null) =>
        !Suspended && (Level != Closed || (NewConstitution ? Elections != null :
            country?.ElectionCycle != null || country?.ExecutiveCycle != null));

    public bool Military => Authority is Junta or "Military government";
    public bool Democracy => Level is Electoral or Liberal;
    public bool Monarchy => Charter != null ? Charter.Crown != null :
        Form is "Monarchy" or "Constitutional monarchy" or "Principality" or "Co-principality" or "Grand duchy" or "Elective monarchy";
    public static double Index(PoliticalAxes a) => .50 * a.Competition + .28 * a.CivilLiberties + .22 * a.ExecutiveChecks;

    public static string Classification(CountryDefinition country, InstitutionState? state)
    {
        if (state == null) return country.Regime;
        if (!state.HasState) return state.Arrangement ?? "Stateless administration";
        if (state.Government is { } current) return current.Level;
        // Pre-migration saves keep their historical class until the first review.
        return country.Regime;
    }
}
