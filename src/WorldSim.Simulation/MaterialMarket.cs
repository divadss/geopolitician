using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Physical satellite of industrial trade. Tonnes, ore for iron and phosphate, contained material otherwise.
// Supplier access is limited by settled contracts. No second invoice for the same inputs.
internal static partial class MaterialMarket
{
    private sealed record Ore(string Name, double WorldTonnes, double Cost, double Years, string Producers);
    private static readonly Ore[] Ores =
    [
        new("Iron ore", 1.05e9, 15, 52, "BRA CHN IND RUS UKR USA CAN SWE KAZ IRN VEN MEX"),
        new("Copper", 13.2e6, 1050, 29, "USA CAN CHN PER RUS IDN POL ZMB KAZ MEX COD"),
        new("Lithium", 13200, 2400, 55, "CHL AUS ARG CHN ZWE PRT BRA CAN"),
        new("Nickel", 1.25e6, 4600, 35, "RUS CAN IDN FRA CHN CUB DOM COL PHL FIN BWA"),
        new("Uranium", 36112, 19000, 55, ""),
        new("Gold", 2580, 7.4e6, 22, "ZAF USA AUS CHN CAN RUS PER IDN UZB GHA BRA PNG MEX"),
        new("Rare earths", 84000, 4100, 82, "CHN USA IND MYS BRA"),
        new("Phosphate rock", 132e6, 25, 60, ""),
        // Keep indices stable for existing worlds. Rough diamonds use tonnes (5 million carats).
        new("Platinum group", 212, 12e6, 85, ""),
        new("Chromite", 15e6, 60, 55, "ZAF KAZ IND TUR ZWE FIN BRA"),
        new("Manganese", 7.6e6, 560, 60, "ZAF AUS GAB CHN BRA IND UKR"),
        new("Diamonds", 22.3, 290e6, 32, ""),
        new("Cobalt", 34000, 24600, 70, "FRA"),
        new("Bauxite", 139e6, 22, 90, "SRB"),
        new("Graphite", 2.06e6, 440, 62, ""),
        new("Tungsten", 30400, 5400, 52, ""),
        new("Titanium minerals", 10.385e6, 82, 62, ""),
        new("Zinc", 8.8e6, 960, 24, ""),
        new("Tin", 249000, 5350, 32, ""),
        new("Silver", 18179, 159000, 28, ""),
        new("High-purity silicon", 21500, 37000, 110, "USA DEU JPN ITA CHN NOR"),
        new("Potash", 26.9e6, 127, 105, ""),
        new("Gallium", 98, 475000, 65, "DEU KAZ FRA JPN RUS CHN HUN"),
        new("Germanium", 65, 1100000, 40, "FRA DEU RUS ITA"),
        new("Tantalum", 1100, 125000, 48, "AUS BRA CAN RWA COD ETH NGA BDI"),
        new("Molybdenum", 136000, 5400, 48, ""),
        new("Palladium", 238.45, 20500000, 65, "")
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
        [(7, "AUS")] = (977146, null),
        // BGS World Mineral Production 1999–2003, calendar 2000, see docs/STRATEGIC-MATERIALS.md.
        [(8, "RUS")] = (49.9, null),
        [(8, "ZAF")] = (150.952, null),
        [(8, "ZWE")] = (.544, null),
        [(8, "CAN")] = (6.6, null),
        [(8, "USA")] = (3.11, null),
        [(8, "COL")] = (.339, null),
        [(8, "AUS")] = (.171, null),
        [(12, "RUS")] = (4100, null),
        [(12, "BWA")] = (308, null),
        [(12, "COD")] = (7000, null),
        [(12, "MAR")] = (1001, null),
        [(12, "ZAF")] = (397, null),
        [(12, "ZMB")] = (3342, null),
        [(12, "ZWE")] = (79, null),
        [(12, "CAN")] = (5298, null),
        [(12, "CUB")] = (2900, null),
        [(12, "BRA")] = (4100, null),
        [(12, "CHN")] = (411, null),
        [(12, "IDN")] = (650, null),
        [(12, "AUS")] = (1726, null),
        [(13, "BIH")] = (20700, null),
        [(13, "FRA")] = (185000, null),
        [(13, "GRC")] = (1965561, null),
        [(13, "HUN")] = (1046470, null),
        [(13, "RUS")] = (5089000, null),
        [(13, "TUR")] = (458537, null),
        [(13, "GHA")] = (503824, null),
        [(13, "GIN")] = (17991900, null),
        [(13, "MOZ")] = (8130, null),
        [(13, "JAM")] = (11126524, null),
        [(13, "USA")] = (200000, null),
        [(13, "BRA")] = (13974480, null),
        [(13, "GUY")] = (2689451, null),
        [(13, "SUR")] = (3610381, null),
        [(13, "VEN")] = (4360720, null),
        [(13, "CHN")] = (7900000, null),
        [(13, "IND")] = (7992782, null),
        [(13, "IDN")] = (1150776, null),
        [(13, "IRN")] = (485130, null),
        [(13, "KAZ")] = (3729600, null),
        [(13, "MYS")] = (123270, null),
        [(13, "PAK")] = (10377, null),
        [(13, "VNM")] = (16000, null),
        [(13, "AUS")] = (53802000, null),
        [(14, "AUT")] = (669, null),
        [(14, "CZE")] = (23000, null),
        [(14, "DEU")] = (3414, null),
        [(14, "NOR")] = (8392, null),
        [(14, "ROU")] = (1251, null),
        [(14, "RUS")] = (20125, null),
        [(14, "SWE")] = (5602, null),
        [(14, "UKR")] = (7431, null),
        [(14, "MDG")] = (40328, null),
        [(14, "ZWE")] = (11838, null),
        [(14, "CAN")] = (22610, null),
        [(14, "MEX")] = (30330, null),
        [(14, "BRA")] = (71208, null),
        [(14, "CHN")] = (1650000, null),
        [(14, "IND")] = (124790, null),
        [(14, "PRK")] = (30000, null),
        [(14, "KOR")] = (65, null),
        [(14, "LKA")] = (5902, null),
        [(15, "AUT")] = (1237, null),
        [(15, "PRT")] = (743, null),
        [(15, "RUS")] = (3500, null),
        [(15, "RWA")] = (144, null),
        [(15, "BOL")] = (393, null),
        [(15, "BRA")] = (18, null),
        [(15, "CHN")] = (23453, null),
        [(15, "PRK")] = (500, null),
        [(15, "KGZ")] = (100, null),
        [(15, "MNG")] = (52, null),
        [(15, "MMR")] = (74, null),
        [(15, "THA")] = (28, null),
        [(15, "UZB")] = (192, null),
        [(16, "NOR")] = (690900, null),
        [(16, "UKR")] = (709266, null),
        [(16, "EGY")] = (66000, null),
        [(16, "ZAF")] = (1976000, null),
        [(16, "CAN")] = (2400000, null),
        [(16, "USA")] = (400000, null),
        [(16, "BRA")] = (288122, null),
        [(16, "CHN")] = (600000, null),
        [(16, "IND")] = (448681, null),
        [(16, "KOR")] = (168664, null),
        [(16, "MYS")] = (124801, null),
        [(16, "VNM")] = (130000, null),
        [(16, "AUS")] = (2390000, null),
        [(17, "BGR")] = (10100, null),
        [(17, "FIN")] = (16100, null),
        [(17, "GEO")] = (1000, null),
        [(17, "GRC")] = (16834, null),
        [(17, "IRL")] = (263000, null),
        [(17, "MKD")] = (25000, null),
        [(17, "POL")] = (156900, null),
        [(17, "ROU")] = (27452, null),
        [(17, "RUS")] = (136000, null),
        [(17, "ESP")] = (202360, null),
        [(17, "SWE")] = (176788, null),
        [(17, "TUR")] = (48000, null),
        [(17, "DZA")] = (5500, null),
        [(17, "COD")] = (200, null),
        [(17, "MAR")] = (105082, null),
        [(17, "NAM")] = (32937, null),
        [(17, "ZAF")] = (62703, null),
        [(17, "TUN")] = (41200, null),
        [(17, "CAN")] = (1002242, null),
        [(17, "HND")] = (43064, null),
        [(17, "MEX")] = (392791, null),
        [(17, "USA")] = (851900, null),
        [(17, "ARG")] = (34858, null),
        [(17, "BOL")] = (149134, null),
        [(17, "BRA")] = (100254, null),
        [(17, "CHL")] = (31403, null),
        [(17, "PER")] = (910303, null),
        [(17, "CHN")] = (1780300, null),
        [(17, "IND")] = (198800, null),
        [(17, "IRN")] = (102000, null),
        [(17, "JPN")] = (63480, null),
        [(17, "KAZ")] = (322100, null),
        [(17, "PRK")] = (34000, null),
        [(17, "KOR")] = (11500, null),
        [(17, "MMR")] = (400, null),
        [(17, "SAU")] = (3047, null),
        [(17, "THA")] = (16400, null),
        [(17, "VNM")] = (22000, null),
        [(17, "AUS")] = (1419000, null),
        [(18, "PRT")] = (1246, null),
        [(18, "RUS")] = (6600, null),
        [(18, "NGA")] = (2760, null),
        [(18, "RWA")] = (400, null),
        [(18, "BOL")] = (12503, null),
        [(18, "BRA")] = (13773, null),
        [(18, "PER")] = (37410, null),
        [(18, "CHN")] = (99400, null),
        [(18, "IDN")] = (51629, null),
        [(18, "KAZ")] = (500, null),
        [(18, "LAO")] = (560, null),
        [(18, "MYS")] = (6307, null),
        [(18, "MMR")] = (180, null),
        [(18, "THA")] = (1700, null),
        [(18, "VNM")] = (4500, null),
        [(18, "AUS")] = (9106, null),
        [(19, "BGR")] = (54.534, null),
        [(19, "FRA")] = (7.239, null),
        [(19, "GRC")] = (30.644, null),
        [(19, "IRL")] = (16.7, null),
        [(19, "ITA")] = (1, null),
        [(19, "MKD")] = (10, null),
        [(19, "POL")] = (1164.7, null),
        [(19, "PRT")] = (20.43, null),
        [(19, "ROU")] = (18, null),
        [(19, "RUS")] = (400, null),
        [(19, "ESP")] = (114.537, null),
        [(19, "SWE")] = (328.737, null),
        [(19, "TUR")] = (193, null),
        [(19, "DZA")] = (1.5, null),
        [(19, "ETH")] = (1.018, null),
        [(19, "GHA")] = (2.1, null),
        [(19, "MAR")] = (289, null),
        [(19, "NAM")] = (9.3, null),
        [(19, "ZAF")] = (144.1, null),
        [(19, "TUN")] = (3.7, null),
        [(19, "ZMB")] = (6, null),
        [(19, "ZWE")] = (3.799, null),
        [(19, "CAN")] = (1212.386, null),
        [(19, "HND")] = (52.485, null),
        [(19, "MEX")] = (2620.495, null),
        [(19, "NIC")] = (1.589, null),
        [(19, "PAN")] = (2, null),
        [(19, "USA")] = (1980.1, null),
        [(19, "ARG")] = (78.271, null),
        [(19, "BOL")] = (433.59, null),
        [(19, "BRA")] = (10, null),
        [(19, "CHL")] = (1242.194, null),
        [(19, "COL")] = (7.97, null),
        [(19, "PER")] = (2437.706, null),
        [(19, "CHN")] = (1569.145, null),
        [(19, "IND")] = (46.15, null),
        [(19, "IDN")] = (314.032, null),
        [(19, "IRN")] = (20, null),
        [(19, "JPN")] = (103.587, null),
        [(19, "KAZ")] = (895.077, null),
        [(19, "PRK")] = (50, null),
        [(19, "MYS")] = (.004, null),
        [(19, "MNG")] = (21, null),
        [(19, "MMR")] = (2.019, null),
        [(19, "PHL")] = (23.569, null),
        [(19, "SAU")] = (9.39, null),
        [(19, "UZB")] = (60, null),
        [(19, "AUS")] = (2059, null),
        [(19, "FJI")] = (1.475, null),
        [(19, "NZL")] = (22.886, null),
        [(19, "PNG")] = (79.197, null),
        [(19, "SLB")] = (.7, null),
        [(21, "BLR")] = (3786000, null),
        [(21, "FRA")] = (321000, null),
        [(21, "DEU")] = (3407467, null),
        [(21, "RUS")] = (3716000, null),
        [(21, "ESP")] = (521984, null),
        [(21, "UKR")] = (84700, null),
        [(21, "GBR")] = (600800, null),
        [(21, "CAN")] = (9202000, null),
        [(21, "USA")] = (1300000, null),
        [(21, "BRA")] = (351748, null),
        [(21, "CHL")] = (413000, null),
        [(21, "CHN")] = (275000, null),
        [(21, "ISR")] = (1747800, null),
        [(21, "JOR")] = (1161593, null),
        [(23, "USA")] = (23, null),
        [(23, "CHN")] = (14, null),
        [(23, "JPN")] = (2, null),
        [(25, "ARM")] = (3082, null),
        [(25, "RUS")] = (3700, null),
        [(25, "CAN")] = (7457, null),
        [(25, "MEX")] = (6886, null),
        [(25, "USA")] = (40900, null),
        [(25, "CHL")] = (33639, null),
        [(25, "PER")] = (7205, null),
        [(25, "CHN")] = (28755, null),
        [(25, "IRN")] = (2000, null),
        [(25, "KAZ")] = (2159, null),
        // NEA/IAEA Uranium 2001, Tables 9 and 2. Add 2000 production back to end-year RAR.
        [(4, "AUS")] = (7579, 704579),
        [(4, "BRA")] = (80, 162080),
        [(4, "CAN")] = (10683, 325243),
        [(4, "CHN")] = (700, null),
        [(4, "CZE")] = (507, 2877),
        [(4, "FRA")] = (296, 486),
        [(4, "DEU")] = (28, 3028),
        [(4, "HUN")] = (10, null),
        [(4, "IND")] = (207, null),
        [(4, "KAZ")] = (1870, 596700),
        [(4, "NAM")] = (2715, 177815),
        [(4, "NER")] = (2911, 32511),
        [(4, "PAK")] = (23, null),
        [(4, "PRT")] = (14, 7464),
        [(4, "ROU")] = (86, 4636),
        [(4, "RUS")] = (2760, 140760),
        [(4, "ZAF")] = (838, 291838),
        [(4, "ESP")] = (255, 5175),
        [(4, "UKR")] = (1000, 82000),
        [(4, "USA")] = (1522, 349522),
        [(4, "UZB")] = (2028, 117378),
        // Identified RAR without recorded mine output. No installed capacity at opening.
        [(4, "DZA")] = (0, 26000),
        [(4, "ARG")] = (0, 7080),
        [(4, "BGR")] = (0, 7830),
        [(4, "CAF")] = (0, 16000),
        [(4, "COD")] = (0, 1800),
        [(4, "DNK")] = (0, 27000),
        [(4, "FIN")] = (0, 1500),
        [(4, "GAB")] = (0, 4830),
        [(4, "GRC")] = (0, 1000),
        [(4, "IDN")] = (0, 6800),
        [(4, "ITA")] = (0, 4800),
        [(4, "IRN")] = (0, 490),
        [(4, "JPN")] = (0, 6600),
        [(4, "MWI")] = (0, 11700),
        [(4, "MEX")] = (0, 1700),
        [(4, "MNG")] = (0, 61600),
        [(4, "PER")] = (0, 1790),
        [(4, "SVN")] = (0, 2200),
        [(4, "SOM")] = (0, 6600),
        [(4, "SWE")] = (0, 4000),
        [(4, "THA")] = (0, 10),
        [(4, "TUR")] = (0, 9130),
        [(4, "VNM")] = (0, 1340),
        [(4, "ZWE")] = (0, 1800),
        [(25, "KGZ")] = (250, null),
        [(25, "MNG")] = (1336, null),
        [(25, "UZB")] = (348, null),
        [(26, "RUS")] = (161.7, null),
        [(26, "ZAF")] = (55.818, null),
        [(26, "ZWE")] = (.36, null),
        [(26, "CAN")] = (9.5, null),
        [(26, "USA")] = (10.26, null),
        [(26, "AUS")] = (.812, null),
    };

