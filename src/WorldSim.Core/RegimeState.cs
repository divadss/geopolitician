using System.Collections.Immutable;

namespace WorldSim.Core;

// The franchise, the constitution and the current holder of power are separate facts.
// Never persist individual names in the constitutional record.
public sealed record ElectionSettlement(int TermYears, int HeadYears, int TermLimit, ElectoralAct Ballot);
public sealed record PresidentialMandate(string Party, DateOnly Since, DateOnly Next, int Terms, bool Acting = false);
public sealed record IndirectMandate(string? Party, DateOnly Since, DateOnly Next, int Votes, int Round, bool Acting = false);
public sealed record RegimeChange(DateOnly Date, string Reason, string Level, string Form, string Authority);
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

    public CollectivePresidency? College { get; init; }
    public CandidateReview? Vetting { get; init; }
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
    public double SecurityLoyalty { get; init; } = 60;
    public double Protest { get; init; }
    public double Organization { get; init; }
    public int StrikeMonths { get; init; }
    public int MobilizedMonths { get; init; }
    public int CalmMonths { get; init; }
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
    public int EmergencyMonths { get; init; }
    public int Cooldown { get; init; }
    public string? Candidate { get; init; }
    public int CandidateMonths { get; init; }
    public int ReformMonths { get; init; }
    public string? Programme { get; init; }
    public int PartyTerms { get; init; }
    public string? GoverningParty { get; init; }
    public bool NewConstitution { get; init; }
    public DateOnly? LastRevolt { get; init; }
    public DateOnly? LastCoup { get; init; }
    public DateOnly? LastFraud { get; init; }
    public DateOnly? LastConvention { get; init; }
    public ImmutableArray<RegimeChange> History { get; init; } = [];
    // The contest is cleared on transfer. Only a dated takeover counts, including
    // a second coup inside a junta. Failed attempts never set LastCoup.
    public static bool TookPower(CountryState country, DateOnly on) =>
        country.Institutions?.Government?.LastCoup == on;

    public bool Suspended => Authority is Junta or Interim or Occupation or Collapse;

    // A provisional administration formed during the same transition can
    // honour a standing agreement to seat nonpartisan delegates. A takeover,
    // occupation or replacement charter breaks that continuity.
    public bool PermitsDelegateAssembly(CountryDefinition country) =>
        Authority is Collapse or Interim && Charter is { Fragmented: true, Executive: ExecutiveModel.Transitional, Head: HeadSelection.Appointment } &&
        country.ElectionLaw is null && country.Assembly is { ConvenesOn: { } opens, Opening.Cabinet: null } assembly &&
        (Authority == Interim || opens >= Since) && LastCoup == null && LastRevolt == null &&
        History.All(change => change.Authority == Collapse || change.Authority == Authority) &&
        assembly.Opening.Seats.Count > 0 && assembly.Opening.Seats.Keys.All(id =>
            assembly.Parties.TryGetValue(id, out var party) && party.Unaffiliated);

    public bool Military => Authority is Junta or "Military government";
    public bool Democracy => Level is Electoral or Liberal;
    public bool Monarchy => Form is "Monarchy" or "Constitutional monarchy" or "Principality" or "Co-principality" or "Elective monarchy";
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
