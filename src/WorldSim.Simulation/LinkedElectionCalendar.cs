using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A confirmed assembly election can also supply the presidential vote
// or a field of qualified MPs. Neither route is a cabinet negotiation.
internal static class LinkedElectionCalendar
{
    internal static ParliamentaryOfficeholder? Opening(CountryDefinition def)
    {
        if (def.Charter?.Representation?.Presidency is not { } law || def.Leadership == null) return null;
        var party = law.OpeningParty == null ? null : def.Assembly?.Parties.GetValueOrDefault(law.OpeningParty)?.Name;
        return new(null, def.Leadership.Opening.InOfficeSince, party);
    }

    internal static RegimeState Align(CountryState c, CountryDefinition def, RegimeState g, LinkedPresidency law, DateOnly date)
    {
        var due = c.Assembly?.Nomination?.Due ?? c.NextElection;
        if (g.Indirect is { } current)
            return current.Next == due ? g : g with { Indirect = current with { Next = due } };
        var first = c.Assembly?.Election <= law.OpeningPoll;
        var party = first ? law.OpeningParty : c.Assembly?.Cabinet is [var firstParty, ..] ? firstParty : g.GoverningParty;
        var start = c.NationalOffice?.InOfficeSince ?? def.Leadership?.Opening.InOfficeSince ?? date;
        return g with
        {
            GoverningParty = party,
            Indirect = new(party, start, due, 0, 0)
            {
                Terms = first ? law.OpeningTerms : 1,
                LastPoll = first ? law.OpeningPoll : c.Assembly?.Election
            }
        };
    }

    // Before linkage the original charter stored an ordinary cabinet vote.
    // Preserve completed mandates and reforms. No old party can acquire a
    // presidential term by completing an obsolete cabinet negotiation.
    internal static CountryState Restore(CountryState c, CountryDefinition def, DateOnly date)
    {
        if (def.Charter?.Representation?.Presidency is not { } law ||
            c.Institutions?.Government is not
            {
                Suspended: false, NewConstitution: false,
                Charter: { Executive: ExecutiveModel.Presidential, Head: HeadSelection.Popular or HeadSelection.Electors } old
            } g ||
            old.Representation?.Presidency != null) return c;
        var rules = old with
        {
            Head = def.Charter.Head,
            Representation = (old.Representation ?? new()) with { Presidency = law }
        };
        var first = c.Assembly?.Election <= law.OpeningPoll;
        c = c with
        {
            NationalOffice = first ? Opening(def) : c.NationalOffice,
            ExecutiveCycle = null,
            Assembly = c.Assembly is { Pending: not null } house ? house with { Pending = null } : c.Assembly
        };
        var order = Align(c, def, g with { Charter = rules, Indirect = null }, law, date);
        return c with { Institutions = c.Institutions with { Government = order } };
    }

