using System.Collections.Immutable;

namespace WorldSim.Core;

// Percentages of local civil authority, independent of sovereignty and tax jurisdiction.
public sealed record LocalAuthority(string RegionId, double Opposition, double Foreign, double Support,
    double Administration, double Safety, double Infrastructure, double Intensity)
{
    public double Government => Math.Max(0, 100 - Opposition - Foreign);
}

public sealed record CivilConflict(string CountryId, string WarId, string Sponsor, DateOnly Since, DateOnly AsOf,
    string Opposition, string Objective, double Recognition, double Viability, string Phase,
    ImmutableArray<LocalAuthority> Regions, int CrisisMonths, int QuietMonths, DateOnly? TransferOn = null,
    DateOnly? ResolvedOn = null, string? FormerGovernment = null, DateOnly? RestorationOn = null);

// Monthly political model shared by World 2000 and the isolated calibration runs.
// Inputs are settled social indices (0..100). All coefficients are scenario assumptions.
public readonly record struct CivilConditions(double Administration, double Loyalty, double Support,
    double Finance, double Services, double Corruption, double Inclusion, double Employment);

public static class CivilTransition
{
    public const string Change = "Political transition";
    public const string Stabilize = "Restore civil government";
    public const string Limited = "Limited intervention";
    public const string Interim = "Interim administration";
    public const string Civilian = "Civil administration";
    public const string Recovery = "Civil reconstruction";
    public const string Uprising = "Insurgency";
    public const string CivilWar = "Civil war";
    public const string Stable = "Civil authority restored";
    public const string Restoration = "Former ruling movement returns";
    public const string Crisis = "Government in crisis";
    public const string Active = "Regional conflict";

    public static double Viability(double control, CivilConditions c, double recognition) =>
        .25 * control + .20 * c.Administration + .15 * c.Loyalty + .15 * c.Support +
        .15 * c.Finance + .10 * recognition;

    public static LocalAuthority Review(LocalAuthority region, CivilConditions c, double pressure,
        double recognition, bool organized, bool transition, double variation)
    {
        var services = .5 * region.Infrastructure + .5 * c.Services;
        var confidence = .22 * region.Support + .18 * region.Safety + .15 * services +
            .15 * c.Employment + .15 * c.Inclusion + .15 * (100 - c.Corruption);
        var intensity = Math.Clamp(.4 * region.Intensity + pressure +
            (transition ? Math.Max(0, 47 - confidence) * 1.8 : 0), 0, 100);
        var administration = Math.Clamp(.5 * region.Administration + .5 * c.Administration -
            .32 * intensity + .12 * (services - 50), 0, 100);
        var grievance = 50 - confidence + .18 * region.Foreign;
        var change = organized && !transition
            ? intensity * Math.Max(0, 72 - recognition) / 135 : .065 * intensity;
        // Local institutions can regain support during a lull. Persistent exclusion can
        // sustain civil conflict after the international parties have signed a peace.
        var shift = change + .14 * grievance + variation -
            (pressure == 0 ? 3 : 0) - .08 * Math.Max(0, administration - 50);
        var opposition = Math.Clamp(region.Opposition + shift, 0, 100 - region.Foreign);
        return region with { Opposition = opposition, Administration = administration, Intensity = intensity };
    }

    public static CivilConflict Settle(CivilConflict old, DateOnly date, CivilConditions country,
        ImmutableArray<LocalAuthority> regions, IReadOnlyDictionary<string, long> people,
        bool atWar, bool canTransfer, double variation)
    {
        if (old.AsOf >= date || old.ResolvedOn != null || regions.IsEmpty) return old;
        var total = regions.Sum(r => Math.Max(1L, people[r.RegionId]));
        double Mean(Func<LocalAuthority, double> metric) =>
            regions.Sum(r => Math.Max(1L, people[r.RegionId]) * metric(r)) / total;
        var authority = Mean(r => r.Government);
        var intensity = Mean(r => r.Intensity);
        var opposition = Mean(r => r.Opposition);
        var domestic = country with { Administration = Mean(r => r.Administration), Support = Mean(r => r.Support) };
        var recognition = Math.Clamp(old.Recognition + (old.TransferOn != null && old.RestorationOn == null ? 3 : atWar ? -1 : 1), 0, 100);
        var viability = Viability(authority, domestic, recognition);
        var crisis = viability < 46 && authority < 70 ? old.CrisisMonths + 1 : 0;
        var quiet = !atWar && intensity < 15 && authority > 65 ? old.QuietMonths + 1 : 0;
        var transfer = canTransfer && old.TransferOn == null && crisis >= 2 && opposition >= 45 &&
            viability < 40 + variation;
        var restoration = canTransfer && !atWar && old.RestorationOn == null && old.TransferOn is { } since &&
            date >= since.AddMonths(6) && opposition >= 75 && crisis >= 3 && viability < 40 + variation;
        if (transfer || restoration)
        {
            // A domestic transfer swaps the government's and opposition's shares only.
            regions = [.. regions.Select(r => r with { Opposition = r.Government, Support = 100 - r.Support })];
            recognition = Math.Clamp(100 - recognition, 35, 75);
            viability = Viability(opposition, domestic with { Support = 100 - domestic.Support }, recognition);
            crisis = 0;
        }
        var phase = restoration ? Restoration : transfer ? Interim : quiet >= 6 ? Stable :
            old.TransferOn != null && date < old.TransferOn.Value.AddMonths(3) ? Interim :
            opposition >= 45 && intensity >= 35 ? CivilWar :
            old.TransferOn != null && opposition >= 25 && intensity >= 15 ? Uprising :
            crisis > 0 ? Crisis : !atWar || old.TransferOn != null ? Recovery : Active;
        return old with
        {
            AsOf = date,
            Regions = regions,
            Phase = phase,
            Recognition = recognition,
            Viability = viability,
            CrisisMonths = crisis,
            QuietMonths = quiet,
            TransferOn = transfer ? date : old.TransferOn,
            ResolvedOn = phase == Stable ? date : null,
            RestorationOn = restoration ? date : old.RestorationOn
        };
    }
}
