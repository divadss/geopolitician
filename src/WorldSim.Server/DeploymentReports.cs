using System.Runtime.CompilerServices;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

// Observers often replay the same day. Share the projected report for an
// actual battle, never a user-supplied list of regions or the full inventory.
// A live, checkpoint or historical read must refer to the same snapshot.
internal sealed class DeploymentReports(WorldRunner runner)
{
    private static readonly ConditionalWeakTable<WorldRunner, DeploymentReports> Worlds = new();
    internal static DeploymentReports For(WorldRunner runner) => Worlds.GetValue(runner, static r => new(r));

    private readonly record struct Key(Guid Branch, long Revision, DateOnly Snapshot, DateOnly Day, string Battle);
    private sealed record Entry(Key Key, Lazy<FrontDeployment?> Report);

    // Enough to revisit a fortnight on four fronts. The list is local to
    // this world and bounds even a long game with hundreds of conflicts.
    private const int Capacity = 64;
    private readonly Lock _gate = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _reports = [];
    private readonly LinkedList<Entry> _recent = new();

    internal FrontDeployment? Read(RunState run, DateOnly day, DisputeState dispute, BattleState battle)
    {
        var key = new Key(run.BranchId, run.World.Revision, run.World.Date, day, battle.Id);
        LinkedListNode<Entry> node;
        lock (_gate)
        {
            if (_reports.TryGetValue(key, out var saved))
            {
                node = saved;
                _recent.Remove(node);
                _recent.AddFirst(node);
            }
            else
            {
                if (_reports.Count == Capacity)
                {
                    _reports.Remove(_recent.Last!.Value.Key);
                    _recent.RemoveLast();
                }
                node = _recent.AddFirst(new Entry(key, new(() => Load(key, run.World, dispute, battle))));
                _reports.Add(key, node);
            }
        }
        // Decode and project outside the lock. Only observers waiting for
        // this particular battle and day share the work.
        try
        {
            return node.Value.Report.Value;
        }
        catch
        {
            lock (_gate)
            {
                if (node.List != null)
                {
                    _recent.Remove(node);
                    _reports.Remove(key);
                }
            }
            throw;
        }
    }

    private FrontDeployment? Load(Key key, WorldState world, DisputeState dispute, BattleState battle)
    {
        FieldFront? line;
        string? opposition;
        string status;
        if (key.Day == key.Snapshot)
        {
            if (battle.CeasefireUntil != null || battle.Suspended) return null;
            line = battle.Line;
            status = battle.Status;
            opposition = dispute.DomesticOpposition?.Name;
        }
        else
        {
            var history = runner.BattleHistory(key.Branch, battle.Id, key.Day, 1);
            if (history.Count == 0) return null;
            var day = history[0];
            if (day.Date != key.Day || day.Status is not ("Active" or "Stalemate")) return null;
            line = day.Line;
            status = day.Status;
            opposition = day.Participation?.FirstOrDefault(p => p.Side == ConflictSide.B && p.ActorName != null)?.ActorName;
        }
        if (line == null || line.On != key.Day) return null;
        var index = ScenarioIndex.For(runner.Scenario);
        string Name(string country) => index.Countries.TryGetValue(country, out var item) ? item.Name : country;
        var a = battle.LocalParties?.SideA ?? dispute.SideA;
        var b = battle.LocalParties?.SideB ?? dispute.SideB;
        return new(battle.Id, key.Day, battle.OpenedOn, status, line.Phase, line.Bearing, line.WidthKm, line.Intensity,
            DeployedSide.From(Name(a), line.Left), DeployedSide.From(opposition ?? Name(b), line.Right), line.Sectors,
            FrontControl.From(world, index.Owners.GetValueOrDefault(battle.RegionId), dispute, battle, line),
            a, opposition == null ? b : null);
    }
}
