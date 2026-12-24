using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace WorldSim.Simulation;

// Enable with a MeterListener or dotnet-counters. No activity or tag allocations
// on the simulation thread when nobody is observing the histogram.
internal struct SettlementTimer
{
    private static readonly Meter Meter = new("WorldSim.Simulation");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("worldsim.month.phase", "ms");
    private static readonly Histogram<double> Military = Meter.CreateHistogram<double>("worldsim.military.phase", "ms");
    private static readonly Histogram<double> Detail = Meter.CreateHistogram<double>("worldsim.military.detail", "ms");
    private static readonly Counter<long> Routing = Meter.CreateCounter<long>("worldsim.route.lookups");
    internal static void Lookup(string result)
    {
        if (Routing.Enabled) Routing.Add(1, new KeyValuePair<string, object?>("result", result));
    }

    private readonly Histogram<double> _histogram;
    public static SettlementTimer Detailed() => new(Detail);
    private SettlementTimer(Histogram<double> histogram)
    {
        _histogram = histogram;
        _start = histogram.Enabled ? Stopwatch.GetTimestamp() : 0;
    }
    private long _start;
    public SettlementTimer() : this(Duration) { }
    public SettlementTimer(bool military) : this(military ? Military : Duration) { }
    public void Next(string phase)
    {
        if (_start == 0) return;
        var end = Stopwatch.GetTimestamp();
        _histogram.Record(Stopwatch.GetElapsedTime(_start, end).TotalMilliseconds, new KeyValuePair<string, object?>("phase", phase));
        _start = end;
    }
}
