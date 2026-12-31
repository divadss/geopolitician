using System.Collections.Immutable;

namespace WorldSim.Core;

// Separate marginal distributions. Learned languages can overlap. Neither
// citizenship, belief nor political preferences are attributes of these rows.
public readonly record struct GroupShare(string Name, double Share);
public sealed record LanguageLaw(ImmutableArray<string> Official, int Rights, int Schools, int Offices,
    DateOnly? Reformed = null);
public sealed record CommunityDistrict(ImmutableArray<GroupShare> Nationalities, ImmutableArray<GroupShare> Native,
    ImmutableArray<GroupShare> Learned, string Authority, double Integration = 100, double Autonomy = 0,
    double Barrier = 0, double Exclusion = 0, double Grievance = 0, double Arrivals = 0)
{
    public double HiringPenalty => Math.Min(.045, .00035 * Exclusion + .00012 * Barrier);
}
public sealed record CommunityReport(ImmutableArray<GroupShare> Nationalities, ImmutableArray<GroupShare> Native,
    ImmutableArray<GroupShare> Learned, LanguageLaw Law, double Integration, double Autonomy, double Barrier,
    double Exclusion, double Grievance, double DiasporaVoice, string? Petition, string? Constituency);

public static class PopulationGroups
{
    public const string Other = "ostatní";
    public static double Share(this ImmutableArray<GroupShare> rows, string name)
    {
        foreach (var row in rows) if (row.Name == name) return row.Share;
        return 0;
    }
    public static GroupShare Leading(this ImmutableArray<GroupShare> rows)
    {
        var result = new GroupShare(Other, 0);
        foreach (var row in rows)
            if (row.Name != Other && row.Share > result.Share) result = row;
        return result;
    }
}
