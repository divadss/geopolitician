using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using WorldSim.Cli;
using WorldSim.Data;
using WorldSim.Simulation;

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

if (args.Length != 3 || args[0] is not ("run" or "benchmark")
    || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var days) || days < 1)
{
    Console.Error.WriteLine("Usage: WorldSim.Cli [run|benchmark] <scenario.json> <days>");
    Console.Error.WriteLine("       WorldSim.Cli institution-coverage <scenario.json>");
    return 2;
}

var scenario = ScenarioLoader.Load(args[1]);
if (days > DateOnly.MaxValue.DayNumber - scenario.Start.DayNumber)
{
    Console.Error.WriteLine("The requested duration exceeds the supported calendar.");
    return 2;
}

var engine = new WorldEngine(scenario);
if (args[0] == "run")
{
    Run(days, printEvents: true);
    return 0;
}

Run(Math.Min(days, 365), printEvents: false);
Console.WriteLine("sample,days,seconds,days_per_second,allocated_bytes_per_day");
for (var sample = 1; sample <= 5; sample++)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    var start = Stopwatch.GetTimestamp();
    Run(days, printEvents: false);
    var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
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
