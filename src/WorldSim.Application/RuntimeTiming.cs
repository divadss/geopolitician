using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace WorldSim.Application;

public readonly struct RuntimeTiming(string operation) : IDisposable
{
    private static readonly Meter Meter = new("WorldSim.Application");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("worldsim.duration", "ms");
    private readonly long _start = Duration.Enabled ? Stopwatch.GetTimestamp() : 0;

    public void Dispose()
    {
        if (_start != 0) Duration.Record(Stopwatch.GetElapsedTime(_start).TotalMilliseconds,
            new KeyValuePair<string, object?>("operation", operation));
    }
}
