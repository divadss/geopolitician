using System.Globalization;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class DisasterAudit
{
    // Common start, not a reconstruction of historical populations or GDP.
    private sealed record Trial(string Name, string Origin, string Kind, double Strength, bool Offshore = false,
        int Months = 3, string? Expected = null);

    private static readonly Trial[] Cases =
    [
        new("vltava-2002", "CZ-31", "flood", .96, Expected: "DE-SN"),
        new("sumatra-2004", "ID-AC", "quake", 1, true, Expected: "tsunami"),
        new("katrina-2005", "US-LA", "cyclone", .97, Expected: "surge"),
        new("haiti-2010", "HT-OU", "quake", .98, Months: 6),
        new("maule-2010", "CL-ML", "quake", .92, true, Expected: "tsunami"),
        new("tohoku-2011", "JP-04", "quake", 1, true, Expected: "tsunami"),
        new("horn-2011", "SO-GE", "drought", .96, Months: 6),
        new("haiyan-2013", "PHL-2583", "cyclone", 1, Expected: "surge"),
        new("australia-2019", "AUS-2654", "fire", .91, Expected: "smoke"),
        new("indus-2022", "PK-KP", "flood", 1, Expected: "PK-SD"),
        new("anatolia-2023", "TR-46", "quake", .95, Expected: "SY-HL"),
        new("oder-2024", "CZ-80", "flood", .83, Expected: "PL-DS")
    ];

    internal static int Run(string[] args)
    {
        if (args.Length is < 3 or > 5 || !int.TryParse(args[2], out var seed)) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var cases = Cases.Where(t => args.Length < 4 || args[3] == "all" || args[3] == t.Name).ToArray();
        if (cases.Length == 0) return 2;
        Console.WriteLine("seed,case,months,countries,regions,deaths,injured,evacuated,homeless,assetsUsdMillion,firstDamage,finalDamage,foodLost,peakCare,peakWaterLoss,maxNutritionStage,responders,secondary");
        foreach (var t in cases)
        {
            var world = engine.SeedDisaster(opening, t.Origin, t.Kind, t.Strength, t.Offshore);
            var id = world.Disasters!.Pending[0].Incident;
            var months = args.Length == 5 ? int.Parse(args[4], CultureInfo.InvariantCulture) : t.Months;
            if (months < 1) return 2;
            var first = 0d;
            var food = 0d;
            var care = 0d;
            var nutrition = 0;
            var origin = opening.Regions.Select(r => r.Id).ToList().IndexOf(t.Origin);
            while (world.Date < scenario.Start.AddMonths(months))
            {
                world = engine.Advance(world, true);
                var r = world.Regions[origin];
                if (r.Hazard?.Cause == id)
                {
                    food = Math.Max(food, r.Hazard.FoodLost);
                    care = Math.Max(care, r.Hazard.Care);
                }
                if (world.Date.Day == 1) nutrition = Math.Max(nutrition, r.Accounts?.Food?.Nutrition?.Stage ?? 0);
                if (world.Date == scenario.Start.AddMonths(1)) first = r.District!.Damage;
                if (world.Date.Day == 1 && world.Regions.Any(x => !double.IsFinite(x.RealOutput) || x.FoodStock < -.000001 ||
                    x.Hazard?.Damage is < 0 or > 1 || x.District?.Damage is < 0 or > 1))
                    throw new InvalidDataException($"{t.Name} {world.Date}");
            }
            var hits = world.Disasters!.History.Where(h => h.Incident == id).ToArray();
            if (t.Kind == "cyclone" && hits.DistinctBy(h => h.Region).Count() < 2)
                throw new InvalidDataException($"No storm track beyond landfall in {t.Name}");
            if (first <= 0 || hits.Length == 0 || hits.Any(h => h.Deaths < 0 || !double.IsFinite(h.AssetsUsd)) ||
                t.Expected != null && !hits.Any(h => h.Region == t.Expected || h.Kind == t.Expected))
                throw new InvalidDataException($"Missing or invalid impact in {t.Name} ({t.Expected})");
            var secondary = string.Join('+', hits.Select(h => h.Kind).Distinct().Where(k => k != t.Kind));
            Console.WriteLine(FormattableString.Invariant(
                $"{seed},{t.Name},{months},{hits.DistinctBy(h => h.Country).Count()},{hits.DistinctBy(h => h.Region).Count()},{hits.Sum(h => h.Deaths)},{hits.Sum(h => h.Injured)},{hits.Sum(h => h.Evacuated)},{hits.Sum(h => h.Homeless)},{hits.Sum(h => h.AssetsUsd):F2},{first:F6},{world.Regions[origin].District!.Damage:F6},{food:F4},{care:F4},{hits.Max(h => h.WaterLoss):F4},{nutrition},{hits.Sum(h => h.Rescuers)},{secondary}"));
        }
        return 0;
    }
}
