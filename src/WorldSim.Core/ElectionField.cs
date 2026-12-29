namespace WorldSim.Core;

// The set of affiliations visible today can differ from a closed ballot.
// It never consults future election returns, names or survey weights.
public static class ElectionField
{
    public static string? Alliance(ConstitutionalRules? law, string? ticket)
    {
        if (ticket == null || law?.Sharing?.Alliances is not { } alliances) return ticket;
        foreach (var group in alliances)
            if (group.Lists.Contains(ticket)) return group.Id;
        return ticket;
    }

    private static bool Permitted(CountryDefinition country, CountryState state, string ticket, DateOnly on,
        out string? list)
    {
        var order = state.Institutions?.Government;
        var law = order?.Charter ?? country.Charter;
        if (!Permitted(order, law, ticket, on, out list)) return false;
        if (state.Assembly?.OpeningExecutive?.Ticket == ticket && ExecutiveCaucus.Current(state, order) is { } group)
            return Permitted(order, law, group, on, out list);
        return true;
    }

    internal static CandidateReview? Review(RegimeState? order, ConstitutionalRules? law)
    {
        if (order?.Vetting is not { } review || order.Suspended) return null;
        if (review.CommissionParty != null)
            return order.ElectoralBias >= 8 && order.SuppressedParty != review.CommissionParty &&
                law?.Procedure.GuardianReview == false ? review : null;
        return law?.Procedure.GuardianReview == true ? review : null;
    }

    internal static bool Permitted(RegimeState? order, ConstitutionalRules? law, string ticket, DateOnly on,
        out string? list)
    {
        var review = Review(order, law);
        list = Alliance(law, ticket);
        return (order?.SuppressedParty is not { } blocked || blocked != ticket && blocked != list) &&
            review?.Bars(ticket, on) != true && (ticket == list || review?.Bars(list, on) != true);
    }

    // Several names on the same joint ticket offer one choice. With
    // no counted slate the result is unknown, not an uncontested win.
    internal static bool Unopposed(ConstitutionalRules? law, IEnumerable<string> tickets)
    {
        string? first = null;
        foreach (var id in tickets)
        {
            var ticket = Alliance(law, id);
            if (first == null) first = ticket;
            else if (first != ticket) return false;
        }
        return first != null;
    }

    internal static bool ReceivedVotes(IReadOnlyList<RegionalBallot> ballots, string party)
    {
        for (var i = 0; i < ballots.Count; i++)
        {
            var b = ballots[i];
            if (b.Votes.GetValueOrDefault(party) > 0 || b.ListVotes?.GetValueOrDefault(party) > 0)
                return true;
        }
        return false;
    }

    // Losing an election, or a fall in the competition index, does not by
    // itself deregister a party. Use the current elected chamber only. A
    // reserved seat or an appointed assembly is not a popular mandate.
    internal static bool RetainsRegistration(CountryState state, RegimeState order, string party, DateOnly on)
    {
        if (order.Military || !order.PermitsElections(state) ||
            order.Charter?.Executive is not (ExecutiveModel.Parliamentary or ExecutiveModel.Dual or
                ExecutiveModel.Presidential or ExecutiveModel.AssemblyPresident or ExecutiveModel.Directory) ||
            state.Assembly is not { Constituent: false, Provisional: false } chamber ||
            state.ElectionCycle is not { SuspendedOn: null, ReviewOn: null, RerunOrderedOn: null } cycle ||
            cycle.LastElection != chamber.Election || chamber.Election > on ||
            state.NextElection == DateOnly.MaxValue || state.NextElection < on ||
            state.Politics?.System.Act?.ReservedParty == party || party is "civic-bloc" or "civic-forum" ||
            !Permitted(order, order.Charter, party, on, out _)) return false;
        // A temporary refusal to certify candidates cannot also cancel
        // their list's standing for the following election.
        if (order.Registration?.Bars(party, chamber.Election) == true) return true;
        // Opening chambers may only have a seat count. Where votes are
        // recorded, they also protect parties without any surviving seats.
        return chamber.Ballots is { Count: > 0 } ballots
            ? ReceivedVotes(ballots, party) : chamber.Seats.GetValueOrDefault(party) > 0;
    }

