using WorldSim.Core;

namespace WorldSim.Simulation;

// Coarse estimates for the year 2000. A river assignment only denotes access
// to bulk navigation in part of a region. It does not create a route graph.
internal static class TransportBaseline
{
    private static readonly Dictionary<string, string> Rivers = new Dictionary<string, string>
    {
        ["Amazon"] = "BR-AM BR-PA BR-AP BR-AC BR-RO BR-RR PE-LOR",
        ["Paraná"] = "BR-PR BR-MS BR-SP PY-10 AR-S AR-E AR-W AR-N",
        ["Paraguay"] = "BR-MT PY-1 PY-15",
        ["São Francisco"] = "BR-BA BR-MG BR-PE",
        ["Danube"] = "DE-BY AT-4 AT-3 AT-9 SK-BL SK-TA SK-NI HU-GS HU-KE HU-PE HU-BU HU-FE HU-DU HU-BK HU-TO HU-BA HR-14 HR-16 RS-05 RS-06 RS-07 RS-04 RS-00 RS-10 RS-11 RS-14 RO-CS RO-MH RO-DJ RO-OT RO-TR RO-GR RO-CL RO-IL RO-CT RO-BR RO-GL RO-TL BG-05 BG-12 BG-06 BG-15 BG-04 BG-18 BG-19 UA-51",
        ["Rhine"] = "CH-BS CH-BL FR-68 FR-67 DE-BW DE-RP DE-HE DE-NW NL-GE NL-ZH",
        ["Elbe"] = "CZ-53 CZ-20 CZ-42 DE-SN DE-ST DE-BB DE-MV DE-NI DE-SH DE-HH",
        ["Mississippi"] = "US-MN US-WI US-IA US-IL US-MO US-KY US-TN US-AR US-MS US-LA",
        ["Yangtze"] = "CN-SC CN-CQ CN-HB CN-HN CN-JX CN-AH CN-JS CN-SH"
    }.SelectMany(pair => pair.Value.Split(' ').Select(id => (id, pair.Key))).ToDictionary();

    internal static RegionalTransport Estimate(string country, RegionDefinition r, double income,
        LandTransportReference? observation = null, TerrainProfile? terrain = null)
    {
        var urban = r.OpeningUrban ?? .5;
        var density = Math.Min(1, Math.Sqrt(r.Population / Math.Max(1, r.AreaKm2) / 220));
        var wealth = income / (income + 5500);
        var access = (.25 + .4 * density + .35 * urban) * (terrain?.SurfaceCapacity ?? 1);
        var railBase = country switch
        {
            "ISL" or "MLT" or "CYP" or "AFG" or "BTN" or "MDV" or "BHS" or "BHR" or "QAT" or "KWT" or "OMN"
                or "ARE" or "BRN" or "RWA" or "BDI" or "SOM" or "NER" or "TCD" or "CAF" or "AND" or "VUT"
                or "WSM" or "TUV" or "TON" or "KIR" or "PLW" or "GRD" or "SYC" or "ATG" or "CPV" or "COM"
                or "MHL" or "COK" or "NIU" or "FSM" or "LCA" or "VCT" or "DMA" or "PNG" or "SLB" => 0,
            "CZE" or "SVK" or "POL" or "HUN" or "DEU" or "CHE" or "AUT" or "BEL" => 100,
            "IND" or "RUS" or "UKR" or "CHN" or "ROU" => 75,
            _ => 18 + 75 * wealth
        };
        var roadBase = country switch
        {
            "USA" or "DEU" or "NLD" or "BEL" => 100,
            "SVK" => 42,
            "POL" or "CHN" => 15,
            "ISL" or "AFG" or "BTN" => 0,
            _ => Math.Max(0, 105 * wealth - 8)
        };
        // The opening Czech network is concentrated on D1, D2, D5, D8 and D11.
        if (country == "CZE")
            roadBase = r.Id switch
            {
                "CZ-10" or "CZ-20" or "CZ-64" => 78,
                "CZ-63" or "CZ-32" => 65,
                "CZ-42" or "CZ-52" => 25,
                _ => 0
            };
        // Approximate the area within reach of a line, allowing for overlapping corridors.
        // The distances are assumptions. Absence of a reported length retains the estimate.
        double Reach(double length, double radius) => 100 * (1 - Math.Exp(-2 * radius * length / Math.Max(1, r.AreaKm2)));
        var motorway = observation?.MotorwayKm is { } roadKm ? Reach(roadKm, 20) : Math.Min(100, roadBase * access);
        var rail = observation?.RailwayKm is { } railKm ? Reach(railKm, 5) : Math.Min(100, railBase * access);
        var quality = 18 + 65 * wealth + 14 * urban;
        var basis = new RegionalTransport(motorway, motorway > 0 ? quality : 0,
            rail, rail > 0 ? Math.Min(100, quality * .82 + .16 * railBase) : 0, 0, Rivers.GetValueOrDefault(r.Id));
        return basis with { CarsPerThousand = Cars(country, income, basis) };
    }