    private static DateOnly After(DateOnly date, int days) =>
        date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    internal static CountryState Advance(CountryState prior, CountryState c, CountryDefinition def, DateOnly date,
        int seed, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Institutions?.Government is not { Suspended: false, NewConstitution: false } g ||
            g.Charter?.Representation?.Presidency is not { } law ||
            c.Assembly is not { Provisional: false, Constituent: false, Pending: null } elected ||
            c.ElectionCycle is not { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null }) return c;
        var newHouse = elected.Election == date && prior.Assembly?.Election != elected.Election ||
            prior.Assembly is { Provisional: true } reviewed && reviewed.Election == elected.Election;
        if (newHouse && law.Mode == LinkedSelection.PresidentialList)
        {
            var votes = ListVotes(c, def);
            if (votes.Count == 0) return Repeat(c, date, events);
            var winner = votes.OrderByDescending(item => item.Value)
                .ThenBy(item => RandomEventCalendar.Sample(seed, date, "tied lists", c.Id + "/" + item.Key))
                .ThenBy(item => item.Key, StringComparer.Ordinal).First();
            return Confirm(c, def, g, elected, date, winner.Key, CanReturn(g, law, winner.Key),
                winner.Value, votes.Values.Sum(), votes.Count, events);
        }
        if (law.Mode != LinkedSelection.HouseNomination) return c;
        if (newHouse)
        {
            var qualified = Nominate(c, def, g, law, date, seed);
            // No invented members or second seat for an ineligible incumbent.
            if (qualified.Length < law.Minimum) return Repeat(c, date, events);
            var due = After(date, law.DelayDays);
            events?.Add(new(ElectionCalendar.EventId(date, "presidential_nomination", c.Id), "presidential_nomination",
                date, c.Id, null, "Presidential candidates nominated",
                FormattableString.Invariant($"The chamber nominated {qualified.Length} members for the popular vote."),
                ElectionCalendar.EventId(elected.Election, "general_election", c.Id)));
            return c with
            {
                Assembly = elected with { Nomination = new(due, qualified) },
                Institutions = c.Institutions with
                {
                    Government = g with { Indirect = g.Indirect is { } office ? office with { Next = due } : null }
                }
            };
        }
        if (elected.Nomination is not { } ballot || ballot.Due > date || date == DateOnly.MaxValue) return c;
        var valid = ballot.Candidates.Where(n => Eligible(c, def, n.Party) &&
            (!n.Incumbent || CanReturn(g, law, n.Party))).ToArray();
        if (valid.Length < law.Minimum) return Repeat(c, date, events);
        var poll = Vote(c, def, valid, date, seed);
        if (poll.Total <= 0 || poll.Tied)
        {
            var next = After(date, 14);
            events?.Add(new(ElectionCalendar.EventId(date, "presidential_repoll", c.Id), "presidential_repoll",
                date, c.Id, null, "New presidential ballot required",
                "The national ballot did not produce a unique winner.", null));
            return c with
            {
                Assembly = elected with { Nomination = ballot with { Due = next } },
                Institutions = c.Institutions with
                {
                    Government = g with { Indirect = g.Indirect is { } office ? office with { Next = next } : null }
                }
            };
        }
        var nominee = valid[poll.Winner];
        return Confirm(c, def, g, elected, date, nominee.Party, nominee.Incumbent,
            poll.Votes, poll.Total, valid.Length, events);
    }

    private static bool CanReturn(RegimeState g, LinkedPresidency law, string? party) =>
        g.Indirect is { Acting: false } prior && prior.Party == party &&
        (g.UnlimitedTerms || law.TermLimit == 0 || prior.Terms < law.TermLimit);

    private static bool Eligible(CountryState c, CountryDefinition def, string? id)
    {
        if (id == null) return true;
        if (AssemblyState.Vacant(id) || c.Institutions?.Government?.SuppressedParty == id) return false;
        var known = def.Assembly?.Parties.GetValueOrDefault(id);
        if (known is { Appointed: true } or { Unaffiliated: true }) return false;
        return c.Politics?.Parties.FirstOrDefault(p => p.Id == id)?.Admitted ?? known != null;
    }

    internal static Dictionary<string, long> ListVotes(CountryState c, CountryDefinition def)
    {
        var votes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var b in c.Assembly?.Ballots ?? [])
            foreach (var (id, count) in b.ListVotes ?? b.Votes)
                if (count > 0) votes[id] = votes.GetValueOrDefault(id) + count;
        foreach (var id in votes.Keys.ToArray())
            if (!Eligible(c, def, id)) votes.Remove(id);
        return votes;
    }

    // The members rank up to the number of open nomination places. With
    // four places, a member casts 4, 3, 2 and 1 point, exactly once each.
    internal static ImmutableArray<PresidentialNominee> Nominate(CountryState c, CountryDefinition def,
        RegimeState g, LinkedPresidency law, DateOnly date, int seed)
    {
        var pool = new List<(PresidentialNominee Candidate, PoliticalParty? Group, double Merit, uint Key)>();
        var caucuses = new List<(string? Id, int Members, PoliticalParty? Group)>();
        var unattached = 0;
        foreach (var (id, n) in c.Assembly!.Seats.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            if (n <= 0 || AssemblyState.Vacant(id)) continue;
            var known = def.Assembly?.Parties.GetValueOrDefault(id);
            if (known?.Appointed == true) continue;
            if (known?.Unaffiliated == true) { unattached += n; continue; }
            if (Eligible(c, def, id)) caucuses.Add((id, n, c.Politics?.Parties.FirstOrDefault(p => p.Id == id)));
        }
        if (unattached > 0) caucuses.Add((null, unattached, null));
        foreach (var (id, n, group) in caucuses)
            for (var slot = 0; slot < Math.Min(n, law.Maximum); slot++)
            {
                var returning = slot == 0 && CanReturn(g, law, id);
                var key = RandomEventCalendar.Hash(FormattableString.Invariant($"{c.Id}/{id}/{slot}"));
                var merit = .15 * (group?.Credibility ?? 50) - 5 * slot + (returning ? 6 : 0) +
                    RandomEventCalendar.Roll(seed, date, key, 0x6ABu) * 15;
                pool.Add((new(id, slot, returning), group, merit, key));
            }
        if (pool.Count <= law.Maximum) return [.. pool.Select(e => e.Candidate)];

        var scores = new int[pool.Count];
        var affinity = new double[pool.Count];
        var preference = new double[pool.Count];
        Span<int> ranked = stackalloc int[law.Maximum];
        foreach (var (id, members, party) in caucuses)
        {
            var bloc = RandomEventCalendar.Hash(c.Id + "/" + id);
            for (var i = 0; i < pool.Count; i++)
            {
                var (candidate, group, merit, _) = pool[i];
                var aligned = id != null && id == candidate.Party;
                affinity[i] = merit + (aligned ? (party?.Cohesion ?? 50) * .44 :
                    group != null && party != null ? 13 - .32 * party.Program.Distance(group.Program) : 0);
            }
            for (var member = 0; member < members; member++)
            {
                for (var i = 0; i < pool.Count; i++)
                    preference[i] = affinity[i] +
                        35 * RandomEventCalendar.Roll(seed, date, unchecked(bloc + (uint)member), pool[i].Key);
                Rank(preference, ranked, scores);
            }
        }
        return [.. Enumerable.Range(0, pool.Count).OrderByDescending(i => scores[i])
            .ThenBy(i => RandomEventCalendar.Roll(seed, date, pool[i].Key, 0x4C3u))
            .Take(law.Maximum).Select(i => pool[i].Candidate)];
    }

    // Only the first few places score. Reuse the same small index window
    // for all members instead of sorting a separate object graph per ballot.
    internal static void Rank(ReadOnlySpan<double> choices, Span<int> ranked, Span<int> scores)
    {
        var used = 0;
        for (var i = 0; i < choices.Length; i++)
        {
            var insert = used;
            while (insert > 0 && choices[i] > choices[ranked[insert - 1]]) insert--;
            if (insert >= ranked.Length) continue;
            used = Math.Min(used + 1, ranked.Length);
            for (var j = used - 1; j > insert; j--) ranked[j] = ranked[j - 1];
            ranked[insert] = i;
        }
        for (var place = 0; place < used; place++) scores[ranked[place]] += used - place;
    }
    internal static (int Winner, long Votes, long Total, bool Tied) Vote(CountryState c, CountryDefinition def,
        PresidentialNominee[] candidates, DateOnly date, int seed)
    {
        if (c.Politics is not { } life || candidates.Length == 0) return default;
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        var occupied = PoliticalBallots.Occupied(c.Assembly!);
        var independentSeats = c.Assembly!.Seats.Where(s => !AssemblyState.Vacant(s.Key) &&
            def.Assembly?.Parties.GetValueOrDefault(s.Key) is { Unaffiliated: true, Appointed: false }).Sum(s => s.Value);
        var independent = occupied == 0 ? 0 : (double)independentSeats / occupied;
        var turnout = life.Regions.Sum(r => (long)Math.Round(r.Eligible * r.Turnout / 100));
        for (var i = 0; i < candidates.Length; i++)
        {
            var entry = candidates[i];
            var party = life.Parties.FirstOrDefault(p => p.Id == entry.Party);
            var draw = RandomEventCalendar.Sample(seed, date, "national presidential vote",
                FormattableString.Invariant($"{c.Id}/{entry.Party}/{entry.Slot}"));
            var appeal = .78 + .44 * draw + (entry.Incumbent ? .005 * (c.GovernmentSupport - 50) : 0);
            double votes = 0;
            foreach (var source in life.Parties)
            {
                if (!source.Admitted) continue;
                var fit = party == null ? .35 : party.Id == source.Id ? 1 :
                    Math.Clamp(.60 - .007 * party.Program.Distance(source.Program), .04, .6);
                votes += Math.Max(0, source.Official) * fit * (1 - independent);
            }
            votes += independent * (entry.Party == null ? 100 : 30);
            var shared = candidates.Count(x => x.Party == entry.Party);
            weights[i.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                votes * appeal * (.65 + .007 * (party?.Leader.Appeal ?? 50)) / shared;
        }
        var allocated = RegionalVoting.Apportion(weights, turnout);
        if (allocated.Count == 0) return default;
        var top = allocated.MaxBy(x => x.Value);
        return (int.Parse(top.Key, System.Globalization.CultureInfo.InvariantCulture), top.Value, turnout,
            allocated.Count(x => x.Value == top.Value) > 1);
    }

    // A minority on its own is not a lost division. A crisis may bring a
    // motion to the floor, then an absolute majority must actually support it.
    internal static bool ConfidenceLost(CountryState c, RegimeState g, DateOnly on, double motion)
    {
        if (g.Charter?.Representation?.Presidency is not { ConfidenceDissolves: true } ||
            g.Indirect is not { Acting: false } office || g.Suspended || g.NewConstitution ||
            g.Emergency?.Applies(on) == true || !g.PermitsElections(c) ||
            c.Politics is not { } life ||
            c.Assembly is not { Nomination: null, Provisional: false, Pending: null, Constituent: false } house ||
            c.ElectionCycle is not { EarlyElectionCalledOn: null, ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null } ||
            house.Election > office.LastPoll || on <= office.LastPoll) return false;
        var crisis = life.Power.CrisisMonths;
        var stalled = LegislativeConsent.PriorStall(house, g, on);
        var pact = life.PresidentialPact?.President == office.Party ? life.PresidentialPact : null;
        if (crisis < 2 && stalled < 3 && pact?.Crisis != true) return false;
        var pressure = Math.Clamp((48 - c.GovernmentSupport) / 55 +
            Math.Min(crisis, 8) * .04 + Math.Min(stalled, 8) * .05, 0, 1);
        if (motion >= pressure * .35) return false;
        var members = PoliticalBallots.Occupied(house);
        var yes = 0;
        foreach (var (id, seats) in house.Seats)
        {
            if (AssemblyState.Vacant(id) || id == office.Party || pact?.Partners.Contains(id) == true) continue;
            var group = life.Parties.FirstOrDefault(p => p.Id == id);
            var unity = (group?.Cohesion ?? 0) / 100;
            var backing = .25 + .50 * pressure + .25 * unity;
            yes += (int)Math.Round(seats * backing);
        }
        return yes > members / 2;
    }

    private static CountryState Repeat(CountryState c, DateOnly date, ImmutableArray<WorldEvent>.Builder? events)
    {
        events?.Add(new(ElectionCalendar.EventId(date, "early_election_called", c.Id), "early_election_called", date,
            c.Id, null, "Early legislative election called", "The assembly could not produce a valid presidential ballot.", null));
        return c with
        {
            NextElection = After(date, 60),
            ElectionCycle = c.ElectionCycle!.Call(date, c.NextElection, c.Institutions?.Government?.Charter),
            Assembly = c.Assembly! with { Nomination = null, PresidentialResult = null }
        };
    }

    private static CountryState Confirm(CountryState c, CountryDefinition def, RegimeState g, AssemblyState elected,
        DateOnly date, string? party, bool retained, long votes, long total, int candidates,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        var since = retained ? g.Indirect!.Since : date;
        var holder = party == null ? "Independent (nonpartisan)" :
            c.Politics?.Parties.FirstOrDefault(p => p.Id == party)?.Name ??
            def.Assembly?.Parties.GetValueOrDefault(party)?.Name ?? "Independent (nonpartisan)";
        var office = new IndirectMandate(party, since, c.NextElection, 0, 0)
        {
            LastPoll = date,
            Terms = retained ? g.Indirect!.Terms + 1 : 1
        };
        var cause = ElectionCalendar.EventId(elected.Election, "general_election", c.Id);
        events?.Add(new(ElectionCalendar.EventId(date, "executive_election", c.Id), "executive_election", date,
            c.Id, null, "Presidential election", "The presidential mandate was decided by popular vote.", cause,
            new(null, party ?? "independent", holder)));
        return c with
        {
            NationalOffice = new(null, since, holder),
            GovernmentTerm = c.GovernmentTerm + 1,
            GovernmentSupport = retained ? c.GovernmentSupport : 53,
            Assembly = elected with
            {
                Cabinet = party == null ? [] : [party],
                Pending = null,
                Nomination = null,
                PresidentialResult = new(date, votes, total, candidates),
                Caretaker = false,
                Confidence = null,
                ConfidenceLostOn = null,
                OutgoingSince = null
            },
            Institutions = c.Institutions! with { Government = g with { GoverningParty = party, Indirect = office } }
        };
    }
}
