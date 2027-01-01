using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class NuclearAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Console.WriteLine("seed,month,extracted,feed,imports,stock,unprocessed,output,capacity,building,sites,operators,holders,programmes,renewed,extensions,closures,emergency,shortages,shortfall,firstProjects,legacyTonnes,releasedTonnes");
        for (var m = 1; m <= months; m++)
        {
            var prior = world.Power?.Countries;
            var end = scenario.Start.AddMonths(m);
            while (world.Date < end) world = engine.Advance(world, true);
            var grid = world.Power!.Countries;
            var policies = world.Security!.NuclearAffairs!.Countries.Values.ToArray();
            var sectors = grid.Values.Select(a => a.Nuclear!).ToArray();
            var fuel = sectors.Select(n => n.Fuel).ToArray();
            var plants = grid.Values.Select(a => a.Plants[3]).ToArray();
            var raw = world.Countries.Sum(c => c.Progress!.Minerals.First(a => a.Mineral == "Uranium").Extracted);
            Check(fuel.Sum(f => f.Imports - f.Exports));
            Check(fuel.Sum(f => f.SalesUsd - f.Imports * (f.Contract?.Price ?? 0)));
            foreach (var (id, account) in grid)
            {
                var n = account.Nuclear!;
                var f = n.Fuel;
                var p = account.Plants[3];
                Check(f.Opening + f.Processed + f.Imports - f.Exports - f.Used - f.Closing);
                if (prior?.GetValueOrDefault(id)?.Nuclear is { } before && prior.Count == grid.Count)
                {
                    Check(before.Fuel.Closing - f.Opening);
                    Check(before.LegacyTonnes - n.LegacyTonnes - n.ReleasedTonnes);
                    Check(before.Fuel.Pending + f.Feed - f.Pending - f.Processed - f.Imports + f.Exports);
                }
                Check(f.Used - p.Output);
                Check(n.Stations.Sum(s => s.Capacity) - p.Capacity);
                Check(n.Stations.Sum(s => s.Output) - p.Output);
                if (f.Closing < 0 || f.Pending < 0 || f.Imports < 0 || p.Output < 0 || p.Output > p.Capacity + 1e-8 ||
                    n.Expertise is < 0 or > 1 || n.Staffing is < 0 or > 1)
                    throw new InvalidDataException($"{id} / {end}");
            }
            var missing = plants.Sum(p => Math.Max(0, p.Capacity - p.Offline - p.Output));
            var newcomers = grid.Count(k => k.Value.Plants[3].Building > 0 && k.Value.Plants[3].Capacity == 0);
            Console.WriteLine(FormattableString.Invariant($"{seed},{m},{raw:F3},{fuel.Sum(f => f.Feed):F3},{fuel.Sum(f => f.Imports):F3},{fuel.Sum(f => f.Closing):F3},{fuel.Sum(f => f.Pending):F3},{plants.Sum(p => p.Output):F3},{plants.Sum(p => p.Capacity):F3},{plants.Sum(p => p.Building):F3},{sectors.Sum(n => n.Stations.Length)},{plants.Count(p => p.Capacity > 0)},{policies.Count(p => p.Doctrine?.Reserve > 0)},{policies.Count(p => p.Programme?.Status == "Programme")},{policies.Sum(p => p.Programme?.Renewed ?? 0)},{sectors.Sum(n => n.ExtensionUsd):F2},{sectors.Sum(n => n.DecommissionUsd):F2},{sectors.Sum(n => n.EmergencyUsd):F2},{plants.Count(p => p.Output + p.Offline < p.Capacity - 1e-8)},{missing:F4},{newcomers},{sectors.Sum(n => n.LegacyTonnes):F3},{sectors.Sum(n => n.ReleasedTonnes):F3}"));
        }
        return 0;

        static void Check(double difference)
        {
            if (!double.IsFinite(difference) || Math.Abs(difference) > 1e-6)
                throw new InvalidDataException($"Civil nuclear balance: {difference}");
        }
    }
}
