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
            (g.SuppressedParty != null || g.Suspended || g.Charter?.Procedure.GuardianReview == true)) return false;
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
        var guardian = (order?.Charter ?? country.Charter)?.Procedure.GuardianReview == true ? order?.Vetting : null;
        var prior = Math.Exp(-(poll.DayNumber - survey.AsOf.DayNumber) / 180d);
        var reported = survey.Support.Values.Sum();
        var seats = c.Assembly;
        var size = seats == null ? 0 : PoliticalBallots.Occupied(seats);
        foreach (var (ticket, share) in survey.Support)
        {
            if (ticket == order?.SuppressedParty || guardian?.Bars(ticket, poll) == true) continue;
            var independent = ticket == "independent";
            var party = c.Politics?.Parties.FirstOrDefault(p => p.Id == ticket);
            if (!independent && c.Politics != null && party?.Admitted != true) continue;
            var returns = country.PoliticalBaseline?.Parties.GetValueOrDefault(ticket)?.Votes ??
                (size > 0 && !independent ? 100d * seats!.Seats.GetValueOrDefault(ticket) / size : share);
            var current = party?.Official ?? returns;
            var incumbent = survey.IncumbentTicket == ticket && holder.TermStarted == law.OpeningOfficeholder.TermStarted &&
                holder.Name == law.OpeningOfficeholder.Name;
            if (independent && survey.IncumbentTicket == ticket && !incumbent) continue;
            if (independent && incumbent) current = .5 * current + .5 * c.GovernmentSupport;
            var weight = Math.Max(1, (int)Math.Round(1000 * (current + (100 * share / reported - current) * prior)));
            var label = independent ? "Independent" : party?.Name ?? country.Assembly?.Parties.GetValueOrDefault(ticket)?.Name;
            if (label == null) continue;
            yield return incumbent ? new(holder.Name, ticket, label, weight) : Challenger(ticket, label, poll, weight);
        }
        // A pre-election poll is not a closed candidate register.
        if (survey.RegisteredOnly || c.Politics == null) yield break;
        foreach (var list in c.Politics.Parties)
        {
            if (survey.Support.ContainsKey(list.Id) || !list.Admitted || list.Id == order?.SuppressedParty ||
                guardian?.Bars(list.Id, poll) == true) continue;
            var weight = (int)Math.Round(1000 * (1 - prior) * list.Official);
            if (weight > 0) yield return Challenger(list.Id, list.Name, poll, weight);
        }
    }

    // An unaffiliated incumbent can run without claiming the leadership of
    // whichever party currently heads the legislature.
    internal static IEnumerable<ElectionCandidate> IncludeIndependent(IEnumerable<ElectionCandidate> nominees,
        ExecutiveOfficeholder holder, CountryState state)
    {
        var trust = state.Politics!.Power;
        var share = Math.Clamp(.45 * state.GovernmentSupport + .35 * trust.Legitimacy +
            .2 * trust.Approval + .1 * (trust.MediaControl - trust.Competition), 5, 85);
        foreach (var choice in nominees)
            yield return choice with { Weight = Math.Max(1, (int)Math.Round(choice.Weight * (100 - share) / 100)) };
        yield return new(holder.Name, holder.PartyId ?? "independent", "Independent", (int)Math.Round(1000 * share));
    }
}
