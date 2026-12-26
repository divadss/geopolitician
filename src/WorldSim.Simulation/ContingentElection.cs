using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ContingentElection
{
    internal static DateOnly FirstVote(DateOnly poll, FederalApportionment plan)
    {
        var day = new DateOnly(poll.Year, plan.CountMonth, plan.CountDay);
        return day > poll ? day : ElectionCalendar.AddYears(day, 1);
    }

    // Only the new House votes. Each delegation has one vote. A tie within
    // a delegation counts for the quorum but awards no vote to a candidate.
    internal static DelegationCount Count(AssemblyState? chamber, FederalCongress congress, PoliticalLife life,
        ElectionCandidate[] slate, int round)
    {
        var present = 0;
        var states = congress.Districts.Count;
        var byState = new Dictionary<string, string>(StringComparer.Ordinal);
        var presentStates = new HashSet<string>(StringComparer.Ordinal);
        var tallies = slate.ToDictionary(p => p.PartyId, _ => 0, StringComparer.Ordinal);
        var recommendations = new Dictionary<string, string>(StringComparer.Ordinal);
        // From the second division, unrepresented parties may endorse a
        // finalist. Party discipline, ideological distance and trust constrain it.
        if (round > 1)
        {
            foreach (var party in life.Parties)
            {
                if (!party.Admitted || tallies.ContainsKey(party.Id)) continue;
                var allies = life.Parties.Where(p => p.Admitted && tallies.ContainsKey(p.Id) &&
                    !PoliticalDirection.Incompatible(p, party));
                double Distance(PoliticalParty p) => party.Program.Distance(p.Program) +
                    (50 - (life.PartiesDetail?.Trust(party.Id, p.Id) ?? 50)) * .4;
                var closest = allies.MinBy(Distance);
                if (closest != null && Distance(closest) < 18 + Math.Min(round, 5) * 4)
                    recommendations[party.Id] = closest.Id;
            }
        }
        foreach (var region in chamber?.Ballots ?? [])
        {
            if (region.Seats == null || !congress.Districts.ContainsKey(region.RegionId) ||
                !presentStates.Add(region.RegionId)) continue;
            var count = 0;
            Dictionary<string, int> votes = new(StringComparer.Ordinal);
            foreach (var (group, seats) in region.Seats)
            {
                if (seats <= 0 || AssemblyState.Vacant(group)) continue;
                count += seats;
                var id = recommendations.GetValueOrDefault(group) ?? group;
                if (tallies.ContainsKey(id)) votes[id] = votes.GetValueOrDefault(id) + seats;
            }
            if (count == 0) continue;
            present++;
            foreach (var (id, number) in votes)
            {
                if (number * 2 <= count) continue;
                byState[region.RegionId] = id;
                tallies[id]++;
                break;
            }
        }
        return new(round, states, present, byState, tallies);
    }

    // The scenario represents joint tickets, so the two leading affiliations
    // stand for the corresponding vice-presidential candidates in the Senate.
    private static ExecutiveOfficeholder Acting(FederalCongress congress, ElectionCandidate[] slate, DateOnly date)
    {
        var ticket = slate.Take(2).FirstOrDefault(candidate =>
            congress.Senators.Count(s => s.Party == candidate.PartyId) * 2 > congress.Senators.Count);
        return new(FormattableString.Invariant($"acting/{date.DayNumber}"), date, 0,
            ticket?.PartyId, ticket?.Party, Acting: true);
    }

    internal static CountryState Review(CountryState state, CountryDefinition definition, DateOnly date,
        ExecutiveCycle cycle, DelegationVote vote, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (state.Politics is not { Congress: { } congress } life ||
            state.Institutions?.Government is { Suspended: true } or { NewConstitution: true } ||
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head != HeadSelection.Electors ||
            cycle.Result is not { HouseDecision: true, Winner.Length: 0 } ballot)
            return state with { ExecutiveCycle = cycle with { Delegation = null } };
        var slate = vote.Finalists.Where(c => ExecutiveCalendar.IsLivingCandidate(cycle, c.Name)).ToArray();
        var result = Count(state.Assembly, congress, life, slate, (ballot.Division?.Round ?? 0) + 1);
        var winner = result.Quorum ? slate.FirstOrDefault(c => result.Votes[c.PartyId] >= result.Required) : null;
        if (winner != null)
        {
            var inauguration = date < vote.Inauguration ? vote.Inauguration : date;
            var reelected = !cycle.Officeholder.Acting && winner.Name != null && winner.Name == cycle.Officeholder.Name;
            const string kind = "executive_election";
            events?.Add(new(ElectionCalendar.EventId(cycle.LastElection, kind, definition.Id), kind, date, definition.Id, null,
                "Presidential election", $"{winner.Party} won the presidency.",
                ElectionCalendar.EventId(cycle.LastElection, "executive_delegations", definition.Id), winner));
            var decided = cycle with
            {
                Result = ballot with { Division = result, Winner = winner.PartyId },
                Delegation = null,
                PendingTransition = new(inauguration, reelected, winner, vote.TermYears)
            };
            var elected = state with { ExecutiveCycle = decided };
            return inauguration > date ? elected : ExecutiveCalendar.Advance(elected, definition, date, events);
        }
        var holder = cycle.Officeholder;
        if (date >= vote.Inauguration && (!holder.Acting || holder.TermStarted < vote.Inauguration))
        {
            holder = Acting(congress, slate, date);
            const string kind = "acting_president";
            events?.Add(new(ElectionCalendar.EventId(date, kind, definition.Id), kind, date, definition.Id, null,
                "Acting presidency", "Delegations have not elected a president. A temporary officeholder has taken over.", null));
        }
        var next = date.AddDays(Math.Min(14, DateOnly.MaxValue.DayNumber - date.DayNumber));
        if (date < vote.Inauguration && next > vote.Inauguration) next = vote.Inauguration;
        return state with
        {
            ExecutiveCycle = cycle with
            {
                Officeholder = holder,
                Result = ballot with { Division = result },
                Delegation = next < cycle.NextElection ? vote with { Next = next } : null
            }
        };
    }
}