    private readonly record struct Survey(MineralDeposit? Deposit, bool Output = false, bool Reserves = false);

    // Allocate the opening inventory once. The monthly market then follows
    // the deposits and their remaining stocks, even after a state divides.
    private static readonly Dictionary<string, Survey>[] Surveys = Ores.Select(OpenMines).ToArray();

    private static Dictionary<string, Survey> OpenMines(Ore ore, int index)
    {
        var mines = new Dictionary<string, Survey>(StringComparer.Ordinal);
        void Estimate(string id, double tonnes, double? stock = null) =>
            mines[id] = new(new(tonnes, stock ?? tonnes * ore.Years, Finite: stock.HasValue));

        if (ore.Name == "Diamonds")
        {
            foreach (var (id, row) in EconomicHistory.RoughDiamonds)
            {
                var tonnes = row.Carats / 5e6;
                var quality = row.ExportMillions is { } sales ? sales * 1e6 / (tonnes * ore.Cost) : 1;
                mines[id] = new(new(tonnes, tonnes * ore.Years, quality), !row.Estimated);
            }
            return mines;
        }
        var remaining = ore.WorldTonnes;
        foreach (var ((k, country), pilot) in Pilot)
        {
            if (k != index) continue;
            remaining -= pilot.Output;
            mines[country] = new(new(pilot.Output, pilot.Reserves ?? pilot.Output * ore.Years), true, pilot.Reserves.HasValue);
        }
        if (ore.Name == "Phosphate rock")
        {
            // Only the accessible primary deposit is included for this island.
            Estimate("NRU", 650791, 1.65e6);
            Estimate("CXR", 612000);
            Estimate("IRQ", 200000);
            Estimate("PRK", 100000);
        }
        else
        {
            var producers = ore.Producers.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var distribution = producers.Select((id, i) => (id, w: index == 6 && i == 0 ? 6 : 1 / Math.Pow(i + 1, .78))).ToDictionary();
            if (index is 9 or 10) distribution["ZAF"] = index switch { 9 => 1.65, _ => .68 };
            var weight = distribution.Values.Sum();
            foreach (var (id, fraction) in distribution)
                if (!mines.ContainsKey(id)) Estimate(id, remaining * fraction / weight);
        }
        return mines;
    }

