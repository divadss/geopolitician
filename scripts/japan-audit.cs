#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Run from the repository root. Read only published monthly accounts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var years = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 20;
if (years is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(args), "Expected between 1 and 100 years.");
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with
{
    EventSeed = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 2000
};
var engine = new WorldEngine(scenario);
var world = engine.Create();
var ids = new HashSet<string> { "JPN", "KOR", "DEU", "ITA", "FIN", "FRA", "ESP", "GBR", "CHE", "USA", "CAN", "AUS" };
var basis = new Dictionary<string, double>();
Console.WriteLine("year,country,seed,growth_pct,population_m,unemployment_pct,life_years,gross_debt_pct,generation_twh,unserved_pct,seniors_pct,natural_increase,net_migration,net_debt_pct,max_food_shortage_pct");
for (var year = 0; year < years; year++)
{
    var months = new List<(CountryState Country, PowerAccount Power)>();
    for (var month = 1; month <= 12; month++)
    {
        var close = scenario.Start.AddYears(year).AddMonths(month);
        while (world.Date < close) world = engine.Advance(world, true);
        foreach (var c in world.Countries.Where(c => c.Id == "JPN" || year < 5 && ids.Contains(c.Id)))
            months.Add((c, world.Power!.Countries[c.Id]));
    }
    foreach (var series in months.GroupBy(m => m.Country.Id))
    {
        var id = series.Key;
        var samples = series.Select(m => m.Country.Development!.Observation).ToArray();
        if (samples.Length != 12) throw new InvalidOperationException($"Incomplete year for {id}");
        var output = samples.Sum(s => s.RealOutputUsd);
        basis.TryAdd(id, output);
        var end = series.Last().Country;
        var report = end.EconomyReport!;
        var demand = series.Sum(m => m.Power.Demand);
        var senior = end.Development!.Ages.Seniors;
        if (report.BalanceSheet is { } holders)
        {
            var held = holders.Banks + holders.PensionFunds + holders.Insurers + holders.CentralBank +
                holders.OtherDomestic + report.Treasury.ForeignHeld;
            if (Math.Abs(held - end.Debt) > Math.Max(1, end.Debt) * 1e-9)
                throw new InvalidOperationException($"Debt ownership mismatch for {id} in {world.Date}");
        }
        Console.WriteLine(string.Join(",", new object?[]
        {
            world.Date.Year - 1, id, scenario.EventSeed, 100 * (output / basis[id] - 1),
            samples[5].Population / 1e6, 100 * (1 - samples.Average(s => s.Employment)),
            series.Average(m => m.Country.Progress!.LifeExpectancy), 100 * report.Treasury.DebtRatio,
            series.Sum(m => m.Power.Generation), demand == 0 ? null : 100 * series.Sum(m => m.Power.Unserved) / demand,
            100d * senior / samples[^1].Population, samples.Sum(s => s.Births - s.Deaths),
            samples.Sum(s => s.NetMigration), 100 * report.BalanceSheet?.NetDebtRatio, 100 * samples.Max(s => s.Shortfall)
        }));
    }
}
