using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationDeployments
{
    internal sealed record DispatchOrder(int Index, FormationFront Front, int People, FormationRoute Route);

    // Only combine stationary detachments of the same formation on the same
    // assignment. In-transit units still have their own route and cost ledger.
    internal static bool Consolidate(ImmutableArray<ArmyFormation>.Builder groups)
    {
        var changed = false;
        var seen = new Dictionary<(string Parent, string Region, FormationMission Mission), int>();
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g is not
                {
                    Branch: MilitaryBranch.Land, Movement: null, EquipmentPurchaseId: null,
                    DetachmentOf: { } parent, Mission: { Lift: null } mission
                } || g.RegionId != mission.RegionId) continue;
            var key = (parent, g.RegionId, mission);
            if (seen.TryAdd(key, i)) continue;
            var index = seen[key];
            var prior = groups[index];
            if (prior.Home != g.Home || prior.Mobility != g.Mobility) continue;
            var people = prior.Personnel + g.Personnel;
            groups[index] = prior with
            {
                Personnel = people,
                Establishment = prior.Establishment == 0 && g.Establishment == 0 ? 0 :
                    Math.Max(prior.Personnel, prior.Establishment) + Math.Max(g.Personnel, g.Establishment),
                Experience = (prior.Experience * prior.Personnel + g.Experience * g.Personnel) / people,
                Fatigue = (prior.Fatigue * prior.Personnel + g.Fatigue * g.Personnel) / people,
                RestUntil = prior.RestUntil.GetValueOrDefault() >= g.RestUntil.GetValueOrDefault() ? prior.RestUntil : g.RestUntil
            };
            groups.RemoveAt(i--);
            changed = true;
        }
        return changed;
    }

    // Only a trained replacement column that has physically arrived can
    // refill a depleted detachment. Keep the receiving unit's chain of command.
    internal static bool Refill(ImmutableArray<ArmyFormation>.Builder groups)
    {
        var changed = false;
        foreach (var column in groups.Where(g => g.DetachmentOf?.StartsWith("replacement/", StringComparison.Ordinal) == true &&
            g.Mission is { Lift: null } m && g.RegionId == m.RegionId && g.Movement == null &&
            g.Branch == MilitaryBranch.Land && g.EquipmentPurchaseId == null).ToArray())
        {
            var receiver = groups.Where(g => g.DetachmentOf != null && !g.DetachmentOf.StartsWith("replacement/", StringComparison.Ordinal) &&
                MilitaryAccounting.Reservist(g) == MilitaryAccounting.Reservist(column) &&
                g.Branch == column.Branch && g.Mobility.GetValueOrDefault() == column.Mobility.GetValueOrDefault() &&
                g.Movement == null && g.RegionId == column.RegionId && g.Mission == column.Mission &&
                g.EquipmentPurchaseId == null && g.Personnel < 3000).MinBy(g => g.Personnel);
            if (receiver == null) continue;
            var count = Math.Min(3000 - receiver.Personnel, column.Personnel);
            var total = receiver.Personnel + count;
            groups[groups.IndexOf(receiver)] = receiver with
            {
                Personnel = total,
                Experience = (receiver.Personnel * receiver.Experience + count * column.Experience) / total,
                Fatigue = (receiver.Personnel * receiver.Fatigue + count * column.Fatigue) / total
            };
            if (count == column.Personnel) groups.Remove(column);
            else groups[groups.IndexOf(column)] = column with
            {
                Personnel = column.Personnel - count,
                Establishment = column.Establishment - CampaignModel.Establishment(column, count)
            };
            changed = true;
        }
        return changed;
    }

    // Reduce a persistent overload before the whole assignment has to leave.
    // The usual withdrawal policy remains authoritative if supply still fails.
    internal static int Thin(ImmutableArray<ArmyFormation>.Builder groups, FormationFront front,
        RegionalDeploymentSupply previous, DeploymentLogisticsPolicy policy, DateOnly date, Func<ArmyFormation, bool> canReturn, int? allowance = null)
    {
        var review = previous.WithdrawUntil > date;
        if (front.Limited || front.Condition == null || previous.RegionId != front.RegionId ||
            previous.Coverage >= policy.MinimumCoverage || !review &&
            (front.ActiveDays < policy.ShortfallDays / 2 || front.Condition.Routes == 0 || previous.Coverage <= 0 ||
                previous.ConsecutiveShortfallDays < Math.Max(2, policy.ShortfallDays / 2))) return 0;
        var candidates = groups.Where(g => g is
        {
            Branch: MilitaryBranch.Land, DetachmentOf: not null,
            Movement: null, EquipmentPurchaseId: null, Mission.Lift: null
        } &&
                g.Mission?.BattleId == front.BattleId && g.RegionId == front.RegionId && g.RegionId != g.Home)
            .OrderByDescending(g => g.Fatigue).ThenBy(g => g.Id, StringComparer.Ordinal).ToArray();
        var retain = (int)Math.Floor(previous.Personnel * previous.Coverage / Math.Min(1, policy.MinimumCoverage + .1));
        var target = previous.Personnel - retain;
        // A token rear guard cannot substitute for a viable deployment. If
        // relief alone cannot clear the deficit, let the withdrawal review run.
        if (review)
        {
            // Evacuate progressively, even when deliveries have stopped. The route
            // and movement allowance, not a calendar deadline, determine departures.
            var room = Math.Max(0, (allowance ?? policy.DailyTransportCapacity) - DeploymentLogistics.Dispatched(groups, date));
            target = (int)Math.Min(target, Math.Floor(room / 1.5));
        }
        else if (target >= candidates.Sum(g => g.Personnel)) return 0;
        if (target <= 0) return 0;
        var released = 0;
        foreach (var group in candidates)
        {
            if (released >= target) break;
            if (!canReturn(group)) continue;
            var count = Math.Min(group.Personnel, target - released);
            var departing = group with { Personnel = count, Mission = null, RestUntil = date.AddDays(Math.Min(2, DateOnly.MaxValue.DayNumber - date.DayNumber)) };
            var index = groups.IndexOf(group);
            if (count == group.Personnel) groups[index] = departing;
            else
            {
                groups[index] = group with { Personnel = group.Personnel - count };
                groups.Add(departing with { Id = group.Id + "/relief/" + date.DayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }
            released += count;
        }
        return released;
    }

    // Allocate personnel, not whole formations. A residual edge may reassign
    // soldiers before any real detachment or transport charge is created.
    internal List<DispatchOrder> AllocateGround(DefenseState force, ImmutableArray<ArmyFormation>.Builder groups,
        FormationFront[] fronts, HashSet<string> threatened, MovementDay day, Func<string, bool> transit,
        double limit, DateOnly date, Func<FormationFront, int> remaining)
    {
        var plan = force.Operations!;
        var orders = plan.Orders.ToDictionary(o => o.Battle);
        var available = groups.Index().Where(x => x.Item is
        {
            Branch: MilitaryBranch.Land,
            Mission: null, Movement: null, DetachmentOf: null, EquipmentPurchaseId: null, Personnel: > 0
        } g &&
            g.RegionId == g.Home && !(g.RestUntil > date) && !g.Id.StartsWith("exchange-", StringComparison.Ordinal) &&
            !day.Blocked(g.Home) && !day.Severed(force.CountryId).Contains(g.Home) &&
            day.Controllers.GetValueOrDefault(g.Home, _owners[g.Home]) == force.CountryId)
            .OrderBy(x => x.Item.Id, StringComparer.Ordinal).ToArray();
        const int baseNode = 1;
        var frontNode = baseNode + available.Length;
        var sink = frontNode + fronts.Length;
        var network = new MinCostFlow(sink + 1);
        var choices = new List<(MinCostFlow.Arc Arc, int Index, FormationFront Front, FormationRoute Route, MarchRouter Router)>();
        var moves = new List<DispatchOrder>();
        var demandByFront = new int[fronts.Length];
        var supply = new long[available.Length];
        var detached = groups.Where(u => u.DetachmentOf != null).ToLookup(u => u.DetachmentOf!);
        var routers = new Dictionary<(string Goal, bool Enter), MarchRouter>();
        void Repair(string region)
        {
            foreach (var active in routers.Values) active.Changed(region);
        }

        foreach (var (i, pair) in available.Index())
        {
            var g = pair.Item;
            var attached = detached[g.Id].Sum(u => (long)u.Personnel);
            var reserve = (long)Math.Ceiling((g.Personnel + attached) * plan.Reserve * (MilitaryAccounting.Reservist(g) ? .5 : 1));
            supply[i] = Math.Max(0, g.Personnel - reserve);
            network.Add(0, baseNode + i, supply[i]);
        }
        foreach (var (j, f) in fronts.Index())
        {
            var order = orders[f.BattleId];
            if (order.Phase == "Withdraw" || order.Phase == "Resupply" && f.Condition is { Committed: > 0 } && f.Urgency < .42 ||
                day.Blocked(f.RegionId)) continue;
            var key = (f.RegionId, f.MayEnter);
            if (!routers.TryGetValue(key, out var router))
                routers[key] = router = new MarchRouter(routes, _owners, day, f.RegionId, transit, f.MayEnter);
            var demand = remaining(f);
            if (demand == 0) day.BlockDispatch(force.CountryId, f.BattleId, "Regional supply limit");
            else if (limit < 1) day.BlockDispatch(force.CountryId, f.BattleId, "No funded supply slots");
            foreach (var (i, pair) in available.Index())
            {
                var g = pair.Item;
                if (g.Home == f.RegionId)
                {
                    // Local defenders already participate and use no marching capacity.
                    moves.Add(new(pair.Index, f, g.Personnel, new(0, [g.Home])));
                    demand = Math.Max(0, demand - g.Personnel);
                    continue;
                }
                if (supply[i] <= 0 || limit < 1 || threatened.Contains(g.Home) || force.ApprovedMonthlyBudget is not > 0 ||
                    !DeploymentLogistics.CanDeploy(force, f.RegionId, date) ||
                    detached[g.Id].Any(u => u.Mission?.BattleId == f.BattleId &&
                        (!f.Reinforce || u.Mission.Lift != null || u.Movement?.StartedOn == date)) ||
                    router.Route(g) is not { } path || path.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                var trained = f.Reinforce && g.Id.StartsWith("replacement/", StringComparison.Ordinal);
                var rotation = trained && MilitaryAccounting.Reservist(g) && f.Condition != null
                    ? (int)Math.Min(9, f.ActiveDays / 28d + 6 * f.Condition.Fatigue) : 0;
                var mechanized = g.Mobility == GroundMobility.Mechanized;
                var suitable = f.Condition?.Report is { } report &&
                    (mechanized ? report.Armour < .15 && report.Mobility > .65 : report.Infantry < .75 || report.Mobility <= .65);
                var cost = Math.Max(0, Math.Min(500, path.Days) + (int)(f.Urgency * Math.Min(30, path.Days)) +
                    (suitable ? 0 : 3) + (int)(g.Fatigue / 5) +
                    (int)(8 * (1 - CampaignModel.Staffing(g))) - (trained ? 3 : 0) - rotation);
                var arc = network.Add(baseNode + i, frontNode + j, g.Personnel, cost);
                choices.Add((arc, pair.Index, f, path, router));
            }
            if (demand > 0 && limit >= 1 && !choices.Any(c => c.Front.BattleId == f.BattleId))
                day.BlockDispatch(force.CountryId, f.BattleId, "No eligible ground route");
            demandByFront[j] = demand;
        }
        // Count each reachable source only once, excluding local garrisons and reserves.
        var reachable = choices.Select(c => c.Front.BattleId).ToHashSet();
        var requested = reachable.Sum(b => orders[b].Share);
        var origins = choices.Select(c => c.Index).ToHashSet();
        limit = Math.Floor(Math.Min(limit, available.Index().Where(p => origins.Contains(p.Item.Index)).Sum(p => supply[p.Index])));
        foreach (var (j, f) in fronts.Index())
        {
            if (!reachable.Contains(f.BattleId)) continue;
            var order = orders[f.BattleId];
            var demand = demandByFront[j];
            // Prefer a first tranche for each front, then release spare capacity.
            var tranche = Math.Min(demand, Math.Floor(limit * order.Share / Math.Max(.001, requested)));
            network.Add(frontNode + j, sink, tranche, 100 - order.Priority);
            network.Add(frontNode + j, sink, demand - tranche, 800 - order.Priority);
        }
        network.Solve(0, sink, Math.Floor(limit));
        foreach (var choice in choices.Where(c => c.Arc.Sent >= 1)
            .OrderByDescending(c => orders[c.Front.BattleId].Priority).ThenBy(c => c.Index))
        {
            var g = groups[choice.Index];
            var load = force.Deployment != null ? DeploymentLogistics.Load(g) : 1;
            var count = (int)Math.Min(choice.Arc.Sent, Math.Floor(limit / load));
            if (count < 1) continue;
            limit -= count * load;
            var route = choice.Router.Coordinate(g, choice.Router.Route(g) ?? choice.Route) ?? choice.Route;
            if (route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
            moves.Add(new(choice.Index, choice.Front, count, route));
            if (day.Marches != null)
            {
                day.Marches.Book(g with { Personnel = count }, new(choice.Front.RegionId, date.AddDays(route.Days),
                    g.Id, Route: route.Regions, LegArrivalDays: route.LegArrivalDays), Repair);
            }
        }
        return moves.DistinctBy(m => (m.Index, m.Route.Days == 0 ? "" : m.Front.BattleId)).ToList();
    }
}