    private static MineralAccount? Previous(CountryState country, int k)
    {
        var items = country.Progress?.Minerals ?? country.InheritedMinerals;
        if (items.IsDefaultOrEmpty) return null;
        // Earlier ledgers included palladium in platinum-group stocks. Divide the original
        // physical balances on first load, retaining the aggregate rather than seeding another deposit.
        if (k is 8 or 26 && items.Length < 27 && items.FirstOrDefault(m => m.Mineral == "Platinum group") is { Processing: null } group &&
            !items.Any(m => m.Mineral == "Palladium"))
        {
            var baseMetals = Surveys[8].GetValueOrDefault(country.Id).Deposit?.AnnualTonnes ?? 0;
            var palladium = Surveys[26].GetValueOrDefault(country.Id).Deposit?.AnnualTonnes ?? 0;
            var fraction = palladium + baseMetals > 0 ? palladium / (palladium + baseMetals) : .53;
            if (k == 8) fraction = 1 - fraction;
            return group with
            {
                Mineral = Ores[k].Name,
                Reserves = group.Reserves * fraction,
                Inventory = group.Inventory * fraction,
                Extracted = group.Extracted * fraction,
                Demand = group.Demand * fraction,
                Capacity = group.Capacity * fraction,
                Deposit = group.Deposit is { } old ? old with { InitialTonnes = old.InitialTonnes * fraction, AnnualTonnes = old.AnnualTonnes * fraction } : null
            };
        }
        if (items.Length > k && items[k].Mineral == Ores[k].Name) return items[k];
        foreach (var m in items)
            if (m.Mineral == Ores[k].Name) return m;
        return null;
    }