    // A ban or a ruling can take effect in between the regular monthly surveys.
    // Preserve party indices used by regional support arrays and the survey itself.
    public static PoliticalLife AtPoll(PoliticalLife life, RegimeState? order, ConstitutionalRules? charter,
        DateOnly on)
    {
        var law = order?.Charter ?? charter;
        if (order?.SuppressedParty == null && Review(order, law) == null)
            return life;
        System.Collections.Immutable.ImmutableArray<PoliticalParty>.Builder? changes = null;
        for (var i = 0; i < life.Parties.Length; i++)
        {
            var party = life.Parties[i];
            if (!party.Admitted || Permitted(order, law, party.Id, on, out _)) continue;
            changes ??= life.Parties.ToBuilder();
            changes[i] = party with { Admitted = false, Campaign = 0, Official = 0 };
        }
        return changes == null ? life : life with { Parties = changes.MoveToImmutable() };
    }

    public static bool Admitted(CountryDefinition country, CountryState state, string ticket, DateOnly on)
    {
        if (!Permitted(country, state, ticket, on, out var list)) return false;
        // A registered independent or a finalist from an ongoing opening
        // contest does not have to hold any seats in the outgoing chamber.
        if (state.Politics != null)
            foreach (var party in state.Politics.Parties)
                if (party.Id == list) return party.Admitted;
        return true;
    }

    internal static OpeningCampaign? Campaign(CountryDefinition country, CountryState state, DateOnly on) =>
        state.Institutions?.Government?.NewConstitution != true && state.Assembly is { } current &&
        current.Election == country.Assembly?.Opening.Date &&
        country.PoliticalBaseline?.Landscape?.Campaign is { } launch && !(launch.AsOf > on) ? launch : null;

    public static ExecutiveCampaign? Presidency(CountryDefinition country, CountryState state, DateOnly on) =>
        state.Institutions?.Government?.NewConstitution != true &&
        country.ExecutiveElectionLaw is { } law && state.ExecutiveCycle?.NextElection == law.FirstElection &&
        country.PoliticalBaseline?.Landscape?.Presidency is { } poll && poll.AsOf <= on ? poll : null;

    // Enumerated only when a user opens the national detail. At the start
    // the first monthly register is not yet available. A list can already be
    // active in the opening campaign even if it won no seats last time.
    public static IEnumerable<(string Id, string Label)> Groups(CountryDefinition country, CountryState state,
        DateOnly on, bool presidential)
    {
        var next = presidential ? state.ExecutiveCycle?.NextElection : state.NextElection;
        if (next == null || next == DateOnly.MaxValue || state.Institutions?.Government?.Suspended == true)
            yield break;
        var poll = presidential ? Presidency(country, state, on) : null;
        bool Open(string id) => (poll?.RegisteredOnly != true || poll.Support.ContainsKey(id)) &&
            Permitted(country, state, id, on, out _);
        if (state.Politics is { } active)
        {
            foreach (var party in active.Parties)
                if (party.Admitted && Open(party.Id)) yield return (party.Id, party.Name);
        }
        else if (country.Assembly is { } house && state.Assembly is { } current)
        {
            var start = Campaign(country, state, on);
            foreach (var (id, group) in house.Parties)
            {
                if (group.Unaffiliated || group.Appointed || !Open(id)) continue;
                if (start?.Replace != true && current.Seats.GetValueOrDefault(id) > 0 ||
                    start?.Support.ContainsKey(id) == true || poll?.Support.ContainsKey(id) == true)
                    yield return (id, group.Name);
            }
        }

        if (!presidential || state.ExecutiveCycle is not { } cycle || country.ExecutiveElectionLaw is not { } law)
            yield break;
        var holder = cycle.Officeholder;
        var nominee = poll?.Support.ContainsKey("independent") == true;
        var returning = nominee && poll!.IncumbentTicket == "independent";
        if (returning && (holder.Name != law.OpeningOfficeholder.Name ||
            holder.TermStarted != law.OpeningOfficeholder.TermStarted)) yield break;
        if (poll == null && !holder.Acting && (holder.Party == "Independent" || holder.PartyId == "independent"))
            returning = true;
        if (returning && state.Institutions?.Government?.UnlimitedTerms != true &&
            !law.RulesFor(on, cycle.NextElection).CanStand(cycle, holder.Name)) yield break;
        if ((returning || nominee) && Open("independent") && (!returning || holder.PartyId == null ||
            Permitted(country, state, holder.PartyId, on, out _)))
            yield return (returning ? holder.PartyId ?? "independent" : "independent", "Independent");
    }
}
