using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Physical satellite of industrial trade. Tonnes, ore for iron, contained material otherwise.
// Supplier access is limited by settled contracts. No second invoice for the same inputs.
internal static class MaterialMarket
{
    private sealed record Ore(string Name, double WorldTonnes, double Cost, double Years, string Producers);
    private static readonly Ore[] Ores =
    [
        new("Iron ore", 1.05e9, 15, 52, "BRA CHN IND RUS UKR USA CAN SWE KAZ IRN VEN MEX"),
        new("Copper", 13.2e6, 1050, 29, "USA CAN CHN PER RUS IDN POL ZMB KAZ MEX COD"),
        new("Lithium", 13200, 2400, 55, "CHL AUS ARG CHN ZWE PRT BRA CAN"),
        new("Nickel", 1.25e6, 4600, 35, "RUS CAN IDN FRA CHN CUB DOM COL PHL FIN BWA"),
        new("Uranium", 35500, 19000, 55, "CAN AUS NER NAM RUS KAZ UZB USA UKR ZAF CHN"),
        new("Gold", 2580, 7.4e6, 22, "ZAF USA AUS CHN CAN RUS PER IDN UZB GHA BRA PNG MEX"),
        new("Rare earths", 84000, 4100, 82, "CHN USA IND MYS BRA")
    ];

    // BGS 2000 mine output and USGS 2000 reserve edition, converted to tonnes.
    private static readonly Dictionary<(int, string), (double Output, double? Reserves)> Pilot = new()
    {
        [(0, "AUS")] = (171508000, 18e9),
        [(0, "ZAF")] = (33707364, 1e9),
        [(0, "CHL")] = (8728927, null),
        [(0, "NOR")] = (470000, null),
        [(1, "AUS")] = (832000, 7e6),
        [(1, "CHL")] = (4602000, 88e6),
        [(1, "ZAF")] = (147600, null),
        [(1, "SAU")] = (837, null),
        [(3, "AUS")] = (165700, 9.1e6),
        [(3, "NOR")] = (2536, null),
        [(3, "ZAF")] = (36614, 2.5e6)
    };