    internal static double AnnualValue(CountryState country)
    {
        double gross = 0;
        for (var k = 0; k < Ores.Length; k++)
        {
            var mine = Previous(country, k) is { } account ? account.Deposit : Surveys[k].GetValueOrDefault(country.Id).Deposit;
            if (mine != null) gross += mine.AnnualTonnes * Ores[k].Cost * mine.Quality;
        }
        return gross / 1e6;
    }

    // Closing flows belong to the government that recorded them. Divide
    // unprocessed inventories, in-ground reserves and installed throughput,
    // with the same quality on both sides. A split cannot make a new find.
    internal static (ImmutableArray<MineralAccount> Retained, ImmutableArray<MineralAccount> Released)
        Partition(CountryState parent, double portion, HashSet<string> districts)
    {
        var rows = parent.Progress?.Minerals ?? parent.InheritedMinerals;
        if (rows.IsDefaultOrEmpty) return (rows, rows);
        var retained = ImmutableArray.CreateBuilder<MineralAccount>(rows.Length);
        var released = ImmutableArray.CreateBuilder<MineralAccount>(rows.Length);
        foreach (var m in rows)
        {
            var deposit = m.Deposit;
            if (deposit == null && (m.Reserves > 0 || m.Capacity > 0))
            {
                var index = Array.FindIndex(Ores, x => x.Name == m.Mineral);
                if (index >= 0) deposit = Surveys[index].GetValueOrDefault(parent.Id).Deposit;
            }
            MineralAccount Stock(double fraction, bool child)
            {
                var mapped = !m.Sites.IsDefaultOrEmpty;
                var sites = mapped ? m.Sites.Where(s => districts.Contains(s.Region) == child).ToImmutableArray() : default;
                return m with
                {
                    Sites = sites.IsDefaultOrEmpty ? default : sites,
                    Reserves = mapped ? sites.Sum(s => s.Economic) : m.Reserves * fraction,
                    Inventory = m.Inventory * fraction,
                    Capacity = mapped ? sites.Sum(s => s.Capacity) : m.Capacity * fraction,
                    Deposit = deposit == null ? null : deposit with
                    {
                        AnnualTonnes = mapped ? sites.Sum(s => s.Annual) : deposit.AnnualTonnes * fraction,
                        InitialTonnes = mapped ? sites.Sum(s => s.Initial) : deposit.InitialTonnes * fraction
                    },
                    Processing = m.Processing is { } mill ? mill with
                    {
                        RefiningCapacity = mill.RefiningCapacity * fraction,
                        StrategicStock = mill.StrategicStock * fraction,
                        ComponentOutput = mill.ComponentOutput * fraction
                    } : null,
                    Deliveries = child ? default : m.Deliveries
                };
            }
            retained.Add(Stock(1 - portion, false));
            released.Add(Stock(portion, true) with
            {
                Extracted = 0,
                Discovery = 0,
                Demand = 0,
                Imported = 0,
                Exported = 0,
                Used = 0,
                DocumentedOutput = false,
                DocumentedReserves = false
            });
        }
        return (retained.MoveToImmutable(), released.MoveToImmutable());
    }

