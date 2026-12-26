using WorldSim.Core;

namespace WorldSim.Cli;

// Anonymous dates and seat counts only. There is deliberately no list of
// comparison countries or expected outcomes in the simulation.
internal sealed class CabinetLedger
{
    internal sealed record Term(string Country, DateOnly Poll, DateOnly Start, int Parties, int Seats,
        int Total, bool Caretaker);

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
            if (!changed && e.Type is not ("general_election" or "constitutional_poll" or "cabinet_formed" or "premier_election"))
                continue;
            var government = world.Countries.FirstOrDefault(c => c.Id == e.CountryId);
            var house = government?.Assembly;
            if (e.Type is "general_election" or "constitutional_poll")
            {
                if (house?.Provisional == true) continue;
                polls.Add((e.CountryId, e.Date));
                // A founding convention can name the cabinet on polling day.
                if (e.Type != "constitutional_poll" || house?.Pending != null || house?.Cabinet?.Count is not > 0) continue;
            }
            if (house == null || house.Provisional || house.Premier != null ||
                e.Type == "premier_election" && house.Pending != null || changed && (house.Pending != null || house.ConfidenceLostOn != null)) continue;
            var seats = house.Cabinet?.Distinct(StringComparer.Ordinal).Sum(id => house.Seats.GetValueOrDefault(id)) ?? 0;
            // Coalition membership and the appointment may change on the same
            // day. There is only one incoming cabinet in the closing snapshot.
            if (appointments.Count > 0 && appointments[^1].Start == e.Date &&
                appointments.Any(x => x.Country == e.CountryId && x.Start == e.Date)) continue;
            appointments.Add(new(e.CountryId, house.Election, e.Date, house.Cabinet?.Count ?? 0,
                seats, house.Seats.Values.Sum(), house.Caretaker));
        }
    }

    public object Report() => new
    {
        polls = polls.Select(e => new { e.Country, e.Date }).ToArray(),
        appointments = appointments.ToArray()
    };
}
