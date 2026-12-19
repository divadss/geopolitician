using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class TerritoryAudit
{
    internal static int Run(Scenario scenario, int trials)
    {
        if (scenario.Id != "world-2000") return 2;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        while (opening.Date < new DateOnly(2000, 2, 1)) opening = engine.Advance(opening, true);
        var plans = engine.Initiatives().Where(p => p.Id is "SCO" or "CAT" or "XGL" or "CSK" or "USE" or "SML").ToArray();
        var paths = StatusPath.All;
        var rows = paths.Select(p => p.Id).Concat(plans.Select(p => p.Id)).ToDictionary(id => id, _ => new List<int>());
        for (int seed = 0; seed < trials; seed++)
        {
            ConstitutionalState? previous = null;
            var processes = new ConstitutionalProcess?[paths.Length];
            bool frozen = true;
            for (int year = 2000; year <= 2025; year++)
            {
                var on = new DateOnly(year, 2, 2);
                for (int i = 0; i < paths.Length; i++)
                {
                    var path = paths[i];
                    var p = path.Step(seed, on, [path.Id], processes[i], 0, 0, false, true);
                    if (p.Updated == on && p.Stage is "Independent" or "Declared" or "Transferred")
                        rows[path.Id].Add(year);
                    processes[i] = p;
                }
                var sim = opening with { Date = on, Constitution = previous, Events = [] };
                var next = engine.ReviewConstitution(sim, seed, plans).Constitution!;
                foreach (var s in next.States.Where(s => s.Since == on && s.Id != "SML")) rows[s.Id].Add(year);
                foreach (var f in next.Federations.Where(f => f.Since == on)) rows[f.Id].Add(year);
                if (frozen && TerritorialSettlement.Reintegration(seed, on, "SOL", .88, 72)) frozen = false;
                previous = next;
            }
            if (frozen || previous!.States.Any(s => s.Id == "SML")) rows["SML"].Add(2025);
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            trials,
            start = 2000,
            end = 2025,
            results = rows.Select(r => new
            {
                id = r.Key,
                successes = r.Value.Count,
                rate = (double)r.Value.Count / trials,
                years = r.Value.Count == 0 || r.Key == "SML" ? null : r.Value.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count())
            })
        }, ScenarioLoader.JsonOptions));
        return 0;
    }
}