    internal static double Corridor(RegionalTransport transport, double queue)
    {
        var rail = transport.RailAccess * transport.RailQuality / 10000;
        var road = transport.MotorwayAccess * transport.MotorwayQuality / 10000;
        var water = transport.Activity?.Navigability ?? 0;
        return Math.Clamp(.65 + .52 * rail + .35 * road + .25 * water, .65, 1) / (1 + Math.Clamp(queue, 0, 3));
    }

    // Only the part of economic activity exposed to domestic extraction is at risk.
    internal static (double Exposure, double Loss, double Margin) Mining(CountryState country)
    {
        if (country.Progress is not { } p || country.Development?.Observation.NominalOutputUsd is not > 0) return default;
        double full = 0, depleted = 0, margin = 0;
        foreach (var m in p.Minerals)
        {
            var capacity = Math.Max(m.Capacity, m.Deposit is { Finite: true } mine ? mine.AnnualTonnes / 12 : 0) * m.UnitCost;
            full += capacity;
            depleted += capacity * Math.Clamp(m.Depletion, 0, 1);
            // Domestic use is not an export loss. Only the sold part
            // of domestic production earns a world-price margin.
            margin += Math.Min(m.Exported, m.Extracted) * (m.MinePrice - m.UnitCost);
        }
        if (full <= 0) return default;
        var exposure = Math.Clamp(full / (country.Development.Observation.NominalOutputUsd * 1e6 * .2), 0, 1);
        return (exposure, exposure * depleted / full, exposure * Math.Clamp(margin / full, -.68, .8));
    }

