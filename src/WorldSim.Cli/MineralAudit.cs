using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// All sectors and every daily tick. No substituted market, exogenous trades or scripted crises.
internal static class MineralAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) || !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Countries.Length != 198) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var previous = new Dictionary<string, (double Ground, double Stock)>();
        var output = new Dictionary<(string, string), double>();
        Console.WriteLine("month,seed,mineral,countries,producers,extracted,imports,demand,coverage,unserved,critical,stockDays,publicDays,recycled,substitution,contracts,spot,projects,closed,foreign,cartel,price,defence,inventoryError,groundError,tradeError,industry");
        for (var period = 1; period <= months; period++)
        {
            var end = scenario.Start.AddMonths(period);
            while (world.Date < end) world = engine.Advance(world, true);
            var active = world.Countries.Where(c => c.Progress?.Published == world.Date).ToArray();
            if (active.Length < 198 || active.Any(c => c.Progress!.Minerals.Select(m => m.Mineral).Distinct().Count() != MaterialMarket.MineralCount))
                throw new InvalidDataException("Missing country or mineral reports");
            var industry = active.Sum(c => c.EconomyReport!.History[^1].IndustrialOutput);
            foreach (var group in active.SelectMany(c => c.Progress!.Minerals).GroupBy(m => m.Mineral))
            {
                var a = group.ToArray();
                var deposits = a.Where(m => !m.Sites.IsDefaultOrEmpty).SelectMany(m => m.Sites).ToArray();
                var contracts = a.Where(m => !m.Deliveries.IsDefaultOrEmpty).SelectMany(m => m.Deliveries).ToArray();
                var demand = a.Sum(m => m.Demand);
                var produced = a.Sum(m => m.Extracted);
                var imports = a.Sum(m => m.Imported);
                var inventory = a.Sum(m => m.Inventory);
                var ground = a.Sum(m => m.Reserves);
                var known = previous.TryGetValue(group.Key, out var last);
                var storageError = known ? Math.Abs(last.Stock + produced - a.Sum(m => m.Used) - inventory) : 0;
                var reserveError = known ? Math.Abs(last.Ground + a.Sum(m => m.Discovery) - produced - ground) : 0;
                var tradeError = Math.Abs(imports - a.Sum(m => m.Exported));
                if (a.Length != active.Length || !double.IsFinite(demand + industry + storageError + reserveError + tradeError) ||
                    a.Any(m => m.Inventory < 0 || m.Reserves < 0 || m.Processing == null || m.Processing.StrategicStock > m.Inventory + 1e-8 ||
                    m.Processing.CriticalUsed > m.Processing.CriticalDemand || m.Processing.ComponentOutput > m.Demand + 1e-8) ||
                    deposits.Any(s => s.Economic > s.Geological + .001 || s.Economic < 0) ||
                    Math.Abs(contracts.Sum(d => d.Delivered) - imports) > .001 || storageError > .001 || reserveError > .01 || tradeError > .001)
                    throw new InvalidDataException($"{world.Date} {group.Key} unbalanced {storageError} {reserveError} {tradeError}");
                previous[group.Key] = (ground, inventory);
                foreach (var (i, m) in a.Index())
                {
                    var key = (active[i].Id, group.Key);
                    if (output.TryGetValue(key, out var prior) && prior > produced * .04 && m.Extracted < .8 * prior)
                        Console.Error.WriteLine($"{period} {group.Key} {active[i].Id} output {prior:G4} -> {m.Extracted:G4} price={m.WorldPrice:G4} cost={m.UnitCost:G4}");
                    output[key] = m.Extracted;
                }
                if (period % 12 == 0 && a.Count(m => m.Coverage < .85) > 6)
                {
                    var weak = a.Index().Where(pair => pair.Item.Coverage < .85).OrderByDescending(pair => pair.Item.Demand).Take(3);
                    foreach (var (i, m) in weak)
                        Console.Error.WriteLine($"{period} {group.Key} {active[i].Id} demand={m.Demand:G3} imports={m.Imported:G3} inventory={m.Inventory:G3} capacity={m.Processing!.RefiningCapacity:G3} arms={m.Processing!.DefenceDemand:G3}");
                }
                var feed = Math.Max(1e-10, demand);
                var military = a.Sum(m => m.Processing!.DefenceDemand);
                double[] values =
                [
                    active.Length, a.Count(m => m.Extracted > 0), produced, imports, demand,
                    a.Sum(m => m.Processing!.ComponentOutput) / feed, a.Count(m => m.Coverage < .85),
                    a.Count(m => m.Critical), 30 * inventory / feed, 30 * a.Sum(m => m.Processing!.StrategicStock) / feed,
                    a.Sum(m => m.Processing!.Recycled), a.Sum(m => m.Processing!.Substituted), contracts.Count(d => d.Contract > 0),
                    contracts.Sum(d => d.Spot), deposits.Count(s => s.BuildMonths > 0), deposits.Count(s => s.Capacity == 0 && s.BuildMonths == 0),
                    deposits.Count(s => s.ForeignShare > 0), a.Count(m => m.Processing!.CoordinatedCut), a[0].WorldPrice,
                    military > 0 ? a.Sum(m => m.Processing!.DefenceDelivered) / military : 1, storageError, reserveError, tradeError, industry
                ];
                var row = string.Join(',', values.Select(n => n.ToString("G10", CultureInfo.InvariantCulture)));
                Console.WriteLine($"{period},{seed},{group.Key},{row}");
            }
            Console.Error.WriteLine($"{world.Date:yyyy-MM-dd} {seed} {active.Length} countries");
        }
        return 0;
    }
}
