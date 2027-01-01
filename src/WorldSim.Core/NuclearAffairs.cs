using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record TreatyParticipation(string Id, string Name, string Status, DateOnly? ChangedOn = null);

// A change of cabinet alone does not reset a continuing government's commitments.
public readonly record struct DoctrineRegime(string Authority, string? Level, string? Form, string? System, DateOnly Since);
public sealed record PledgeStatement(DateOnly On, string Decision);

// Counts are whole warheads. A store is a regional balance rather than a point on the map.
public sealed record WarheadStore(string RegionId, int Available, int Sealed = 0, int Destroyed = 0,
    DateOnly? LastHit = null, int LastDestroyed = 0, int LastSealed = 0, DateOnly? SecuredOn = null,
    bool Blocked = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarheadCustody? Custody { get; init; }

    // Additional storage commissioned when the state loses a whole region.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ReceivingCapacity { get; init; }
}

public sealed record WarheadCustody(string? Controller, DateOnly Since, DateOnly ReviewedOn, string Status);

public sealed record WarheadTransfer(string EventId, DateOnly Departed, string Origin, string Destination,
    string Enemy, int Count, DateOnly Updated, int RemainingDays, int DurationDays, bool Paused = false,
    bool Supervised = false, bool Diverted = false, bool Returning = false)
{
    // On a diverted inbound load the departing territory differs from Origin.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WithdrawalFrom { get; init; }
}

public sealed record WarheadInventory(int Opening, ImmutableArray<WarheadStore> Stores, int Used = 0,
    bool Migrated = false, int LegacyLost = 0, int LegacyUsed = 0, DateOnly AsOf = default)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<WarheadTransfer>? Transfers { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Produced { get; init; }
    [JsonIgnore] public int InTransit => Transfers?.Sum(t => t.Count) ?? 0;

    public bool Balances(NuclearDoctrine policy) =>
        Opening >= 0 && Produced >= 0 && (long)Opening + Produced > 0 && LegacyLost >= 0 && LegacyUsed >= 0 && Used >= LegacyUsed && policy.Retired >= 0 &&
        !Stores.IsDefault && Stores.All(s => s.Available >= 0 && s.Sealed >= 0 && s.Destroyed >= 0 &&
            (!s.Blocked || s.Available == 0)) &&
        Stores.Sum(s => (long)s.Available) == policy.Available &&
        Stores.Sum(s => (long)s.Sealed) == policy.Sealed &&
        Stores.Sum(s => (long)s.Destroyed) + LegacyLost == policy.Lost &&
        (Transfers == null || Transfers.Value.All(t => t.Count > 0 && t.RemainingDays > 0 &&
            t.RemainingDays <= t.DurationDays && t.Departed <= t.Updated && t.Updated <= AsOf &&
            Stores.Any(s => s.RegionId == t.Origin) && Stores.Any(s => s.RegionId == t.Destination))) &&
        policy.Reserve == policy.Available + policy.Sealed + InTransit &&
        (long)Opening + Produced == (long)policy.Reserve + policy.Lost + policy.Retired + Used;
}

public sealed record NuclearDoctrine(string Posture, DateOnly Since, int Reserve, double Credibility,
    DateOnly? PledgeOn = null, DateOnly? BreachOn = null, int Sealed = 0, int Retired = 0,
    int InspectionMonths = 0, double Memory = 0, DateOnly? ReviewedOn = null, DoctrineRegime? Regime = null,
    DateOnly? ReviewStarted = null, DateOnly? SafetyReview = null, int Lost = 0, DateOnly? RegimeChangedOn = null)
{
    // Keep the last public ruling even after the rolling minutes expire.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PledgeStatement? Statement { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarheadInventory? Inventory { get; init; }
    [JsonIgnore] public int InTransit => Inventory?.InTransit ?? 0;
    [JsonIgnore] public int Available => Math.Max(0, Reserve - Sealed - InTransit);
    [JsonIgnore] public bool Pledged => PledgeOn.HasValue;
}

// A political commitment and an appropriation, with no technical production model.
public sealed record StrategicProgramme(string Policy, string Status, int FundedMonths, double Spending,
    int Renewed, int Added, int Withdrawn, double Pressure, DateOnly Reviewed)
{
    public int RequiredMonths { get; init; }
    public double MaterialAccess { get; init; }
    public double Scrutiny { get; init; }
}

