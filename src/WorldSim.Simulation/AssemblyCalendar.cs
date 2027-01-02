using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class AssemblyCalendar
{
    public static AssemblyState? Initialize(AssemblyDefinition? definition, DateOnly date)
    {
        if (definition == null || definition.ConvenesOn > date) return null;
        var opening = definition.Opening;
        AssemblyState chamber = definition.Caucuses is { } caucuses && caucuses.Since <= date
            ? new(opening.Date, caucuses.Seats, caucuses.Cabinet) { StatutoryMajority = definition.StatutoryMajority }
            : new(opening.Date, opening.Seats, opening.Cabinet, Confidence: opening.Confidence)
            {
                StatutoryMajority = definition.StatutoryMajority,
                CorrectiveSeats = definition.Map?.Mixed is { } mixed
                    ? opening.Size - (mixed.PreviousSize ?? mixed.Total) : 0
            };
        if (opening.ExecutiveCaucus != null) chamber = chamber with { OpeningExecutive = opening.ExecutiveCaucus };
        return ByElectionCalendar.Opening(chamber, definition, date);
    }

    public static bool IsDue(CountryState state, CountryDefinition definition, DateOnly date) =>
        state.Assembly?.Pending?.Date == date || state.Assembly?.Confidence?.EffectiveOn == date ||
        state.Assembly?.Formation?.Due == date || state.Assembly?.Supplementary?.Due == date ||
        (state.Assembly is null && definition.Assembly?.ConvenesOn == date);

    internal static bool ConventionDue(CountryState state, CountryDefinition definition, DateOnly date) =>
        definition.Assembly is { } profile && profile.ConvenesOn == date && profile.CanConstitute(state);

    public static CountryState Convene(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (state.Assembly is not null || definition.Assembly is not { } profile || profile.ConvenesOn != date) return state;

        var chamber = profile.Chamber ?? definition.ElectionLaw?.Chamber ?? "legislature";
        const string type = "legislature_convened";
        events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
            "Legislature convenes", FormattableString.Invariant($"The {chamber} convened with {profile.Opening.Size} seats."), null));
        var chamberState = Initialize(profile, date)!;
        if (ConventionDue(state, definition, date))
            chamberState = chamberState with
            {
                Constituent = true,
                Cabinet = null,
                Confidence = null,
                Pending = null,
                Chamber = chamber
            };
        return state with { Assembly = chamberState };
    }

    public static AssemblyState? Restore(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (definition.Assembly is not { } profile)
        {
            return state.Assembly;
        }

        if (state.ElectionCycle?.SuspendedOn != null) return null;
        if (state.Assembly is { } existing)
        {
            if (existing.CorrectiveSeats == 0 && profile.Map?.Mixed is { } mixed &&
                existing.Election == profile.Opening.Date && existing.Seats.Values.Sum() == profile.Opening.Size &&
                profile.Opening.Size > (mixed.PreviousSize ?? mixed.Total))
                existing = existing with { CorrectiveSeats = profile.Opening.Size - (mixed.PreviousSize ?? mixed.Total) };
            if (state.Institutions?.Government?.NewConstitution != true)
            {
                if (profile.StatutoryMajority && !existing.StatutoryMajority)
                    existing = existing with { StatutoryMajority = true };
                if (existing.Election == profile.Opening.Date && existing.LastSupplementary == null &&
                    existing.Supplementary == null && profile.Map?.National is { Repeat.Opening: not null } tier &&
                    state.Politics is { Power.CharterAdopted: null } life && tier.Applies(life.System, existing.OrdinarySize(life.System.Act)))
                    existing = ByElectionCalendar.Opening(existing, profile, date, state.NextElection);
            }
            return !existing.Caretaker && existing.Premier == null && existing.Pending == null &&
                existing.Confidence is null && existing.LastConfidenceWithdrawal is null && existing.ConfidenceLostOn is null &&
                existing.Election == profile.Opening.Date &&
                profile.Opening is { Confidence: { } confidence, Cabinet: { } startingCabinet } &&
                existing.Cabinet?.SequenceEqual(startingCabinet, StringComparer.Ordinal) == true
                ? existing with { Confidence = confidence } : existing;
        }

        if (profile.ChamberTransitions?.Any(change => change.SuspendedOn <= date && date < change.ConvenesOn) == true)
            return null;

        if (profile.ConvenesOn > date || definition.ElectionLaw is not { } law || state.ElectionCycle is not { } cycle ||
            cycle.LastElection <= law.PreviousElection)
        {
            return Initialize(profile, date);
        }

        var winner = state.LegislativeWinner?.PartyId;
        var (seats, _) = Allocate(definition, profile, state, cycle.LastElection, law.SharedSchedule?.RenewsInParts == true, out var nonresident, winner);
        // Old snapshots already contain the appointed officeholder. Keep that cabinet decision.
        IReadOnlyList<string>? cabinet = null;
        if (law.FormsGovernment)
        {
            if (winner is not null && seats.ContainsKey(winner) && !profile.Parties[winner].Unaffiliated)
            {
                cabinet = [winner];
            }
            else
            {
                var current = state.ParliamentaryOffices?.HeadOfGovernment ?? state.NationalOffice;
                var opening = definition.ParliamentaryProfile?.HeadOfGovernment ?? definition.Leadership?.Opening;
                if (current is not null && opening is not null && current.Name == opening.Holder && current.InOfficeSince == opening.InOfficeSince)
                {
                    cabinet = profile.Opening.Cabinet;
                }
            }
        }
        return new(cycle.LastElection, seats, cabinet)
        {
            Nonresident = nonresident,
            StatutoryMajority = profile.StatutoryMajority
        };
    }

    public static CountryState Elect(CountryState state, CountryDefinition definition, DateOnly poll, string? causeId,
        ImmutableArray<WorldEvent>.Builder? events, double legislativeSupport)
    {
        var profile = definition.Assembly!;
        // A newly enfranchised chamber may have no election statute in the
        // opening scenario. Use the operative charter in that case.
        var law = definition.ElectionLaw;
        var formsGovernment = law?.FormsGovernment ?? (state.Institutions?.Government?.Charter?.Executive is
            ExecutiveModel.Parliamentary or ExecutiveModel.AssemblyPresident or ExecutiveModel.Directory);
        var (seats, ballots) = Allocate(definition, profile, state, poll, law?.SharedSchedule?.RenewsInParts == true,
            out var nonresident, legislativeSupport: legislativeSupport);
        var available = seats.Where(pair => pair.Value > 0 && !PoliticalBallots.Vacant(pair.Key) &&
                pair.Key != state.Institutions?.Government?.SuppressedParty &&
                profile.Parties.GetValueOrDefault(pair.Key)?.Unaffiliated == false)
            .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key).ToArray();
        ElectionCandidate Candidate(string id)
        {
            var party = state.Politics?.Parties.FirstOrDefault(p => p.Id == id);
            return party is null ? Nominee(definition, id, poll) : new(party.Leader.Name, id, party.Name);
        }
        var winner = available.Length == 0 ? null : Candidate(available[0]);
        var provisional = state.ElectionCycle?.ReviewOn != null ||
            profile.PollReviews?.Any(review => review.PollOn == poll) == true;
        var assembly = new AssemblyState(poll, seats, state.Assembly?.Cabinet, Confidence: provisional ? state.Assembly?.Confidence : null,
            ConfidenceLostOn: state.Assembly?.ConfidenceLostOn, Caretaker: state.Assembly?.Caretaker == true,
            Ballots: ballots, Provisional: provisional, Chamber: state.Assembly?.Chamber)
        {
            Nonresident = nonresident,
            StatutoryMajority = profile.StatutoryMajority && state.Institutions?.Government?.NewConstitution != true,
            OutgoingSince = state.Assembly?.OutgoingSince,
            CorrectiveSeats = profile.Map?.Mixed is { } mixed && ballots.Count > 0 &&
                ballots[0].Tier is SeatTier.NationalList or SeatTier.RegionalList
                ? Math.Max(0, seats.Values.Sum() - mixed.Total) :
                definition.Charter?.Representation?.MajorityCorrection == true &&
                state.Assembly is { } old && state.Politics?.System is { Method: "Transferable vote" } system
                ? Math.Max(0, seats.Values.Sum() - old.OrdinarySize(system.Act)) : 0
        };
        if (formsGovernment && !provisional && state.Politics != null && PremierCalendar.Law(state, definition) != null)
            assembly = PremierCalendar.Concurrent(state, assembly, poll, "general_election");
        else if (formsGovernment && !provisional && (winner != null || state.Politics != null))
        {
            var majority = assembly.Majority();
            if (state.Politics is { } politics)
            {
                var rules = state.Institutions?.Government?.Charter ?? definition.Charter;
                var rounds = rules?.Articles?.Formation;
                var first = CabinetFormation.FirstNominee(rounds, politics, available, state.Institutions?.Government?.SuppressedParty);
                var proposal = PoliticalBallots.Negotiate(politics, assembly, available, majority,
                    rules?.Procedure.Investiture ?? InvestitureRule.Absolute, PoliticalBallots.IndependentSeats(profile, assembly), first);
                var takesOffice = poll.AddDays(Math.Min(proposal.Delay, DateOnly.MaxValue.DayNumber - poll.DayNumber));
                var supported = proposal.Supported(majority, rules);
                var confidence = proposal.Confidence is { } deal ? deal with { EffectiveOn = takesOffice } : null;
                assembly = supported
                    ? assembly with
                    {
                        Pending = new(takesOffice, proposal.Cabinet, Candidate(proposal.Cabinet[0]), confidence)
                        { Negotiated = true, Division = proposal.Ballot(takesOffice) }
                    }
                    : rounds != null
                    ? CabinetFormation.Begin(assembly, rounds, poll, ElectionCalendar.EventId(poll, "general_election", definition.Id), true)
                    : assembly with
                    {
                        Pending = CaretakerMandate.Appointment(takesOffice),
                        ConfidenceLostOn = assembly.ConfidenceLostOn ?? poll
                    };
                assembly = CaretakerMandate.AfterElection(assembly, state.Assembly, poll, rules);
            }
            else
            {
                var historical = profile.Results.GetValueOrDefault(poll.Year);
                var confidence = HistoricalConfidence(assembly, historical, available[0], majority);
                var modeled = historical?.Cabinet is null && confidence is null && definition.ModeledPolitics
                    ? ModeledConfidence(profile, assembly, available, majority) : null;
                confidence ??= modeled;
                var cabinet = modeled is not null ? [available[0]] : confidence is not null ? historical!.Cabinet!.ToArray() :
                    FormCabinet(profile, assembly, available, majority, historical?.Confidence is null ? historical?.Cabinet : null);
                var delay = cabinet.Length == 1 && seats[cabinet[0]] >= majority ? 1 : 14;
                var takesOffice = historical is { Appointed: { } appointed, Cabinet: { } previousCabinet } &&
                    appointed > poll && Math.Abs(poll.DayNumber - historical.Date.DayNumber) <= 7 && cabinet.SequenceEqual(previousCabinet)
                    ? appointed
                    : poll.AddDays(Math.Min(delay, DateOnly.MaxValue.DayNumber - poll.DayNumber));
                if (confidence is not null && (confidence.EffectiveOn is not { } effective || effective < takesOffice))
                {
                    confidence = confidence with { EffectiveOn = takesOffice };
                }
                assembly = assembly with { Pending = new(takesOffice, cabinet, Candidate(cabinet[0]), confidence) };
            }
        }

        if (!formsGovernment && state.Institutions?.Government?.Charter?.Articles?.Ministry is { } ministry &&
            state.Assembly is { } previous)
        {
            // A new chamber does not by itself remove a presidential appointee.
            // New votes use the new seat distribution and a fresh set of pledges.
            assembly = assembly with
            {
                AppointedOn = previous.AppointedOn,
                Investiture = previous.Investiture,
                UpperInvestiture = previous.UpperInvestiture,
                Censure = ministry.AnnualCensure ? previous.Censure : null,
                Confidence = null,
                ConfidenceLostOn = previous.ConfidenceLostOn
            };
        }

        const string type = "general_election";
        var chamber = profile.Chamber ?? law?.Chamber ?? "legislature";
        var explanation = winner is null
            ? $"Voters elected the {chamber}."
            : FormattableString.Invariant($"{winner.Party} won the most seats in the {chamber} with {seats[winner.PartyId]}.");
        events?.Add(new(ElectionCalendar.EventId(poll, type, definition.Id), type, poll, definition.Id, null,
            provisional ? "Provisional legislative result" : formsGovernment ? "General election" : "Legislative election",
            explanation, causeId, winner));

        if (!provisional) assembly = ByElectionCalendar.AfterPoll(state, profile, assembly, ballots, poll);
        return state with { Assembly = assembly, LegislativeWinner = provisional ? null : winner };
    }

    public static CountryState Appoint(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (state.Assembly is not { Pending: { } appointment } assembly || appointment.Date != date) return state;

        if (appointment.Presidential is { } nomination)
            return PresidentialMinistry.Decide(state, definition, date, appointment, nomination, events);
        if (appointment.Negotiated && !CabinetSurvival.CanAppoint(state, definition, assembly, appointment))
        {
            var id = ElectionCalendar.EventId(date, "cabinet_formation_failed", definition.Id);
            events?.Add(new(id, "cabinet_formation_failed", date, definition.Id, null, "Government formation failed",
                "The proposed cabinet lost its mandate before taking office.", appointment.CauseId));
            var retaining = appointment.LeadershipChange || state.Institutions?.Government?.Charter?.Procedure.Constructive == true &&
                assembly.ConfidenceLostOn > assembly.Election && !assembly.Caretaker;
            if (retaining) return state with { Assembly = assembly with { Pending = null, ConfidenceLostOn = null } };
            var interim = state with
            {
                Assembly = assembly with
                {
                    Pending = null,
                    Confidence = null,
                    ConfidenceLostOn = date,
                    OutgoingSince = assembly.OutgoingSince ?? (assembly.Cabinet?.Count > 0 ? date : null),
                    Caretaker = true
                }
            };
            if (state.Institutions?.Government?.Charter?.Articles?.Formation is { } rounds)
                return interim with { Assembly = CabinetFormation.FailedAppointment(interim.Assembly!, rounds, date, id, appointment) };
            return PremierCalendar.FailedNomination(interim, definition, date, events, id, appointment.Nominee.PartyId);
        }

        var nominee = appointment.Nominee;
        var sameParty = assembly.Cabinet is { Count: > 0 } current && nominee.PartyId == current[0];
        var retain = sameParty && !appointment.LeadershipChange && (state.Politics is null ||
            nominee.Name == (state.ParliamentaryOffices?.HeadOfGovernment ?? state.NationalOffice)?.Name);
        // The national office can represent the independently elected president.
        // Ministerial responsibility alone never transfers that mandate.
        if (state.Institutions?.Government?.Charter?.Articles?.Ministry == null ||
            state.ParliamentaryOffices != null || definition.Leadership?.SeparateOffice == true)
            state = ParliamentaryCalendar.AppointHeadOfGovernment(state, definition, date, nominee.Name, retain);

        if (appointment.LeadershipChange && state.Politics is { } life &&
            life.Parties.FirstOrDefault(p => p.Id == nominee.PartyId) is { } party)
            state = state with { Politics = life with { Power = life.Power with { Leader = party.Leader, Pillar = party.Name } } };

        var explanation = appointment.Caretaker && appointment.Confidence == null ? "An interim cabinet took office pending a majority." :
            appointment.Caretaker ? "An independent technocratic cabinet took office." : appointment.Parties.Count == 1
            ? $"{nominee.Party} formed a government."
            : $"{nominee.Party} formed a coalition government.";
        const string type = "cabinet_formed";
        events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
            appointment.Caretaker ? "Caretaker government takes office" : "Government takes office", explanation,
            appointment.CauseId ?? ElectionCalendar.EventId(assembly.Election, "general_election", definition.Id), nominee));

        return state with
        {
            Assembly = assembly with
            {
                Cabinet = appointment.Parties,
                Pending = null,
                Formation = appointment.Caretaker ? assembly.Formation : null,
                Confidence = appointment.Confidence,
                Investiture = appointment.Division,
                Caretaker = appointment.Caretaker,
                OutgoingSince = appointment.Caretaker && appointment.Parties.Count > 0 ? date : null,
                ConfidenceLostOn = appointment.Caretaker ? assembly.ConfidenceLostOn : null
            },
            GovernmentTerm = state.GovernmentTerm + 1,
            GovernmentSupport = sameParty ? state.GovernmentSupport : state.Politics is { } politics
                ? Math.Clamp(35 + .35 * politics.Parties.Where(p => appointment.Parties.Contains(p.Id)).Sum(p => p.Support), 35, 70) : 53,
        };
    }

    public static void AnnounceConfidence(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (events is null || state.Assembly is not { Confidence: { } agreement } assembly || agreement.EffectiveOn != date) return;

        const string type = "confidence_agreement";
        var parties = agreement.Parties.Select(id =>
            state.Politics?.Parties.FirstOrDefault(p => p.Id == id)?.Name ??
            definition.Assembly?.Parties.GetValueOrDefault(id)?.Name ?? "Independent");
        events.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
            agreement.AbstainOnly ? "Tolerance agreement takes effect" : "Confidence and supply agreement takes effect",
            agreement.AbstainOnly ? $"{string.Join(", ", parties)} agreed not to vote against the cabinet on confidence." :
                $"{string.Join(", ", parties)} agreed to support the government on confidence and supply.",
            ElectionCalendar.EventId(assembly.Election, "general_election", definition.Id)));
    }

    private static ElectionCandidate Nominee(CountryDefinition definition, string id, DateOnly poll)
    {
        var name = definition.CompetitiveElections?.Legislature?.Candidates(poll.Year)
            .FirstOrDefault(candidate => candidate.PartyId == id && candidate.Name is not null)?.Name;
        return new(name, id, definition.Assembly!.Parties[id].Name);
    }

    private static (FrozenDictionary<string, int> Seats, IReadOnlyList<RegionalBallot> Ballots) Allocate(
        CountryDefinition country, AssemblyDefinition profile, CountryState state, DateOnly date,
        bool partialRenewal, out NonresidentTally? nonresident, string? recordedWinner = null,
        double? legislativeSupport = null)
    {
        nonresident = null;
        var external = !partialRenewal && state.Institutions?.Government?.NewConstitution != true
            ? profile.Map?.Nonresident : null;
        var abroad = external != null && state.Progress is { } progress && !progress.Diaspora.IsDefaultOrEmpty
            ? progress.Diaspora.Sum(g => g.Residents) : 0L;
        if (state.Politics is { } politics && state.Assembly is { } current && recordedWinner is null)
        {
            politics = ElectionField.AtPoll(politics, state.Institutions?.Government, country.Charter, date);
            if (politics.Parties.Any(p => p.Admitted) && (politics.Power.CharterAdopted != null ||
                current.Seats.Any(s => profile.Parties.GetValueOrDefault(s.Key)?.Unaffiliated != true) ||
                PoliticalBallots.Occupied(current) == 0))
                return PoliticalBallots.Count(country, current, politics, date, partialRenewal, abroad, out nonresident);

            // An unaffiliated chamber can still elect independents. Vacancies and
            // barred parties cannot introduce an electoral return from the future.
            var remaining = current.Seats.Where(s => AssemblyState.Vacant(s.Key) ||
                profile.Parties.GetValueOrDefault(s.Key)?.Unaffiliated == true).ToDictionary(StringComparer.Ordinal);
            var unfilled = current.Seats.Values.Sum() - remaining.Values.Sum();
            if (unfilled > 0) remaining["vacant-seats"] = remaining.GetValueOrDefault("vacant-seats") + unfilled;
            return (remaining.ToFrozenDictionary(StringComparer.Ordinal), []);
        }
        if (state.Politics == null && state.Assembly?.Election == profile.Opening.Date &&
            profile.Results.Count == 0 && recordedWinner == null &&
            ElectionField.Campaign(country, state, date) is { Replace: true } launch)
        {
            // A vote can precede the first monthly survey. Use the actual
            // campaign field and the enacted district plan, never the party
            // weights of the outgoing chamber or the next recorded return.
            var scores = OpeningContest.Support(country, state, launch, date, legislativeSupport);
            var system = PoliticalBallots.Rules(country);
            if (external != null && system is { Method: "D’Hondt", Preferential: false })
                return NonresidentVoting.Count(country, external, date,
                    OpeningContest.Ballots(country, scores, external.DomesticTurnout),
                    system.Threshold, new(StringComparer.Ordinal), abroad, out nonresident);
            return OpeningContest.Count(country, scores, system);
        }
        var reference = (state.Politics == null ? profile.Results.GetValueOrDefault(date.Year)?.Seats : null)
            ?? state.Assembly?.Seats ?? profile.Opening.Seats;
        // A movement can disappear between elections, including while the chamber is suspended.
        // Without an active ballot, keep the chamber size but do not put dissolved parties on the list.
        if (reference.Keys.Any(id => !profile.Parties.ContainsKey(id)))
        {
            var remaining = reference.Where(s => profile.Parties.ContainsKey(s.Key)).ToDictionary(StringComparer.Ordinal);
            var unassigned = reference.Values.Sum() - remaining.Values.Sum();
            var eligible = remaining.Where(s => !profile.Parties[s.Key].Unaffiliated)
                .ToDictionary(s => s.Key, s => (double)s.Value, StringComparer.Ordinal);
            if (eligible.Values.Sum() == 0)
                eligible = profile.Opening.Seats.ToDictionary(s => s.Key, s => (double)s.Value, StringComparer.Ordinal);
            foreach (var (id, count) in RegionalVoting.Apportion(eligible, unassigned))
                remaining[id] = remaining.GetValueOrDefault(id) + (int)count;
            reference = remaining;
        }
        var incumbent = (state.Assembly?.Cabinet ?? profile.Opening.Cabinet)?.ToHashSet(StringComparer.Ordinal) ?? [];
        if (incumbent.Count == 0)
        {
            var leader = state.LegislativeWinner?.PartyId ?? (state.Assembly?.Seats ?? profile.Opening.Seats)
                .Where(pair => profile.Parties.GetValueOrDefault(pair.Key)?.Unaffiliated == false)
                .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).FirstOrDefault().Key;
            if (leader is not null) incumbent.Add(leader);
        }

        // Government support shifts seats between the incumbent bloc and its opponents.
        var support = Math.Clamp(legislativeSupport ?? state.GovernmentSupport, 0, 100);
        var swing = incumbent.Count == 0 ? 0 : (support - 50) * (partialRenewal ? 0.006 : 0.012);
        var pool = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, count) in reference)
        {
            if (!profile.Parties[id].Unaffiliated) pool.Add(id, count * (incumbent.Contains(id) ? 1 + swing : 1 - swing));
        }
        if (pool.Count > 0 && recordedWinner is not null && profile.Parties.TryGetValue(recordedWinner, out var savedParty) && !savedParty.Unaffiliated)
        {
            pool[recordedWinner] = Math.Max(pool.GetValueOrDefault(recordedWinner), pool.Values.Max() + 1);
        }

        return RegionalVoting.Count(country, reference, pool);
    }

    private static ConfidenceAgreement? HistoricalConfidence(AssemblyState assembly, AssemblyBaseline? reference,
        string largestParty, int majority)
    {
        if (reference is not { Cabinet: { } cabinet, Confidence: { } agreement } ||
            Math.Abs(reference.Date.DayNumber - assembly.Election.DayNumber) > 7 ||
            assembly.Seats[largestParty] >= majority ||
            !cabinet.All(assembly.Seats.ContainsKey) || !agreement.Parties.All(assembly.Seats.ContainsKey))
        {
            return null;
        }

        var cabinetSeats = cabinet.Sum(id => assembly.Seats[id]);
        return cabinetSeats < majority && cabinetSeats + agreement.Parties.Sum(id => assembly.Seats[id]) >= majority
            ? agreement : null;
    }

    private static ConfidenceAgreement? ModeledConfidence(AssemblyDefinition profile, AssemblyState assembly,
        string[] parties, int majority)
    {
        var lead = parties[0];
        var seats = assembly.Seats[lead];
        if (seats >= majority || seats < majority * 0.8) return null;
        var platform = PartyPlatform.ForParty(profile.Parties[lead], assembly.Election);
        var partner = parties.Skip(1).Where(party => seats + assembly.Seats[party] >= majority)
            .Select(party => (Id: party, Distance: platform.DistanceFrom(PartyPlatform.ForParty(profile.Parties[party], assembly.Election))))
            .Where(item => item.Distance is >= 12 and <= 36).OrderBy(item => item.Distance).FirstOrDefault();
        return partner.Id is null ? null : new([partner.Id], "Parliamentary support");
    }

    private static string[] FormCabinet(AssemblyDefinition profile, AssemblyState assembly, string[] ranked, int majority,
        IReadOnlyList<string>? recorded)
    {
        var lead = ranked[0];
        var historical = recorded?.All(assembly.Seats.ContainsKey) == true ? recorded : null;
        if (historical is not null && historical[0] == lead) return historical.ToArray();

        if (assembly.Seats[lead] >= majority) return [lead];
        if (assembly.Cabinet is { } current && current.Sum(id => assembly.Seats.GetValueOrDefault(id)) >= majority &&
            assembly.Seats.ContainsKey(current[0]))
        {
            return current.Where(assembly.Seats.ContainsKey).ToArray();
        }

        if (historical is not null && historical.Sum(id => assembly.Seats[id]) >= majority)
        {
            return historical.ToArray();
        }

        var leadPlatform = PartyPlatform.ForParty(profile.Parties[lead], assembly.Election);
        var seatCount = assembly.Seats[lead];
        var partners = assembly.Cabinet?.Contains(lead, StringComparer.Ordinal) == true ? assembly.Cabinet : null;
        List<string> cabinet = [lead];
        foreach (var partner in ranked.Skip(1)
            .OrderBy(id => leadPlatform.DistanceFrom(PartyPlatform.ForParty(profile.Parties[id], assembly.Election))
                - (partners?.Contains(id, StringComparer.Ordinal) == true ? 8 : 0)))
        {
            cabinet.Add(partner);
            seatCount += assembly.Seats[partner];
            if (seatCount >= majority) break;
        }
        return seatCount >= majority ? [.. cabinet] : [lead];
    }
}
