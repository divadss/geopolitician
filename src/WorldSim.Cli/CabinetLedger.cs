using WorldSim.Core;

namespace WorldSim.Cli;

// Anonymous dates and seat counts only. There is deliberately no list of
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

    public void Observe(WorldState world)
    {
        if (world.Date is { Month: 1, Day: 1 })
        {
            polls.Clear();
            appointments.Clear();
        }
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
    }

    public object Report() => new
    {
        polls = polls.Select(e => new { e.Country, e.Date }).ToArray(),
        appointments = appointments.ToArray()
    };
}