public sealed record NuclearPosition(string CountryId, string Posture, double Concern, double DisarmamentSupport,
    double AssuranceConfidence, double ApprovalChange, bool Demonstrations, ImmutableArray<TreatyParticipation> Treaties,
    int GovernmentTerm, double PolicySpending = 0, DateOnly? LastDecision = null, double ReliefContribution = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CustodyPressure { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NuclearDoctrine? Doctrine { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StrategicProgramme? Programme { get; init; }
}

public sealed record DiplomaticCrisis(string DisputeId, string EventId, DateOnly OpenedOn, string Response,
    DateOnly? ResolvedOn = null);

public sealed record PlantExposure(DateOnly On, string OriginRegion, double Land, double Water,
    double Exclusion, long Shelter);

public sealed record SafetyRestriction(string Country, DateOnly Since, DateOnly Until);

public sealed record CivilEmergency(string RegionId, string CountryId, string CauseId, DateOnly On, double Burden,
    long LastMonthReliefTreatments = 0)
{
    // Null on ordinary wartime health emergencies, even in countries with elevated readiness.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionalAftermath? Aftermath { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlantExposure? Plant { get; init; }
}

public sealed record RegionalAftermath(double Contamination, double Damage, double InitialBurden, DateOnly LastReview,
    double Recovery = 0, double AcuteBurden = 0, double CapitalLossThisMonth = 0);

public sealed record NuclearCouncil(string Country, string Opponent, string DisputeId, DateOnly WarSince,
    DateOnly Since, int Level, string Reason, string EventId, string? AnswerTo = null, bool Decided = false);

// Each summary is a completed simulation outcome. Only an observed impact has an affected region.
public sealed record NuclearAction(string Actor, string Delivery, int Committed, int Stopped, int Magnitude,
    string Scope, string? RegionId, string? AnswerTo = null, bool Breach = false)
{
    [JsonIgnore] public int Reached => Math.Max(0, Committed - Stopped);
    [JsonIgnore]
    public double Burden => Reached == 0 ? 0 :
        Math.Min(1, (.19 + .22 * (Magnitude - 1)) * (1 + .42 * (Reached - 1)));
}

// A published humanitarian report links both societies to one episode.
// The order of the countries carries no attribution.
public sealed record NuclearCrisisReport(string EventId, string DisputeId, DateOnly WarSince, DateOnly On,
    string CountryA, string CountryB, bool DiplomaticAlert = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? UsedBy = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NuclearAction? Action { get; init; }

    // The response belongs to this incident even when the government
    // declined and there is no second incident to link back to it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? ReplyDecidedOn { get; init; }

    public bool Concerns(string country) => country == CountryA || country == CountryB;
    public double CarePressure(DateOnly date)
    {
        if (date < On) return 0;
        var months = (date.Year - On.Year) * 12 + date.Month - On.Month;
        if (DiplomaticAlert) return months == 0 ? .005 : 0;
        if (Action is { Reached: 0 }) return months == 0 ? .008 : 0;
        if (UsedBy is null) return months == 0 ? .015 : 0;
        // Direct regional cases are already held in the local casualty ledger.
        return (Action == null ? .10 : .02 + .06 * Action.Burden) * Math.Max(0, 1 - months / 12d);
    }
}

public sealed record NuclearMinute(string EventId, DateOnly On, string Country, string? Partner,
    string? DisputeId, string Decision, string Reason)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RegionId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Destroyed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Sealed { get; init; }
}

public sealed record NuclearAffairs(ImmutableDictionary<string, NuclearPosition> Countries,
    ImmutableArray<DiplomaticCrisis> Crises, ImmutableArray<CivilEmergency> Emergencies,
    DateOnly? SettledMonth = null, double MarketShock = 0, string? MarketCause = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<NuclearCrisisReport>? Reports = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<NuclearCouncil>? Councils { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<NuclearMinute>? Minutes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ClimateStress { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<SafetyRestriction>? SafetyRestrictions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double HarvestLoss { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? ReviewedOn { get; init; }
}
