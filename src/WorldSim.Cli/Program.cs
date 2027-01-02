using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using WorldSim.Cli;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

if (args is ["unrest-audit", ..]) return UnrestAudit.Run(args);
if (args is ["intelligence-audit", ..]) return IntelligenceAudit.Run(args);
if (args is ["production-audit", ..]) return ProductionAudit.Run(args);
if (args is ["faith-audit", ..]) return FaithAudit.Run(args);
if (args is ["community-audit", ..]) return CommunityAudit.Run(args);
if (args is ["rural-audit", ..]) return RuralAudit.Run(args);
if (args is ["disaster-audit", ..]) return DisasterAudit.Run(args);
if (args is ["plant-audit", ..]) return PlantAudit.Run(args);
if (args is ["nuclear-audit", ..]) return NuclearAudit.Run(args);
if (args is ["mineral-audit", ..]) return MineralAudit.Run(args);
if (args is ["cabinet-scenarios", ..]) return CabinetScenarios.Run(args);
if (args is ["economic-panel", ..]) return EconomicPanel.Run(args);
if (args is ["economic-stress", ..]) return EconomicStress.Run(args);
if (args is ["seed-war", ..]) return WarSeries.Seed(args);
if (args is ["profile-war", ..]) return WarSeries.Profile(args);
if (args is ["war-series", ..]) return WarSeries.Run(args);
if (args is ["campaign-trials", ..]) return CampaignTrials.Run(args);
if (args is ["intervention-audit", ..]) return InterventionAudit.Run(args);
if (args is ["mandate-audit", ..]) return MandateAudit.Run(args);
if (args is ["regime-audit" or "regime-free", ..]) return RegimeAudit.Run(args);
if (args is ["trade-audit", ..]) return TradeAudit.Run(args);
if (args is ["missile-audit", ..]) return MissileAudit.Run(args);
if (args is ["front-audit", ..]) return FrontAudit.Run(args);
if (args is ["conflict-audit", ..]) return ConflictAudit.Run(args);

if (args is ["horizon", ..]) return HorizonAudit.Run(args);

