#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

// Run from the repository root, optionally passing a seed and --shock.
// Each JSON line describes one country and one completed month.
using System.Globalization;
using System.Text.Json;
using WorldSim.Data;
using WorldSim.Simulation;

var shock = args.Contains("--shock");
var seed = int.Parse(args.FirstOrDefault(x => x != "--shock") ?? "2000", CultureInfo.InvariantCulture);
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with { EventSeed = seed };
var engine = new WorldEngine(scenario);
var world = engine.Create();
string[] ids = ["VEN", "ECU", "COL", "MEX", "AGO", "NGA", "IRN", "DZA", "KAZ", "SAU", "NOR", "RUS"];
var currencies = scenario.Countries.ToDictionary(c => c.Id, c => c.CurrencyId);
for (var i = 1; i <= 60; i++)
{
    if (shock && i == 25)
    {
        var grid = world.Power!.Countries["VEN"];
        var fuels = grid.Fuels.ToArray();
        fuels[0] = fuels[0] with { Capacity = .5 * fuels[0].Capacity };
        world.Power.Countries["VEN"] = grid with { Fuels = fuels };
    }
    do world = engine.Advance(world, true); while (world.Date.Day != 1);
    var regions = world.Regions.ToDictionary(r => r.Id);
    foreach (var c in world.Countries.Where(c => ids.Contains(c.Id)))
    {
        var report = c.EconomyReport!;
        var power = world.Power!.Countries[c.Id];
        foreach (var f in power.Fuels)
            if (Math.Abs(f.Opening + f.Production + f.Imports - f.Exports - f.Used - f.Closing) > 1e-6)
                throw new InvalidDataException($"Unbalanced fuel account for {c.Id}, month {i}.");
        if (report.Petroleum is { } oil &&
            (Math.Abs(oil.RevenueUsd - oil.CostsUsd - oil.PublicClaimUsd - oil.InvestmentUsd - oil.RetainedUsd) > 1e-6 ||
             Math.Abs(oil.Light + oil.Heavy + oil.ExtraHeavy - power.Fuels[0].Production) > 1e-6))
            throw new InvalidDataException($"Unbalanced upstream account for {c.Id}, month {i}.");
        var currency = world.Currencies.Single(f => f.Id == currencies[c.Id]);
        var local = scenario.Countries.Single(d => d.Id == c.Id).Regions.Select(r => regions[r.Id]).ToArray();
        var moved = world.Migration!.Flows.Where(x => x.FromCountryId == c.Id && x.ToCountryId != c.Id)
            .Sum(x => (long)x.Moved);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            i, c.Id, report.Month, g = c.Development!.Observation, b = report.External,
            report.Inflation, currency.UnitsPerDollar, report.Treasury, report.Crisis, report.Petroleum,
            c.GovernmentSupport, c.Politics?.Power.Stability, c.Politics?.Power.Leader.Name,
            power.Fuels, power.Generation, power.Unserved, power.Demand, hydro = power.Plants[4].Output,
            power.ReservoirTwh, life = c.Progress?.LifeExpectancy, moved,
            food = local.Sum(r => r.Accounts?.Food?.Demand), harvest = local.Sum(r => r.Accounts?.Food?.Harvest)
        }));
    }
}
