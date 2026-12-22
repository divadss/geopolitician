using System.Collections.Immutable;

namespace WorldSim.Core;

// Simulated regional accounts. No site coordinates. Costs in millions of USD.
public sealed record StationChange(DateOnly Date, string Status, int Personnel);
public sealed record Station(string Id, string Country, string Region, string Host, MilitaryBranch Branch,
    int Capacity, int Permanent, int Temporary, double Condition, string Status, bool Shared,
    double OperationsUsd, double ConstructionUsd, int CivilJobs, double PublicSupport, ImmutableArray<StationChange> History);
public sealed record StationAgreement(string Guest, string Host, string Region, DateOnly From, DateOnly Until,
    string Basis, string? Government, double Support, double FeeUsd, DateOnly? Ended = null, string? Reason = null);
public sealed record Posting(string Formation, string Region, DateOnly Since, int Personnel);
public sealed record StationRegister(ImmutableArray<Station> Sites, ImmutableArray<StationAgreement> Agreements,
    ImmutableArray<Posting> Postings, bool InlandPortsAssigned = false);

public sealed record ConflictMonth(DateOnly Date, int Days, int FrontDays, int Intensity, string Phase, double CostUsd);
public sealed record PoliticalFaction(string Name, double Support, double Consent);
public sealed record Settlement(string Terms, bool Autonomy, bool Observers, double Recognition,
    string? Payer, double ReparationsUsd, double PaidUsd = 0);
public sealed record LandingSite(string Region, bool Harbour, string? PortObjective, int WorkDays = 0)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Pier => !Harbour && WorkDays >= 12;
}

public sealed record OverseasCampaign(string Id, string Defender, ImmutableArray<string> Initiators,
    ImmutableArray<string> Allies, ImmutableArray<string> Engaged, int MaritimeDays = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LandingSite? Site { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PortBattle { get; init; }
    public string? LandingBattle { get; init; }
    public string? Destination { get; init; }
    public string? StagingCountry { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? StagingRegion { get; init; }
    public string? Operation { get; init; }
    public int AirDays { get; init; }
    public int LandingDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OverseasTheatre? Theatre { get; init; }
}

// The balance is signed from the initiating coalition's perspective.
public sealed record OverseasTheatre(string Coast, double SeaBalance = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PriorLandingDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AuthorizedBy { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? ReadyOn { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Preparation { get; init; }
}
public sealed record ConflictHistory(DateOnly? FirstContact, DateOnly? LastContact, string Phase, int Days,
    int FrontDays, int Intensity, int Rounds, double ConsentA, double ConsentB, double Grievance,
    ImmutableArray<PoliticalFaction> Factions, ImmutableArray<ConflictMonth> Timeline,
    long ServiceDeaths = 0, long CivilDeaths = 0, long Injured = 0, long Displaced = 0, double CostUsd = 0,
    Settlement? Agreement = null, int Pauses = 0, int Resumptions = 0, int QuietDays = 0, double CapitalLossUsd = 0,
    int SeaContactDays = 0, DateOnly? LastSeaContact = null, ImmutableArray<string>? Participants = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WarStrategy? Strategy { get; init; }
    public long IndirectDeaths { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<FrontMonth>? FrontMonths { get; init; }
}
public sealed record SocialBurden(double Trauma, double Protests, double Informality, double Recovery,
    int Missing, int Captive, int Disabled, long IndirectDeaths, double AidUsd, double ReparationsUsd,
    double HostFeesUsd, double EmergencyDebtUsd);
