#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

// Run from the repository root. One JSON record per country and year.
// Column names and units match docs/calibration/jar-2004.csv.
using System.Text.Json;
using WorldSim.Data;
using WorldSim.Simulation;

var run = args.SingleOrDefault() ?? "base";
if (run is not ("base" or "other" or "shock" or "fx"))
    throw new ArgumentException("Expected base, other, shock or fx.");
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with { EventSeed = run == "other" ? 2027 : 2000 };
var engine = new WorldEngine(scenario);
var world = engine.Create();
string[] ids = ["ZAF", "NAM", "BWA", "LSO", "SWZ", "MOZ", "ZWE", "ZMB", "AGO", "KEN", "NGA", "BRA"];
string[] pegged = ["LSO", "SWZ", "NAM"];
var definitions = scenario.Countries.ToDictionary(c => c.Id);
var initial = new Dictionary<string, double>();
var outage = 0d;
for (var year = 2000; year <= 2004; year++)
{
    if (run == "fx" && year == 2001)
        world = world with
        {
            Currencies = [.. world.Currencies.Select(c => c.Id == "ZAR" ? c with { UnitsPerDollar = c.UnitsPerDollar / .8 } : c)]
        };
    if (run == "shock" && year is 2001 or 2002)
    {
        var grid = world.Power!.Countries["ZAF"];
        var plants = grid.Plants.ToArray();
        if (year == 2001) outage = .2 * plants[0].Capacity;
        plants[0] = plants[0] with { Capacity = plants[0].Capacity + (year == 2001 ? -outage : outage) };
        world.Power.Countries["ZAF"] = grid with { Plants = plants };
    }
    var months = Enumerable.Range(1, 12).Select(month =>
    {
        do world = engine.Advance(world, true); while (world.Date.Day != 1);
        var quotes = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        foreach (var id in pegged)
            if (Math.Abs(quotes[definitions[id].CurrencyId] - quotes["ZAR"]) > 1e-8)
                throw new InvalidDataException($"Currency peg lost in {id}, {year}-{month}.");
        return world.Countries.Where(c => ids.Contains(c.Id)).ToDictionary(c => c.Id, c =>
        {
            var a = c.EconomyReport!;
            var p = world.Power!.Countries[c.Id];
            if (c.Id == "ZAF" && (Math.Abs(p.Regions.Sum(r => r.Generation) - p.Generation) > 1e-6 ||
                c.Assembly!.Seats.Values.Sum() != 400 ||
                c.Progress!.Minerals.Any(r => r.Used < -1e-7 || r.Inventory < -1e-7 || r.Reserves < -1e-7)))
                throw new InvalidDataException($"South African accounts failed in {year}-{month}.");
            return new
            {
                g = c.Development!.Observation, c.Progress!.LifeExpectancy, a.Labour.YouthRate,
                p.Generation, p.Unserved, p.Demand, p.Imports, p.Exports, coal = p.Plants[0].Output,
                a.External.ExportsUsd, a.External.ImportsUsd, a.External.TradeUsd, a.External.ReservesUsd,
                rate = quotes[definitions[c.Id].CurrencyId], a.Inflation
            };
        });
    }).ToArray();
    foreach (var id in ids)
    {
        var a = months.Select(m => m[id]).ToArray();
        var output = a.Sum(m => m.g.RealOutputUsd);
        if (year == 2000) initial[id] = output;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            run, country = id, year,
            growth = 100 * (output / initial[id] - 1), pop = a[5].g.Population / 1e6,
            life = a.Average(m => m.LifeExpectancy), unemp = 100 * (1 - a.Average(m => m.g.Employment)),
            youth = 100 * a.Average(m => m.YouthRate), power = a.Sum(m => m.Generation),
            @short = 100 * a.Sum(m => m.Unserved) / a.Sum(m => m.Demand),
            net = a.Sum(m => m.Imports - m.Exports), coal = a.Sum(m => m.coal),
            exports = a.Sum(m => m.ExportsUsd) / 1e3, imports = a.Sum(m => m.ImportsUsd) / 1e3,
            balance = a.Sum(m => m.TradeUsd) / 1e3, rate = a.Average(m => m.rate),
            infl = a.All(m => m.Inflation.HasValue) ? 100 * a.Average(m => m.Inflation) : null,
            reserve = a[^1].ReservesUsd / 1e3
        }));
    }
}
