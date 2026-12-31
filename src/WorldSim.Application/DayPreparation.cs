using System.Diagnostics;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

// Staging must not write database pages, ledger entries, or publicly visible caches.
public interface IDayStaging
{
    IStagedDay? Stage(RunState stateToCommit);
}

public interface IStagedDay
{
    void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        IReadOnlyList<BattleDay>? battles, IReadOnlyList<CountryObservation> observations, IReadOnlyList<long> revisions);
}

public sealed partial class WorldRunner
{
    private sealed record Projection(WorldState World, IStagedDay? Save, double Milliseconds);
    private sealed record Preparation(WorldState Source, bool Shocks, Task<Projection> Work);
    private readonly bool _prepareDays;
    private bool _overdue;
    private volatile Preparation? _preparation;
    // Keep the warm engine for all calendar steps. Only allocate a separate
    // set of caches if a request actually overlaps a background calculation.
    private WorldEngine AvailableEngine =>
        _preparation is { Work.IsCompleted: false } ? _alternate.Value : _engine;
    // Initial costs in milliseconds for ordinary, wartime, month-end and
    // year-end steps. The first close includes cold monthly model caches.
    private readonly double[] _duration = [350, 900, 6500, 8500];
    private DateOnly _retryAfter;

    private static int DayType(DateOnly date) =>
        date.Day != DateTime.DaysInMonth(date.Year, date.Month) ? 0 : date.Month == 12 ? 3 : 2;

    private static int SampleType(WorldState world)
    {
        int kind = DayType(world.Date);
        if (kind == 0 && world.Security?.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null) == true) return 1;
        return kind;
    }

    // Keep an expiring decision available up to the actual daily boundary. Nothing
    // can sign a bill, settle a vote, or expire the offer behind the player's back.
    private static bool ClosingDecision(WorldState world)
    {
        if (world.PlayerStates is not { } ledger) return false;
        var tomorrow = world.Date.AddDays(1);
        if (ledger.Proposals?.Any(p => p.Expires <= tomorrow) == true) return true;
        foreach (var state in ledger.States)
        {
            if (state.Office is not { } office || !state.InOffice) continue;
            if (office.Agenda.Any(m => m.Review <= tomorrow && m.Stage != "enacted") ||
                !state.Conferences.IsDefaultOrEmpty && state.Conferences.Any(c => c.Status == "pending" && c.Due <= tomorrow) ||
                office.Continuity is { } plan &&
                (plan.Letters.Any(n => n.Reply == null && n.Expires <= tomorrow) ||
                 plan.Dilemmas.Any(d => d.Choice == null && d.Result == null && d.Due <= tomorrow) ||
                 plan.Civic.Matters.Any(m => m.Result == null && m.Due <= tomorrow))) return true;
            if (world.Countries.FirstOrDefault(c => c.Id == state.Id)?.NextElection == tomorrow) return true;
        }
        return false;
    }

    private bool Sealed => _preparation is { } job && ReferenceEquals(job.Source, _current.World) &&
        job.Shocks == _current.ShockEnabled;

    private void Schedule(RunState run)
    {
        if (!_prepareDays || _store is not IDayStaging staging || run.Paused || run.Speed > 60 || run.World.Date == DateOnly.MaxValue ||
            run.World.Date < _retryAfter || _preparation != null) return;
        var remaining = MillisecondsLeft(run);
        if (remaining > 12000) return;
        var kind = SampleType(run.World);
        // Include poll granularity and retain recent spikes, but never seal more than one day.
        var lead = Math.Min(12000, 150 + 1.35 * _duration[kind]);
        // The first step after a close consumes newly published accounts and
        // rewrites more pages than the preceding ordinary steps. On slower
        // clocks leave room for that spike without extending every cutoff.
        if (run.Speed != 60 && run.World.Date.Day == 1 && run.World.Date > Scenario.Start)
            lead = Math.Max(lead, 1600);
        if (remaining > lead || ClosingDecision(run.World)) return;
        var calculator = _engine;
        _preparation = new(run.World, run.ShockEnabled, Task.Run(() =>
        {
            var start = Stopwatch.GetTimestamp();
            using var timer = new RuntimeTiming("day.prepare");
            WorldState tomorrow;
            using (new RuntimeTiming(kind >= 2 ? "advance.month" : "advance.day"))
                tomorrow = calculator.Advance(run.World, run.ShockEnabled);
            var save = staging.Stage(run with { World = tomorrow, ClockRemainder = 0 });
            return new Projection(tomorrow, save, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }));
    }

    private static double MillisecondsLeft(RunState run) =>
        (SimulationClock.Day - run.ClockRemainder) / (double)TimeSpan.TicksPerMillisecond /
        (run.Speed == SimulationClock.Quarter ? 365d / 5760 : run.Speed);

    // Poll less than a full tick before the boundary. Never count wall clock time while paused.
    public TimeSpan NextPoll
    {
        get
        {
            var run = Current;
            if (run.Paused || !_prepareDays || run.Speed > 60) return TimeSpan.FromMilliseconds(100);
            var sinceSample = _clock.GetElapsedTime(_origin).TotalMilliseconds - _lastElapsedTicks / (double)TimeSpan.TicksPerMillisecond;
            return TimeSpan.FromMilliseconds(Math.Clamp(MillisecondsLeft(run) - sinceSample, 1, 100));
        }
    }

    private Projection? TakePrepared(WorldState world, bool shocks)
    {
        if (_preparation is not { } job || !job.Work.IsCompleted) return null;
        _preparation = null;
        if (!job.Work.IsCompletedSuccessfully)
        {
            // The ordinary path will report a real simulation fault and pause on invalid data.
            _ = job.Work.Exception;
            _engine = new WorldEngine(Scenario);
            _retryAfter = world.Date < DateOnly.MaxValue ? world.Date.AddDays(1) : world.Date;
            using var failed = new RuntimeTiming("day.fallback");
            return null;
        }
        if (!ReferenceEquals(world, job.Source) || shocks != job.Shocks) return null;
        var step = job.Work.GetAwaiter().GetResult();
        var kind = SampleType(world);
        _duration[kind] = Math.Clamp(Math.Max(.82 * _duration[kind], step.Milliseconds), 25, 9000);
        return step;
    }
}
