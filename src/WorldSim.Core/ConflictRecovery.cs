using System.Collections.Immutable;
using System.Text.Json.Serialization;
namespace WorldSim.Core;

public sealed record ServiceLossPolicy(string CountryId, string RegionId, MilitaryBranch Branch, int PersonnelPerActiveDay,
    ServiceRecoveryPolicy? Recovery = null);

public sealed record ServiceRecoveryPolicy(string ResidentRegionId, int DeathsPerActiveDay, int RecoveryDays,
    double ReturnToServiceShare, double MonthlyVeteranBenefitMillions, int VeteranBenefitMonths, double? EstimatedFatalShare = null);

public sealed record ServiceLossAccount(string CountryId, MilitaryBranch Branch, int PersonnelUnavailable,
    DateOnly LastRecordedOn, int? Deaths = null, int? Injuries = null, int? Recovering = null,
    int? ReturnedToService = null, int? ReturnedToCivilianLife = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double FatalRemainder = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ReturnRemainder = 0,
    int Missing = 0, int Captive = 0, int Disabled = 0, int Located = 0, int Released = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Deserted = 0);

public sealed record ServiceRecoveryCohort(string CauseId, string CountryId, string ResidentRegionId, MilitaryBranch Branch,
    DateOnly DueOn, int Personnel, int EligibleForService, double MonthlyBenefitMillions, int BenefitMonths,
    string Status = "recovery", int DisabilityCases = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WarId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Battle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? InjuryMonth = null);

public sealed record VeteranBenefitCohort(string CountryId, DateOnly FirstMonth, DateOnly Until,
    int Recipients, double MonthlyBenefitMillions);

public sealed record RegionalVitalRate(string RegionId, double AnnualBirthRate, double AnnualOrdinaryDeathRate,
    VitalRateEvidence? Evidence = null);

public sealed record VitalRateEvidence(string AreaId, string Area, int Year, string Source, bool Regional = false,
    string? Publisher = null, string? Publication = null, string? Coverage = null);

public sealed record BirthCohort(int Year, long Children,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? RelativeBirthRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long NaturalBalanceAtBirth = 0);

public sealed record RegionalVitalBalance(string RegionId, long TotalBirths, long TotalOrdinaryDeaths,
    long LastMonthBirths, long LastMonthDeaths, double BirthRemainder, double DeathRemainder, DateOnly Month,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BirthCohort>? BirthCohorts = null, long IndirectDeaths = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Hunger = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Outbreak = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableDictionary<int, double>? DeferredBirths = null)
{
    public long ChildrenBelow(int age) => BirthCohorts?.Where(cohort => Month.Year - cohort.Year < age).Sum(cohort => cohort.Children) ?? 0;
}

public sealed record ReconstructionGrant(string Id, string RegionId, DateOnly AuthorizedOn, DateOnly FirstMonth,
    double PledgedMillionsUsd, double MonthlyLimitMillionsUsd, string Source);

public sealed record ReconstructionGrantAccount(string Id, double SpentMillionsUsd, double LastMonthSpentMillionsUsd, DateOnly Month);

public sealed record DefenseEvidence(string CountryId, DateOnly On, string Kind, string Title, string Source);
