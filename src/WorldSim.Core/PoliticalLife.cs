using System.Collections.Immutable;

namespace WorldSim.Core;

// Factual starting conditions, discarded as political control changes.
public sealed record OrganizedOpposition(string Incumbent, string Movement, double Control, double Recognition);
public sealed record OpeningAuthority(string Regime, string Pillar, OrganizedOpposition? Opposition = null,
    ImmutableArray<AuthorityBloc>? Groups = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProvisionalTerm? Transition { get; init; }
}

public sealed record PartyEstimate(double? Market = null, double? Progress = null, double? Welfare = null,
    double? Openness = null, double? Devolution = null, double? Liberties = null, double? Secularism = null,
    double? Votes = null, bool Inferred = false);

// Scores and vote shares are percentage points. Only completed observations are retained.
public sealed record PresidentialPact(string President, ImmutableArray<string> Partners, int Seats,
    int Majority, int MinorityMonths, double Pressure, bool Crisis);

public sealed record PoliticalLife(DateOnly AsOf, PoliticalSystem System, PowerBalance Power,
    ImmutableArray<PoliticalParty> Parties, ImmutableArray<Constituency> Regions, ImmutableArray<Electorate> Groups,
    ImmutableArray<Minister> Ministers, ImmutableArray<Bill> Bills, ImmutableArray<PoliticalRecord> History,
    IReadOnlyDictionary<string, int>? Senate, double Memory, double Trust, double Services, double Transfers,
    double Payroll, double Turnout, string Agreement, string Issue, int Term, PartySystem? PartiesDetail = null,
    FederalCongress? Congress = null)
{
    [global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GovernmentDirection? Direction { get; init; }
    [global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PresidentialPact? PresidentialPact { get; init; }
    [global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool DefenseMandate { get; init; }

    // Older appointments store the party key, ordinary cabinet reports store
    // the affiliation. Do not infer a party from a minister's personal name.
    public PoliticalParty? MinistryParty(Minister minister)
    {
        PoliticalParty? label = null;
        foreach (var party in Parties)
        {
            if (party.Id == minister.Party) return party;
            if (party.Name == minister.Party) label = party;
        }
        return label;
    }

    public CountryDefinition WithParties(CountryDefinition definition)
    {
        if (definition.Assembly is not { } chamber) return definition;
        var parties = chamber.Parties.ToDictionary(StringComparer.Ordinal);
        foreach (var party in Parties)
            parties[party.Id] = new(party.Name, party.Family, Platform:
                new(DateOnly.MinValue, DateOnly.MaxValue, party.Program.Market, party.Program.Progress));
        if (Power.CharterAdopted is { } adopted)
            definition = definition with
            {
                ElectionLaw = new("National Assembly", 5, adopted, adopted.AddMonths(3), DayOfWeek.Monday, 4,
                    null, null, HasObservedFirstPoll: false)
            };
        return definition with { Assembly = chamber with { Parties = parties } };
    }
}

public sealed record PoliticalSystem(string Method, double Threshold, int UpperSeats, bool Preferential)
{
    public ElectoralAct? Act { get; init; }
}
public sealed record Manifesto(double Market, double Taxes, double Welfare, double Progress, double Migration,
    double Openness, double Integration, double Environment, double Devolution, double Liberties,
    double Secularism, double Defence)
{
    // Desired scope of compulsory government, independent of social and market freedoms.
    public double StateScope { get; init; } = Math.Clamp(.4 * Welfare + .3 * Taxes + .3 * Defence, 25, 95);

    public double Distance(Manifesto other) => new PolicyPosition(Market, Taxes, Welfare, Progress, Migration, Openness,
        Integration, Environment, Devolution, Liberties, Secularism, Defence, StateScope).Distance(other);
}

// An ephemeral voter profile. The monthly survey evaluates one per
// cohort and region without allocating a persistent party manifesto.
public readonly record struct PolicyPosition(double Market, double Taxes, double Welfare, double Progress,
    double Migration, double Openness, double Integration, double Environment, double Devolution, double Liberties,
    double Secularism, double Defence, double StateScope)
{
    public double Distance(Manifesto other) =>
        (Math.Abs(Market - other.Market) + Math.Abs(Taxes - other.Taxes) + Math.Abs(Welfare - other.Welfare)
        + Math.Abs(Progress - other.Progress) + Math.Abs(Migration - other.Migration) + Math.Abs(Openness - other.Openness)
        + Math.Abs(Integration - other.Integration) + Math.Abs(Environment - other.Environment)
        + Math.Abs(Devolution - other.Devolution) + Math.Abs(Liberties - other.Liberties)
        + Math.Abs(StateScope - other.StateScope)
        + Math.Abs(Secularism - other.Secularism) + Math.Abs(Defence - other.Defence)) / 13;
}

public sealed record FoundingBranch(string Id, string Name, int? Family, Manifesto Program, double Support);

public sealed record Politician(string Name, int Age, double Health, double Experience, double Ambition, double Appeal);
public sealed record PoliticalParty(string Id, string Name, int? Family, Manifesto Program, Politician Leader,
    double Base, double Support, double Poll, double Campaign, double Credibility, double Cohesion, double ReformWing,
    double Loyalty, double Official, bool Admitted, double PreferenceVotes = 0, PartyOrganization? Organization = null);
public sealed record PowerBloc(string Name, double Influence, double Loyalty, double Cohesion, double Ambition, string Ally);
// Shares in [0,1]. Capture is an informal constraint, independent of formal
// regime and constitutional rights. Months count sustained concentration.
public sealed record InterestBalance(double LiquidShare, double Market, double Donations, double Business,
    double Labour, double Safeguards, double Capture, int Months)
{
    public bool Oligarchic => Months >= 12;
}

public sealed record PowerBalance(string Regime, string Pillar, double Legitimacy, double Loyalty, double Stability,
    double MediaControl, double Patronage, double Corruption, double Approval, double Declared, double Competition,
    ImmutableArray<PowerBloc> Blocs, string Lobby, Politician Leader, int CrisisMonths, double ReformPressure, SuccessionContest? Contest = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int CharterMonths { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double StabilityShift { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ReformShift { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public InterestBalance? Interests { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? CharterAdopted { get; init; }
}
public sealed record Constituency(string Id, string Name, long Eligible, double Turnout, double Authority,
    ImmutableArray<double> Support, string? Council, string? Mayor, double Undecided = 0, IReadOnlyList<double>? Branches = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? LocalSupport { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LocalMandate? RegionalVote { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LocalMandate? MunicipalVote { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SharedCouncil { get; init; }
}
public sealed record Electorate(string Name, double Share, double Approval, string Preference, double Participation = 0, double Undecided = 0);
public sealed record Minister(string Office, string Party, string Name, double Skill, double Integrity)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Community { get; init; }
}
public sealed record PublicVote(string Kind, DateOnly Deadline, long Signatures = 0, double? CantonsYes = null, double? CantonsTotal = null)
{
    public int? Required { get; init; }
    public double? Quorum { get; init; }
    public double? Turnout { get; init; }
    public bool? DoubleMajority { get; init; }
}
public sealed record Bill(string Title, DateOnly Proposed, DateOnly? Decided, int Yes, int Total, string Status,
    double Implementation, double? Referendum = null, int? UpperYes = null, string? Sponsor = null, string? Amendment = null,
    IReadOnlyDictionary<string, int>? Division = null, double Direction = 1,
    bool? Assent = null, int? DelegationsYes = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CommunityReview { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Review { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PublicVote? PublicVote { get; init; }
}
public sealed record PoliticalRecord(DateOnly Date, string Kind, string Detail);
