using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    internal static BallotAssistance ConsultDistricts(PoliticalLife life, RegimeState g, Func<string, double> draw)
    {
        var stations = ImmutableArray.CreateBuilder<string>();
        foreach (var r in life.Regions)
        {
            if (!BallotAssistance.Available(r, g)) continue;
            var elected = Elected(r.RegionalVote) || Elected(r.MunicipalVote);
            var assent = .45 * r.Authority + .20 * r.Turnout + .20 * life.Trust + .15 * g.Organization +
                (elected ? 8 : 0) + Math.Min(8, .5 * (g.CalmMonths - CivilSettlement.AccessMonths));
            if (draw("polling station/" + r.Id) * 100 < Math.Clamp(assent, 0, 95)) stations.Add(r.Id);
        }
        stations.Sort(StringComparer.Ordinal);
        return new(g.Reviewed, stations.ToImmutable());

        bool Elected(LocalMandate? mandate) => mandate is { Postponed: null, Elected: { } date } &&
            date <= g.Reviewed && g.Reviewed.DayNumber - date.DayNumber <= 4 * 366;
    }

    private sealed partial class ReviewMonth
    {
        private void PollingAccess()
        {
            if (!BallotAssistance.CanOrganize(country, g))
            {
                if (g.Polling != null) g = g with { Polling = null };
                return;
            }
            if (g.Polling is { } prior)
            {
                if (prior.InTerm(g))
                {
                    if (prior.Districts.IsDefaultOrEmpty || prior.Supports(country, g)) return;
                    // A lost majority requires a fresh consultation.
                    g = g with { Polling = new(date, []) };
                    Record("District support for polling lapsed", "civil_authority");
                    return;
                }
                g = g with { Polling = null };
            }
            if (CivilSettlement.Stage(country, g) != ProvisionalStage.Capacity ||
                !country.Politics!.Regions.Any(r => BallotAssistance.Available(r, g)) ||
                Draw("polling conference") >= .04 + .0015 * (country.Society!.Administration + g.Organization)) return;

            var motion = ConsultDistricts(country.Politics, g, Draw);
            var vote = motion.Tally(country.Politics, g);
            g = g with { Polling = vote.Passed ? motion : new(date, []) };
            Record(vote.Passed ? "Districts agreed to organize polling" :
                "Districts declined to organize polling", "civil_authority", vote);
        }
    }
}
