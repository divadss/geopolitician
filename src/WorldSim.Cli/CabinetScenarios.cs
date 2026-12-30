using System.Diagnostics;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// External drivers only. All dates after the common start are complete daily world ticks.
internal static class CabinetScenarios
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[3], out var seed) ||
            args[2] is not ("away" or "social" or "stress" or "regimes" or "summit" or "active" or "auto" or "control")) return 2;
        var mode = args[2];
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (scenario.Countries.Length != 198 || !scenario.GlobalCalibration) throw new InvalidDataException("Expected full world");
        var start = scenario.Start.AddMonths(1);
        var end = start.AddYears(mode switch { "away" or "social" or "summit" => 3, "stress" => 2, _ => 5 });
        if (mode == "stress")
        {
            var month = start.AddMonths(1);
            scenario = scenario with
            {
                Banking = [.. scenario.Banking!.Value.Select(b => b with
                {
                    Shocks = [new(month, .12, .055), .. (b.Shocks ?? []).Where(x => x.Month != month)]
                })]
            };
        }
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var prices = StatePrices.Prepare(scenario, world);
        while (world.Date < start) world = engine.Advance(world, true);
        var offers = GovernmentMarket.Offers(scenario, world, prices)
            .Where(o => o.Offices.Any(s => s.Role == GovernmentMarket.Executive && !s.Occupied))
            .OrderBy(o => o.Country, StringComparer.Ordinal).ToArray();
        var opening = world.Countries.ToDictionary(c => c.Id);
        double Competition(GovernmentOffer o) => opening[o.Country].Institutions!.Practice.Axes.Competition;
        var cohort = offers.OrderBy(Competition).Take(10).Concat(offers.OrderByDescending(Competition).Take(10)).ToArray();
        if (mode == "stress")
        {
            var combatants = offers.Where(x => x.Country is "IND" or "PAK").ToArray();
            if (combatants.Length != 2) throw new InvalidDataException("Missing belligerent");
            cohort = combatants.Concat(cohort).DistinctBy(x => x.Country).Take(20).ToArray();
        }
        if (cohort.Select(x => x.Country).Distinct().Count() != 20) throw new InvalidDataException("Expected 20 offices");
        var roster = cohort.Select(x => x.Country).ToArray();
        var tokens = new Dictionary<string, Guid>();
        var seq = 0;
        Guid Serial() => new(++seq, 0, 0, new byte[8]);
        var commands = 0;
        bool Incumbent(string id) => world.PlayerStates?.Find(id) is { InOffice: true, HasExecutive: true } p &&
            tokens.TryGetValue(id, out var seat) && p.Seats?.Any(s => s.Id == seat) == true;
        void Send(string id, CabinetCommand cmd)
        {
            var person = world.PlayerStates!.Find(id)!;
            var order = new PlayerOrder(Serial(), tokens[id], id, person.Office!.Leader.Mandate, "standing",
                Confirm: true, Seat: tokens[id])
            { Cabinet = cmd };
            world = engine.Govern(world, order).World;
            commands++;
        }
        foreach (var offer in cohort)
        {
            if (mode == "control") break;
            var job = offer.Offices.Single(o => o.Role == GovernmentMarket.Executive);
            var token = Serial();
            tokens.Add(offer.Country, token);
            var purchase = new SeatOrder(token, token, offer.Country, job.Role, offer.Term, offer.Form, job.Party, job.Credits, 1);
            world = engine.Appoint(world, new(purchase, token, world.Date));
            Send(offer.Country, new("preset", mode == "regimes" ? "recession" : "peace"));
            Send(offer.Country, new("remit", Threshold: 90, Amount: 45, Days: 1825,
                Message: "35,15,25,15,10|shortage,recession,warCouncil,faction,ministerCrisis,strike,diplomacy"));
            if (mode == "social")
            {
                Send(offer.Country, new("ministry", Area: "interior", Mode: "rules"));
                Send(offer.Country, new("ministry", Area: "foreign", Mode: "auto"));
                Send(offer.Country, new("bargaining", "6", "leave", Threshold: 4, Priority: 2, Days: 730, Amount: 6,
                    Terms: new(Minimum: 2, Penalty: 4)));
            }
        }
        if (mode == "stress")
        {
            world = engine.Declare(world, "IND", "PAK", null);
            var power = world.Power!;
            var fuel = (double[])power.Prices.Clone();
            fuel[0] *= 2.5;
            fuel[3] *= 2;
            world = world with { Power = power with { Prices = fuel } };
        }
        var initial = roster.Select(id => engine.Standing(world, id)).ToArray();
        var executions = new HashSet<Guid>();
        var completed = new HashSet<Guid>();
        var proposals = new Dictionary<Guid, string>();
        var paid = new HashSet<Guid>();
        var issues = new Dictionary<Guid, string?>();
        var problemOwners = new Dictionary<Guid, string>();
        var subjects = new Dictionary<Guid, string>();
        var decisions = new HashSet<Guid>();
        var joined = new HashSet<string>();
        var recent = new Dictionary<(string, string, string?), DateOnly>();
        var duplicate = 0;
        var shortages = 0;
        var simultaneous = 0;
        int strikes = 0, general = 0, movements = 0, agreements = 0, monthsWithUnions = 0;
        var warDays = 0;
        var recessions = 0;
        var interruptions = 0;
        var active = tokens.Count;
        var times = new List<double>();
        var clock = Stopwatch.StartNew();
        var rounds = 0;
        while (world.Date < end)
        {
            if (world.Date.Day == 1)
            {
                foreach (var c in world.Countries)
                {
                    if (c.PublicAffairs is not { } life) continue;
                    if (life.Unions.Length > 0) monthsWithUnions++;
                    strikes += life.Unions.Count(u => u.Months == 1);
                    if (IndustrialRelations.General(c)) general++;
                    if (life.Campaign?.Organized == true) movements++;
                    agreements += life.Unions.Count(u => u.Contract is { } deal && deal.SignedOn <= world.Date &&
                        deal.SignedOn > world.Date.AddMonths(-1));
                }
                var ids = roster.Where(Incumbent).ToArray();
                if (mode == "summit")
                {
                    ids = [.. ids.Where(id => world.Countries.First(c => c.Id == id).Assembly?.Caretaker != true &&
                        world.PlayerStates!.Find(id)!.Diplomacy != null)];
                    // Try to pair a recipient with willing, liquid donors. Never fund them from the driver.
                    double Liquidity(string id)
                    {
                        var c = world.Countries.First(x => x.Id == id);
                        if (c.Budget == null || c.PublicAccounts?.Law.Status == "Shutdown") return double.NegativeInfinity;
                        var monthly = Math.Max(.000001, c.PublicAccounts?.Law.ReferenceOutput / 12 ?? c.Budget.Revenue * 3);
                        return c.Budget.GrantCapacity / monthly - world.PlayerStates!.Find(id)!.Office!.Policy.Reserve / 100d;
                    }
                    var queue = ids.OrderByDescending(Liquidity).ToArray();
                    for (int group = 0; group < queue.Length / 3; group++)
                    {
                        // Rotate unsorted invitations periodically, including governments with little free cash.
                        var team = rounds % 3 == 0 ? ids.Skip(3 * group).Take(3).ToArray() :
                            [queue[2 * group], queue[2 * group + 1], queue[^(group + 1)]];
                        var kind = ((rounds + group) % 4) switch
                        {
                            0 => "resolution",
                            1 => "aid",
                            2 => "works",
                            _ => "defenceAid"
                        };
                        var recipient = world.Countries.First(c => c.Id == team[2]);
                        if (recipient.Budget == null || team.Any(id => world.PlayerStates!.Find(id)!.Diplomacy!
                            .Active("sanctions", team[2], world.Date))) kind = "resolution";
                        Send(team[0], new("conference", kind, Partner: team[2], Days: 2, Amount: 1,
                            Message: string.Join(',', team.Skip(1))));
                        var meeting = world.PlayerStates!.Find(team[0])!.Conferences[^1];
                        joined.UnionWith(team);
                        foreach (var member in team.Skip(1))
                            Send(member, new("ballot", Mode: "yes", Item: meeting.Id));
                    }
                }
                if (mode == "active")
                    foreach (var id in ids)
                    {
                        var person = world.PlayerStates!.Find(id)!;
                        if (person.Office!.Leader.Capital >= 6 && person.Office.Continuity?.Dilemmas
                            .Where(x => x.Result == null && x.Choice == null && x.Due > world.Date)
                            .MaxBy(x => x.Urgency) is { } problem)
                            Send(id, new("council", problem.Urgency >= 60 ? "concede" : "hold", Amount: problem.Issue == "strike" ? Math.Max(1, problem.Level) : 0, Item: problem.Id));
                    }
                foreach (var (i, id) in roster.Index())
                {
                    var item = engine.Standing(world, id);
                    if (item.Food < .85 || item.Power < .8) shortages++;
                    if (item.Output < .97 * initial[i].Output) recessions++;
                    if (world.PlayerStates?.Find(id)?.Office?.ReliefAt(world.Date).Count() > 1) simultaneous++;
                }
                rounds++;
                if (rounds % 6 == 1) Console.Error.WriteLine($"{mode} {seed} {world.Date:yyyy-MM-dd} {active} seats {clock.Elapsed.TotalSeconds:F1}s");
            }
            var tick = Stopwatch.GetTimestamp();
            world = engine.Advance(world, true);
            times.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
            if (mode == "stress" && world.Security!.Disputes.Any(w => w.Opposes("IND", "PAK"))) warDays++;
            if (world.PlayerStates == null) continue;
            var serving = roster.Count(Incumbent);
            if (serving < active) interruptions += active - serving;
            active = serving;
            foreach (var state in world.PlayerStates.States)
            {
                if (!tokens.ContainsKey(state.Id)) continue;
                if (!state.Conferences.IsDefault)
                    foreach (var item in state.Conferences)
                    {
                        proposals[item.Id] = item.Status;
                        if (item.Paid > 0) paid.Add(item.Id);
                    }
                if (state.Office?.Continuity is not { } plan) continue;
                foreach (var issue in plan.Dilemmas)
                {
                    issues[issue.Id] = issue.Result;
                    problemOwners[issue.Id] = state.Id;
                    subjects[issue.Id] = issue.Issue;
                }
                foreach (var action in plan.Log)
                    if (action.Reason == "initiative" && action.Motion is { } motion &&
                        action.Result is "concede" or "hold") decisions.Add(motion);
                foreach (var receipt in plan.Executions)
                {
                    if (receipt.Completed != null) completed.Add(receipt.Motion);
                    if (!executions.Add(receipt.Motion)) continue;
                    var key = (state.Id, receipt.Key, receipt.Subject);
                    if (recent.TryGetValue(key, out var date) && receipt.Filed.DayNumber - date.DayNumber < 30) duplicate++;
                    recent[key] = receipt.Filed;
                }
            }
        }
        foreach (var id in issues.Where(x => x.Value == null).Select(x => x.Key).ToList())
            if (!Incumbent(problemOwners[id])) issues[id] = "termEnded";
        var final = roster.Select(id => engine.Standing(world, id)).ToArray();
        var groups = Enumerable.Range(0, 2).Select(g =>
        {
            var range = Enumerable.Range(g * 10, 10).ToArray();
            return new
            {
                competition = range.Average(i => Competition(cohort[i])),
                approvalChange = range.Average(i => final[i].Approval - initial[i].Approval),
                outputRatio = range.Sum(i => final[i].Output) / Math.Max(.001, range.Sum(i => initial[i].Output)),
                newTerms = range.Count(i => opening[roster[i]].GovernmentTerm != world.Countries.First(c => c.Id == roster[i]).GovernmentTerm)
            };
        }).ToArray();
        times.Sort();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode,
            seed,
            start,
            end = world.Date,
            countries = world.Countries.Length,
            roster,
            days = times.Count,
            commands,
            active,
            interruptions,
            executions = executions.Count,
            completed = completed.Count,
            duplicate,
            issues = issues.Count,
            delegated = decisions.Count,
            negotiating = joined.Count,
            paid = paid.Count,
            paidInFull = paid.Count(id => proposals[id] == "fulfilled"),
            open = issues.Count(x => x.Value == null),
            outcomes = issues.Values.GroupBy(x => x ?? "open").ToDictionary(g => g.Key, g => g.Count()),
            byTopic = issues.GroupBy(x => subjects[x.Key]).ToDictionary(g => g.Key,
                g => g.GroupBy(x => x.Value ?? "open").ToDictionary(h => h.Key, h => h.Count())),
            shortages,
            society = new
            {
                countryMonthsWithUnions = monthsWithUnions,
                strikes,
                generalStrikeMonths = general,
                movementMonths = movements,
                agreements,
                projectResults = world.Countries.SelectMany(c => c.PublicAffairs?.Archive ?? [])
                    .GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count())
            },
            simultaneous,
            recessions,
            warDays,
            meetings = proposals.Values.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()),
            groups,
            ms = times.Average(),
            p95 = times[(int)(.95 * times.Count)],
            seconds = clock.Elapsed.TotalSeconds
        }));
        return world.Date != end || duplicate != 0 || mode == "stress" && warDays == 0 ||
            mode == "summit" && !proposals.ContainsValue("fulfilled") ? 1 : 0;
    }
}
