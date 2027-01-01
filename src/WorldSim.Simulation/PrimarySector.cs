using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PrimarySector
{
    private sealed record Endowment(double Area = 0, double Farms = 0, double? Arable = null, double? Perennials = null,
        double? Forest = null, double? Logs = null, double LogImports = 0, double LogExports = 0, double Fuel = 0,
        double Paper = 0, double Pulp = 0, double Sawn = 0, double? Fish = null, double Aquaculture = 0,
        double? Nitrogen = null, double? Ammonia = null, double? Intensity = null, double Animals = 0,
        double Crops = 0, double Kcal = 0, double AnimalKcal = 0, double FishKcal = 0, double Feed = 0,
        double Grain = 0, double GrainUse = 0, double GrainImports = 0, double GrainExports = 0);

    private static readonly Dictionary<string, Endowment> Catalog = Read();
    private static Dictionary<string, Endowment> Read()
    {
        using var stream = typeof(PrimarySector).Assembly.GetManifestResourceStream("primary-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Endowment>>(stream, JsonSerializerOptions.Web)!;
    }

    private static double Unit(double x) => Math.Clamp(x, 0, 1);
    private static double Share(double x, double y) => y > 0 ? x / y : 0;
    private sealed record Basis(RuralDistrict District, double Production, double Nitrogen, double Feed, double FeedProduction,
        double WoodDemand, double Fuel, double Farmwood, double Mills, double Paper, double Population, double Annual, double Dependence);
    private static readonly ConditionalWeakTable<Scenario, Dictionary<string, Basis>> Opening = new();

    // Opening electricity demand already includes the usual water drawn by farms.
    // Use the same physical units as Landscape with normal rainfall and no outage.
    internal static double[] NormalPumping(Scenario scenario)
    {
        if (!scenario.GlobalCalibration || scenario.FoodMarket == null || scenario.History?.PhysicalAtlas == null) return [];
        var basis = Opening.GetValue(scenario, Allocate);
        return scenario.Countries.Select(c => c.Regions.Sum(r =>
        {
            var land = basis[r.Id].District.Land;
            return (land.Fields * 300 * land.Irrigation + land.Pasture * 2.6) * .34 / 1e9;
        })).ToArray();
    }

    // Balance hectares against the national totals, preserving differences between districts.
    // The last column absorbs non-farm, non-forest land. All rows must fit on the map.
    private static Dictionary<string, Basis> Allocate(Scenario scenario)
    {
        var result = new Dictionary<string, Basis>();
        var coastline = scenario.Security?.FormationNetwork;
        var ports = (coastline?.OceanPorts() ?? []).ToHashSet();
        var harvest = (scenario.FoodMarket?.Regions ?? []).ToDictionary(r => r.RegionId);
        foreach (var c in SurveyAreas(scenario))
        {
            var data = Catalog.GetValueOrDefault(c.Id) ?? new();
            var size = c.Regions.Sum(r => r.AreaKm2 * 100);
            var people = c.Regions.Sum(r => (double)r.Population);
            var fish = data.Fish ?? people * .006;
            var stocks = new double[c.Regions.Length, 5];
            var ocean = new double[c.Regions.Length];
            var waters = new double[c.Regions.Length];
            var sums = new double[5];
            foreach (var (i, r) in c.Regions.Index())
            {
                var cell = scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(r.Id);
                double Cover(string key, double fallback) => cell?.LandCover?.Shares.GetValueOrDefault(key) ?? fallback;
                var area = r.AreaKm2 * 100;
                stocks[i, 0] = area * (.001 + Cover("Cropland", .18));
                stocks[i, 1] = area * (.001 + Cover("Shrubland and grassland", .2));
                stocks[i, 2] = area * (.001 + Cover("Forest", .22));
                stocks[i, 3] = area * (.0001 + Cover("Built-up land", Unit(r.Population / Math.Max(1, area * 28))));
                stocks[i, 4] = area * .002 + Math.Max(0, area - stocks[i, 0] - stocks[i, 1] - stocks[i, 2] - stocks[i, 3]);
                for (var k = 0; k < 5; k++) sums[k] += stocks[i, k];
                ocean[i] = Math.Sqrt(coastline?.LandingCoasts?.GetValueOrDefault(r.Id)?.Km ?? 0) + (ports.Contains(r.Id) ? 5 : 0);
                waters[i] = Math.Sqrt(area * (.001 + Cover("Water", .01))) + Math.Sqrt(r.Population) * .004;
            }
            // A reported agricultural total includes both crops and pasture. If neither
            // component is known, split the total using the footprint on the map.
            var fields = data.Arable == null && data.Perennials == null
                ? data.Farms * Share(sums[0], sums[0] + sums[1])
                : (data.Arable ?? 0) + (data.Perennials ?? 0);
            var targets = new[] { data.Farms > 0 ? fields : sums[0], data.Farms > 0 ? Math.Max(0, data.Farms - fields) : sums[1],
                data.Forest ?? sums[2], Math.Min(size * .95, sums[3]), 0d };
            var scale = Math.Min(1, size / Math.Max(1, targets.Sum()));
            for (var k = 0; k < 4; k++) targets[k] *= scale;
            targets[4] = Math.Max(0, size - targets.Sum());
            for (var pass = 0; pass < 40; pass++)
            {
                var next = new double[5];
                for (var i = 0; i < c.Regions.Length; i++)
                {
                    var total = 0d;
                    for (var k = 0; k < 5; k++) total += stocks[i, k] *= Share(targets[k], sums[k]);
                    var factor = Share(100 * c.Regions[i].AreaKm2, total);
                    for (var k = 0; k < 5; k++) next[k] += stocks[i, k] *= factor;
                }
                sums = next;
            }
            var equipped = IrrigationModel.Opening(c, stocks, sums[0]);
            var sea = ocean.Sum();
            var inland = waters.Sum();
            var aqua = Unit(Share(data.Aquaculture, fish));
            var marine = sea > 0 ? Math.Clamp(.65 + .22 * Unit(sea / Math.Max(1, Math.Sqrt(size) * .03)), .5, .95) : 0;
            var output = c.Regions.Sum(r => harvest.GetValueOrDefault(r.Id)?.AnnualHarvest ?? 0);
            var livestock = data.Kcal > 0 ? (data.AnimalKcal - data.FishKcal) / data.Kcal :
                .5 * Share(data.Animals, data.Crops + data.Animals);
            foreach (var (i, r) in c.Regions.Index())
            {
                var forest = stocks[i, 2];
                var farmland = stocks[i, 0];
                var pasture = stocks[i, 1];
                var shore = (1 - aqua) * marine * Share(ocean[i], sea);
                var water = Share(waters[i], inland);
                var production = fish * (shore + (1 - (1 - aqua) * marine) * water);
                var fertility = Math.Clamp(.86 + .15 * Math.Cos((Math.Abs(r.Latitude) - 36) * .04) +
                    .1 * Share(farmland, r.AreaKm2 * 100), .65, 1.1);
                var land = new LandUse(r.AreaKm2 * 100, farmland, Math.Min(farmland, farmland * Share(data.Perennials ?? 0, fields)),
                    pasture, forest, stocks[i, 3], forest * .10, farmland, pasture, forest, fertility, 0, 0,
                    equipped[i], 0, 0, 0, 0, 0);
                var density = 75 + 120 * Math.Cos(Math.Abs(r.Latitude) * .015) + 35 * Share(forest, land.Area);
                land = land with { Carbon = forest * density * .245 };
                // The roundwood total includes trees on farms and plantations outside forests.
                // Bound both sources independently. Missing capacity must be covered by imports.
                var rawWood = data.Logs ?? sums[2] * .58;
                var outside = Math.Min(5 * (sums[0] + sums[1]), Math.Max(0, rawWood - 6 * sums[2]));
                var cut = Math.Min(6 * sums[2], rawWood - outside) * Share(forest, sums[2]);
                var woods = new ForestMonth(forest * density, 0, 0, 0, 0, 0, 0, 0, cut / 10, 0, null,
                    density, cut, 0, 0);
                var profile = harvest.GetValueOrDefault(r.Id);
                var annual = profile?.AnnualHarvest ?? 0;
                var shares = Share(production, Math.Max(.001, Share(annual, output) * people));
                var fishShare = production > 0 ? Math.Clamp(.72 * shares + .25 * Share(data.FishKcal, data.Kcal), 0, .73) : 0;
                var herd = Math.Clamp(.72 * livestock + .19 * Share(pasture, pasture + farmland), 0, .55) * (1 - fishShare);
                var machines = Math.Clamp(.2 + .75 * (RuralProfile.For(c.Id)?.Electricity ?? .6) -
                    .32 * (RuralProfile.For(c.Id)?.Smallholders ?? .35), .08, .97);
                var storage = Math.Max(profile?.OpeningStock ?? 0, annual * .85 + (profile?.MonthlyDemand ?? 0) * 2);
                var farm = new FarmMonth(machines, .5, .5, .35, 1, .7, .15, 0, 0, 1, 1, storage, machines, 1, 1,
                    0, 30, 0, 0, 0, 0, 1, 0, 0);
                var district = new RuralDistrict(land, farm, woods, Share(fish * shore, production), Share(fish * aqua * water, production),
                    herd, fishShare, 1, 0, production);
                var share = Share(r.Population, people);
                var demand = .8 * Share(farmland, sums[0]) + .2 * share;
                var n = data.Nitrogen ?? sums[0] * .041;
                // FAO cereal balances (including feed) are in thousands of tonnes.
                var feed = data.Feed > 0 ? data.Feed : people * .00012;
                var imported = Unit(Share(data.GrainImports, data.GrainUse + data.GrainExports));
                var needs = Math.Max(0, rawWood + data.LogImports - data.LogExports);
                result[r.Id] = new(district, (data.Ammonia ?? n * .52) * share / 12, n * demand / 12,
                    feed * share / 12, (feed * (1 - imported) + data.GrainExports * .37) *
                    Share(farmland, sums[0]) / 12, needs * share / 12, data.Fuel * share / 12,
                    outside * Share(farmland + pasture, sums[0] + sums[1]) / 12,
                    (data.Sawn * 1.65 + data.Pulp * 3.2) * share / 12, data.Paper * share / 12,
                    r.Population, annual, Unit((data.Intensity ?? 85) / 180));
            }
        }
        return result;
    }
}
