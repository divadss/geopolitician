using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExecutiveCampaigns
{
    // At an individual election candidates compete without registering a
    // political party. A ban on a party list cannot enable this fallback.
    internal static bool Individual(CountryDefinition country, CountryState state)
    {
        if (state.Politics is not { } life || life.Parties.Any(p => p.Admitted) ||
            state.Institutions?.Government is { } g &&
            (g.SuppressedParty != null || g.Suspended || g.Charter?.Procedure.GuardianReview == true ||
                ElectionField.Review(g, g.Charter) != null)) return false;
        return state.Assembly is { } house && PoliticalBallots.Occupied(house) > 0 &&
            house.Seats.All(s => s.Value == 0 || AssemblyState.Vacant(s.Key) ||
                country.Assembly?.Parties.GetValueOrDefault(s.Key)?.Unaffiliated == true);
    }

    private static ElectionCandidate Challenger(string ticket, string party, DateOnly poll, int weight) =>
        new(FormattableString.Invariant($"nominee/{ticket}/{poll.DayNumber}"), ticket, party, weight);

    internal static ElectionCandidate[] Independents(CountryState state, DateOnly poll, bool canRun)
    {
        var life = state.Politics!;
        var holder = state.ExecutiveCycle!.Officeholder;
        var support = Math.Clamp(.55 * state.GovernmentSupport + .45 * PoliticalMonth.CivicSupport(life.Power), 3, 97);
        var score = canRun ? support : 50 + .25 * (support - 50) + .08 * (life.Trust - 50);
        var votes = (int)Math.Round(1000 * score);
        return
        [
            canRun ? new(holder.Name, "independent-incumbent", "Independent", votes)
                : Challenger("independent-first", "Independent", poll, votes),
            Challenger("independent-second", "Independent", poll, 100000 - votes)
        ];
    }

    internal static bool Unaffiliated(ExecutiveOfficeholder holder) =>
        holder.Party == "Independent" || holder.PartyId == "independent";

    // A parliamentary poll can fall between the opening survey and the
    // presidential vote, before the first monthly party register exists.
    // Use the new votes only if all party tickets can be matched. A joint
    // slate with an unknown split cannot allocate its entire support to the
    // one remaining party whose identifier happens to be unchanged.
    private static IReadOnlyDictionary<string, double>? EarlyReturns(AssemblyState? seats, ExecutiveCampaign survey,
        DateOnly poll)
    {
        if (seats == null || seats.Election <= survey.AsOf || seats.Election > poll) return null;
        if (seats.Ballots is not { Count: > 0 } ballots)
            return survey.Support.Keys.All(id => id == "independent" || seats.Seats.ContainsKey(id)) ? null : survey.Support;

        var votes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var regional in ballots)
            foreach (var (id, count) in regional.ListVotes ?? regional.Votes)
                if (count > 0) votes[id] = votes.GetValueOrDefault(id) + count;
        return survey.Support.Keys.All(id => id == "independent" || votes.ContainsKey(id)) ? votes : survey.Support;
    }

    // Parliamentary and presidential lists can differ. The opening survey
    // decays as the game advances. It cannot revive a defeated party or
    // override screening, registration, a term limit or a changed office.
    internal static IEnumerable<ElectionCandidate> Nominees(CountryDefinition country, CountryState c,
        DateOnly poll, ExecutiveCampaign survey)
    {
        var law = country.ExecutiveElectionLaw!;
        var cycle = c.ExecutiveCycle!;
        var holder = cycle.Officeholder;
        var order = c.Institutions?.Government;
        var guardian = ElectionField.Review(order, order?.Charter ?? country.Charter);
        var seats = c.Assembly;
        var recent = c.Politics == null ? EarlyReturns(seats, survey, poll) : null;
        var size = seats == null || c.Politics != null || recent != null ? 0 : PoliticalBallots.Occupied(seats);
        var choices = new List<Nomination>(Math.Max(survey.Support.Count, c.Politics?.Parties.Length ?? 0));
        double reported = 0, partyVotes = 0, independent = 0;
        foreach (var (ticket, share) in survey.Support)
        {
            if (ticket == order?.SuppressedParty || guardian?.Bars(ticket, poll) == true) continue;
            var incumbent = survey.IncumbentTicket == ticket && holder.TermStarted == law.OpeningOfficeholder.TermStarted &&
                holder.Name == law.OpeningOfficeholder.Name;
            if (ticket == "independent")
            {
                if (survey.IncumbentTicket == ticket && !incumbent) continue;
                independent = incumbent ? .5 * share + .5 * c.GovernmentSupport : share;
                choices.Add(new(ticket, "Independent", share, independent, incumbent));
            }
            else
            {
                var party = c.Politics?.Parties.FirstOrDefault(p => p.Id == ticket);
                if (c.Politics != null && party?.Admitted != true) continue;
                var label = party?.Name ?? country.Assembly?.Parties.GetValueOrDefault(ticket)?.Name;
                if (label == null) continue;
                var current = party?.Official ?? recent?.GetValueOrDefault(ticket) ??
                    country.PoliticalBaseline?.Parties.GetValueOrDefault(ticket)?.Votes ??
                    (size > 0 ? 100d * seats!.Seats.GetValueOrDefault(ticket) / size : share);
                choices.Add(new(ticket, label, share, current, incumbent));
                partyVotes += current;
            }
            reported += share;
        }
        // A pre-election poll is not a closed candidate register.
        if (!survey.RegisteredOnly && c.Politics != null)
            foreach (var list in c.Politics.Parties)
            {
                if (survey.Support.ContainsKey(list.Id) || !list.Admitted || list.Id == order?.SuppressedParty ||
                    guardian?.Bars(list.Id, poll) == true || list.Official <= 0) continue;
                choices.Add(new(list.Id, list.Name, 0, list.Official, false));
                partyVotes += list.Official;
            }

        // Both components must represent the same electorate. Parliamentary
        // lists divide the share left after an independent nomination. A
        // withdrawn ticket must not attenuate the remaining survey twice.
        var prior = reported <= 0 ? 0 : partyVotes <= 0 ? 1 :
            Math.Exp(-Math.Max(0, poll.DayNumber - survey.AsOf.DayNumber) / 180d);
        var observed = reported > 0 ? 100 * prior / reported : 0;
        var currentScale = partyVotes > 0 ? (1 - prior) * (100 - independent) / partyVotes : 0;
        foreach (var choice in choices)
        {
            var current = choice.Ticket == "independent" ? 1 - prior : currentScale;
            var weight = (int)Math.Round(1000 * (choice.Share * observed + choice.Current * current));
            if (weight <= 0 && choice.Share == 0) continue;
            weight = Math.Max(1, weight);
            yield return choice.Incumbent ? new(holder.Name, choice.Ticket, choice.Party, weight) :
                Challenger(choice.Ticket, choice.Party, poll, weight);
        }
    }

    private readonly record struct Nomination(string Ticket, string Party, double Share, double Current, bool Incumbent);

    // An unaffiliated incumbent can run without claiming the leadership of
    // whichever party currently heads the legislature.
    internal static IEnumerable<ElectionCandidate> IncludeIndependent(IEnumerable<ElectionCandidate> nominees,
        ExecutiveOfficeholder holder, CountryState state)
    {
        var trust = state.Politics!.Power;
        var share = Math.Clamp(.45 * state.GovernmentSupport + .35 * trust.Legitimacy +
            .2 * trust.Approval + .1 * (trust.MediaControl - trust.Competition), 5, 85);
        // A disqualified list does not donate its share to the incumbent.
        var parties = nominees.ToArray();
        var total = parties.Sum(choice => (long)choice.Weight);
        if (total <= 0) share = 100;
        else
        {
            var scale = 1000 * (100 - share) / total;
            foreach (var choice in parties)
                yield return choice with { Weight = Math.Max(1, (int)Math.Round(choice.Weight * scale)) };
        }
        yield return new(holder.Name, holder.PartyId ?? "independent", "Independent", (int)Math.Round(1000 * share));
    }
}
