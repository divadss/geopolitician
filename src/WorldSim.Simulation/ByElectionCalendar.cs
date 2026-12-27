using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ByElectionCalendar
{
    private static readonly RepeatBallotLaw Ordinary = new(4);

    // Poll on the last Sunday inside the time allowed. The date comes
    // from the vacancy and the rule, never from a later election result.
    internal static DateOnly? Schedule(DateOnly from, DateOnly nextGeneral, RepeatBallotLaw law, bool repeat = false)
    {
        var months = repeat ? law.Again ?? law.Months : law.Months;
        if ((9999 - from.Year) * 12 + 12 - from.Month < months) return null;
        var end = from.AddMonths(months);
        // An approaching statutory blackout can shorten the window.
        // Leave time for nominations. Never advance the next general poll.
        var earliest = law.NoticeMonths == 0 ? from.AddDays(28) : from.AddMonths(law.NoticeMonths);
        for (var due = end.AddDays(-(int)end.DayOfWeek); due >= earliest; due = due.AddDays(-7))
            if (Allowed(due, nextGeneral, law)) return due;
        return null;
    }

    private static bool Allowed(DateOnly day, DateOnly nextGeneral, RepeatBallotLaw law)
    {
        if (day >= nextGeneral || day.Year == nextGeneral.Year && day.Month <= law.ClosedThrough ||
            (nextGeneral.Year - 1) * 12 + nextGeneral.Month <= law.ProtectedMonths) return false;
        var boundary = nextGeneral.AddMonths(-law.ProtectedMonths);
        return day < boundary || law.AllowAtBoundary && day == boundary;
    }

    internal static AssemblyState Opening(AssemblyState chamber, AssemblyDefinition definition, DateOnly start,
        DateOnly? nextGeneral = null)
    {
        if (definition.Map?.National?.Repeat is not { Opening: { } empty } law || chamber.Provisional ||
            chamber.Constituent || empty.Values.Sum() > chamber.Seats.Values.Sum() - chamber.Occupied()) return chamber;
        // An older caucus can already have replaced some of the original
        // members. Never restart this deadline simply by loading a save.
        var since = definition.Caucuses?.Since ?? chamber.Election;
        if (since > start) return chamber;
        var due = Schedule(since, nextGeneral ?? DateOnly.MaxValue, law);
        return due > start ? chamber with { Supplementary = new(due.Value, empty, 0) } : chamber;
    }

    internal static AssemblyState AfterPoll(CountryState c, AssemblyDefinition definition, AssemblyState chamber,
        IReadOnlyList<RegionalBallot> ballots, DateOnly day)
    {
        if (!chamber.Seats.TryGetValue("vacant", out var empty) || empty <= 0 ||
            c.Politics is not { } life || ballots.Count == 0) return chamber;
        var plan = Plan(definition, chamber, life);
        if (plan == null && (!Direct(life.System) || definition.Map?.National != null)) return chamber;
        var law = plan?.Repeat ?? Ordinary;
        var due = Schedule(day, c.NextElection, law);
        if (due == null) return chamber;
        Dictionary<string, int> districts = new(StringComparer.Ordinal);
        foreach (var b in ballots)
        {
            if (b.Seats == null || !b.Seats.TryGetValue("vacant", out var count) || count <= 0) continue;
            districts.Add(b.RegionId, count);
            empty -= count;
        }
        // A cap may leave a list seat unassignable. Only a wholly invalid
        // list poll can be repeated, without touching any direct mandates.
        var lists = law.ListQuorum > 0 && plan?.ListSeats == empty ? empty : 0;
        if (empty < 0 || districts.Count == 0 && lists == 0) return chamber;
        return chamber with { Supplementary = new(due.Value, districts, lists) };
    }

    private static bool Direct(PoliticalSystem system) =>
        system.Method is "Plurality" or "Alternative vote" or "Two rounds" && system.Act?.Allocation == null;

    private static NationalTier? Plan(AssemblyDefinition definition, AssemblyState house, PoliticalLife life) =>
        life.Power.CharterAdopted == null && definition.Map?.National is { } plan &&
            plan.Applies(life.System, house.OrdinarySize(life.System.Act)) ? plan : null;

    // Only prospective pledges change. A completed investiture remains
    // a record of the votes cast by the house as it stood on that date.
    internal static CabinetAppointment? Pledges(AssemblyState before, AssemblyState after,
        IReadOnlyDictionary<string, int> gains, DateOnly on)
    {
        if (before.Pending is not { Negotiated: true, Presidential: null, Division: { } ballot } pending ||
            pending.Date < on || pending.Date != ballot.On || gains.Count == 0) return before.Pending;
        var prior = before.Division(0);
        var vote = ballot.Votes;
        if (vote.Total != prior.Total || vote.Vacancies != prior.Vacancies || vote.No < 0) return pending;
        var yes = vote.Yes;
        var abstain = vote.Abstain;
        foreach (var (id, count) in gains)
        {
            if (pending.Parties.Contains(id) || pending.Confidence?.Backs(id, pending.Date) == true) yes += count;
            else if (pending.Confidence is { AbstainOnly: true } pact && pact.Active(pending.Date) &&
                pact.Parties.Contains(id)) abstain += count;
        }
        var revised = after.Division(yes, abstain, vote.Absent);
        return pending with { Division = ballot with { Votes = revised } };
    }

    internal static CountryState Advance(CountryState c, CountryDefinition definition, DateOnly day,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Assembly is not { Supplementary: { } poll } chamber || poll.Due != day) return c;
        var cleared = chamber with { Supplementary = null };
        CountryState Cancel() => c with { Assembly = cleared };
        if (definition.Assembly is not { } profile || c.Politics is not { } life ||
            c.Institutions?.Government is { NewConstitution: true } or { Suspended: true } ||
            c.ElectionCycle is not { SuspendedOn: null, ReviewOn: null, RerunOrderedOn: null } ||
            day >= c.NextElection || chamber is { Constituent: true } or { Provisional: true })
            return Cancel();

        life = ElectionField.AtPoll(life, c.Institutions?.Government, definition.Charter, day);
        var plan = Plan(profile, chamber, life);
        var law = plan?.Repeat ?? Ordinary;
        if (plan == null && (!Direct(life.System) || profile.Map?.National != null) ||
            !Allowed(day, c.NextElection, law) || poll.Seats > chamber.Seats.Values.Sum() - chamber.Occupied())
            return Cancel();

        Dictionary<string, int> gains = new(StringComparer.Ordinal);
        Dictionary<string, int> outstanding = new(StringComparer.Ordinal);
        var lists = poll.ListSeats;
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        void Award(Dictionary<string, int> result)
        {
            foreach (var (id, count) in result)
                if (count > 0 && !AssemblyState.Vacant(id)) gains[id] = gains.GetValueOrDefault(id) + count;
        }

        if (poll.Districts.Count > 0)
        {
            var electorate = life.Regions.ToDictionary(r => r.Id, StringComparer.Ordinal);
            var odds = plan == null ? 0 : NationalTickets.Odds(plan, profile, chamber, life.Trust);
            var joint = profile.Map?.JointNominations == true;
            var runoff = plan?.Runoff ?? (life.System.Method == "Two rounds"
                ? definition.Charter?.Representation?.Runoff ?? new DistrictRunoff() : null);
            var preferences = runoff != null || life.System.Method == "Alternative vote"
                ? new DistrictPreferences(parties, joint, runoff, plan?.Independent) : null;
            var nominations = joint && preferences == null ? new ElectoralAlliances.Nominations(parties) : null;
            foreach (var (id, count) in poll.Districts)
            {
                if (!electorate.TryGetValue(id, out var region)) continue;
                // An opposition administration can prevent a ballot in its
                // own area without cancelling the rest of the election.
                if (RegionalAuthority.Find(c.Institutions?.Government, id) is { Rule: LocalRule.Rival or LocalRule.Foreign, Control: >= .5 })
                {
                    outstanding.Add(id, count);
                    continue;
                }
                var group = new JointDistrict(id);
                void Include(Constituency r)
                {
                    var weights = PoliticalBallots.Weights(life, r);
                    if (plan != null) NationalTickets.CandidateWeights(weights, life, r, plan.Independent, odds);
                    var cast = (long)Math.Round(r.Eligible * r.Turnout / 100);
                    group.Include(r.Eligible, cast, RegionalVoting.Apportion(weights, cast));
                }
                Include(region);
                if (plan?.Within != null)
                    foreach (var (part, main) in plan.Within)
                        if (id == main && electorate.TryGetValue(part, out var area)) Include(area);
                var turnout = 100d * group.Turnout / Math.Max(1L, group.Eligible);
                if (turnout < law.DirectQuorum || group.Votes.Count == 0)
                {
                    outstanding.Add(id, count);
                    continue;
                }
                var won = preferences?.Count(group.Votes, count, id, day, turnout, group.Turnout, null) ??
                    PoliticalBallots.Districts(life.System.Method, group.Votes, count, id, day, nominations);
                Award(won);
                var open = won.GetValueOrDefault("vacant");
                if (open > 0) outstanding.Add(id, open);
            }
        }

        if (lists > 0 && plan?.ListSeats == lists)
        {
            var votes = new Dictionary<string, double>(StringComparer.Ordinal);
            long eligible = 0, cast = 0;
            foreach (var region in life.Regions)
            {
                eligible += region.Eligible;
                var count = (long)Math.Round(region.Eligible * region.Turnout / 100);
                cast += count;
                foreach (var (id, n) in RegionalVoting.Apportion(PoliticalBallots.Weights(life, region), count))
                    votes[id] = votes.GetValueOrDefault(id) + n;
            }
            if (law.ValidList(cast, eligible))
            {
                var award = NationalTickets.Allocate(votes, cast, chamber.Seats, plan, life.System.Threshold,
                    plan.JointThreshold == null ? null : RegionalLists.Partners(life));
                Award(award);
                lists = award.GetValueOrDefault("vacant");
            }
        }

        var filled = gains.Values.Sum();
        var seats = new Dictionary<string, int>(chamber.Seats, StringComparer.Ordinal);
        var remove = filled;
        foreach (var (id, count) in chamber.Seats)
        {
            if (remove == 0) break;
            if (!AssemblyState.Vacant(id)) continue;
            if (remove >= count) seats.Remove(id);
            else seats[id] -= remove;
            remove -= Math.Min(remove, count);
        }
        foreach (var (id, n) in gains) seats[id] = seats.GetValueOrDefault(id) + n;

        SupplementaryPoll? next = null;
        // A longer deadline for another failed district ballot never
        // postpones a list vote. Hold both on the earlier legal date.
        var districtDeadline = lists == 0 || outstanding.Count > 0 && law.Again < law.Months;
        if ((outstanding.Count > 0 || lists > 0) &&
            Schedule(day, c.NextElection, law, districtDeadline) is { } date)
            next = new(date, outstanding, lists);
        var returned = cleared with
        {
            Seats = seats.ToFrozenDictionary(StringComparer.Ordinal),
            Supplementary = next,
            LastSupplementary = new(day, gains, poll.Seats - filled)
        };
        if (chamber.Pending?.Division != null && filled > 0)
            returned = returned with { Pending = Pledges(chamber, returned, gains, day) };
        const string type = "legislative_by_election";
        var cause = chamber.Election == profile.Opening.Date ? null :
            ElectionCalendar.EventId(chamber.Election, "general_election", c.Id);
        events?.Add(new(ElectionCalendar.EventId(day, type, c.Id), type, day, c.Id, null,
            "Supplementary election", FormattableString.Invariant($"Voters filled {filled} of {poll.Seats} vacant seats."), cause));
        return c with { Assembly = returned };
    }
}
