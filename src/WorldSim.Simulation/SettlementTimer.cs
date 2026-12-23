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
    private readonly bool military;
    private long _start;
    public SettlementTimer() => _start = Duration.Enabled ? Stopwatch.GetTimestamp() : 0;
    public SettlementTimer(bool military)
    {
        this.military = military;
        _start = (military ? Military : Duration).Enabled ? Stopwatch.GetTimestamp() : 0;
    }
    public void Next(string phase)
    {
        if (_start == 0) return;
        var end = Stopwatch.GetTimestamp();
        (military ? Military : Duration).Record(Stopwatch.GetElapsedTime(_start, end).TotalMilliseconds, new KeyValuePair<string, object?>("phase", phase));
        _start = end;
    }
}
