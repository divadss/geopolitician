using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Physical satellite of industrial trade. Tonnes, ore for iron and phosphate, contained material otherwise.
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
        new("Rare earths", 84000, 4100, 82, "CHN USA IND MYS BRA"),
        new("Phosphate rock", 132e6, 25, 60, ""),
        // Keep indices stable for existing worlds. Rough diamonds use tonnes (5 million carats).
        new("Platinum group", 380, 12e6, 85, "ZAF RUS CAN USA ZWE FIN"),
        new("Chromite", 15e6, 60, 55, "ZAF KAZ IND TUR ZWE FIN BRA"),
        new("Manganese", 7.6e6, 560, 60, "ZAF AUS GAB CHN BRA IND UKR"),
        new("Diamonds", 24, 290e6, 32, "BWA RUS COD ZAF AUS AGO CAN NAM")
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
        [(3, "ZAF")] = (36614, 2.5e6),
        // BGS 1999–2003, Production of phosphate rock, 2000. Aggregate the two Senegal
        // rows. The Christmas Island export proxy is included below, outside mine data.
        [(7, "FIN")] = (751291, null),
        [(7, "RUS")] = (10540000, null),
        [(7, "DZA")] = (877000, null),
        [(7, "EGY")] = (1095900, null),
        [(7, "MAR")] = (19658000, null),
        [(7, "SEN")] = (1860710, null),
        [(7, "ZAF")] = (2796225, null),
        [(7, "TZA")] = (5100, null),
        [(7, "TGO")] = (1370100, null),
        [(7, "TUN")] = (8301200, null),
        [(7, "ZWE")] = (77662, null),
        [(7, "CAN")] = (486000, null),
        [(7, "MEX")] = (1052464, null),
        [(7, "USA")] = (38600000, null),
        [(7, "BRA")] = (4725106, null),
        [(7, "CHL")] = (18524, null),
        [(7, "COL")] = (42615, null),
        [(7, "PER")] = (5581, null),
        [(7, "VEN")] = (389000, null),
        [(7, "CHN")] = (22475800, null),
        [(7, "IND")] = (1264035, null),
        [(7, "ISR")] = (3914000, null),
        [(7, "JOR")] = (5458260, null),
        [(7, "KAZ")] = (610000, null),
        [(7, "PAK")] = (5208, null),
        [(7, "LKA")] = (34443, null),
        [(7, "SYR")] = (2166000, null),
        [(7, "THA")] = (3260, null),
        [(7, "UZB")] = (169800, null),
        [(7, "VNM")] = (791000, null),
        [(7, "AUS")] = (977146, null)
    };

    internal static double Corridor(WorldState world)
    {
        double rail = 0;
        var count = 0;
        foreach (var r in world.Regions)
            if (r.Id is "ZA-NC" or "ZA-NW" or "ZA-MP" or "ZA-LP" && r.Transport is { } t)
            {
                rail += Math.Clamp(.008 * t.RailAccess + .012 * t.RailQuality, 0, 1);
                count++;
            }
        var ports = world.CivilTransport?.Maritime?.Ports.Where(p => p.CountryId == "ZAF").ToArray() ?? [];
        var queue = ports.Sum(p => p.Waiting) / Math.Max(1, ports.Sum(p => p.Capacity));
        return (.36 + .64 * (count == 0 ? 1 : rail / count)) / (1 + Math.Min(3, queue));
    }

    internal static ImmutableArray<MineralAccount>[] Clear(WorldState world, Scenario scenario)
    {
        var corridor = Corridor(world);
        var countries = world.Countries;
        var count = countries.Length;
        var rows = countries.Select(_ => ImmutableArray.CreateBuilder<MineralAccount>(Ores.Length)).ToArray();
        var industrial = countries.Select(c => c.EconomyReport?.History.LastOrDefault()?.IndustrialOutput ?? 0).ToArray();
        var worldBase = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions * .77 * r.IndustrialShare) /
            scenario.Currencies.First(x => x.Id == c.CurrencyId).UnitsPerDollar);
        var elapsed = Math.Max(0, world.Date.Year - scenario.Start.Year);
        foreach (var (k, ore) in Ores.Index())
        {
            var producers = ore.Producers.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var distribution = producers.Select((id, i) => (id, w: k == 6 && i == 0 ? 6 : 1 / Math.Pow(i + 1, .78))).ToDictionary();
            if (k >= 8) distribution["ZAF"] = k switch { 8 => 2.45, 9 => 1.65, 10 => .68, _ => .39 };
            // A sustained shortage encourages development of existing deposits.
            var last = countries.Where(c => c.Progress is { } p && p.Minerals.Length > k).Select(c => c.Progress!.Minerals[k]).ToArray();
            var tightness = Math.Clamp(last.Sum(x => x.Demand) / Math.Max(1, last.Sum(x => x.Extracted)) - 1, 0, 1);
            // Only the accessible primary deposit is modelled on Nauru. Estimates
            // stay separate from the documented pilot observations.
            var phosphate = ore.Name == "Phosphate rock";
            var remaining = ore.WorldTonnes - Pilot.Where(p => p.Key.Item1 == k).Sum(p => p.Value.Output);
            var price = ore.Cost * (1 + .65 * tightness);
            var weight = distribution.Values.Sum();
            var offer = new double[count];
            var order = new double[count];
            var stocks = new double[count];
            for (var i = 0; i < count; i++)
            {
                var country = countries[i];
                var known = Pilot.TryGetValue((k, country.Id), out var pilot);
                var finite = country.Id == "NRU" && phosphate;
                var yearly = known ? pilot.Output : phosphate
                    ? country.Id switch { "NRU" => 650791, "CXR" => 612000, "IRQ" => 200000, "PRK" => 100000, _ => 0 }
                    : remaining * distribution.GetValueOrDefault(country.Id) / weight;
                var old = country.Progress is { } priorReport && priorReport.Minerals.Length > k && priorReport.Minerals[k].Mineral == ore.Name
                    ? priorReport.Minerals[k] : country.Progress?.Minerals.FirstOrDefault(m => m.Mineral == ore.Name);
                var initial = finite ? 1.65e6 : pilot.Reserves ?? yearly * ore.Years;
                var opening = old?.Reserves ?? initial;
                var technology = Math.Clamp(1 + .05 * (country.Development?.Milestones.Length ?? 0) +
                    .25 * ((country.Development?.Education ?? .6) - .6), .75, 1.8);
                var depth = Math.Clamp(1 - opening / Math.Max(1, initial), 0, 1);
                var cost = ore.Cost * (1 + 1.6 * depth) / technology;
                var exploration = RandomEventCalendar.Sample(scenario.EventSeed, world.Date, ore.Name, country.Id);
                var discovery = !finite && exploration < .004 * technology ? yearly * (1 + 3 * technology) : 0;
                var coverage = country.Development?.Observation.EnergyCoverage ?? 0;
                // Grow installed throughput gradually. Thin seams retire equipment faster
                // than it can be replaced. A new find only becomes accessible next month.
                var baseCapacity = yearly / 12;
                var prior = old is { Capacity: > 0 } ? old.Capacity : baseCapacity;
                var target = baseCapacity * Math.Min(3, 1 + elapsed * .024 + .48 * tightness);
                var stress = Math.Clamp(country.EconomyReport?.Funding?.Stress ?? 0, 0, 1);
                var replacement = Math.Min(.004 * baseCapacity, Math.Max(0, target - prior)) * (1 - stress);
                var capacity = opening <= 0 ? 0 : (prior + replacement) * (1 - .04 * Math.Max(0, depth - .70));
                var extracted = Math.Min(opening, capacity * Math.Clamp(coverage, 0, 1) * Math.Clamp(price / cost, .25, 1));
                var closing = opening - extracted + discovery;
                var depletion = initial > 0 ? Math.Clamp(1 - closing / initial, 0, 1) : 0;
                var demand = ore.WorldTonnes / 12 * .93 * Math.Max(0, industrial[i]) / Math.Max(1, worldBase);
                demand /= Math.Pow(1.011, Math.Min(70, elapsed));
                if (k == 4) demand = (world.Power?.Countries.GetValueOrDefault(country.Id)?.Plants[3].Output ?? 0) * 14;
                if (k == 2 || k == 6) demand *= 1 + .08 * (country.Development?.Milestones.Length ?? 0);
                stocks[i] = (old?.Inventory ?? demand * 1.5) + extracted;
                offer[i] = Math.Max(0, stocks[i] - demand * 1.2);
                // Strategic export restrictions reduce the offer before clearing. Unsold material remains in inventory.
                if (ore.Name is "Rare earths" or "Lithium" or "Nickel" && country.Exposure is { PaymentBlock: > .1 } sanctions)
                    offer[i] *= 1 - .6 * sanctions.PaymentBlock;
                if (country.Id == "ZAF") offer[i] = Math.Min(offer[i], 1.3 * capacity * corridor);
                var access = Math.Clamp(country.Development?.InputCoverage ?? 0, 0, 1);
                order[i] = Math.Max(0, demand * 1.2 - stocks[i]) * access;
                rows[i].Add(new(ore.Name, closing, extracted, discovery,
                    cost, demand, 0, 0, 0, 0, known, pilot.Reserves.HasValue, depletion, capacity)
                { WorldPrice = price });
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
        ("Metals",null,[0,3,9,10]), ("Chemicals",null,[2,7]), ("Machinery","Metals",[0,1,11]),
        ("Electronics","Chemicals",[1,5,6]), ("Vehicles","Electronics",[0,2,3,8]),
        ("Construction","Metals",[0,1]), ("Textiles","Chemicals",[]), ("Energy",null,[4])
    ];

    internal static ImmutableArray<SupplyChain> Chains(CountryState country, ImmutableArray<MineralAccount> minerals,
        Dictionary<string, CountryState> suppliers, NationalIndustry? survey = null)
    {
        var contracts = country.EconomyReport?.Suppliers ?? [];
        var ordered = contracts.Sum(r => r.OrderedUsd);
        var result = ImmutableArray.CreateBuilder<SupplyChain>();
        foreach (var (sector, input, recipe) in Recipes)
        {
            var raw = 1d;
            foreach (var k in recipe)
            {
                if (k >= minerals.Length) continue; // Pre-phosphate saves.
                var m = minerals[k];
                if (m.Demand > 0) raw = Math.Min(raw, m.Used / m.Demand);
            }
            double Capacity(CountryState c) => c.Progress?.Chains.FirstOrDefault(s => s.Sector == input)?.Capacity ?? 1;
            var cross = ordered <= 0 ? 1 : Math.Min(1, contracts.Sum(p => p.DeliveredUsd *
                (suppliers.TryGetValue(p.Supplier, out var source) ? Capacity(source) : 0)) / ordered);
            var benchmark = survey?.Inputs.GetValueOrDefault(sector);
            var imported = benchmark?.Imported ?? (input == null ? 0 : .35);
            // Orders for complementary parts constrain assembly independently
            // of how much the contracted suppliers actually delivered.
            var parts = sector is "Electronics" or "Vehicles" or "Machinery" or "Textiles"
                ? country.EconomyReport?.External.Other?.InputCoverage ?? 1 : 1;
            if (sector is "Electronics" or "Vehicles" or "Machinery")
                // The rest of the shortfall is already in paid input deliveries.
                parts *= 1 - .55 * Math.Min(.05, country.Exposure?.TechnologyGap ?? 0);
            var domestic = (1 - imported) * Capacity(country);
            var suppliersCovered = domestic + imported * cross;
            var components = domestic + imported * (cross * parts);
            var reliance = sector == "Energy" ? .10 : sector == "Chemicals" ? .12 : .42;
            var exposure = benchmark?.Intensity ?? .45;
            result.Add(new(sector, raw, suppliersCovered, (1 - reliance * (1 - raw)) * (1 - exposure * (1 - components))));
        }
        return result.ToImmutable();
    }
}
