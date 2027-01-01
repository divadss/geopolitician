using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class RuralAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[2], out var seed) || !int.TryParse(args[3], out var months) || months < 1 ||
            args[4] is not ("control" or "all" or "oil" or "fertiliser" or "drought" or "war" or "clearing")) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Countries.Length != 198) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var checkpoint = world;
        Console.WriteLine("case,seed,month,id,food,need,stock,animals,fish,catch,forest,standing,cut,growth,damage,imports,exports,price,nitrogen,feed,wood,days,cover,population,output,consumed,foodExports,water,protests,conflicts");
        var mode = args[4];
        foreach (var run in mode == "all" ? new[] { "control", "fertiliser", "oil", "drought", "clearing", "war" } : [mode])
        {
            if (mode == "all" && run != "control") world = checkpoint;
            var first = mode == "all" && run != "control" ? 13 : 1;
            var stop = run switch
            {
                "oil" or "fertiliser" or "war" => Math.Min(24, months),
                "drought" => Math.Min(36, months),
                _ => months
            };
            for (var period = first; period <= stop; period++)
            {
                if (period == 13 && run == "war") world = WarSeries.WorldConflict(scenario, engine, world);
                var end = scenario.Start.AddMonths(period);
                while (world.Date < end.AddDays(-1)) world = engine.Advance(world, true);
                if (period > 12) world = Shock(world, run, period);
                var before = world;
                world = engine.Advance(world, true);
                if (period == 12 && run == "control") checkpoint = world;
                Verify(before, world, run, period, seed);
                Console.Error.WriteLine($"{run} {seed} {period} {world.Date:yyyy-MM-dd} {world.Countries.Length} {world.Regions.Length}");
            }
        }
        return 0;
    }

    private static WorldState Shock(WorldState w, string run, int month)
    {
        if (run == "oil" && w.Power is { } power)
        {
            var prices = (double[])power.Prices.Clone();
            prices[0] = 2.2;
            prices[3] = 2.2;
            var books = power.Countries.ToDictionary(p => p.Key, p =>
            {
                var fuels = (FuelBook[])p.Value.Fuels.Clone();
                fuels[3] = fuels[3] with { Used = .62 * fuels[3].Demand };
                return p.Value with { Fuels = fuels };
            });
            return w with { Power = power with { Countries = books, Prices = prices } };
        }
        if (run == "fertiliser")
            return w with
            {
                Countries = [.. w.Countries.Select(c => c.Progress == null ? c : c with
                {
                    Progress = c.Progress with
                    {
                        Chains = [.. c.Progress.Chains.Select(s => s.Sector == "Fertiliser" ? s with { MaterialCoverage = .28 } : s)]
                    }
                })]
            };
        if (run == "drought")
            return w with
            {
                Regions = [.. w.Regions.Select(r => r.Community == null ? r : r with
                {
                    Community = r.Community with { Rainfall = .48, Stress = .84, DroughtStress = .92, HarvestFactor = .76 }
                })]
            };
        if (run == "clearing" && month % 12 == 1)
            return w with
            {
                Regions = [.. w.Regions.Select(r =>
                {
                    if (r.RuralLand is not { } d) return r;
                    var area = .03 * Math.Max(0, d.Land.Woods - d.Land.Protected - d.Land.Young);
                    var cut = d.Forest.Volume * area / Math.Max(1, d.Land.Woods - d.Land.Young);
                    return r with
                    {
                        RuralLand = d with
                        {
                            Land = d.Land with
                            {
                                Woods = d.Land.Woods - area, Fields = d.Land.Fields + area,
                                Carbon = d.Land.Carbon - .245 * cut
                            },
                            Forest = d.Forest with { Volume = d.Forest.Volume - cut }
                        }
                    };
                })]
            };
        return w;
    }

    private static void Verify(WorldState before, WorldState after, string run, int period, int seed)
    {
        static void Check(double a, double b, string name)
        {
            if (!double.IsFinite(a + b) || Math.Abs(a - b) > .00001 + .000000001 * Math.Abs(a))
                throw new InvalidDataException($"{name} {a} != {b}");
        }
        var totals = new double[3];
        double sum = 0, need = 0;
        foreach (var (i, r) in after.Regions.Index())
        {
            var d = r.RuralLand ?? throw new InvalidDataException(r.Id);
            var land = d.Land;
            var used = land.Woods + land.Fields + land.Pasture + land.Built;
            if (!double.IsFinite(used + d.Forest.Volume + land.Water) || used > land.Area + .0001 ||
                land.Fields < 0 || land.Pasture < 0 || land.Woods < 0 || d.Forest.Volume < 0 ||
                land.Young > land.Woods + .001 || land.Protected > land.Woods + .001)
                throw new InvalidDataException($"land {r.Id} {used} {land}");
            if (before.Regions[i].RuralLand is { } old)
                Check(old.Forest.Volume + d.Forest.Growth, d.Forest.Volume + d.Forest.Harvest + d.Forest.Lost, r.Id);
            if (r.Accounts?.Food is not { } food) continue;
            Check(d.Farm.Crops + d.Farm.Animals + d.Farm.Fish, food.Harvest, r.Id);
            if (d.Farm.StockReserve > r.FoodStock + .001) throw new InvalidDataException(r.Id);
            sum += food.Harvest;
            need += food.Demand;
        }
        double accounted = 0;
        var count = 0;
        var conflicts = after.Security?.Disputes.Count(w => w.WarSince != null && w.PeaceOn == null) ?? 0;
        foreach (var c in after.Countries)
        {
            if (c.Primary is not { } p || p.Date != after.Date) continue;
            count++;
            var current = p.History[^1];
            accounted += current.Food;
            foreach (var (index, goods) in new[] { p.Timber, p.Nitrogen, p.Feed }.Index())
            {
                totals[index] += goods.Exports - goods.Imports;
                Check(goods.Opening + goods.Produced + goods.Imports, goods.Exports + goods.Used + goods.Closing + goods.StorageLoss, c.Id);
                Check(goods.Imports, goods.Deliveries.Sum(d => d.Delivered), c.Id);
                if (goods.Closing < 0 || goods.StorageLoss < 0 || goods.Used < 0 || goods.Used > goods.Demand + .00001) throw new InvalidDataException(c.Id);
            }
            double[] row = [current.Food, current.Demand, current.Stock, p.AnimalOutput, p.FishOutput, p.Catch, p.Forest, p.Volume,
                p.Timber.Produced, p.Growth, p.Damage, p.Timber.Imports, p.Timber.Exports, p.Timber.Price, p.Nitrogen.Coverage,
                p.Feed.Coverage, p.Timber.Coverage, p.Stock * 30, p.Balance, c.Development?.Observation.Population ?? 0,
                c.Development?.Observation.NominalOutputUsd ?? 0, p.Consumption,
                p.FoodExports, p.Water, p.Protests, conflicts];
            if (row.Any(x => !double.IsFinite(x) || x < -.0001)) throw new InvalidDataException(c.Id);
            Console.WriteLine($"{run},{seed},{period},{c.Id}," + string.Join(',', row.Select(v => v.ToString("G10", CultureInfo.InvariantCulture))));
        }
        if (count < 198 || need <= 0) throw new InvalidDataException("Incomplete primary sector");
        Check(sum, accounted, "Food");
        foreach (var net in totals) Check(net, 0, "Trade");
    }
}
