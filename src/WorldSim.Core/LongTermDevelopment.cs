using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Additional disruption since the opening baseline. Cohorts represent
// equivalent months missed per pupil at ages 6 through 17. Only affected
// districts need a ledger. The public view omits individual cohort slots.
public sealed record SchoolRecovery(ImmutableArray<double> Cohorts, double PupilGap, double WorkerGap,
    double Missed, double CaughtUp, double Insecurity, int QuietMonths)
{
    [JsonIgnore]
    public double SkillFactor => Math.Exp(-.05 * WorkerGap / 12);
}

// Calendar year observations. Stocks describe the last published close.
// Output in constant USD millions and resident months are summed separately,
// including when the territory changes midyear.
public sealed record DevelopmentPeriod(DateOnly Through, int Months, long OpeningPopulation,
    long Population, long WorkingAge, long Seniors, long Births, long Deaths, long NetMigration,
    long TerritoryChange, long OtherChange, double Turned15, double Turned65, double RealOutputUsd,
    long ResidentMonths, double LifeExpectancy, double TechnologyShare, double PupilGap,
    double WorkerGap, long Displaced, long Returned, int AffectedRegions, double RepairSpendingUsd,
    bool BoundaryChange);

public sealed record DevelopmentHistory(DevelopmentPeriod Current, ImmutableArray<DevelopmentPeriod> Years);
