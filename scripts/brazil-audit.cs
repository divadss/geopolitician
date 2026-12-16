#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

// Run from the repository root in a fresh process for each experiment.
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

var run = args.SingleOrDefault() ?? "base";
if (run is not ("base" or "other" or "shock" or "fdi"))
    throw new ArgumentException("Expected base, other, shock or fdi.");
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with { EventSeed = run == "other" ? 2027 : 2000 };
var engine = new WorldEngine(scenario);
var world = engine.Create();
string[] ids = ["BRA", "ARG", "COL", "MEX", "CHL", "PER", "ZAF", "IDN", "IND", "TUR", "CAN", "AUS"];
var definitions = scenario.Countries.ToDictionary(c => c.Id);
var outage = 0d;
for (var i = 1; i <= 60; i++)
{
    if (i == 13 && run == "fdi")
    {
        // The embedded catalog is process-local. Do not write to the source files or a saved game.
        var baseline = EconomicHistory.Commerce("BRA")!;
        typeof(TradeBaseline).GetProperty(nameof(TradeBaseline.Investment))!.SetValue(baseline, .02383);
    }
    if (run == "shock" && i is 18 or 27)
    {
        var grid = world.Power!.Countries["BRA"];
        var plants = grid.Plants.ToArray();
        if (i == 18) outage = .2 * plants[4].Capacity;
        plants[4] = plants[4] with { Capacity = plants[4].Capacity + (i == 18 ? -outage : outage) };
        world.Power.Countries["BRA"] = grid with { Plants = plants };
    }
    do world = engine.Advance(world, true); while (world.Date.Day != 1);
    var regions = world.Regions.ToDictionary(r => r.Id);
    foreach (var c in world.Countries.Where(c => ids.Contains(c.Id)))
    {
        var a = c.EconomyReport!;
        var p = world.Power!.Countries[c.Id];
        foreach (var fuel in p.Fuels)
            if (Math.Abs(fuel.Opening + fuel.Production + fuel.Imports - fuel.Exports - fuel.Used - fuel.Closing) > 1e-6)
                throw new InvalidDataException($"Fuel imbalance in {c.Id}, month {i}.");
        foreach (var basin in p.Basins ?? [])
            if (Math.Abs(basin.Opening + basin.Inflow - basin.Release - basin.Spill - basin.Stored) > 1e-6)
                throw new InvalidDataException($"Water imbalance in {basin.Name}, month {i}.");
        var def = definitions[c.Id];
        var fx = world.Currencies.Single(x => x.Id == def.CurrencyId);
        var states = def.Regions.Select(r => regions[r.Id]).ToArray();
        var moves = world.Migration!.Flows.Where(x => x.FromCountryId == c.Id);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            i, c.Id, g = c.Development!.Observation, b = a.External, a.ExportCycle, a.Labour.Unemployed,
            a.Labour.Workforce, a.Inflation, fx.UnitsPerDollar, fx.PolicyRate, a.Treasury, a.Crisis, a.Funding,
            c.GovernmentSupport, c.Politics?.Power.Stability, c.Politics?.PresidentialPact,
            c.Assembly?.Election, c.ExecutiveCycle?.LastElection, c.Development.InvestmentShare,
            c.Development.InputCoverage, p.Fuels, p.Trade, p.Generation, p.Unserved, p.Demand, p.Imports,
            p.Exports, p.Price, p.Lost, p.Spill, p.Runoff, p.ReservoirTwh, p.Basins, p.Purchases,
            hydro = p.Plants[4].Output, life = c.Progress?.LifeExpectancy,
            moved = moves.Where(x => x.ToCountryId != c.Id).Sum(x => (long)x.Moved),
            local = moves.Where(x => x.ToCountryId == c.Id).Sum(x => (long)x.Moved),
            food = states.Sum(r => r.Accounts?.Food?.Demand), harvest = states.Sum(r => r.Accounts?.Food?.Harvest)
        }));
    }
}