if (args.Length > 0 && args[0] == "verify-scenarios")
{
    if (args.Length is not (3 or 5) || args[1] != "--file" || args.Length == 5 && args[3] != "--id")
    {
        Console.Error.WriteLine("Usage: WorldSim.Cli verify-scenarios --file <scenarios.json> [--id <id>]");
        return 2;
    }

    try
    {
        var results = ReferenceScenarioVerifier.Verify(args[2], args.Length == 5 ? args[4] : null);
        foreach (var result in results)
        {
            Console.WriteLine($"{result.Id} {(result.FirstDifference is null ? "PASS" : "FAIL")}");
            Console.WriteLine($"  Expected {result.Expected.GetRawText()}");
            Console.WriteLine($"  Actual   {result.Actual.GetRawText()}");
            if (result.FirstDifference is { } path) Console.WriteLine($"  First difference {path}");
        }
        return results.Any(result => result.FirstDifference is not null) ? 1 : 0;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or JsonException or KeyNotFoundException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (args.Length is 3 or 4 && args[0] == "m3-coverage")
{
    try
    {
        var catalog = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "..", "catalogs");
        var historicalScenario = ScenarioLoader.Load(args[1]);
        var infrastructure = HistoricalInfrastructure.Load(Path.Combine(catalog, "transport-2000.json"));
        using var statistics = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(catalog, "opening-statistics-audit-2000.json")));
        using var artwork = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(catalog, "flag-artwork-audit-2000.json")));
        var regionalFile = historicalScenario.RegionalCalibration;
        if (string.IsNullOrWhiteSpace(regionalFile) || regionalFile != Path.GetFileName(regionalFile))
            throw new InvalidDataException("A regional population comparison is required.");
        using var regional = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(catalog, regionalFile)));
        var refresh = args.Length == 4 && args[3] == "--refresh-comparisons";
        var scenarioText = File.ReadAllText(args[1]).Replace("\r\n", "\n", StringComparison.Ordinal);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(scenarioText)));
        if (refresh)
        {
            var updated = HistoricalCoverage.RefreshStatistics(historicalScenario, statistics.RootElement, hash);
            var people = JsonNode.Parse(regional.RootElement.GetRawText())!.AsObject();
            people["scenarioSha256"] = hash;
            using var updatedStatistics = JsonDocument.Parse(updated.ToJsonString());
            using var updatedPopulation = JsonDocument.Parse(people.ToJsonString());
            if (!HistoricalCoverage.Write(historicalScenario, infrastructure, updatedStatistics.RootElement, artwork.RootElement,
                updatedPopulation.RootElement, args[2], Console.Out, null)) return 1;
            var json = new JsonSerializerOptions(ScenarioLoader.JsonOptions) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(Path.Combine(catalog, "opening-statistics-audit-2000.json"), updated.ToJsonString(json) + "\n");
            File.WriteAllText(Path.Combine(catalog, regionalFile), people.ToJsonString(new(json) { WriteIndented = true }) + "\n");
            return 0;
        }
        if (hash != statistics.RootElement.GetProperty("scenarioSha256").GetString())
            throw new InvalidDataException("The statistical comparison must be regenerated for this opening scenario.");
        if (hash != regional.RootElement.GetProperty("scenarioSha256").GetString())
            throw new InvalidDataException("The regional comparison must be regenerated for this opening scenario.");
        return HistoricalCoverage.Write(historicalScenario, infrastructure, statistics.RootElement, artwork.RootElement,
            regional.RootElement, args[2], Console.Out, args.Length == 4 ? args[3] : null) ? 0 : 1;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or JsonException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (args is ["institution-coverage", var scenarioPath])
{
    try
    {
        InstitutionCoverage.Write(ScenarioLoader.Load(scenarioPath), Console.Out);
        return 0;
    }
    catch (Exception error) when (error is IOException or InvalidDataException or JsonException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (args is ["audit-territories", var territoryFile, var size] && int.TryParse(size, out var trials) && trials is >= 1 and <= 100000)
    return TerritoryAudit.Run(ScenarioLoader.Load(territoryFile), trials);

if (args is ["calibration-parameters"])
{
    Console.WriteLine(JsonSerializer.Serialize(CalibrationParameters.Registry, ScenarioLoader.JsonOptions));
    return 0;
}

var calibration = "free";
var fromYear = 2000;
string? parameterPath = null, resumePath = null, checkpointPath = null;
string? foodPath = null;
while (args.Length >= 5 && (args[^2] == "--calibration" ||
    args[0] is ("audit" or "audit-all") && args[^2] == "--food-report" ||
    args[0] == "audit-all" && args[^2] is ("--parameters" or "--from-year" or "--resume" or "--checkpoint")))
{
    if (args[^2] == "--calibration") calibration = args[^1];
    else if (args[^2] == "--parameters") parameterPath = args[^1];
    else if (args[^2] == "--from-year")
    {
        if (!int.TryParse(args[^1], out fromYear) || fromYear is < 2000 or > 9998) return 2;
    }
    else if (args[^2] == "--resume") resumePath = args[^1];
    else if (args[^2] == "--checkpoint") checkpointPath = args[^1];
    else foodPath = args[^1];
    args = args[..^2];
}
var seed = 0;
var seededAudit = args.Length == 4 && args[0] is ("audit" or "audit-all") && int.TryParse(args[3], CultureInfo.InvariantCulture, out seed);
if (!ScenarioCalibration.IsValid(calibration) || args.Length != 3 && !seededAudit || args[0] is not ("run" or "benchmark" or "benchmark-simd" or "profile" or "audit" or "audit-all")
    || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var days) || days < 1)
{
    Console.Error.WriteLine("Usage: WorldSim.Cli [run|benchmark|benchmark-simd|profile|audit|audit-all] <scenario.json> <days> [audit-seed] [--calibration historical|free|no-migration|no-vitals] [--food-report new.csv]");
    Console.Error.WriteLine("       audit-all options: [--parameters file.json] [--from-year year] [--resume input.gz] [--checkpoint output.gz]");
    Console.Error.WriteLine("       WorldSim.Cli institution-coverage <scenario.json>");
    Console.Error.WriteLine("       WorldSim.Cli m3-coverage <scenario.json> <web/public> [flag-sheet.html|--refresh-comparisons]");
    return 2;
}

var scenario = ScenarioCalibration.Apply(ScenarioLoader.Load(args[1]), calibration) with { ReferenceExperiment = calibration != "free" };
if (seededAudit) scenario = scenario with { EventSeed = seed };
if (days > DateOnly.MaxValue.DayNumber - scenario.Start.DayNumber)
{
    Console.Error.WriteLine("The requested duration exceeds the supported calendar.");
    return 2;
}

if (args[0] == "benchmark-simd") return SimdBenchmark.Run(scenario, days);

var parameters = CalibrationParameters.Default;
if (parameterPath != null)
{
    try { parameters = CalibrationParameters.Read(File.ReadAllText(parameterPath)); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }
}
if ((resumePath != null || checkpointPath != null) &&
    (scenario.Id != "world-2000" || scenario.Start != new DateOnly(2000, 1, 1) ||
     scenario.Start.AddDays(days) is not { Month: 1, Day: 1 } || foodPath != null))
{
    Console.Error.WriteLine("Checkpoints require audit-all of complete World 2000 years without --food-report.");
    return 2;
}
var engine = new WorldEngine(scenario, NumericBatch.Automatic, parameters, fromYear);
if (args[0] == "profile")
{
    SimulationProfile.Run(engine, days);
    return 0;
}
if (args[0] is "audit" or "audit-all")
{
    try
    {
        using var foodReport = foodPath == null ? null : new StreamWriter(File.Open(foodPath, FileMode.CreateNew, FileAccess.Write));
        return SimulationAudit.Run(scenario, engine, days, Console.Out, args[0] == "audit-all", foodReport, calibration,
            new(resumePath, checkpointPath, args[1], calibration, scenario.EventSeed, parameters, fromYear)) ? 0 : 1;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }
}
if (args[0] == "run")
{
    Run(days, printEvents: true);
    return 0;
}

Run(Math.Min(days, 365), printEvents: false);
Console.WriteLine("sample,days,seconds,days_per_second,allocated_bytes_per_day");
for (var sample = 1; sample <= 5; sample++)
{
    var before = GC.GetTotalAllocatedBytes(precise: true);
    var start = Stopwatch.GetTimestamp();
    Run(days, printEvents: false);
    var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
    Console.WriteLine(FormattableString.Invariant($"{sample},{days},{seconds:F4},{days / seconds:F0},{(double)allocated / days:F1}"));
}
return 0;

void Run(int count, bool printEvents)
{
    var state = engine.Create();
    for (var i = 0; i < count; i++)
    {
        state = engine.Advance(state, shockEnabled: true);
        if (printEvents)
        {
            foreach (var item in state.Events)
            {
                Console.WriteLine(FormattableString.Invariant($"{item.Date:yyyy-MM-dd}  {item.CountryId}  {item.Title}"));
            }
        }
    }

    if (printEvents)
    {
        Console.WriteLine(FormattableString.Invariant($"Completed {state.Revision} days. Simulation date {state.Date:yyyy-MM-dd}."));
    }
}
