#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Audit the ordinary calendar, including short-lived crises between annual observations.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

int months = args.Length > 0 ? int.Parse(args[0]) : 120;
if (months is < 1 or > 1200) throw new ArgumentOutOfRangeException(nameof(months));
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with
{
    EventSeed = args.Length > 1 ? int.Parse(args[1]) : 2000
};
var engine = new WorldEngine(scenario);
var world = engine.Create();
var counted = new Dictionary<string, DateOnly>();
for (int i = 1; i <= months; i++)
{
    List<WorldEvent> events = [];
    while (world.Date < scenario.Start.AddMonths(i))
    {
        world = engine.Advance(world, true);
        events.AddRange(world.Events.Where(e => e.Type is "cabinet_formed" or "early_election_called" or "government_lost_confidence"));
    }
    foreach (var c in world.Countries)
    {
        if (c.Politics is not { } p) continue;
        var a = c.Assembly;
        var seat = a?.Seats.Values.Select(x => (double)x).ToArray() ?? [];
        var poll = a is { Provisional: false, Ballots.Count: > 0 } && a.Election > counted.GetValueOrDefault(c.Id);
        if (poll) counted[c.Id] = a!.Election;
        var ballots = poll ? a!.Ballots : null;
        var votes = ballots?.SelectMany(b => b.Votes).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Value));
        var eligible = ballots?.Sum(b => b.Eligible);
        var cabinets = events.Where(e => e.CountryId == c.Id && e.Type == "cabinet_formed").Select(e => e.Date);
        if (Math.Abs(p.Parties.Sum(x => x.Support) - 100) > 1e-5 || p.Regions.Any(r => r.Support.Length != p.Parties.Length ||
            Math.Abs(r.Support.Sum() - 100) > 1e-5) || ballots?.Any(b => b.Turnout != b.Votes.Values.Sum()) == true)
            throw new InvalidOperationException($"{world.Date} {c.Id} inconsistent party totals");
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            seed = scenario.EventSeed, month = i, id = c.Id, p.Term, p.Power.Regime, p.Power.Competition,
            crisis = p.Power.CrisisMonths, parties = p.Parties.Select(x => x.Id), cabinets,
            early = events.Count(e => e.CountryId == c.Id && e.Type == "early_election_called"),
            cabinet = a?.Cabinet, caretaker = a?.Caretaker, pending = a?.Pending != null,
            election = a?.Election, votes, turnout = eligible > 0 ? 100d * votes!.Values.Sum() / eligible : (double?)null,
            effective = seat.Sum() > 0 ? Math.Pow(seat.Sum(), 2) / seat.Sum(x => x * x) : (double?)null,
            coalition = p.History.Count(e => e.Date == p.AsOf && e.Kind == "Coalition exit"),
            actions = p.History.Where(e => e.Date == p.AsOf).Select(e => e.Kind)
        }));
    }
}
