using System.Collections.Immutable;

namespace WorldSim.Core;

// Simulated regional accounts. No site coordinates. Costs in millions of USD.
public sealed record StationChange(DateOnly Date, string Status, int Personnel);
public sealed record Station(string Id, string Country, string Region, string Host, MilitaryBranch Branch,
    int Capacity, int Permanent, int Temporary, double Condition, string Status, bool Shared,
    double OperationsUsd, double ConstructionUsd, int CivilJobs, double PublicSupport, ImmutableArray<StationChange> History);
public sealed record StationAgreement(string Guest, string Host, string Region, DateOnly From, DateOnly Until,
    string Basis, string? Government, double Support, double FeeUsd, DateOnly? Ended = null, string? Reason = null)
{
    public int Capacity { get; init; } = int.MaxValue;
    public bool Land { get; init; } = true;
    public bool Air { get; init; } = true;
    public bool Naval { get; init; } = true;
    public string? Treaty { get; init; }

    public bool Allows(MilitaryBranch branch, DateOnly date, int personnel = 1) =>
        From <= date && date < Until && Ended == null && Support >= 30 && personnel <= Capacity &&
        (branch == MilitaryBranch.Air ? Air : branch == MilitaryBranch.Navy ? Naval : Land);

    // Independent leases need no pact. A posting granted under one loses
    // access on the day coverage ends, even before the next monthly review.
    internal bool HasAuthority(SecurityState? security, DateOnly date)
    {
        if (Treaty == null) return true;
        foreach (var pact in security?.DefensePacts ?? [])
            if (pact.Id == Treaty && pact.Since <= date && pact.Owes(Guest, Host) && pact.CoversRegion(Region))
                return true;
        return false;
    }

    internal bool Usable(MilitaryBranch branch, DateOnly date, SecurityState security,
        IReadOnlyDictionary<string, string> controllers) =>
        Allows(branch, date) && (branch != MilitaryBranch.Air || Support >= 50) &&
        controllers.GetValueOrDefault(Region, Host) == Host && HasAuthority(security, date) &&
        ArmyFormations.HostAvailable(security, Guest, Host, Region, date);
}
public sealed record Posting(string Formation, string Region, DateOnly Since, int Personnel);
public sealed record StationRegister(ImmutableArray<Station> Sites, ImmutableArray<StationAgreement> Agreements,
    ImmutableArray<Posting> Postings, bool InlandPortsAssigned = false);

public sealed record ConflictMonth(DateOnly Date, int Days, int FrontDays, int Intensity, string Phase, double CostUsd);
public sealed record PoliticalFaction(string Name, double Support, double Consent);
public sealed record Settlement(string Terms, bool Autonomy, bool Observers, double Recognition,
    string? Payer, double ReparationsUsd, double PaidUsd = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? DemilitarizedUntil { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? BufferRegions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Guarantors { get; init; }
}
public sealed record LandingSite(string Region, bool Harbour, string? PortObjective, int WorkDays = 0)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Pier => !Harbour && WorkDays >= 12;
}

// Independent landing orders share the war, maritime contacts and settlement ledger.
public sealed record ExpeditionCommand(string Country, OverseasTheatre Theatre, LandingSite Site,
    string? Battle, int Days)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Dispatch { get; init; }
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
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ExpeditionGroundDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ExpeditionBalance { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public double SeaBalance => Theatre?.SeaBalance ?? ExpeditionBalance;
    public int LandingDays { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OverseasTheatre? Theatre { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<ExpeditionCommand>? Commands { get; init; }

    public bool Owns(string? dispatch) => dispatch != null &&
        (dispatch == Id || Commands?.Any(o => o.Dispatch == dispatch) == true);

    public OverseasCampaign Flank(ExpeditionCommand order) => this with
    {
        Id = order.Dispatch!,
        Initiators = [order.Country],
        Theatre = order.Theatre,
        Site = order.Site,
        LandingBattle = order.Battle,
        LandingDays = order.Days,
        PortBattle = null,
        Commands = null
    };

    public IEnumerable<OverseasCampaign> Operations(string country)
    {
        yield return ForMember(country);
        foreach (var order in Commands ?? [])
            if (order.Country == country && order.Dispatch != null) yield return Flank(order);
    }

    private ExpeditionCommand? MainOrder(string country)
    {
        foreach (var order in Commands ?? [])
            if (order.Country == country && order.Dispatch == null) return order;
        return null;
    }

    // Equivalent to checking Operations(country) for this battle, without
    // copying the coalition roster for every country on every front.
    internal bool HasLanding(string country, string battle)
    {
        // A separate main order still overrides the common landing when
        // its battle is null (the expedition is preparing to sail).
        var main = MainOrder(country);
        if ((main == null ? LandingBattle : main.Battle) == battle) return true;
        foreach (var order in Commands ?? [])
            if (order.Dispatch != null && order.Country == country && order.Battle == battle) return true;
        return false;
    }

    internal OverseasTheatre? TheatreFor(string country) => MainOrder(country)?.Theatre ?? Theatre;

    public OverseasCampaign ForMember(string country)
    {
        if (Commands is not { Length: > 0 }) return this;
        if (MainOrder(country) is { } own)
            return this with
            {
                Initiators = [country],
                Theatre = own.Theatre,
                Site = own.Site,
                LandingBattle = own.Battle,
                LandingDays = own.Days,
                PortBattle = null,
                Commands = null
            };
        return this with { Initiators = [.. Initiators.Where(i => MainOrder(i) == null)], Commands = null };
    }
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
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Constraint { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? Reviewed { get; init; }
}
[Flags]
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ContactKind>))]
public enum ContactKind { None = 0, Ground = 1, Air = 2, Naval = 4, Missile = 8 }