    internal static ImmutableArray<MineralAccount>[] Clear(WorldState world, Scenario scenario)
    {
        var countries = world.Countries;
        var count = countries.Length;
        var rows = countries.Select(_ => ImmutableArray.CreateBuilder<MineralAccount>(Ores.Length)).ToArray();
        var industrial = countries.Select(c => c.EconomyReport?.History.LastOrDefault()?.IndustrialOutput ?? 0).ToArray();
        var worldBase = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions * .77 * r.IndustrialShare) /
            scenario.Currencies.First(x => x.Id == c.CurrencyId).UnitsPerDollar);
        var elapsed = Math.Max(0, world.Date.Year - scenario.Start.Year);
        foreach (var (k, ore) in Ores.Index())
        {
            var producers = ore.Producers.Split(' ');
            var distribution = producers.Select((id, i) => (id, w: k == 6 && i == 0 ? 6 : 1 / Math.Pow(i + 1, .78))).ToDictionary();
            // A sustained shortage encourages development of existing deposits.
            var last = countries.Where(c => c.Progress != null).Select(c => c.Progress!.Minerals[k]).ToArray();
            var tightness = Math.Clamp(last.Sum(x => x.Demand) / Math.Max(1, last.Sum(x => x.Extracted)) - 1, 0, 1);
            var remaining = ore.WorldTonnes - Pilot.Where(p => p.Key.Item1 == k).Sum(p => p.Value.Output);
            var weight = distribution.Values.Sum();
            var offer = new double[count];
            var order = new double[count];
            var stocks = new double[count];
            for (var i = 0; i < count; i++)
            {
                var country = countries[i];
                var known = Pilot.TryGetValue((k, country.Id), out var pilot);
                var yearly = known ? pilot.Output : remaining * distribution.GetValueOrDefault(country.Id) / weight;
                var old = country.Progress?.Minerals.FirstOrDefault(m => m.Mineral == ore.Name);
                var initial = pilot.Reserves ?? yearly * ore.Years;
                var opening = old?.Reserves ?? initial;
                var technology = Math.Clamp(1 + .05 * (country.Development?.Milestones.Length ?? 0) +
                    .25 * ((country.Development?.Education ?? .6) - .6), .75, 1.8);
                var depth = Math.Clamp(1 - opening / Math.Max(1, initial), 0, 1);
                var cost = ore.Cost * (1 + 1.6 * depth) / technology;
                var exploration = RandomEventCalendar.Sample(scenario.EventSeed, world.Date, ore.Name, country.Id);
                var discovery = exploration < .004 * technology ? yearly * (1 + 3 * technology) : 0;
                var coverage = country.Development?.Observation.EnergyCoverage ?? 0;
                var extracted = Math.Min(opening, yearly / 12 * coverage * Math.Clamp(ore.Cost / cost, .25, 1.25) *
                    Math.Min(3, 1 + elapsed * .024 + .48 * tightness));
                var demand = ore.WorldTonnes / 12 * .93 * Math.Max(0, industrial[i]) / Math.Max(1, worldBase);
                demand /= Math.Pow(1.011, Math.Min(70, elapsed));
                if (k == 4) demand = (world.Power?.Countries.GetValueOrDefault(country.Id)?.Plants[3].Output ?? 0) * 14;
                if (k == 2 || k == 6) demand *= 1 + .08 * (country.Development?.Milestones.Length ?? 0);
                stocks[i] = (old?.Inventory ?? demand * 1.5) + extracted;
                offer[i] = Math.Max(0, stocks[i] - demand * 1.2);
                var access = Math.Clamp(country.Development?.InputCoverage ?? 0, 0, 1);
                order[i] = Math.Max(0, demand * 1.2 - stocks[i]) * access;
                rows[i].Add(new(ore.Name, opening - extracted + discovery, extracted, discovery,
                    cost, demand, 0, 0, 0, 0, known, pilot.Reserves.HasValue));
            }
            var supply = offer.Sum();
            var requested = order.Sum();
            var traded = Math.Min(supply, requested);
            for (var i = 0; i < count; i++)
            {
                var exports = supply > 0 ? offer[i] * (traded / supply) : 0;
                var imports = requested > 0 ? order[i] * (traded / requested) : 0;
                var available = stocks[i] + imports - exports;
                var row = rows[i][k];
                var used = Math.Min(available, row.Demand);
                rows[i][k] = row with { Imported = imports, Exported = exports, Used = used, Inventory = available - used };
            }
        }
        return [.. rows.Select(b => b.MoveToImmutable())];
    }

    private static readonly (string Sector, string? Input, int[] Minerals)[] Recipes =
    [
        ("Metals",null,[0,3]), ("Chemicals",null,[2]), ("Machinery","Metals",[0,1]),
        ("Electronics","Chemicals",[1,5,6]), ("Vehicles","Electronics",[0,2,3]),
        ("Construction","Metals",[0,1]), ("Textiles","Chemicals",[]), ("Energy",null,[4])
    ];

    internal static ImmutableArray<SupplyChain> Chains(CountryState country, ImmutableArray<MineralAccount> minerals,
        Dictionary<string, CountryState> suppliers)
    {
        var contracts = country.EconomyReport?.Suppliers ?? [];
        var ordered = contracts.Sum(r => r.OrderedUsd);
        var result = ImmutableArray.CreateBuilder<SupplyChain>();
        foreach (var (sector, input, recipe) in Recipes)
        {
            var raw = 1d;
            foreach (var k in recipe)
            {
                var m = minerals[k];
                if (m.Demand > 0) raw = Math.Min(raw, m.Used / m.Demand);
            }
            double Capacity(CountryState c) => c.Progress?.Chains.FirstOrDefault(s => s.Sector == input)?.Capacity ?? 1;
            var cross = ordered <= 0 ? 1 : Math.Min(1, contracts.Sum(p => p.DeliveredUsd *
                (suppliers.TryGetValue(p.Supplier, out var source) ? Capacity(source) : 0)) / ordered);
            var components = input == null ? 1 : .65 * Capacity(country) + .35 * cross;
            var reliance = sector == "Energy" ? .10 : sector == "Chemicals" ? .12 : .42;
            result.Add(new(sector, raw, components, (1 - reliance * (1 - raw)) * (.55 + .45 * components)));
        }
        return result.ToImmutable();
    }
}