    // Apply each observed rate once. For wider areas keep the model's ordering
    // and move rates proportionately towards 0 or 800 until the weighted mean matches.
    internal static void ApplyCarStocks(IReadOnlyList<RegionDefinition> regions, RegionalTransport[] networks,
        IReadOnlyDictionary<string, LandTransportReference> observations)
    {
        var groups = Enumerable.Range(0, regions.Count).GroupBy(i => observations.GetValueOrDefault(regions[i].Id));
        foreach (var group in groups)
        {
            if (group.Key is not { } entry || entry.CarsPerThousand == null && entry.Cars == null) continue;
            var population = group.Sum(i => regions[i].Population);
            if (population <= 0) continue;
            var target = entry.CarsPerThousand ?? 1000d * entry.Cars!.Value / population;
            if (target is <= 0 or > 800) throw new InvalidDataException($"Invalid motorisation for {entry.Geo}.");
            var mean = group.Sum(i => regions[i].Population * networks[i].CarsPerThousand) / population;
            var weight = target == mean ? 1 : target < mean ? target / mean : (800 - target) / (800 - mean);
            foreach (var i in group)
            {
                var rate = entry.Regions.Length == 1 ? target : target + weight * (networks[i].CarsPerThousand - mean);
                networks[i] = networks[i] with { CarsPerThousand = Math.Clamp(rate, 0, 800) };
            }
        }
    }

    internal static double Cars(string country, double income, RegionalTransport network)
    {
        // Regional income elasticity around approximate national motorisation levels.
        // Anchors precede the access correction, including dense rail networks in Central Europe.
        var (cars, reference) = country switch
        {
            "CZE" => (380, 6060),
            "SVK" => (265, 3830),
            "POL" => (295, 4520),
            "DEU" => (530, 23900),
            "USA" => (480, 36000),
            "JPN" => (410, 39750),
            "CHN" => (7, 1100),
            "IND" => (6, 443),
            "RUS" => (135, 1770),
            "BRA" => (115, 3770),
            "MEX" => (115, 7520),
            "ITA" => (585, 20190),
            "KOR" => (185, 12710),
            "SGP" => (115, 23850),
            "PRK" => (3, 12920),
            "EST" => (310, 4070),
            "LVA" => (225, 3280),
            "LTU" => (310, 3300),
            "BGR" => (260, 1620),
            "HUN" => (265, 4630),
            "ROU" => (145, 1660),
            "SVN" => (460, 10140),
            "HRV" => (285, 4950),
            "SRB" => (170, 1020),
            "UKR" => (110, 650),
            "BLR" => (160, 1280),
            "KAZ" => (85, 1180),
            _ => (300, 9500)
        };
        var relative = Math.Pow(Math.Max(0, income) / reference, country is "IND" or "CHN" ? 1.3 : reference == 9500 && income < reference ? 1.55 : .95);
        var access = 1 + .0013 * network.MotorwayAccess - .0017 * network.RailAccess;
        return Math.Clamp(access * 760 * cars * relative / (760 - cars + cars * relative), 0, 800);
    }
}