public sealed record ConflictHistory(DateOnly? FirstContact, DateOnly? LastContact, string Phase, int Days,
    int FrontDays, int Intensity, int Rounds, double ConsentA, double ConsentB, double Grievance,
    ImmutableArray<PoliticalFaction> Factions, ImmutableArray<ConflictMonth> Timeline,
    long ServiceDeaths = 0, long CivilDeaths = 0, long Injured = 0, long Displaced = 0, double CostUsd = 0,
    Settlement? Agreement = null, int Pauses = 0, int Resumptions = 0, int QuietDays = 0, double CapitalLossUsd = 0,
    int SeaContactDays = 0, DateOnly? LastSeaContact = null, ImmutableArray<string>? Participants = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WarStrategy? Strategy { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CampaignReview? Operation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ContactKind OpeningActions { get; init; }

    public static bool UnderwayAtOpening(DateOnly? since, DateOnly start, DisputeDefinition? definition) =>
        since <= start && definition is { OngoingAtOpening: true } or { WarSince: not null };

    public long IndirectDeaths { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<FrontMonth>? FrontMonths { get; init; }
}
public sealed record SocialBurden(double Trauma, double Protests, double Informality, double Recovery,
    int Missing, int Captive, int Disabled, long IndirectDeaths, double AidUsd, double ReparationsUsd,
    double HostFeesUsd, double EmergencyDebtUsd);

// Observations and adopted decisions only. Do not publish the simulated cabinet's forecasts.
public sealed record CampaignReview(DateOnly On, DateOnly LastProgress, int IdleDays, string Phase,
    string Posture, string? Obstacle, DateOnly? Talks, DateOnly? StandDown, string? Partner,
    string? Role, string? Hub, bool RivalClaim, int Replans, int CoordinationDays, int SupportDays,
    int AirDays, int NavalDays, int EconomicDays, int TransitDays)
{
    public JointCommand? Command { get; init; }
    public string? SettlementBarrier { get; init; }
    public string? Stage { get; init; }
    public int Deployed { get; init; }
    public int EnRoute { get; init; }
    public int Waiting { get; init; }
    public int DeliveredKits { get; init; }
    public int Volunteers { get; init; }
    public double AidUsd { get; init; }
    public ImmutableArray<SupplyPath> Paths { get; init; } = [];
    public ImmutableArray<DeploymentRecord> Deployments { get; init; } = [];
    public ImmutableArray<CampaignMonth> Activity { get; init; } = [];
    public ImmutableArray<CampaignMilestone> Milestones { get; init; } = [];
}

public sealed record JointMember(string Country, string Role, string? Hub, string? Claim, bool Priority);
public sealed record JointCommand(string Leader, ImmutableArray<JointMember> Members, int Friction);
public sealed record DeploymentRecord(string Country, int Front, int Travelling, int Waiting, string? Constraint,
    int NationalUsed, int NationalCapacity, int CargoInTransit, double SupplyInTransit);
public sealed record SupplyPath(string Country, string Mode, ImmutableArray<string> Regions);
public sealed record CampaignMonth(DateOnly Month, long Killed, int PeakDeployed, int Fronts);
public sealed record CampaignMilestone(DateOnly On, string Kind, string? Detail);
