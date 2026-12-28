using System.Collections.Immutable;

namespace WorldSim.Core;

// Financial flows in USD millions. Policy and investment effects are levels,
// applied to the following period only, never accumulated as monthly growth.
public sealed record DevelopmentStrategy(string Goal, DateOnly Adopted, double Baseline, double Target,
    double Current, string Reform, DateOnly Enacted, double Implementation, double Legacy);
public sealed record IndustryCapital(string Sector, double Inflow, double Capital, double RelocatedIn,
    double RelocatedOut, double Transfer, double Efficiency);
public sealed record ForeignPartner(string Country, double Weight, double Economic, double Security);
public sealed record Movement(long Children, long Working, long Seniors, long Educated, long Skilled)
{
    public long People => Children + Working + Seniors;
    public static Movement operator +(Movement a, Movement b) => new(a.Children + b.Children, a.Working + b.Working,
        a.Seniors + b.Seniors, a.Educated + b.Educated, a.Skilled + b.Skilled);
}
public sealed record MigrationProfile(Movement Arrivals, Movement Departures);
public sealed record NationalYear(int Year, int Months, long Population, long Births, long Deaths, long Migration,
    double Output, double Employment, double Imports, double Exports, double Investment, double Reserves,
    double DebtRatio, double Shortfall, double Life, double Support, double? Growth, long SkilledBalance,
    int CrisisMonths, int WarMonths);
public sealed record NationalReview(DevelopmentStrategy Strategy, ImmutableArray<IndustryCapital> Industries,
    double Productivity, ImmutableArray<ForeignPartner> Partners, NationalYear Period, NationalYear? Annual,
    double Borrowing, double Redemption, double Revaluation, double Relief, double ReserveCover, double CoverTarget)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProductionNetwork? Network { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? PriorExports { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? EarlierExports { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StrategicAffairs? Affairs { get; init; }
}

// Structural groups use opening characteristics, never the later audit errors.
public static class EconomicPeers
{
    public static string Group(string id) =>
        IslandEconomy.For(id) != null ? "islands" :
        ExporterProfile.For(id) != null ? "resources" :
        EconomicHistory.Advanced(id) != null ? "advanced" :
        EconomicHistory.Emerging(id) != null ? "industrializing" :
        RuralProfile.For(id) is { Farm: >= .35 } ? "agrarian" : "mixed";

    public static double CoverAdjustment(string id) => Group(id) switch
    {
        "islands" => 1.25,
        "resources" => .65,
        "agrarian" => 1,
        "industrializing" => 0,
        "advanced" => -.25,
        _ => .4
    };
}
