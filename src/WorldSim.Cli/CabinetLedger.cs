using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Only anonymous dates, counts and changes leave the audit. There is no list of
// comparison countries or expected outcomes in the simulation.
internal sealed class CabinetLedger
{
    internal sealed record Term(string Country, DateOnly Poll, DateOnly Start, int Parties, int Seats,
        int Total, bool Caretaker)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool Continuation { get; init; }
    }

    private readonly List<(string Country, DateOnly Date)> polls = [];
    private readonly List<Term> appointments = [];
    internal IReadOnlyList<Term> Appointments => appointments;

    private readonly Dictionary<string, string> lastRegular = [];
    private readonly Dictionary<string, string> preceding = [];
    private readonly Dictionary<string, bool> changes = [];

    private void ObserveLeader(CountryState c)
    {
        if (c.Institutions is not { HasState: true, Government: { Suspended: false } g })
        {
            lastRegular.Remove(c.Id);
            return;
        }
        // The last regular cabinet remains the comparator through a negotiation
        // or caretaker interval. A coalition reshuffle alone is not alternation.
        if (c.Assembly is { Caretaker: true } or { Provisional: true } or { IndependentCaretaker: true }) return;
        if (InstitutionalReview.Cabinet(c, g) is { } party) lastRegular[c.Id] = party;
    }

    private void CloseYear(WorldState world)
    {
        changes.Clear();
        foreach (var c in world.Countries)
        {
            if (!lastRegular.TryGetValue(c.Id, out var party)) continue;
            if (preceding.TryGetValue(c.Id, out var prior)) changes[c.Id] = party != prior;
        }
        preceding.Clear();
        foreach (var c in world.Countries)
            if (lastRegular.TryGetValue(c.Id, out var party)) preceding[c.Id] = party;
    }

    public void Observe(WorldState world)
    {
        if (world.Date is { Month: 1, Day: 1 })
        {
            polls.Clear();
            appointments.Clear();
        }
        var closing = world.Date is { Month: 12, Day: 31 };
        if (world.Date.Day == 1 || closing)
            foreach (var c in world.Countries) ObserveLeader(c);
        foreach (var e in world.Events)
        {
            var changed = e is { Type: "political_change", Title: "Coalition exit" or "National unity" };
            var election = e.Type is "general_election" or "constitutional_poll";
            var resignation = e.Type is "early_election_called" or "government_lost_confidence" or
                "cabinet_formation_failed" or "cabinet_nomination" or "cabinet_dismissal" or "cabinet_resignation";
            if (!changed && !election && !resignation && e.Type is not ("cabinet_formed" or "premier_election"))
                continue;
            var government = world.Countries.FirstOrDefault(c => c.Id == e.CountryId);
            var house = government?.Assembly;
            var outgoing = house is { Caretaker: true, Cabinet.Count: > 0 } && house.OutgoingSince == e.Date;
            if (resignation && !outgoing) continue;
            if (election)
            {
                if (house?.Provisional == true) continue;
                polls.Add((e.CountryId, e.Date));
                // A founding convention can name the cabinet on polling day.
                if (!outgoing && (e.Type != "constitutional_poll" || house?.Pending != null || house?.Cabinet?.Count is not > 0)) continue;
            }
            if (house == null || house.Provisional || house.Premier != null ||
                e.Type == "premier_election" && house.Pending != null || changed && (house.Pending != null || house.ConfidenceLostOn != null)) continue;
            var seats = house.Cabinet?.Distinct(StringComparer.Ordinal).Sum(id => house.Seats.GetValueOrDefault(id)) ?? 0;
            // Coalition membership and the appointment may change on the same
            // day. There is only one incoming cabinet in the closing snapshot.
            if (appointments.Count > 0 && appointments[^1].Start == e.Date &&
                appointments.Any(x => x.Country == e.CountryId && x.Start == e.Date)) continue;
            if (government != null) ObserveLeader(government);
            appointments.Add(new(e.CountryId, house.Election, e.Date, house.Cabinet?.Count ?? 0,
                seats, house.Seats.Values.Sum(), house.Caretaker)
            {
                // A formal loss of confidence is a new caretaker mandate.
                // Mere continuations are classified by their actual length
                // after the full series is available, even across New Year.
                Continuation = outgoing && (election || e.Type is "early_election_called" or "cabinet_nomination" &&
                    house.ConfidenceLostOn != e.Date)
            });
        }
        if (closing) CloseYear(world);
    }

    public object Report() => new
    {
        polls = polls.Select(e => new { e.Country, e.Date }).ToArray(),
        appointments = appointments.ToArray(),
        leaderChanges = new Dictionary<string, bool>(changes)
    };
}
