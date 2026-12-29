using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A conference binds named war episodes. It cannot grant territory, revive
// an occupation, or turn a supplier into a co-belligerent. Existing
// representation and territorial clauses are checked by the normal close.
public static class RegionalConferences
{
    private static Guid Key(string basis)
    {
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(basis), digest);
        return new(digest[..16]);
    }

    private static bool Overlap(ConferenceAgenda a, ConferenceAgenda b) =>
        a.Wars.Any(b.Wars.Contains);

    private static bool Available(ConferenceAgenda proposal, ImmutableArray<PeaceConference> sessions, DateOnly date) =>
        date.DayNumber < DateOnly.MaxValue.DayNumber - 140 &&
        !sessions.Any(c => (c.Active || date.DayNumber - c.Changed.DayNumber < 45) && Overlap(proposal, c.Agenda));

    private static bool Valid(ConferenceAgenda agenda, ImmutableArray<DisputeState> disputes,
        Dictionary<string, CountryState> countries, DateOnly date, out DisputeState[] wars)
    {
        wars = new DisputeState[agenda.Wars.Length];
        if (wars.Length < 2) return false;
        var parties = new HashSet<string>();
        for (var i = 0; i < wars.Length; i++)
        {
            var episode = agenda.Wars[i];
            var war = disputes.FirstOrDefault(episode.Matches);
            if (war == null || !ConflictConnections.Regular(war) ||
                war.SideA != agenda.Convenor && war.SideB != agenda.Convenor) return false;
            parties.UnionWith(ConflictConnections.Signatories(war, date));
            wars[i] = war;
        }
        return parties.SetEquals(agenda.Parties) && parties.All(id => countries.TryGetValue(id, out var c) &&
            c.Institutions?.HasState != false);
    }

    public static bool CanConvene(WorldState world, ConferenceAgenda agenda) =>
        world.Security?.Network is { } network && network.Agendas.Contains(agenda) &&
        Available(agenda, network.Conferences, world.Date) &&
        Valid(agenda, world.Security.Disputes, world.Countries.ToDictionary(c => c.Id), world.Date, out var wars) &&
        !Conflict(wars, world.Security.CeasefireOffers, world.Date);

    public static bool CanVote(WorldState world, PeaceConference meeting, string country)
    {
        if (!meeting.Pending || world.Date.DayNumber - meeting.Opened.DayNumber is < 0 or >= 21 ||
            !meeting.Agenda.Parties.Contains(country) || meeting.Signatures.Any(s => s.Country == country) ||
            world.Security?.Network?.Conferences.Contains(meeting) != true) return false;
        var governments = world.Countries.ToDictionary(c => c.Id);
        return Valid(meeting.Agenda, world.Security.Disputes, governments, world.Date, out var wars) &&
            meeting.Signatures.All(s => s.Term == governments[s.Country].GovernmentTerm) &&
            !Conflict(wars, world.Security.CeasefireOffers, world.Date);
    }

    private static PeaceConference Convene(Guid id, ConferenceAgenda agenda, CountryState host, DateOnly date) =>
        new(id, agenda, date, "Consulting", date, [new(host.Id, host.GovernmentTerm, date)]);

    private static PeaceConference Sign(PeaceConference session, CountryState government, DateOnly date)
    {
        var signatures = session.Signatures.Add(new(government.Id, government.GovernmentTerm, date));
        var all = signatures.Length == session.Agenda.Parties.Length;
        return session with
        {
            Signatures = signatures,
            Changed = date,
            Phase = all ? "Signed" : session.Phase,
            Effective = all ? date.AddDays(1) : null,
            Until = all ? date.AddDays(31) : null
        };
    }

    internal static WorldState Order(WorldState world, WorldCommand command)
    {
        if (world.Security?.Network is not { } network || command.Ceasefire is not { } request ||
            world.Revision != request.ExpectedRevision || request.RegionId != null || request.Days != null)
            throw new InvalidOperationException("Review the current joint negotiations before signing.");
        if (world.Countries.FirstOrDefault(c => c.Id == request.CountryId) is not { } government)
            throw new InvalidOperationException("Only a participating government may sign.");
        var sessions = network.Conferences;
        var date = world.Date;
        PeaceConference result;
        if (command.Kind == "conference-propose" && request.OfferId == null)
        {
            var agenda = network.Agendas.FirstOrDefault(a => a.Convenor == government.Id &&
                a.Wars.Any(w => w.Id == request.DisputeId));
            if (agenda == null || !CanConvene(world, agenda))
                throw new InvalidOperationException("No compatible joint ceasefire can be proposed.");
            result = Convene(command.Id, agenda, government, date);
            sessions = sessions.Add(result);
        }
        else
        {
            var meeting = sessions.FirstOrDefault(c => c.Id == request.OfferId);
            if (command.Kind is not ("conference-accept" or "conference-decline") ||
                meeting == null || !meeting.Agenda.Wars.Any(w => w.Id == request.DisputeId) ||
                !CanVote(world, meeting, government.Id))
                throw new InvalidOperationException("Only an invited government with a pending vote can respond.");
            result = command.Kind == "conference-accept" ? Sign(meeting, government, date) :
                meeting with { Phase = "Declined", Changed = date, Objection = government.Id };
            sessions = sessions.Replace(meeting, result);
        }
        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = world.Security with { Network = network with { Conferences = sessions } },
            Events = [Notice(result, date, government.Id)]
        };
    }

    private static WorldEvent Notice(PeaceConference session, DateOnly date, string actor) =>
        new($"conference/{session.Id:N}/{session.Phase}/{date:yyyyMMdd}/{actor}/{session.Signatures.Length}",
            "joint_negotiation", date, actor, null, session.Phase switch
            {
                "Consulting" when session.Signatures.Length <= 1 => "Regional peace conference convened",
                "Consulting" => "Delegation endorses a joint ceasefire",
                "Signed" => "Joint ceasefire signed",
                "Monitoring" => "Joint ceasefire under observation",
                "Ratifying" => "Regional settlement ready for ratification",
                "Settled" => "Regional peace agreement concluded",
                "Separate" => "Separate peace ends joint negotiations",
                "Declined" => "Delegation rejects the joint ceasefire",
                "Expired" => "Joint negotiations expire",
                _ => "Joint negotiations suspended"
            }, "Linked conflicts", null, PartnerCountryId: actor != session.Agenda.Convenor
                ? session.Agenda.Convenor : session.Agenda.Parties.FirstOrDefault(id => id != actor));

    // Do not supersede a player's pending offer, accepted mandate or
    // longer unexpired local truce. Independent talks remain possible.
    private static bool Conflict(DisputeState[] wars, ImmutableArray<CeasefireOffer>? offers, DateOnly date)
    {
        foreach (var offer in offers ?? [])
            if (offer.VoidedOn == null && (offer.CanRespond(date) || offer.Accepted == true && offer.EndsOn > date)
                && wars.Any(offer.IsFor)) return true;
        return false;
    }

    private static bool WillSign(DisputeState[] wars, string id, CountryState country, DateOnly date, int rounds)
    {
        if (country.DeploymentMandate != null || country.Institutions?.HasState == false ||
            country.Assembly?.Caretaker == true) return false;
        double total = 0;
        var count = 0;
        foreach (var w in wars)
        {
            if (!w.Involves(id, date)) continue;
            if (date.DayNumber - w.WarSince!.Value.DayNumber < 28) return false;
            var history = w.Chronicle;
            var mandate = WarStrategyCalendar.Mandate(history?.Strategy, id);
            var prior = id == w.SideA ? history?.ConsentA : id == w.SideB ? history?.ConsentB :
                w.Members().FirstOrDefault(m => m.CountryId == id)?.Consent;
            var open = mandate?.OpenToPeace == true || history?.Strategy?.Accepted == true;
            var willingness = mandate?.Willingness ?? prior ?? 30;
            if (!open && willingness < 28 && history?.QuietDays is not >= 30) return false;
            total += willingness + (open ? 9 : 0) + Math.Min(8, (history?.QuietDays ?? 0) * .2);
            count++;
        }
        if (count == 0) return false;
        var strain = Math.Clamp(country.EconomyReport?.Funding?.Stress ?? 0, 0, 1);
        return total / count + 10 * strain + Math.Min(8, 4 * (count - 1)) + 2 * rounds >= 54;
    }

    internal static SecurityState Advance(SecurityState state, DateOnly date, bool review,
        Dictionary<string, CountryState> governments, Dictionary<string, DisputeDefinition> definitions,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.Network is not { } network || network.Conferences.IsEmpty &&
            (date.Day != 1 || network.Agendas.IsEmpty)) return state;
        var meetings = network.Conferences;
        var offers = state.CeasefireOffers;
        if (date.Day == 1)
        {
            if (meetings.Any(c => !c.Active && date.DayNumber - c.Changed.DayNumber > 730))
                meetings = [.. meetings.Where(c => c.Active || date.DayNumber - c.Changed.DayNumber <= 730)];
            foreach (var agenda in network.Agendas)
            {
                if (!Available(agenda, meetings, date) || !Valid(agenda, state.Disputes, governments, date, out var wars) ||
                    Conflict(wars, offers, date) || !WillSign(wars, agenda.Convenor, governments[agenda.Convenor], date, 0))
                    continue;
                var id = Key(FormattableString.Invariant($"negotiation/{date:yyyyMMdd}/{agenda.Convenor}/{agenda.Wars[0].Id}"));
                var proposal = Convene(id, agenda, governments[agenda.Convenor], date);
                meetings = meetings.Add(proposal);
                events.Add(Notice(proposal, date, agenda.Convenor));
            }
        }
        for (var i = 0; i < meetings.Length; i++)
        {
            var session = meetings[i];
            if (!session.Active || session.Opened == date || !review && session.Phase is not ("Signed" or "Ratifying") &&
                session.Until != date && !(session.Pending && date.DayNumber - session.Opened.DayNumber >= 21)) continue;
            var next = Review(session, state.Disputes, date, governments, definitions, ref offers);
            if (ReferenceEquals(next, session)) continue;
            meetings = meetings.SetItem(i, next);
            events.Add(Notice(next, date, next.Objection ?? (next.Signatures.Length > session.Signatures.Length ?
                next.Signatures[^1].Country : next.Agenda.Convenor)));
        }
        if (meetings == network.Conferences) return state;
        return state with { Network = network with { Conferences = meetings }, CeasefireOffers = offers };
    }

    private static PeaceConference Review(PeaceConference session, ImmutableArray<DisputeState> disputes, DateOnly date,
        Dictionary<string, CountryState> governments, Dictionary<string, DisputeDefinition> definitions,
        ref ImmutableArray<CeasefireOffer>? offers)
    {
        var agenda = session.Agenda;
        var age = date.DayNumber - session.Opened.DayNumber;
        PeaceConference End(string reason) => session with { Phase = reason, Changed = date };
        if (!Valid(agenda, disputes, governments, date, out var wars))
        {
            return End(Outcome(session, disputes) ?? "Suspended");
        }
        if (session.Pending || session.Phase == "Signed")
        {
            if (Conflict(wars, offers, date)) return End("Suspended");
            if (session.Signatures.Any(s => s.Term != governments[s.Country].GovernmentTerm))
                return End("Suspended");
            if (session.Pending)
            {
                if (age >= 21) return End("Expired");
                if (age < 7) return session;
                foreach (var id in agenda.Parties)
                    if (!session.Signatures.Any(s => s.Country == id) && WillSign(wars, id, governments[id], date, age / 7))
                        session = Sign(session, governments[id], date);
                return session;
            }
        }
        if (session.Phase == "Ratifying") return End("Suspended");
        var first = session.Phase == "Signed";
        if (!first)
        {
            var duration = date.DayNumber - session.Effective!.Value.DayNumber;
            var ready = duration >= 28 && wars.All(w =>
                (definitions.GetValueOrDefault(w.Id)?.OpeningPeaceReviewOn is not { } gate || date >= gate || w.EarlierWars is { IsEmpty: false }) &&
                CoalitionSettlement.Approved(w) && w.Chronicle is { QuietDays: >= 28 } history &&
                ConflictEvolution.Approved(history) && history.QuietDays >= SecuritySimulation.Stabilization(w) &&
                (history.Strategy?.AcceptedOn is not { } accepted ||
                    date.DayNumber - accepted.DayNumber >= SecuritySimulation.Stabilization(w)));
            if (ready) return End("Ratifying");
            if (session.Until > date) return session;
            if (duration >= 90 || Conflict(wars, offers, date) ||
                !agenda.Parties.All(id => WillSign(wars, id, governments[id], date, 2))) return End("Expired");
        }
        var end = date.AddDays(30);
        var all = offers ?? [];
        // Preflight the entire group before publishing a single ceasefire.
        // Each record enters the existing front, air and sea checks today.
        foreach (var war in wars)
        {
            var id = Key(FormattableString.Invariant($"{session.Id:N}/{war.Id}/{date:yyyyMMdd}"));
            all = all.Add(new(id, war.Id, war.WarSince!.Value, war.SideA, war.SideB, 30, session.Opened,
                date, date, true, date, end));
        }
        offers = all;
        return session with { Phase = "Monitoring", Changed = date, Effective = session.Effective ?? date, Until = end };
    }

    private static string? Outcome(PeaceConference session, ImmutableArray<DisputeState> disputes)
    {
        var ended = session.Agenda.Wars.Count(episode => disputes.Any(w =>
            w.Id == episode.Id && w.WarSince == episode.Since && w.PeaceOn != null));
        return ended == 0 ? null : ended == session.Agenda.Wars.Length && session.Phase is "Monitoring" or "Ratifying"
            ? "Settled" : "Separate";
    }

    internal static SecurityState Resolve(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.Network is not { Conferences.IsEmpty: false } network) return state;
        var meetings = network.Conferences;
        for (var i = 0; i < meetings.Length; i++)
        {
            var session = meetings[i];
            if (!session.Active) continue;
            var phase = Outcome(session, state.Disputes);
            if (phase == null && session.Phase != "Ratifying") continue;
            // Coalition or representation checks can still delay a settlement.
            // A failed vote does not revoke the existing armistice.
            var result = session with { Phase = phase ?? (session.Until > date ? "Monitoring" : "Expired"), Changed = date };
            meetings = meetings.SetItem(i, result);
            events.Add(Notice(result, date, result.Agenda.Convenor));
        }
        return meetings == network.Conferences ? state : state with { Network = network with { Conferences = meetings } };
    }

    internal static double Pressure(ConflictNetwork? network, DisputeState war, string country, double coverage)
    {
        if (network == null) return 0;
        var burden = 0d;
        foreach (var link in network.Connections)
        {
            if (!link.Belligerents.Contains(country) || !link.First.Matches(war) && !link.Second.Matches(war)) continue;
            burden += 2 + 5 * Math.Clamp(1 - coverage, 0, 1);
        }
        var dialogue = network.Conferences.Any(c => c.Phase == "Monitoring" &&
            c.Agenda.Wars.Any(w => w.Matches(war)) && c.Agenda.Parties.Contains(country));
        return Math.Min(15, burden) + (dialogue ? 9 : 0);
    }

    internal static bool Ratified(SecurityState state, DisputeState war)
    {
        foreach (var c in state.Network?.Conferences ?? [])
            if (c.Phase == "Ratifying" && c.Agenda.Wars.Any(episode => episode.Matches(war))) return true;
        return false;
    }
}
