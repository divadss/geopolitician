using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationDeployments
{
    // One dispatch phase, after withdrawals and returns. Positions are stable
    // because new detachments are appended. Retain roster order for every tie.
    internal sealed class DispatchRoster
    {
        private readonly Dictionary<string, int> position = new(StringComparer.Ordinal);
        private readonly Dictionary<MilitaryBranch, List<int>> reserves = [];
        private readonly HashSet<(MilitaryBranch, string)> missions = [];
        private readonly Dictionary<(string Parent, string Battle), bool> sent = [];
        private readonly Dictionary<string, long> attached = [];
        private readonly Dictionary<string, int> land = [], away = [], local = [];
        private readonly DateOnly date;
        private double dispatched;
        internal int Revision { get; private set; }
        internal int Dispatched => (int)Math.Ceiling(dispatched - 1e-7);
        internal int Position(ArmyFormation group) => position[group.Id];
        internal bool HasMission(MilitaryBranch branch, string battle) => missions.Contains((branch, battle));
        // Any active detachment blocks a second initial order. Reinforcements
        // need only wait for a lift or another departure on the same day.
        internal bool Sent(string parent, string battle, bool reinforce = true) =>
            sent.TryGetValue((parent, battle), out var busy) && (!reinforce || busy);
        internal long Detached(string parent) => attached.GetValueOrDefault(parent);
        internal int Assigned(string battle) => land.GetValueOrDefault(battle);
        internal int Away(string region) => away.GetValueOrDefault(region);
        internal int Local(string region) => local.GetValueOrDefault(region);
        internal IReadOnlyList<int> Reserves(MilitaryBranch branch) =>
            reserves.TryGetValue(branch, out var units) ? units : Array.Empty<int>();

        internal DispatchRoster(ImmutableArray<ArmyFormation>.Builder roster, DateOnly on)
        {
            date = on;
            for (int i = 0; i < roster.Count; i++)
            {
                var unit = roster[i];
                Add(unit, i);
                if (unit.Movement != null || unit.Mission != null) continue;
                if (!reserves.TryGetValue(unit.Branch, out var units)) reserves[unit.Branch] = units = [];
                units.Add(i);
                if (unit.Branch == MilitaryBranch.Land && unit.Home == unit.RegionId)
                    local[unit.RegionId] = checked(Local(unit.RegionId) + unit.Personnel);
            }
        }

        // Local and reserve membership describe the opening pool. Consumers
        // recheck current orders before selecting any remaining reserve.
        internal void Add(ArmyFormation unit, int index)
        {
            Revision++;
            var appended = position.TryAdd(unit.Id, index);
            if (unit.Movement is { Purpose: MarchPurpose.Deployment } move && move.StartedOn == date)
                dispatched += unit.Personnel * DeploymentLogistics.Load(unit);
            if (appended && unit.DetachmentOf is { } parent)
                attached[parent] = Detached(parent) + unit.Personnel;
            if (DeploymentLogistics.CommittedMission(unit) is not { } m) return;
            if (unit.DetachmentOf is { } source)
            {
                if (m.Lift != null || unit.Movement?.StartedOn == date) sent[(source, m.BattleId)] = true;
                else sent.TryAdd((source, m.BattleId), false);
            }
            missions.Add((unit.Branch, m.BattleId));
            if (unit.Branch == MilitaryBranch.Land)
            {
                var battle = m.Lift?.LandingBattle ?? m.BattleId;
                land[battle] = checked(Assigned(battle) + unit.Personnel);
            }
            if (DeploymentLogistics.IsAway(unit)) away[m.RegionId] = checked(Away(m.RegionId) + unit.Personnel);
        }
    }

    private static void Compact(ImmutableArray<ArmyFormation>.Builder groups, HashSet<int>? removed)
    {
        if (removed == null) return;
        int write = 0;
        for (int i = 0; i < groups.Count; i++)
            if (!removed.Contains(i)) groups[write++] = groups[i];
        groups.Count = write;
    }
}
