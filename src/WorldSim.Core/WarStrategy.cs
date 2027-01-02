using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record ImposedGovernment(string Sponsor, string Kind, DateOnly Since, string Episode, int Term);

// Per-episode observations and adopted positions. Progress is a percentage of the stated objective.
public sealed record WarObjective(string Goal, string? Region, double Priority, double Progress)
{
    // The mandate stays fixed while Region follows the current operational focus.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Targets { get; init; }
    public int StartDays { get; init; }
    public int StartSeaDays { get; init; }
    public double StartWeakening { get; init; }
    public double StartControl { get; init; }
}
public sealed record EntryConditions(int Personnel, double Output, double EnemyStrength, double EnemyOutput,
    string? EnemyRegime, double DebtRatio, int Allies);
[Flags]
public enum WarCharacter
{
    None = 0, Border = 1, Intervention = 2, Territorial = 4, Attrition = 8, Manoeuvre = 16,
    Entrenched = 32, Asymmetric = 64, Ideological = 128, Existential = 256, Total = 512
}

public sealed partial record WarMandate(string Country, string Side, DateOnly Joined, EntryConditions Entry,
    int Term, string? Regime, WarObjective Primary, WarObjective Secondary, double Support,
    double Exhaustion = 0, double Perceived = 0, double Optimism = 0, double Radicalization = 0,
    double PrestigeCost = 0, double Minimum = 50, double Willingness = 0, int StalledMonths = 0,
    long Killed = 0, long Wounded = 0, long CivilDeaths = 0, double CostUsd = 0,
    string Position = "Mobilization", int Revisions = 0, DateOnly? Left = null, double BestProgress = 0, bool OpenToPeace = false,
    long NavyDeaths = 0, long AirDeaths = 0, int ShipsSunk = 0, int ShipsDamaged = 0, int AircraftLost = 0,
    long TransportDeaths = 0, long NonCombatDeaths = 0, long DiedOfWounds = 0, long BaseDeaths = 0,
    double Threat = 0, double Propaganda = 0, double WarEconomy = 0, double OfficerShortage = 0,
    long OccupationDeaths = 0, long MarchDeaths = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DeploymentConsent? Consent { get; init; }
    // Null in saves that only counted front-days for the war as a whole.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? GroundDays { get; init; }
    public DateOnly? ContinueUntil { get; init; }
    public double MilitaryStrain { get; init; }
    public double EconomicStrain { get; init; }
    public int LowSupportMonths { get; init; }
    public double PoliticalStrain { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? OrderedByTerm { get; init; }
    // A cabinet instruction for this member and this episode only. Null keeps the ordinary simulation.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PeaceMode { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CampaignLimits? Limits { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StaffReport? Briefing { get; init; }
}
public sealed record SettlementBid(DateOnly On, string Author, double ShareA, bool Observers,
    double ReparationsUsd, string? Payer, string Response);
public sealed record WarStrategy(DateOnly Reviewed, ImmutableArray<WarMandate> Members,
    ImmutableArray<SettlementBid> Bids, bool Accepted = false, double Disagreement = 0,
    DateOnly? FrozenSince = null, int Reopenings = 0, DateOnly? AcceptedOn = null, string? Scale = null,
    WarCharacter Character = WarCharacter.None);

// Deaths from wounds are attributed to the month and front of the injury.
// Missing and captured are new reports, not the current stock after exchanges.
public sealed record FrontMonth(DateOnly Month, string Battle, string Region, int Days = 0,
    long PersonDays = 0, int Peak = 0, long ContactHours = 0, int OffensiveDays = 0,
    long Killed = 0, long Wounded = 0, long Minor = 0, long Critical = 0, long Missing = 0,
    long Captured = 0, long DiedOfWounds = 0, long CrewCases = 0, long ShellingDeaths = 0, long CrewDeaths = 0,
    int QuietDays = 0);
