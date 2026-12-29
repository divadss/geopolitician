using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    // A repeat campaign is less appealing soon after an early election.
    // The effect fades with time and yields to a persistent funding crisis.
    // It changes incentives only, never constitutional eligibility.
    internal static double RepeatPollCost(DateOnly election, DateOnly? early, DateOnly on, int budgetMonths)
    {
        if (early != election || election > on) return 0;
        var recency = Math.Max(0, 1 - (on.DayNumber - election.DayNumber) / 730d);
        return .25 * recency * Math.Clamp(1 - budgetMonths / 4d, 0, 1);
    }

    // An assembly can ask for fresh elections even where the executive
    // needs to lose confidence first. The statutory majority includes vacant
    // seats. Confidence agreements do not commit a party on this question.
    private EarlyElectionVote? TermVote(AssemblyState chamber, ImmutableArray<PoliticalParty> parties,
        IReadOnlyList<string> members, int occupied, int held)
    {
        if (occupied == 0 || state.Institutions?.Government is not { Charter.Articles.EarlyVote: { } rule } order)
            return null;
        var majority = chamber.StatutoryMajority ? chamber.Majority() : occupied / 2 + 1;
        var stall = LegislativeConsent.PriorStall(chamber, order, date);
        var crisis = Math.Clamp(.12 * pact.Disputes + .08 * stall +
            (pact.Budget == "Provisional" ? .22 : 0) +
            .012 * Math.Max(0, 40 - state.GovernmentSupport) +
            (held < majority && chamber.Confidence?.Active(date) != true ? .17 : 0), 0, 1);
        // A deadlock can be raised immediately. Otherwise give a new
        // legislature time to govern and require a credible electoral gain.
        if (crisis < .2 && (pact.Months < 9 || date.Month != chamber.Election.Month &&
            date.Month != (chamber.Election.Month + 5) % 12 + 1)) return null;
        var repeat = RepeatPollCost(chamber.Election, state.ElectionCycle?.LastEarlyPoll, date,
            order.Legislature?.BudgetMonths ?? 0);
        var chance = (.17 + .53 * crisis) * (1 - 2 * repeat);
        if (Draw("motion for early elections") >= chance) return null;
        var yes = 0;
        var abstain = 0;
        var total = chamber.Seats.Values.Sum();
        var absent = occupied;
        // A seat bonus in a district election is not a loss of voter support.
        // Count list votes once across constituencies, including lost lists.
        Dictionary<string, long>? tally = null;
        long cast = 0;
        if (chamber.Ballots is { Count: > 0 } ballots)
        {
            tally = new(StringComparer.Ordinal);
            foreach (var district in ballots)
                foreach (var (id, count) in district.ListVotes is { Count: > 0 } list ? list : district.Votes)
                {
                    tally[id] = tally.GetValueOrDefault(id) + count;
                    cast += count;
                }
        }
        foreach (var (id, seats) in chamber.Seats)
        {
            if (seats <= 0 || AssemblyState.Vacant(id) || id == order.SuppressedParty) continue;
            var party = CabinetSurvival.Member(parties, id);
            if (party is not { Admitted: true })
            {
                // A missing caucus cannot be counted against a proposal.
                // Unaffiliated members may support it individually.
                if (party == null && country.Assembly?.Parties.GetValueOrDefault(id)?.Unaffiliated == true)
                {
                    absent -= seats;
                    yes += (int)Math.Round(seats * (.12 + .56 * crisis));
                }
                continue;
            }
            absent -= seats;
            var inOffice = members.Contains(party.Id);
            var result = tally?.GetValueOrDefault(id) ?? 0;
            var baseline = cast > 0 && result > 0 ? 100d * result / cast :
                party.Base > 0 ? party.Base : 100d * seats / occupied;
            var gain = Math.Clamp((party.Poll - baseline) / Math.Max(4, baseline), -.45, .45);
            var barrier = party.Poll < system.Threshold && seats < .12 * occupied ? .20 : 0;
            var backsCabinet = chamber.Confidence?.Backs(id, date) == true;
            var interest = (inOffice ? -.28 : backsCabinet ? -.19 : -.08) + gain + .67 * crisis - barrier - repeat +
                (Draw("support for early elections/" + party.Id) - .5) * .34;
            if (interest > 0)
                yes += (int)Math.Round(seats * Math.Clamp(.82 + .0018 * party.Cohesion + .12 * interest, 0, 1));
            else if (interest > -.08)
                abstain += seats;
        }
        // A sponsorship threshold keeps purely symbolic motions off the floor.
        return 5 * yes < occupied ? null : new(date, rule,
            new(total, yes, abstain, absent) { Vacancies = total - occupied });
    }
}
