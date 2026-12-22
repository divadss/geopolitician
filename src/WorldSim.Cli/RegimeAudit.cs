using System.Globalization;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class RegimeAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length < 5 || !int.TryParse(args[3], CultureInfo.InvariantCulture, out var end) ||
            end is < 2001 or > 9998 || args.Skip(4).Any(x => !int.TryParse(x, CultureInfo.InvariantCulture, out _)))
        {
            Console.Error.WriteLine("regime-audit <world-2000.json> <benchmark.csv> <end-year> <seed> [more-seeds...]");
            return 2;
        }
        var original = ScenarioLoader.Load(args[1]);
        if (args[0] == "regime-free")
            original = ScenarioCalibration.Apply(original, "free") with { ReferenceExperiment = false };
        var rows = File.ReadLines(args[2]).Skip(1).Select(line => line.Split(','))
            .ToDictionary(r => r[0], r => r.Skip(1).Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray());
        if (original.Id != "world-2000" || rows.Count == 0 || rows.Values.Any(a => a.Length != 5) ||
            rows.Keys.Except(original.Countries.Select(c => c.Id)).Any()) return 2;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            benchmark = "2000-2025",
            panel = rows.Count,
            changes = rows.Values.Sum(a => a[0]),
            countries = rows.Values.Count(a => a[0] > 0),
            openings = rows.Values.Sum(a => a[1]),
            closures = rows.Values.Sum(a => a[2]),
            democratizations = rows.Values.Sum(a => a[3]),
            autocratizations = rows.Values.Sum(a => a[4]),
            crossingCountries = rows.Values.Count(a => a[3] + a[4] > 0)
        }));
        foreach (var s in args.Skip(4))
        {
            var seed = int.Parse(s, CultureInfo.InvariantCulture);
            var engine = new WorldEngine(original with { EventSeed = seed });
            var world = engine.Create();
            var last = new Dictionary<string, int>();
            var changed = new HashSet<string>();
            var crossed = new HashSet<string>();
            var events = new Dictionary<string, int>();
            var periods = new Dictionary<string, (string Authority, int Months)>();
            var completed = new Dictionary<string, List<int>>();
            var up = 0;
            var down = 0;
            var gains = 0;
            var losses = 0;
            while (world.Date < new DateOnly(end, 12, 1))
            {
                world = engine.Advance(world, true);
                if (world.Date.Day != 1) continue;
                foreach (var c in world.Countries)
                {
                    if (c.Institutions?.Government is not { } g) continue;
                    if (g.Suspended && (c.NextElection != DateOnly.MaxValue || c.ExecutiveCycle != null))
                        throw new InvalidDataException($"Election during suspension: {c.Id} {world.Date}");
                    foreach (var h in g.History.Reverse().TakeWhile(h => h.Date == world.Date))
                        events[h.Reason] = events.GetValueOrDefault(h.Reason) + 1;
                    if (periods.TryGetValue(c.Id, out var prior) && prior.Authority != g.Authority)
                    {
                        if (!completed.ContainsKey(prior.Authority)) completed.Add(prior.Authority, []);
                        completed[prior.Authority].Add(prior.Months);
                        periods.Remove(c.Id);
                    }
                    if (g.Suspended) periods[c.Id] = (g.Authority, periods.GetValueOrDefault(c.Id).Months + 1);
                    if (world.Date.Month != 12 || !rows.ContainsKey(c.Id)) continue;
                    var level = g.Level switch
                    {
                        RegimeState.Closed => 0,
                        RegimeState.Restricted => 1,
                        RegimeState.Electoral => 2,
                        RegimeState.Liberal => 3,
                        _ => throw new InvalidDataException(c.Id + " " + g.Level)
                    };
                    if (last.TryGetValue(c.Id, out var earlier) && level != earlier)
                    {
                        changed.Add(c.Id);
                        if (level > earlier) up++;
                        else down++;
                        if (earlier / 2 != level / 2)
                        {
                            crossed.Add(c.Id);
                            if (level > earlier) gains++;
                            else losses++;
                        }
                    }
                    last[c.Id] = level;
                }
                if (world.Date.Month != 12) continue;
                if (last.Count != rows.Count) throw new InvalidDataException("Incomplete country panel");
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    seed,
                    year = world.Date.Year,
                    changes = up + down,
                    countries = changed.Count,
                    openings = up,
                    closures = down,
                    democratizations = gains,
                    autocratizations = losses,
                    crossingCountries = crossed.Count,
                    events,
                    durations = completed.ToDictionary(x => x.Key, x => new
                    {
                        n = x.Value.Count,
                        meanMonths = Math.Round(x.Value.Average(), 1),
                        medianMonths = x.Value.Order().ElementAt(x.Value.Count / 2)
                    }),
                    unfinished = periods.Count
                }));
            }
        }
        return 0;
    }
}
