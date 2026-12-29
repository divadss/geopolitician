using System.Collections.Immutable;

namespace WorldSim.Core;

// A temporary offer to staff a national poll. The districts do not
// approve a constitution or appoint a government on behalf of voters.
public sealed record BallotAssistance(DateOnly On, ImmutableArray<string> Districts)
{
    private const double MinimumAdministration = CivilSettlement.Capacity / 2d;

    internal static bool CanOrganize(CountryState country, RegimeState g) =>
        g.Authority == RegimeState.Interim && g.EmergencyMonths >= 12 &&
        g.CalmMonths >= CivilSettlement.AccessMonths && g.RivalControl < 35 &&
        g.Cooldown == 0 && g.StrikeMonths == 0 && g.Protest < 50 &&
        country.Society?.Administration is >= MinimumAdministration and < CivilSettlement.Capacity &&
        country.Politics != null && country.PublicAccounts?.WageDelay(BudgetChapter.Administration) is not > .5;

    internal static bool Available(Constituency district, RegimeState g)
    {
        if (district.Eligible <= 0 || district.Authority < 35 || district.Turnout < 35) return false;
        foreach (var office in g.Districts)
            if (office.Region == district.Id)
                return office.Rule switch
                {
                    LocalRule.Council => office.Capacity >= CivilSettlement.Capacity / 100d,
                    LocalRule.Rival => office.Control < .5,
                    _ => false
                };
        return true;
    }

    // Recheck the whole current electorate. A formerly large district
    // cannot bind inhabitants who have moved or left its jurisdiction.
    internal CouncilAgreement Tally(PoliticalLife life, RegimeState g)
    {
        long eligible = 0, represented = 0;
        var districts = 0;
        var supporting = 0;
        foreach (var r in life.Regions)
        {
            if (r.Eligible <= 0) continue;
            districts++;
            eligible += r.Eligible;
            if (Districts.IsDefaultOrEmpty || Districts.BinarySearch(r.Id, StringComparer.Ordinal) < 0 ||
                !Available(r, g)) continue;
            supporting++;
            represented += r.Eligible;
        }
        return new(districts, supporting, eligible, represented);
    }

    internal bool InTerm(RegimeState g)
    {
        if (On < g.Since || On > g.Reviewed) return false;
        var months = (g.Reviewed.Year - On.Year) * 12 + g.Reviewed.Month - On.Month;
        return months < (Districts.IsDefaultOrEmpty ? 6 : 12) && months < g.CalmMonths;
    }

    internal bool Supports(CountryState country, RegimeState g) =>
        !Districts.IsDefaultOrEmpty && InTerm(g) && CanOrganize(country, g) &&
        Tally(country.Politics!, g).Passed;
}
