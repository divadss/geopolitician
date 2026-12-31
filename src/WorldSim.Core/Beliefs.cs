using System.Collections.Immutable;

namespace WorldSim.Core;

// The order is the on-disk contract of faith-2000 and world snapshots.
// Practice measures intensity (0–100), independent of reported affiliation.
public static class Beliefs
{
    public static readonly ImmutableArray<string> Names =
    [
        "Catholic", "Protestant", "Orthodox", "Anglican", "Other Christian",
        "Sunni", "Shia", "Ibadi", "Alawite", "Ahmadi", "Nation of Islam", "Other Muslim",
        "Shinto", "Taoism", "Jainism", "Bahai", "Zoroastrianism", "Confucianism", "Syncretic",
        "Indigenous traditions", "Other traditions", "Hinduism", "Buddhism", "Judaism", "Sikhism",
        "Unaffiliated", "Unspecified"
    ];
    public const int None = 25;
    public const int Unknown = 26;
    public static int Official(string? name) => name switch
    {
        null => -1,
        "Islam" => 27,
        "Christianity" => 28,
        _ => Names.IndexOf(name)
    };
    public static bool Eligible(string name) => Official(name) is >= 0 and < None or 27 or 28;
    public static bool Covered(int group, int established) =>
        group == established || established == 27 && group is >= 5 and <= 11 || established == 28 && group is >= 0 and <= 4;
    public static double Adherents(ImmutableArray<double> shares, string name)
    {
        var index = Official(name);
        return index switch { 27 => shares[5..12].Sum(), 28 => shares[..5].Sum(), >= 0 => shares[index], _ => 0 };
    }
    public static bool Recognizable(int i) => i is >= 0 and < None and not (4 or 11 or 18 or 19 or 20);
    public static int Largest(ImmutableArray<double> shares, bool religionOnly = false)
    {
        var best = -1;
        for (var i = 0; i < (religionOnly ? None : Unknown); i++)
            if (shares[i] > 0 && (best < 0 || shares[i] > shares[best])) best = i;
        return best < 0 ? Unknown : best;
    }
    public static Dictionary<string, double> Distribution(ImmutableArray<double> shares) =>
        Enumerable.Range(0, Names.Length).Where(i => shares[i] > 0).ToDictionary(i => Names[i], i => shares[i]);
}

public sealed record FaithDistrict(ImmutableArray<double> Shares, double Practice, double Trend,
    double Tension = 0, double Exclusion = 0, double Outreach = 0)
{
    // Independent snapshot reads have different backing arrays. Unchanged
    // districts must still be able to reuse a previously stored region page.
    public bool Equals(FaithDistrict? other) => ReferenceEquals(this, other) ||
        other != null && Practice == other.Practice && Trend == other.Trend && Tension == other.Tension &&
        Exclusion == other.Exclusion && Outreach == other.Outreach && Shares.AsSpan().SequenceEqual(other.Shares.AsSpan());

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Practice);
        hash.Add(Trend);
        hash.Add(Tension);
        hash.Add(Exclusion);
        hash.Add(Outreach);
        foreach (var value in Shares) hash.Add(value);
        return hash.ToHashCode();
    }
}

public sealed record FaithLaw(string? Established, int Freedom, int Protection, int Schools, int Funding,
    DateOnly? Reformed = null, double Reaction = 0);
public sealed record FaithYear(DateOnly Date, ImmutableArray<double> Shares, double Practice);
public sealed record FaithReport(ImmutableArray<double> Shares, double Practice, FaithLaw Law,
    double Freedom, double Tolerance, double Tension, double Exclusion, double Polarization,
    double Relations, double Services, double SchoolInfluence, double Grants, long Refugees,
    ImmutableArray<FaithYear> History, DateOnly? Protest = null);
