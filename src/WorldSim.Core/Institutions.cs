namespace WorldSim.Core;

public sealed record PoliticalAxes(double Competition, double ExecutiveChecks, double CivilLiberties,
    double SocialProgress, double Decentralization, double DirectParticipation, double Secularity, double MarketCoordination,
    double Redistribution, double CivilianControl, double InternationalOpenness, EconomicFreedoms Economic);

public sealed record EconomicFreedoms(double BusinessEntry, double Contracts, double Trade, double PropertyRights, double Choice)
{
    public double Index => (BusinessEntry + Contracts + Trade + PropertyRights + Choice) / 5;
}

public sealed record PoliticalPreferences(double EconomicFreedom, double FamilyChoices, double GenderRoles,
    double PersonalChoices, double SocialChange, double Disagreement)
{
    public double SocialProgress => (FamilyChoices + GenderRoles + PersonalChoices + SocialChange) / 4;
}

public sealed record OwnershipShares(double Private, double Public, double Cooperative, double Common)
{
    public double Total => Private + Public + Cooperative + Common;
}

public sealed record SectorOwnership(OwnershipShares Industry, OwnershipShares Services);

public sealed record ServiceFinancing(double Tax, double Fees, double Voluntary, double Common)
{
    public double Total => Tax + Fees + Voluntary + Common;
}

public sealed record InstitutionRules(string Authority, PoliticalAxes Axes, SectorOwnership Ownership,
    ServiceFinancing Financing, double ProviderChoice)
{
    public const string State = "state";
    public const string Community = "community";
    public const string Contract = "contract";
}

public sealed record InstitutionalProfile(string Form, string Succession, string Legislature, string Executive,
    double Capacity, InstitutionRules Laws, InstitutionRules Practice, PoliticalPreferences Preferences);

public sealed record InstitutionalReform(string Id, string CountryId, DateOnly VoteOn, DateOnly EffectiveOn,
    int TransitionMonths, double RequiredSupport, double MinimumCapacity, double RequiredFunding,
    InstitutionRules? Target = null, IReadOnlyList<string>? SupportingParties = null, double? Decentralization = null,
    string? Title = null, double? VetoOverrideShare = null);

public sealed record InstitutionalTransition(string ReformId, DateOnly EffectiveOn, int TransitionMonths, string? VoteId,
    InstitutionRules Target, InstitutionRules StartingPractice, double Progress = 0, InstitutionRules? PracticeTarget = null);

// A regional charter only delegates powers inside its own territory.
public sealed record ContractReform(DateOnly Started, DateOnly Reviewed, string Stage, double Progress,
    double Opposition, double StartingTax, DateOnly? Poll = null, double? Yes = null, DateOnly? RetryAfter = null,
    DateOnly? MinimalSince = null);

public sealed record InstitutionState(InstitutionRules Laws, InstitutionRules Practice, DateOnly Since,
    InstitutionalTransition? Transition = null, string? LastChangeId = null, string? Arrangement = null,
    string? CandidateArrangement = null, int ArrangementMonths = 0, InstitutionRules? SuspendedPractice = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ContractReform? ContractReform { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, ContractReform>? RegionalContracts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Statutes? Statutes { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RegimeState? Government { get; init; }
    public bool HasState => Practice.Authority == InstitutionRules.State;
    public bool UsesMoney => Practice.Authority != InstitutionRules.Community;
}
