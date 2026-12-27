using WorldSim.Core;

namespace WorldSim.Simulation;

// A redistribution of constitutional competence needs a mandate of its own.
// The administrative score alone never changes the legal order.
internal static class CharterRatification
{
    internal static bool Federal(StateStructure form) =>
        form is StateStructure.Federal or StateStructure.Confederation;

    internal static StateStructure Proposal(StateStructure current, PoliticalLife life,
        double autonomy, int direction = 0)
    {
        if (life.Regions.Length < 2) return current;
        var demand = 0d;
        var support = 0d;
        foreach (var list in life.Parties)
        {
            if (!list.Admitted || list.Support <= 0) continue;
            demand += list.Support * list.Program.Devolution;
            support += list.Support;
        }
        if (support <= 0) return current;
        // A constitutional convention can move one step. Ordinary laws can
        // change what regions administer without changing their legal status.
        var mandate = .55 * autonomy + .45 * demand / support;
        return current switch
        {
            StateStructure.Unitary when direction >= 0 && mandate >= 61 => StateStructure.Devolved,
            StateStructure.Devolved when direction >= 0 && mandate >= 71 => StateStructure.Federal,
            StateStructure.Federal when direction >= 0 && mandate >= 85 => StateStructure.Confederation,
            StateStructure.Confederation when direction <= 0 && mandate <= 55 => StateStructure.Federal,
            StateStructure.Federal when direction <= 0 && mandate <= 35 => StateStructure.Devolved,
            StateStructure.Devolved when direction <= 0 && mandate <= 27 => StateStructure.Unitary,
            _ => current
        };
    }

    internal static bool RequiresVote(CivicRules? civic, StateStructure current, StateStructure target) =>
        civic?.MandatoryCharter == true || current != target && (Federal(current) || Federal(target));

    // An outgoing house under suspension and a provisional result
    // confer no votes. A separately convened constituent body can vote.
    private static int Delegates(CountryState country)
    {
        if (country.Assembly is not { Provisional: false } house ||
            !house.Constituent && (country.Institutions?.Government?.Suspended == true ||
                country.ElectionCycle?.SuspendedOn != null)) return 0;
        return PoliticalBallots.Occupied(house);
    }

    internal static bool RequiresElectorate(CountryState country) => Delegates(country) == 0;

    internal static CharterDecision Count(CountryState country, StateStructure current, StateStructure target,
        CivicRules? civic, bool referendum, double support, DateOnly date, Func<string, double> draw, Bill? amendment = null)
    {
        var life = country.Politics!;
        var regional = civic?.DoubleMajority == true || current != target && (Federal(current) || Federal(target));
        var delegateCount = amendment?.Total ?? Delegates(country);
        referendum |= RequiresVote(civic, current, target) || amendment == null && delegateCount == 0;
        // A proposal can trail in national support but win on regional
        // turnout. Without delegates, the ballot itself decides.
        var delegateYes = amendment?.Yes ?? (int)Math.Round(delegateCount * Math.Clamp(support / 100, 0, 1));
        var direction = Math.Sign((int)target - (int)current);
        string? objection = null;
        if (amendment == null && delegateCount > 0 && country.Assembly is { Constituent: false } house)
        {
            var sharing = country.Institutions?.Government?.Charter?.Sharing;
            var votesByList = sharing?.VitalInterest == true ? new Dictionary<string, int>(StringComparer.Ordinal) : null;
            delegateYes = 0;
            foreach (var (id, seats) in house.Seats)
            {
                if (seats <= 0 || PoliticalBallots.Vacant(id)) continue;
                var party = life.Parties.FirstOrDefault(p => p.Id == id);
                // Delegates outside organized blocs still cast votes. The
                // current chamber alone has standing, irrespective of opinion polls.
                var inclination = party == null ? support : support + .26 * (party.Program.Liberties - 50) +
                    .30 * direction * (party.Program.Devolution - 50) +
                    14 * (draw("convention/" + id) - .5);
                var inFavor = (int)Math.Round(seats * Math.Clamp(inclination / 100, 0, 1));
                delegateYes += inFavor;
                if (votesByList != null) votesByList[id] = inFavor;
            }
            if (votesByList != null)
                objection = PowerSharing.ObjectingGroup(sharing!, house,
                    new Bill("Constitution", date, date, delegateYes, delegateCount, "Proposed", 0), votesByList);
        }
        var authorized = amendment != null ? delegateCount > 0 && 3L * delegateYes >= 2L * delegateCount :
            delegateCount == 0 || 2L * delegateYes > delegateCount;
        var decision = new CharterDecision(date, current, target, amendment != null, delegateYes,
            delegateCount, authorized && objection == null, null, null, null, null, null)
        { Objection = objection };
        if (!decision.Passed || !referendum) return decision;

        double eligible = 0, votes = 0, yes = 0, regions = 0, consenting = 0;
        foreach (var region in life.Regions)
        {
            if (region.Eligible <= 0) continue;
            double preference = 0, weight = 0;
            if (direction != 0)
                for (var i = 0; i < Math.Min(life.Parties.Length, region.Support.Length); i++)
                {
                    if (!life.Parties[i].Admitted) continue;
                    preference += region.Support[i] * (life.Parties[i].Program.Devolution - 50);
                    weight += region.Support[i];
                }
            var local = Math.Clamp(support + .32 * direction * preference / Math.Max(.001, weight)
                + .23 * ((region.LocalSupport ?? country.GovernmentSupport) - country.GovernmentSupport)
                + 16 * (draw("ratification/" + region.Id) - .5), 0, 100);
            var cast = region.Eligible * Math.Clamp(region.Turnout / 100, 0, 1);
            votes += cast;
            yes += cast * local;
            eligible += region.Eligible;
            if (!regional) continue;
            var value = civic == null ? 1 : CivicCalendar.Weight(civic, region.Id);
            regions += value;
            if (cast > 0 && local > 50) consenting += value;
        }
        var result = votes == 0 ? 0 : yes / votes;
        var turnout = eligible == 0 ? 0 : votes / eligible;
        var quorum = civic?.Quorum ?? 0;
        var passed = CivicCalendar.Accepted(result, consenting, regions, regional, turnout, quorum);
        return decision with
        {
            Passed = passed,
            Support = result,
            Turnout = turnout,
            Quorum = quorum > 0 ? quorum : null,
            Regions = regional ? regions : null,
            Assenting = regional ? consenting : null
        };
    }

    internal static double Transfer(double current, StateStructure prior, StateStructure target)
    {
        var direction = Math.Sign((int)target - (int)prior);
        var scope = direction > 0 ? 100 - current : current;
        return Math.Clamp(current + direction * Math.Min(12, scope * .30), 0, 100);
    }
}
