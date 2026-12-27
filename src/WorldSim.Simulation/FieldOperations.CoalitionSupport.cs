using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Joining a war authorizes support. It does not divide the national army
    // evenly between every battle of every partner. Choose the supporting
    // sectors before dividing the shortfall or preparing national budgets.
    // The diplomatic roster and the physical count at each battle stay intact.
    internal void ConcentrateSupport(ArraySegment<FormationFront>[] requests,
        Func<int, (DisputeState War, BattleState Battle, ImmutableArray<CoalitionMandate>? Standing)> context,
        IReadOnlyDictionary<string, DefenseState> forces, MovementDay day, OverseasCalendar? overseas)
    {
        if (requests.Length < 2) return;
        static bool Standing(ImmutableArray<CoalitionMandate>? roster, string country, DateOnly date)
        {
            foreach (var member in roster ?? [])
                if (member.CountryId == country && member.From <= date && !(member.Until <= date)) return true;
            return false;
        }
        static bool LandingAt(OverseasCampaign campaign, string battle)
        {
            if (campaign.LandingBattle == battle) return true;
            foreach (var order in campaign.Commands ?? [])
                if (order.Battle == battle) return true;
            return false;
        }
        var claims = new Dictionary<string, List<(int Row, int Slot, bool Required)>>(StringComparer.Ordinal);
        var shortage = new Dictionary<string, double>(StringComparer.Ordinal);
        var reviewed = new HashSet<string>(StringComparer.Ordinal);
        for (var row = 0; row < requests.Length; row++)
        {
            if (requests[row].Count == 0) continue;
            var (war, battle, standing) = context(row);
            if (war.DomesticOpposition != null || war.Initiator == null || !war.Members().Any()) continue;
            if (reviewed.Add(war.Id) && war.Chronicle?.Strategy is { } strategy)
                foreach (var member in strategy.Members)
                    shortage[member.Country] = Math.Max(shortage.GetValueOrDefault(member.Country), member.OfficerShortage);
            var controller = day.Controllers.GetValueOrDefault(battle.RegionId, battle.Administrator);
            // Most inland sectors are unrelated to any landing. Test the
            // campaign once per battle before scanning either coalition.
            var campaign = war.Campaign;
            if (campaign != null && !LandingAt(campaign, battle.Id)) campaign = null;
            var capacity = Math.Min(war.Battles.Length, requests.Length - row);
            for (var slot = 0; slot < requests[row].Count; slot++)
            {
                ref readonly var front = ref requests[row].AsSpan()[slot];
                var id = front.CountryId;
                if (!claims.TryGetValue(id, out var orders)) claims.Add(id, orders = new(capacity));
                var required = front.Principal || front.Limited || id == controller || id == battle.Administrator ||
                    Standing(standing, id, day.Date) ||
                    campaign != null && (campaign.Defender == id ||
                        campaign.Initiators.Contains(id) || campaign.Allies.Contains(id)) &&
                    campaign.HasLanding(id, battle.Id);
                orders.Add((row, slot, required));
            }
        }

        var omitted = new bool[requests.Length][];
        foreach (var (id, orders) in claims)
        {
            if (orders.Count < 2 || !forces.TryGetValue(id, out var force) ||
                force.Composition?.Formations is not { } roster || force.ActivePersonnel is not > 0) continue;
            var landForce = roster.Where(g => g.Branch == MilitaryBranch.Land).Sum(g => g.Personnel);
            var effort = orders.Max(o => requests[o.Row][o.Slot].Effort);
            var slots = CampaignModel.FrontLimit(Math.Min(landForce, force.ActivePersonnel.Value), effort,
                orders.Count, shortage.GetValueOrDefault(id));
            if (orders.Count <= slots) continue;

            var assigned = new HashSet<string>(StringComparer.Ordinal);
            var local = new HashSet<string>(StringComparer.Ordinal);
            foreach (var unit in roster)
            {
                if (unit.Mission is { } mission && mission.Lift?.Returning != true)
                    assigned.Add(mission.Lift?.LandingBattle ?? mission.BattleId);
                else if (unit.Branch == MilitaryBranch.Land && unit.Movement == null && unit.Mission == null)
                    local.Add(unit.RegionId);
            }
            var candidates = new List<(int Row, int Slot)>(orders.Count);
            foreach (var (row, slot, required) in orders)
            {
                ref readonly var f = ref requests[row].AsSpan()[slot];
                if (required || assigned.Contains(f.BattleId) || local.Contains(f.RegionId))
                {
                    slots--;
                    continue;
                }
                (omitted[row] ??= new bool[requests[row].Count])[slot] = true;
                if (!day.Blocked(f.RegionId) && DeploymentLogistics.CanDeploy(force, f.RegionId, day.Date))
                    candidates.Add((row, slot));
            }
            if (slots <= 0 || candidates.Count == 0 || force.Governance?.CanAuthorize == false) continue;

            var bases = day.Stations(owners, id);
            bases.ExceptWith(day.Contested);
            var reserves = roster.Where(g => AvailableReserve(g, day.Date) && bases.Contains(g.Home) &&
                !day.Blocked(g.Home) && !day.Severed(id).Contains(g.Home))
                .DistinctBy(g => (g.Home, g.Mobility)).ToArray();
            if (reserves.Length == 0) continue;
            var transit = new TransitAccess(day, id, bases, owners, day.Controllers, day.Contested, false);
            var reach = new GroundReachability(routes, owners, day, transit.Allowed);
            Func<FormationFront, bool>? bridge = null;
            var previous = force.Operations?.Orders.Select(o => o.Battle).ToHashSet(StringComparer.Ordinal);
            double Priority(FormationFront f)
            {
                var pressure = f.Condition == null ? 0 : ReliefPlanning.Pressure(f.Condition, f.Contact, f.Retreat, 0);
                var distance = double.PositiveInfinity;
                foreach (var unit in reserves) distance = Math.Min(distance, routes.Distance(unit.Home, f.RegionId));
                return (1 + pressure + (previous?.Contains(f.BattleId) == true ? .2 : 0)) / (1 + distance / 1000);
            }
            foreach (var (row, slot) in candidates
                .OrderByDescending(o => requests[o.Row][o.Slot].Objective)
                .ThenByDescending(o => Priority(requests[o.Row][o.Slot]))
                .ThenBy(o => requests[o.Row][o.Slot].BattleId, StringComparer.Ordinal))
            {
                var f = requests[row][slot];
                var host = day.Controllers.GetValueOrDefault(f.RegionId, owners[f.RegionId]);
                var enter = f.MayEnter || f.Effort >= .6 && day.CanReinforce(id, host, f.BattleId);
                var connected = false;
                foreach (var unit in reserves)
                {
                    if (reach.Connects(unit, f.RegionId, enter) != true) continue;
                    connected = true;
                    break;
                }
                if (!connected && (overseas == null || !(bridge ??= overseas.SupportBridge(force, day))(f))) continue;
                omitted[row][slot] = false;
                if (--slots == 0) break;
            }
        }
        for (var row = 0; row < requests.Length; row++)
            if (omitted[row] is { } skip)
            {
                var entries = requests[row].AsSpan();
                var kept = 0;
                for (var slot = 0; slot < entries.Length; slot++)
                    if (!skip[slot]) entries[kept++] = entries[slot];
                requests[row] = requests[row][..kept];
            }
    }
}
