using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class ProductionAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months is < 1 or > 1200) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Countries.Length != 198) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var variant = args[4];
        ProductionPolicy? policy = variant switch
        {
            "CZE" => new("public", "all", "industry", 90, 85, 10, "jobs", "bonds", 5, false),
            "CUB" => new("market", "all", "balanced", 8, 5, 65, "strategic", "rapid", 4, true),
            "ESP" => new("workers", "all", "services", 12, 8, 50, "jobs", "gradual", 4, true),
            "base" => null,
            _ => throw new ArgumentException("Expected base, CZE, CUB or ESP", nameof(args))
        };
        string[] observe = policy == null ? ["USA", "SWE", "CHN", "VNM", "CUB", "PRK", "BLR", "RUS", "VEN", "CZE", "ESP"] : [variant];
        if (policy != null)
        {
            var c = world.Countries.Single(x => x.Id == variant);
            var revised = (c.PublicAffairs ?? new()) with { EconomicPolicy = policy, EconomicSince = world.Date };
            world = world with { Countries = world.Countries.Replace(c, c with { PublicAffairs = revised }) };
        }
        Console.WriteLine("seed,case,month,id,system,plan,prices,public,coop,foreign,fulfilment,scarcity,queue,idle,rescue,flight,wealth,mobility,opposition,gdp,realPC,gini,employment,inflation,poverty,control,reversed");
        for (var month = 1; month <= months; month++)
        {
            var end = scenario.Start.AddMonths(month);
            while (world.Date < end) world = engine.Advance(world, true);
            foreach (var c in world.Countries)
            {
                if (c.PublicAffairs?.Production is not { } x) continue;
                foreach (var b in x.Sectors)
                    if (!double.IsFinite(b.Equity.Total + b.Output + b.Quota + b.Foreign + b.Rescue) ||
                        Math.Abs(b.Equity.Total - 1) > 1e-7 || b.Equity.Private < -1e-8 || b.Equity.Public < -1e-8 ||
                        b.Foreign > b.Equity.Private + 1e-8 || b.Foreign < 0 || b.Rescue < 0)
                        throw new InvalidDataException($"{world.Date} {c.Id} {b}");
            }
            foreach (var id in observe)
            {
                var c = world.Countries.Single(v => v.Id == id);
                if (c.PublicAffairs?.Production is not { } o || c.EconomyReport is not { } r)
                    throw new InvalidDataException($"{world.Date} missing production for {id}");
                var i = o.Aggregate.Industry;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{seed},{variant},{month},{id},{c.Institutions?.Arrangement},{o.Planning:F5},{o.Prices:F5},{i.Public:F5},{i.Cooperative:F5},{o.Sectors.Average(x => x.Foreign):F5},{o.Fulfilment:F5},{o.Scarcity:F5},{o.QueueHours:F4},{o.HiddenUnemployment:F5},{o.Rescue:F4},{o.CapitalFlight:F5},{o.Wealth:F5},{o.Mobility:F5},{o.Opposition:F5},{c.Development?.Observation.NominalOutputUsd:F4},{r.RealPerCapita:F6},{r.Households.Gini:F5},{c.Development?.Observation.Employment:F5},{r.Inflation:F6},{r.Households.Poverty:F5},{o.StrategicControl:F5},{o.Reversed}"));
            }
            if (month == 1 || month % 12 == 0) Console.Error.WriteLine($"{seed} {variant} {month} {world.Date:yyyy-MM-dd} {world.Countries.Length} {world.Regions.Length}");
        }
        return 0;
    }
}
