#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

using System.Globalization;
using WorldSim.Data;
using WorldSim.Simulation;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with { EventSeed = int.Parse(args.FirstOrDefault() ?? "2000") };
var engine = new WorldEngine(scenario);
var world = engine.Create();
var months = int.Parse(args.ElementAtOrDefault(1) ?? "72");
var regions = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Id))).ToDictionary();
Console.WriteLine("month,country,riverRegions,active,roadTkm,railTkm,riverTkm,fuelLitres,works");
for (var m = 1; m <= months; m++)
{
    while (world.Date < scenario.Start.AddMonths(m)) world = engine.Advance(world, true);
    foreach (var group in world.Regions.GroupBy(r => regions[r.Id]))
    {
        var rows = group.Select(r => r.Transport!).ToArray();
        var traffic = rows.Select(n => n.Activity!).ToArray();
        if (traffic.Any(a => a.RiverTonneKm < 0 || !double.IsFinite(a.FuelLitres) || a.RiverTonneKm > 0 && a.Navigability <= 0))
            throw new InvalidDataException(group.Key);
        Console.WriteLine($"{m},{group.Key},{rows.Count(n => n.River != null)},{traffic.Count(a => a.RiverTonneKm > 0)},{traffic.Sum(a => a.RoadTonneKm):F2},{traffic.Sum(a => a.RailTonneKm):F2},{traffic.Sum(a => a.RiverTonneKm):F2},{traffic.Sum(a => a.FuelLitres):F2},{rows.Count(n => n.Project?.Kind == "waterway")}");
    }
}
