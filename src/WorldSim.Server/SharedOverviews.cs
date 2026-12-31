using System.IO.Compression;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;

namespace WorldSim.Server;

// Coalesce fast ticks away from the simulation thread. A slow group cannot
// queue an unbounded history of projections or block another world.
internal sealed class SharedOverviews(Worlds worlds, LiveViews views, IHubContext<WorldHub> hub,
    ILogger<SharedOverviews> logger) : BackgroundService
{
    private sealed class Audience
    {
        public int Count;
        public Channel<bool> Wake { get; } = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true });
    }
    private readonly Dictionary<string, Audience> _groups = worlds.All.ToDictionary(r => r.Scenario.Id, _ => new Audience());
    private static readonly Action<ILogger, string, Exception?> SendFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2, "OverviewFailed"), "Could not publish overview for {ScenarioId}");

    public static string Group(string id) => "overview:" + id;
    public void Changed(string id)
    {
        var audience = _groups[id];
        if (Volatile.Read(ref audience.Count) > 0) audience.Wake.Writer.TryWrite(true);
    }

    public void Join(string id)
    {
        var audience = _groups[id];
        if (Interlocked.Increment(ref audience.Count) == 1) audience.Wake.Writer.TryWrite(true);
    }
    public void Leave(string id)
    {
        var audience = _groups[id];
        if (Interlocked.Decrement(ref audience.Count) == 0) audience.Wake.Writer.TryWrite(true);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(worlds.All.Select(runner => Publish(runner, stoppingToken)));

    private async Task Publish(WorldRunner runner, CancellationToken token)
    {
        var id = runner.Scenario.Id;
        var audience = _groups[id];
        (Guid Branch, long Revision, bool Paused, int Speed)? last = null;
        var previous = Guid.Empty;
        while (!token.IsCancellationRequested)
        {
            await audience.Wake.Reader.ReadAsync(token);
            if (Volatile.Read(ref audience.Count) == 0)
            {
                last = null;
                previous = Guid.Empty;
                continue;
            }
            try
            {
                var (run, achieved) = runner.Observe();
                var key = (run.BranchId, run.World.Revision, run.Paused, run.Speed);
                if (key == last) continue;
                var (next, patch) = await views.OverviewUpdateAsync(runner, run, achieved, previous);
                var group = hub.Clients.Group(Group(id));
                if (patch != null)
                {
                    using var bytes = new MemoryStream();
                    using (BackendMetrics.Time("view.push.compress"))
                    using (var gzip = new GZipStream(bytes, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(patch);
                    await group.SendAsync("overview", id, previous.ToString(), next.ToString(),
                        (double)run.ClockRemainder / SimulationClock.Day, achieved, bytes.ToArray(), token);
                }
                else await group.SendAsync("updated", id, next.ToString(), token);
                previous = next;
                last = key;
                if (!run.Paused && run.Speed > 60) await Task.Delay(TimeSpan.FromMilliseconds(550), token);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                SendFailed(logger, id, failure);
                previous = Guid.Empty;
                last = null;
                await Task.Delay(TimeSpan.FromMilliseconds(550), token);
                Changed(id);
            }
        }
    }
}
