using System.Diagnostics;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Persist a real campaign in an isolated database. Each JSON line represents a
// complete year, so a failed run still identifies the last healthy checkpoint.
internal static class HorizonAudit
{
    public static int Run(string[] args)
    {
        var sample = args is [_, _, _, _, not "-", "--sample"];
        var resume = args is [_, _, _, _, "-", "--from", _];
        if ((!sample && !resume && args.Length != 5) || !int.TryParse(args[2], out var years) || years is < 1 or > 200 ||
            !int.TryParse(args[3], out var seed))
        {
            Console.Error.WriteLine("horizon <00-world.json> <years> <seed> <new.db|-> [--sample | --from snapshot.db]");
            return 2;
        }
        var scenario = ScenarioCalibration.Apply(ScenarioLoader.Load(args[1]), "historical") with { EventSeed = seed };
        if (scenario.Id != "world-2000" || scenario.Start != new DateOnly(2000, 1, 1)) return 2;
        var path = args[4];
        if (!sample && path != "-")
        {
            // Reserve the name before allowing the store to initialize any schema.
            using var file = File.Open(path, FileMode.CreateNew, FileAccess.Write);
        }
        using var permanent = path == "-" || sample ? null : new SqliteRunStore(path);
        var store = permanent;
        var runner = store == null ? null : new WorldRunner(scenario, store, TimeProvider.System);
        var engine = runner == null ? new WorldEngine(scenario) : null;
        var world = runner?.Current.World ?? engine!.Create();
        if (resume)
        {
            if (!File.Exists(args[6])) throw new FileNotFoundException(args[6]);
            var saved = SqliteRunStore.ReadLastCheckpoint(args[6]);
            if (saved?.World.Date is not { Month: 1, Day: 1 } date || date >= scenario.Start.AddYears(years) ||
                saved.ScenarioId != scenario.Id || saved.SaveGeneration != scenario.SaveGeneration ||
                !engine!.CanRestore(saved.World)) throw new InvalidDataException("Expected a compatible January archive");
            world = saved.World;
        }
        for (var n = world.Date.Year - scenario.Start.Year + 1; n <= years; n++)
        {
            var start = world.Date;
            var target = sample ? $"{path}.{n}.db" : path;
            using var window = sample && (n is 1 or 25 or 50 or 100 || n == years) ? NewWindow(target) : null;
            if (sample)
            {
                store = window;
                runner = null;
                if (window != null)
                {
                    // Keep the calibrated opening basis used for a new campaign. Omitting
                    // this field explicitly requests the legacy uncalibrated economy.
                    var initial = new WorldRunner(scenario, window, TimeProvider.System);
                    if (n > 1)
                    {
                        var state = initial.Current with { World = world, BranchId = Guid.NewGuid() };
                        window.Commit(state, [state], [], discardedBranch: initial.Current.BranchId);
                    }
                    runner = n == 1 ? initial : new WorldRunner(scenario, window, TimeProvider.System);
                    if (runner.Current.World.Date != start)
                        throw new InvalidDataException($"Unable to resume {start}");
                }
            }
            var elapsed = new List<double>();
            var wars = 0;
            var renewals = 0;
            var coups = 0;
            var events = 0;
            var splits = new HashSet<string>();
            var unions = new HashSet<string>();
            var ledger = new Dictionary<string, (long Births, long Deaths, long Net, int Months)>();
            void Count(WorldEvent e)
            {
                events++;
                if (e.Type == "war_opened") wars++;
                if (e.Type == "war_renewed") renewals++;
            }
            for (var m = 0; m < 12; m++)
            {
                var before = world;
                var clock = Stopwatch.StartNew();
                if (runner != null)
                {
                    runner.Execute(new(Guid.NewGuid(), "month", null));
                    world = runner.Current.World;
                    elapsed.Add(clock.Elapsed.TotalMilliseconds);
                    foreach (var e in runner.Edition(before.Date.AddDays(1), world.Date)) Count(e);
                }
                else
                {
                    do
                    {
                        world = engine!.Advance(world, true);
                        foreach (var e in world.Events) Count(e);
                    } while (world.Date.Day != 1);
                    elapsed.Add(clock.Elapsed.TotalMilliseconds);
                }
                foreach (var s in world.Constitution?.States ?? [])
                    if (s.Since > start) splits.Add(s.Id);
                foreach (var f in world.Constitution?.Federations ?? [])
                    if (f.Since > start) unions.Add(f.Id);
                foreach (var c in world.Countries)
                {
                    if (RegimeState.TookPower(c, world.Date)) coups++;
                    if (c.Development?.Observation is not { } o || o.Published != world.Date) continue;
                    var a = ledger.GetValueOrDefault(c.Id);
                    ledger[c.Id] = (a.Births + o.Births, a.Deaths + o.Deaths, a.Net + o.NetMigration, a.Months + 1);
                }
            }
            var tech = world.Technology?.Countries.ToDictionary(t => t.CountryId);
            var countries = world.Countries.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c =>
            {
                var o = c.Development?.Observation;
                var r = c.EconomyReport;
                var t = tech?.GetValueOrDefault(c.Id);
                var a = ledger.GetValueOrDefault(c.Id);
                var gdp = r?.Treasury.AnnualNominal;
                double? Ratio(double? amount) => gdp > 0 ? amount / gdp : null;
                return new
                {
                    id = c.Id,
                    population = o?.Population,
                    births = a.Births,
                    deaths = a.Deaths,
                    migration = a.Net,
                    months = a.Months,
                    real = o?.RealOutputUsd,
                    debt = r?.Treasury.DebtRatio,
                    cash = Ratio(c.Budget?.Cash),
                    fund = Ratio(r?.Treasury.FundBalance),
                    savings = Ratio(r?.Households.Groups.Sum(g => g.Savings)),
                    privateDebt = Ratio(r?.Households.Groups.Sum(g => g.Debt)),
                    reserves = r?.External.ReservesUsd,
                    industry = t?.Knowledge.Industry,
                    services = t?.Knowledge.Services,
                    research = t?.LastResearchShare,
                    milestones = c.Development?.Milestones.Length
                };
            }).ToArray();
            double? readMs = null;
            if (store != null)
            {
                var clock = Stopwatch.StartNew();
                var saved = store.Checkpoint(runner!.Current.BranchId, world.Date);
                readMs = clock.Elapsed.TotalMilliseconds;
                if (saved?.World.Date != world.Date || saved.World.Revision != world.Revision)
                    throw new InvalidDataException($"Archive mismatch at {world.Date}");
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                seed,
                year = start.Year,
                population = countries.Sum(r => r.population),
                events,
                wars,
                renewals,
                coups,
                splits = splits.Order(StringComparer.Ordinal),
                unions = unions.Order(StringComparer.Ordinal),
                countries,
                timing = new
                {
                    monthMs = elapsed.Average(),
                    maxMs = elapsed.Max(),
                    readMs,
                    bytes = store == null ? (long?)null : new[] { target, target + "-wal", target + "-shm" }.Where(File.Exists).Sum(p => new FileInfo(p).Length),
                    workingSet = Environment.WorkingSet
                }
            }));
            Console.Error.WriteLine($"Closed {start.Year}, {elapsed.Average():F0} ms/month, {countries.Length} countries");
        }
        return 0;
    }

    private static SqliteRunStore NewWindow(string path)
    {
        File.Open(path, FileMode.CreateNew, FileAccess.Write).Dispose();
        return new SqliteRunStore(path);
    }
}
