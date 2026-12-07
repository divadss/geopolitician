using System.Diagnostics;
using System.Globalization;
using WorldSim.Data;
using WorldSim.Simulation;

if (args.Length != 3 || args[0] is not ("run" or "benchmark")
    || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var days) || days < 1)
{
    Console.Error.WriteLine("Usage: WorldSim.Cli [run|benchmark] <scenario.json> <days>");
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