    private static readonly (string Sector, string? Input, int[] Minerals)[] Recipes =
    [
        ("Metals",null,[0,3,9,10,13,16,17,25]), ("Chemicals",null,[7,21]), ("Machinery","Metals",[0,1,11,15,16,25]),
        ("Electronics","Chemicals",[1,5,6,18,19,20,22,23,24]), ("Vehicles","Electronics",[0,3,8,13,26]),
        ("Construction","Metals",[0,1,13,17]), ("Textiles","Chemicals",[]), ("Energy",null,[4]),
        ("Aluminium",null,[13]), ("Batteries",null,[2,3,12,14]), ("Fertiliser",null,[7,21])
    ];

    internal static ImmutableArray<SupplyChain> Chains(CountryState country, ImmutableArray<MineralAccount> minerals,
        Dictionary<string, CountryState> suppliers, NationalIndustry? survey = null, PowerAccount? grid = null)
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
                if (m.Demand > 0) raw = Math.Min(raw, sector is "Energy" or "Fertiliser" ? Essential(m) : m.CivilCoverage);
            }
            // A missed ore delivery need not curtail generation while fuel is in store.
            if (sector == "Energy" && grid?.Nuclear != null)
            {
                var plant = grid.Plants[3];
                var missing = Math.Max(0, plant.Capacity - plant.Offline - plant.Output);
                raw = 1 - missing / Math.Max(.000001, grid.Generation + missing);
            }
            if (sector == "Construction" && country.Primary is { } forestry)
                raw *= .82 + .18 * forestry.Timber.Coverage;
            if (sector is "Vehicles" or "Electronics" && country.Progress?.Chains.FirstOrDefault(b => b.Sector == "Batteries") is { } cells)
                raw *= 1 - BatteryShare(country) * (1 - cells.MaterialCoverage);
            double Capacity(CountryState c) => c.Progress?.Chains.FirstOrDefault(s => s.Sector == input)?.Capacity ?? 1;
            var cross = ordered <= 0 ? 1 : Math.Min(1, contracts.Sum(p => p.DeliveredUsd *
                (suppliers.TryGetValue(p.Supplier, out var source) ? Capacity(source) : 0)) / ordered);
            if (country.Development?.Stocks is { DemandUsd: > 0 } inputs)
            {
                // Invoices identify the supplier mix. Physical arrivals and
                // drawdowns determine how much of that mix can be assembled.
                var invoiced = contracts.Sum(p => p.DeliveredUsd);
                var quality = invoiced > 0 ? Math.Min(1, cross * ordered / invoiced) : 1;
                cross = quality * Math.Min(1, inputs.UsedUsd / inputs.DemandUsd);
            }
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
            var capacity = (1 - reliance * (1 - raw)) * (1 - exposure * (1 - components));
            double Feed(int index) => index < minerals.Length ? minerals[index].Demand * minerals[index].CivilCoverage : 0;
            double tonnes = 0;
            if (sector == "Batteries")
            {
                // Approximate contained mass in the rechargeable mix. Only the allocated
                // fractions of nickel, cobalt and graphite can enter the battery line.
                var share = BatteryShare(country);
                var cathode = Math.Min(Feed(2) * (.18 + share) / .025, Feed(3) * (.014 + .24 * share) / .12);
                var anode = Math.Min(Feed(12) * (.14 + share) / .06, Feed(14) * (.015 + .14 * share) / .20);
                capacity = raw * components;
                tonnes = Math.Min(cathode, anode) * components;
            }
            if (sector == "Aluminium" && minerals.Length > 13)
            {
                capacity = raw;
                tonnes = minerals[13].Used / 4;
            }
            if (sector == "Fertiliser")
            {
                capacity = raw;
                tonnes = Math.Min(.30 * Feed(7) / .16, Feed(21) / .16);
                if (country.Primary?.Nitrogen is { Demand: > 0 } nitrogen)
                {
                    capacity *= .55 + .45 * nitrogen.Coverage;
                    tonnes = Math.Min(tonnes, nitrogen.Used / .16);
                }
            }
            result.Add(new(sector, raw, suppliersCovered, capacity) { ProductionTonnes = tonnes });
        }
        return result.ToImmutable();
    }
}
