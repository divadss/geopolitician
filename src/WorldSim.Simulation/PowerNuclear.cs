using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // 2000 global requirements net of ongoing secondary supply. The difference
    // from mine supply came from finite legacy inventories (NEA/IAEA 2001).
    internal const double CivilTonnesPerTwh = (64014d - 13902) / 2540.456;
    internal static double LegacyRelease(double stock, double requirement) =>
        Math.Min(.30 * requirement, stock / 86);

    private static readonly NuclearFuel EmptyFuel = new(0, 0, 0, 0, 0, 0, 0, 0, 0, null);
    private static readonly Dictionary<string, NuclearStation[]> OpeningStations = LoadStations();

    private static Dictionary<string, NuclearStation[]> LoadStations()
    {
        using var file = typeof(PowerMarket).Assembly.GetManifestResourceStream("nuclear-stations-2000.tsv")!;
        using var reader = new StreamReader(file);
        var sites = new List<(string Country, NuclearStation Site)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var row = line.Split('\t');
            sites.Add((row[0], new(row[2], row[1], double.Parse(row[4], CultureInfo.InvariantCulture),
                2000 - int.Parse(row[3], CultureInfo.InvariantCulture), 54)));
        }
        return sites.GroupBy(x => x.Country).ToDictionary(g => g.Key, g => g.Select(x => x.Site).ToArray());
    }

    private static CivilNuclear Learn(Book b, CountryState government, StrategicProgramme? programme)
    {
        var old = b.Old?.Nuclear;
        var fleet = b.Old?.Plants[3];
        var capacity = fleet?.Capacity ?? b.Origin.Generation[3] / 12;
        var running = capacity > 0;
        var training = running || fleet?.Building > 0 || programme is { Spending: > 0, Status: "Programme" or "Inputs" };
        var education = Math.Clamp(government.Development?.Education ?? .55, 0, 1);
        var skill = Math.Clamp(.36 * education + .24 * b.Wealth + .12 * b.Technology + .28 * b.Industry, 0, 1);
        var expertise = old?.Expertise ?? Math.Min(1, skill + (running ? .32 : 0));
        var staffing = old?.Staffing ?? Math.Min(1, skill + (running ? .38 : 0));
        var target = Math.Clamp(skill + (training ? .38 : .08) * b.Finance, 0, 1);
        var labour = government.EconomyReport?.Labour;
        var gap = Math.Clamp((labour?.SkillShortage ?? 0) / Math.Max(1d, labour?.Workforce ?? 0), 0, 1);
        return new(expertise + (target - expertise) / 84, staffing + (target * (1 - gap) - staffing) / 36,
            old?.Stations ?? [], old == null ? EmptyFuel with { Closing = capacity * 6 } : old.Fuel with
            { Opening = old.Fuel.Closing, Used = 0, Feed = 0, Processed = 0, Imports = 0, Exports = 0, SalesUsd = 0 }, 0, 0, 0)
        {
            LegacyTonnes = old?.LegacyTonnes ?? (b.Old == null ? 100000 * b.Origin.Generation[3] / 2540.456 : 0)
        };
    }

    internal static bool CanBuildNuclear(CivilNuclear sector, double demand, double finance, double gdp) =>
        sector.Expertise >= .41 && sector.Staffing >= .4 && demand >= 2 && finance >= .65 && gdp >= 1800;

    // Evaluate the strategic value of dependable generation only in systems large enough for a new site.
    private static bool NewNuclearProject(Book b, PowerAccount? old, double gap, DateOnly month, int seed)
    {
        if (old is not { History.Length: >= 12 } || old.Plants[3].Building > 0 || gap < .17 ||
            !CanBuildNuclear(b.Nuclear, b.Need[4], b.Finance, b.Gdp)) return false;
        var imports = old.Imports / Math.Max(.01, old.Demand);
        var pressure = Math.Clamp(imports + old.Unserved / Math.Max(.01, old.Demand) + b.Green * .3
            + (1 - old.Independence) * .35 + gap / b.Need[4], 0, 1);
        var largeGrid = Math.Min(1, b.Need[4] / 10);
        return RandomEventCalendar.Sample(seed, month, "civil-power", b.Id) <
            pressure * largeGrid * b.Finance * (old.Plants[3].Capacity > 0 ? .045 : .006);
    }

    private static NuclearStation[] OpenStations(Book b, string site, double capacity, double age)
    {
        if (b.Old?.Nuclear != null) return b.Nuclear.Stations;
        if (capacity <= 0) return [];
        var opening = OpeningStations.GetValueOrDefault(b.Id);
        if (opening == null || opening.Any(s => !b.Country.Regions.Any(r => r.Id == s.Region)))
            return [new("", site, capacity, age, 54)];
        var total = opening.Sum(s => s.Capacity);
        return opening.Select(s => s with
        {
            Capacity = capacity * s.Capacity / total,
            Age = b.Old == null ? s.Age : age
        }).ToArray();
    }

    // Per operating site-month, not per reactor. A site may aggregate multiple units.
    // These are gameplay calibration weights, not engineering failure probabilities.
    internal readonly record struct PlantMonth(double Risk, double LegacyRisk, bool Incident, int Generation);

    internal static double OperatingRisk(double ageFraction, double staffing, double damage, double standards, double capacity)
    {
        var size = .5 + .5 * Math.Clamp(capacity, .1, 3);
        var operating = 1 + ageFraction + 1.5 * (1 - staffing) + 2 * damage;
        return Math.Clamp(.000013 * size * operating * (1.35 - .9 * standards), 0, .001);
    }

    internal static NuclearStation ReviewStation(NuclearStation station, double staffing, double finance,
        double damage, bool maintenance, double draw, long residents,
        double standards = .75, int generation = 2, Action<PlantMonth>? observe = null)
    {
        var age = station.Age + 1d / 12;
        var life = station.Life;
        var recovery = Math.Max(0, station.RecoveryMonths - 1);
        if (station.RecoveryMonths == 0 && age >= life && life == 54 && finance >= .72 && staffing >= .68 && damage < .1 && recovery == 0)
        {
            life += 12;
            maintenance = true;
        }
        if (age >= life) return station with
        {
            Capacity = 0,
            Output = 0,
            Age = age,
            RecoveryMonths = recovery,
            Evacuated = recovery > 0 ? station.Evacuated : 0,
            Refuelling = false
        };
        // Do not reroll on the inspection that closes an existing outage.
        var operating = station.RecoveryMonths == 0 && !maintenance && station.Capacity > 0;
        var risk = operating ? OperatingRisk(age / life, staffing, damage, standards, station.Capacity) : 0;
        var incident = draw < risk;
        if (operating && observe != null)
            observe(new(risk, .000003 * (1 + age / life + 3 * (1 - staffing) + 10 * damage), incident, generation));
        if (incident) recovery = 36;
        var evacuated = incident ? (long)Math.Min(.04 * residents, 12000 * station.Capacity) :
            recovery > 0 ? (long)(station.Evacuated * .97) : 0;
        var outage = Math.Clamp(.01 + .02 * age / life + .05 * (1 - staffing) + damage, 0, 1);
        return station with
        {
            Age = age,
            Life = life,
            Refuelling = maintenance,
            RecoveryMonths = recovery,
            Evacuated = evacuated,
            Output = recovery > 0 ? 0 : station.Capacity * (1 - outage) * (maintenance ? .52 : 1)
        };
    }

    private GeneratorFleet OperateStations(Book b, WorldState world, DateOnly month, GeneratorFleet fleet,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var sector = b.Nuclear;
        var sites = OpenStations(b, fleet.Region, fleet.Capacity, fleet.Age);
        if (sites.Length == 0) return fleet;
        var scale = fleet.Capacity / Math.Max(1e-12, sites.Sum(s => s.Capacity));
        List<NuclearStation> next = new(sites.Length);
        double extension = 0, retirement = 0, cleanup = 0, retired = 0, output = 0, capacity = 0, age = 0;
        var time = 12 * month.Year + month.Month;
        foreach (var (index, initial) in sites.Index())
        {
            var s = initial with { Capacity = initial.Capacity * scale };
            var region = _regions[s.Region];
            var damage = InfrastructureLedger.Power(world.Regions[region]) + (b.Accident == s.Region ? .45 : 0);
            var draw = RandomEventCalendar.Sample(_scenario.EventSeed, month, "plant-incident-" + index, s.Region);
            var population = b.Country.Regions.First(r => r.Id == s.Region).Population;
            double Sample(string stream) => RandomEventCalendar.Sample(_scenario.EventSeed, month, stream + index, s.Region);
            var exposure = PlantSafetyCalendar.Inspect(world.Security, b.Id, s.Region, month);
            var reviewed = PlantSafetyCalendar.Review(s, month, exposure, sector.Staffing, sector.Expertise,
                b.Finance, damage, (time + 7 * index + region) % 18 == 0, population, draw, Sample("site-damage-"),
                Sample("site-severity-"), Sample("site-release-"), b.ObservePlants);
            var safety = reviewed.Safety!;
            if (safety.History.LastOrDefault() is { } entry && entry.On == month.AddMonths(1))
            {
                var type = entry.Kind is "destroyed" or "accident" ? "NuclearAccident" : "PlantSafety";
                events.Add(new($"civil-nuclear-{s.Region}-{index}-{month:yyyyMM}", type, entry.On,
                    b.Id, s.Region, "Civil nuclear safety", entry.Kind, null));
            }
            if (reviewed.Capacity > 0 && reviewed.Life > s.Life) extension += 310 * s.Capacity;
            if (reviewed.Capacity < s.Capacity)
            {
                retirement += 550 * s.Capacity;
                retired += s.Capacity;
            }
            if (reviewed.RecoveryMonths > 0)
            {
                cleanup += (safety.Condition == "destroyed" ? 15 : 0) + 35 * reviewed.Capacity + .0007 * reviewed.Evacuated;
            }
            if (reviewed.Capacity <= 0 && reviewed.RecoveryMonths == 0 && safety.History.Length == 0) continue;
            next.Add(reviewed);
            capacity += reviewed.Capacity;
            age += reviewed.Capacity * reviewed.Age;
            output += reviewed.Output;
        }
        // Only fuel in store at the opening can be used. Deliveries enter next month's stock.
        var used = Math.Min(output, sector.Fuel.Closing);
        if (used < output)
            for (var i = 0; i < next.Count; i++) next[i] = next[i] with { Output = next[i].Output * used / output };
        var fuel = sector.Fuel with { Opening = sector.Fuel.Closing, Used = used, Closing = sector.Fuel.Closing - used };
        var order = Math.Clamp(output + (capacity * 5 - fuel.Closing - fuel.Pending) / 6, 0, capacity * 1.5);
        var requirement = order * CivilTonnesPerTwh;
        var released = LegacyRelease(sector.LegacyTonnes, requirement);
        b.Nuclear = sector with
        {
            Stations = [.. next],
            Fuel = fuel,
            ExtensionUsd = extension,
            DecommissionUsd = retirement,
            EmergencyUsd = cleanup,
            LegacyTonnes = sector.LegacyTonnes - released,
            ReleasedTonnes = released
        };
        b.Investment += extension + retirement + cleanup;
        return fleet with
        {
            Capacity = capacity,
            Age = age / Math.Max(1e-12, capacity),
            Offline = capacity - output,
            Output = used,
            Jobs = capacity * 510 + fleet.Building * 1550,
            Retired = retired,
            FuelRequirement = requirement - released,
            Region = next.GroupBy(s => s.Region).MaxBy(g => g.Sum(s => s.Capacity))?.Key ?? fleet.Region
        };
    }
}
