using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Immutable coordinates in the same frame as the formation map. Never store
// sector indices here, as the line can be subdivided during a campaign.
public sealed record FrontSite(string Kind, string Id, FieldPoint Point, double Weight)
{
    public int Lane(int count) => Math.Clamp((int)(Point.Along * count), 0, count - 1);
    public int Holder(ImmutableArray<ContactSector> sectors)
    {
        var lane = sectors[Lane(sectors.Length)];
        return lane.A > Point.Depth ? 1 : lane.B > 1 - Point.Depth ? -1 : 0;
    }
}

public readonly record struct SectorWorks(double PreparationA, double PreparationB, double RearA, double RearB,
    double StrainA, double StrainB, double Rubble, int StableDays);

public sealed partial record FieldFront
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<FrontSite> Sites { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DividedDays { get; init; }
    [JsonIgnore] public double InfrastructureA => Infrastructure(1);
    [JsonIgnore] public double InfrastructureB => Infrastructure(-1);
    [JsonIgnore]
    public string Scale => !Sectors.Any(s => s.Hours > 0) ? "Quiet" :
        BattleDay >= 30 && Axes > 1 ? "Campaign" :
        Math.Max(Left.OffensiveDays, Right.OffensiveDays) >= 5 && Intensity > .35 ? "Offensive" :
        Math.Min(Left.Engaged, Right.Engaged) < 800 || Intensity < .2 ? "Clash" : "Battle";

    private double Infrastructure(int side)
    {
        var area = side == 1 ? ControlA : ControlB;
        if (Sites.IsDefaultOrEmpty) return area;
        double total = 0, held = 0;
        foreach (var site in Sites)
        {
            total += site.Weight;
            if (site.Holder(Sectors) == side) held += site.Weight;
        }
        return total > 0 ? .25 * area + .75 * held / total : area;
    }

    private double Residents(bool left)
    {
        var area = left ? ControlA : ControlB;
        if (Sites.IsDefaultOrEmpty)
            return area * (1 - Urban) + Urban * Sectors.Average(s => Math.Clamp(((left ? s.A : s.B) - .3) / .4, 0, 1));
        double held = 0, total = 0;
        for (int i = 0; i < Sectors.Length; i++)
        {
            var lane = Sectors[i];
            // Integrate a triangular urban density exactly. Subdividing an
            // unchanged lane must not move any residents between authorities.
            static double Mass(double x) => x <= .5 ? 2 * x * x : 1 - 2 * (1 - x) * (1 - x);
            var weight = Mass((i + 1d) / Sectors.Length) - Mass((double)i / Sectors.Length);
            var edge = left ? lane.A : lane.B;
            held += weight * (.65 * Math.Clamp((edge - .42) / .16, 0, 1) + .35 * Math.Clamp((edge - .25) / .5, 0, 1));
            total += weight;
        }
        return area * (1 - Urban) + Urban * held / total;
    }
}

public sealed partial record FieldForce
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TheatreOrder? Order { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldIntelligence? Intelligence { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Withdrawal { get; init; }
}

public sealed record TheatreOrder(string Mission, string Next, DateOnly Execute, DateOnly Review, double Staff,
    double Overload, double Baseline, int Failures, double Friction, double Focus, bool Restricted);
public sealed record FieldIntelligence(DateOnly Seen, bool Confirmed, int Strength, double Supply, double Readiness,
    double Confidence, double Reliability, bool Alert, bool Blackout, int Checks, int Errors);
