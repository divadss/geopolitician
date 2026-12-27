using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationDeployments
{
    internal sealed record DispatchOrder(int Index, FormationFront Front, int People, FormationRoute Route);

    // The strategic reserve applies to the whole parent formation, including
    // its detachments already away. Use the same rule when opening a front.
    internal static int Dispatchable(ArmyFormation group, long attached, double reserveShare, bool reservist)
    {
        var reserve = (long)Math.Ceiling((group.Personnel + attached) * reserveShare * (reservist ? .5 : 1));
        return (int)Math.Max(0, group.Personnel - reserve);
    }

    // As detachments take losses, rounding the parent's reserve frees a
    // handful of soldiers at a time. Assemble the next squad at home. Small
    // independent units and local garrisons retain their normal strength.
    internal static bool AwaitingSquad(long free, long attached) =>
        free is > 0 and < CampaignModel.SquadSize && attached >= CampaignModel.SquadSize;

    // Let the first guard move even if nobody else can defend this region.
    // For later requests a partial squad must be able to arrive in time.
    private int PartialMarchLimit(FormationFront front, DefenseState force, DispatchRoster roster, MovementDay day)
    {
        if (front.Limited || roster.Assigned(front.BattleId) == 0 &&
            day.Controllers.GetValueOrDefault(front.RegionId, _owners[front.RegionId]) == force.CountryId)
            return int.MaxValue;
        return front.Reinforce && ReliefPlanning.Urgent(front) ? DeploymentLogistics.ReinforcementHorizon : 0;
    }

    // Only combine stationary detachments of the same formation on the same
    // assignment. In-transit units still have their own route and cost ledger.
    internal static bool Consolidate(ImmutableArray<ArmyFormation>.Builder groups)
    {
        var changed = false;
        HashSet<int>? removed = null;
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
            if (!ArmyFormationOperations.Compatible(prior, g)) continue;
            groups[index] = ArmyFormationOperations.Combine(prior, g);
            (removed ??= []).Add(i);
            changed = true;
        }
        Compact(groups, removed);
        return changed;
    }

    // Only a trained replacement column that has physically arrived can
    // refill a depleted detachment. Keep the receiving unit's chain of command.
    internal static bool Refill(ImmutableArray<ArmyFormation>.Builder groups)
    {
        static bool Ready(ArmyFormation g) => g is
        {
            Branch: MilitaryBranch.Land, DetachmentOf: not null, Movement: null, EquipmentPurchaseId: null,
            Personnel: > 0, Mission: { Lift: null } mission
        } && g.RegionId == mission.RegionId;
        static bool Replacement(ArmyFormation g) => g.DetachmentOf!.StartsWith("replacement/", StringComparison.Ordinal);
        // Older rosters without an establishment retain the original field target.
        static int Vacancies(ArmyFormation g) => (g.Establishment > 0 ? g.Establishment : 3000) - g.Personnel;
        static (string?, GroundMobility, FormationMission) Key(ArmyFormation g) =>
            (g.ServiceType, g.Mobility.GetValueOrDefault(), g.Mission!);

        List<int>? columns = null;
        for (int i = 0; i < groups.Count; i++)
            if (Ready(groups[i]) && Replacement(groups[i])) (columns ??= []).Add(i);
        if (columns == null) return false;

        // Only index assignments that have received a compatible column.
        // Mixing service types would silently grant the incoming soldiers
        // the training and mobilization status of their destination.
        var receivers = new Dictionary<(string?, GroundMobility, FormationMission), PriorityQueue<int, (int, int)>?>();
        foreach (var i in columns) receivers.TryAdd(Key(groups[i]), null);
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (!Ready(g) || Replacement(g) || Vacancies(g) <= 0) continue;
            var key = Key(g);
            if (!receivers.TryGetValue(key, out var queue)) continue;
            if (queue == null) receivers[key] = queue = new();
            queue.Enqueue(i, (g.Personnel, i));
        }
        HashSet<int>? removed = null;
        var changed = false;
        foreach (var i in columns)
        {
            var column = groups[i];
            if (receivers[Key(column)] is not { } queue) continue;
            var remaining = column.Personnel;
            while (remaining > 0 && queue.TryDequeue(out var target, out _))
            {
                var receiver = groups[target];
                var count = Math.Min(Vacancies(receiver), remaining);
                var updated = ArmyFormationOperations.Reinforce(receiver, column, count);
                groups[target] = updated;
                if (Vacancies(updated) > 0) queue.Enqueue(target, (updated.Personnel, target));
                remaining -= count;
            }
            if (remaining == column.Personnel) continue;
            if (remaining == 0) (removed ??= []).Add(i);
            else groups[i] = column with
            {
                Personnel = remaining,
                Establishment = column.Establishment - CampaignModel.Establishment(column, column.Personnel - remaining)
            };
            changed = true;
        }
        Compact(groups, removed);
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
            var establishment = CampaignModel.Establishment(group, count);
            var departing = group with
            {
                Personnel = count,
                Establishment = establishment,
                Mission = null,
                RestUntil = ArmyFormationOperations.RecoveryUntil(group, date)
            };
            var index = groups.IndexOf(group);
            if (count == group.Personnel) groups[index] = departing;
            else
            {
                groups[index] = group with { Personnel = group.Personnel - count, Establishment = group.Establishment - establishment };
                groups.Add(departing with { Id = group.Id + "/relief/" + date.DayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }
            released += count;
        }
        return released;
    }

    // One column needs transport for today's march and a continuing
    // supply line. Either resource can run out before the other.
    private readonly record struct DispatchSpace(double Movement, double Freight)
    {
        internal int Allow(double requested, double load, double rate) => (int)Math.Max(0, Math.Min(requested,
            Math.Min(Math.Floor((Movement + 1e-7) / load), Math.Floor((Freight + 1e-7) * rate))));

        internal DispatchSpace Spend(int count, double load, double rate) =>
            new(Movement - count * load, Freight - count / rate);
    }

    // Allocate personnel, not whole formations. A residual edge may reassign
    // soldiers before any real detachment or transport charge is created.
    internal List<DispatchOrder> AllocateGround(DefenseState force, ImmutableArray<ArmyFormation>.Builder groups,
        FormationFront[] fronts, HashSet<string> threatened, MovementDay day, Func<string, bool> transit,
        double transport, DateOnly date, Func<FormationFront, int> remaining,
        Dictionary<string, FrontOrder>? byBattle = null, DeploymentLogistics.SupportRoom? support = null,
        DispatchRoster? roster = null, Func<FormationFront, int>? regionalRoom = null)
    {
        // The flow is measured in soldiers. A shortage of people or supplies
        // must not reduce the number of available trucks a second time.
        var room = support ?? DeploymentLogistics.SupportRoom.Unlimited;
        var limit = Math.Min(transport, room.Funding);
        if (room.Freight < limit)
        {
            // The flow needs only an upper bound. Each actual departure
            // spends freight at the rate of its own destination below.
            var best = 1d;
            foreach (var front in fronts) best = Math.Max(best, room.Rate(front.RegionId));
            limit = Math.Min(limit, room.People(best));
        }
        var plan = force.Operations!;
        var orders = byBattle ?? plan.Orders.ToDictionary(o => o.Battle);
        roster ??= new DispatchRoster(groups, date);
        var reserves = roster.Reserves(MilitaryBranch.Land);
        var available = new (int Index, ArmyFormation Item)[reserves.Count];
        var countAvailable = 0;
        for (var i = 0; i < reserves.Count; i++)
        {
            var index = reserves[i];
            var g = groups[index];
            if (!FieldOperations.AvailableReserve(g, date, minimum: 1) ||
                day.Blocked(g.Home) || day.Severed(force.CountryId).Contains(g.Home) ||
                day.Controllers.GetValueOrDefault(g.Home, _owners[g.Home]) != force.CountryId) continue;
            available[countAvailable++] = (index, g);
        }
        available.AsSpan(0, countAvailable).Sort(static (a, b) =>
        {
            var result = string.CompareOrdinal(a.Item.Id, b.Item.Id);
            return result == 0 ? a.Index.CompareTo(b.Index) : result;
        });
        var moves = new List<DispatchOrder>();
        const int baseNode = 1;
        var frontNode = baseNode + countAvailable;
        var sectorNode = frontNode + fronts.Length;
        var (demandByFront, shared, needsMarch) = AllocateLocalDefenders(force.CountryId, available.AsSpan(0, countAvailable),
            fronts, orders, day, remaining, regionalRoom, limit, sectorNode, moves);
        // Covered sectors affect the first tranche only if another sector
        // needs reinforcements. No route search can change an all-local plan.
        if (!needsMarch || limit < 1) return moves;

        var sink = sectorNode + (shared?.Count ?? 0);
        MinCostFlow? network = null;
        var choices = new List<(MinCostFlow.Arc Arc, int Index, int Front, FormationRoute Route, MarchRouter Router)>();
        var partialTranche = new bool[fronts.Length];
        var supply = new long[countAvailable];
        var traits = new (bool Reservist, bool Replacement, bool Mechanized, int Penalty, bool Partial)[countAvailable];
        // A single destination already has its own reverse search. Building a
        // second reachability graph only pays off when sharing it across fronts.
        var connectivity = fronts.Length > 1 ? new GroundReachability(routes, _owners, day, transit) : null;
        // Preserve unit and arc order even for interleaved origins.
        var byOrigin = new Dictionary<(string, GroundMobility?), int>();
        var origin = new int[countAvailable];
        for (int i = 0; i < countAvailable; i++)
        {
            var g = available[i].Item;
            if (!byOrigin.TryGetValue((g.RegionId, g.Mobility), out var slot))
                byOrigin[(g.RegionId, g.Mobility)] = slot = byOrigin.Count;
            origin[i] = slot;
        }
        var reach = new (int Stamp, bool? Result)[byOrigin.Count];
        var reachable = new HashSet<string>();
        var origins = new bool[countAvailable];
        var routers = new Dictionary<(string Goal, bool Enter), MarchRouter>();
        void Repair(string region)
        {
            foreach (var active in routers.Values) active.Changed(region, bookingOnly: true);
        }

        for (var i = 0; i < countAvailable; i++)
        {
            var g = available[i].Item;
            if (threatened.Contains(g.Home)) continue;
            var reservist = MilitaryAccounting.Reservist(g);
            var attached = roster.Detached(g.Id);
            supply[i] = Dispatchable(g, attached, plan.Reserve, reservist);
            traits[i] = (reservist, g.Id.StartsWith("replacement/", StringComparison.Ordinal),
                g.Mobility == GroundMobility.Mechanized, (int)(g.Fatigue / 5) + (int)(8 * (1 - CampaignModel.Staffing(g))),
                AwaitingSquad(supply[i], attached));
        }
        foreach (var (j, f) in fronts.Index())
        {
            var demand = demandByFront[j];
            if (demand < 0) continue;
            var key = (f.RegionId, f.MayEnter);
            var allowed = force.ApprovedMonthlyBudget is > 0 && DeploymentLogistics.CanDeploy(force, f.RegionId, date);
            var partialLimit = PartialMarchLimit(f, force, roster, day);
            var gathering = false;
            for (int i = 0; i < countAvailable; i++)
            {
                var pair = available[i];
                var g = pair.Item;
                if (supply[i] <= 0 || !allowed || g.Home == f.RegionId ||
                    roster.Sent(g.Id, f.BattleId, f.Reinforce)) continue;
                if (traits[i].Partial && partialLimit == 0)
                {
                    gathering = true;
                    continue;
                }
                ref var check = ref reach[origin[i]];
                if (check.Stamp != j + 1)
                    check = (j + 1, connectivity?.Connects(g, f.RegionId, f.MayEnter));
                else SettlementTimer.Lookup("origin.hit");
                var connected = check.Result;
                if (connected == false)
                {
                    SettlementTimer.Lookup("unreachable");
                    continue;
                }
                // Reachable zero-demand fronts affect the first tranche, even
                // though no augmenting path can ever send troops there.
                if (demand == 0 && connected == true)
                {
                    SettlementTimer.Lookup("covered");
                    reachable.Add(f.BattleId);
                    origins[i] = true;
                    continue;
                }
                if (!routers.TryGetValue(key, out var router))
                    routers[key] = router = new MarchRouter(routes, _owners, day, f.RegionId, transit, f.MayEnter);
                if (router.Route(g) is not { } path || path.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                if (traits[i].Partial && path.Days > partialLimit)
                {
                    gathering = true;
                    continue;
                }
                reachable.Add(f.BattleId);
                origins[i] = true;
                if (demand == 0) continue;
                if (path.Days <= partialLimit || roster.Detached(g.Id) < CampaignModel.SquadSize)
                    partialTranche[j] = true;
                var trained = f.Reinforce && traits[i].Replacement;
                var rotation = trained && traits[i].Reservist && f.Condition != null
                    ? (int)Math.Min(9, f.ActiveDays / 28d + 6 * f.Condition.Fatigue) : 0;
                var mechanized = traits[i].Mechanized;
                var suitable = f.Condition?.Report is { } report &&
                    (mechanized ? report.Armour < .15 && report.Mobility > .65 : report.Infantry < .75 || report.Mobility <= .65);
                var cost = Math.Max(0, Math.Min(500, path.Days) + (int)(f.Urgency * Math.Min(30, path.Days)) +
                    (suitable ? 0 : 3) + traits[i].Penalty - (trained ? 3 : 0) - rotation);
                network ??= new MinCostFlow(sink + 1);
                var arc = network.Add(baseNode + i, frontNode + j, g.Personnel, cost);
                choices.Add((arc, pair.Index, j, path, router));
            }
            if (demand > 0 && !reachable.Contains(f.BattleId))
                day.BlockDispatch(force.CountryId, f.BattleId, gathering ? "Assembling reinforcements" : "No eligible ground route");
        }
        // Count each reachable source only once, excluding local garrisons and reserves.
        if (network == null) return moves;
        long supplied = 0;
        for (var i = 0; i < countAvailable; i++)
        {
            if (!origins[i] || supply[i] <= 0) continue;
            supplied = checked(supplied + supply[i]);
            network.Add(0, baseNode + i, supply[i]);
        }
        var requested = reachable.Sum(b => orders[b].Share);
        limit = Math.Floor(Math.Min(limit, supplied));
        // A better-established supply line can expand the common ceiling.
        // Overlapping orders cannot each spend that entire ceiling.
        if (shared != null)
            foreach (var sector in shared.Values)
            {
                network.Add(sector.Node, sink, sector.Capacity);
                foreach (var j in sector.Fronts)
                    if (demandByFront[j] > 0 && reachable.Contains(fronts[j].BattleId))
                        sector.Weight += orders[fronts[j].BattleId].Share;
            }
        foreach (var (j, f) in fronts.Index())
        {
            if (!reachable.Contains(f.BattleId)) continue;
            var order = orders[f.BattleId];
            var demand = demandByFront[j];
            // Prefer a first tranche for each front, then release spare capacity.
            var tranche = Math.Min(demand, Math.Floor(limit * order.Share / Math.Max(.001, requested)));
            var sector = shared?.GetValueOrDefault(f.RegionId);
            if (sector != null)
                tranche = Math.Min(tranche, Math.Floor(sector.Capacity * order.Share / Math.Max(.001, sector.Weight)));
            // An unfilled squad cannot leave on a routine long march. Give
            // the flow a chance to fill one before splitting the next share.
            // The common transport and regional ceilings still apply.
            if (!partialTranche[j] && tranche is > 0 and < CampaignModel.SquadSize && demand >= CampaignModel.SquadSize)
                tranche = CampaignModel.SquadSize;
            network.Add(frontNode + j, sector?.Node ?? sink, tranche, 100 - order.Priority);
            network.Add(frontNode + j, sector?.Node ?? sink, demand - tranche, 800 - order.Priority);
        }
        network.Solve(0, sink, Math.Floor(limit));
        choices.RemoveAll(static c => c.Arc.Sent < 1);
        // Keep the original arc order for two equal-priority fronts using
        // the same formation. No further tie is possible for one pair.
        choices.Sort((a, b) =>
        {
            var priority = orders[fronts[b.Front].BattleId].Priority.CompareTo(orders[fronts[a.Front].BattleId].Priority);
            if (priority != 0) return priority;
            return a.Index == b.Index ? a.Front.CompareTo(b.Front) : a.Index.CompareTo(b.Index);
        });
        int[]? reserved = null;
        var space = new DispatchSpace(transport, room.Freight);
        var movementTight = force.Deployment != null && transport < 1.5 * limit;
        var freightTight = room.Freight < limit;
        if (choices.Count > 1 && fronts.Length > 1 && (movementTight || freightTight))
        {
            // Reserve a first tranche for each front in the scarce resource,
            // then use the balance in priority order.
            reserved = new int[choices.Count];
            var slots = new DispatchSpace[fronts.Length];
            for (var j = 0; j < fronts.Length; j++)
            {
                var weight = orders[fronts[j].BattleId].Share;
                slots[j] = new(movementTight ? transport * weight / Math.Max(.001, requested) : double.PositiveInfinity,
                    freightTight ? room.Freight * weight / Math.Max(.001, requested) : double.PositiveInfinity);
            }
            for (var i = 0; i < choices.Count; i++)
            {
                var choice = choices[i];
                var load = force.Deployment == null ? 1 : DeploymentLogistics.Load(groups[choice.Index]);
                var rate = room.Rate(fronts[choice.Front].RegionId);
                var count = slots[choice.Front].Allow(choice.Arc.Sent, load, rate);
                reserved[i] = count;
                slots[choice.Front] = slots[choice.Front].Spend(count, load, rate);
                space = space.Spend(count, load, rate);
            }
        }
        HashSet<string>? assembling = null;
        List<int>? skipped = null;
        int[]? held = null;
        int Dispatch(int i, int assembled = 0)
        {
            var choice = choices[i];
            var g = groups[choice.Index];
            var front = fronts[choice.Front];
            var load = force.Deployment != null ? DeploymentLogistics.Load(g) : 1;
            var rate = room.Rate(front.RegionId);
            var first = assembled == 0 ? reserved?[i] ?? 0 : 0;
            var sector = shared?.GetValueOrDefault(front.RegionId);
            var ceiling = assembled == 0 ? choice.Arc.Sent :
                Math.Min(assembled, Math.Min(demandByFront[choice.Front], sector?.Capacity ?? int.MaxValue));
            var extra = space.Allow(ceiling - first, load, rate);
            var count = first + extra;
            if (count < (assembled == 0 ? 1 : CampaignModel.SquadSize)) return 0;
            var column = count == g.Personnel ? g : g with { Personnel = count };
            var route = choice.Router.Coordinate(column, choice.Router.Route(column) ?? choice.Route) ?? choice.Route;
            // Shared transport can cut a full proposal down to a single
            // soldier. Check the actual column and its coordinated route.
            if (count < CampaignModel.SquadSize && AwaitingSquad(count, roster.Detached(g.Id)) &&
                route.Days > PartialMarchLimit(front, force, roster, day))
            {
                (assembling ??= []).Add(front.BattleId);
                (skipped ??= []).Add(i);
                (held ??= new int[groups.Count])[choice.Index] += count;
                space = space.Spend(-first, load, rate);
                return 0;
            }
            if (route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber)
            {
                space = space.Spend(-first, load, rate);
                return 0;
            }
            space = space.Spend(extra, load, rate);
            demandByFront[choice.Front] -= count;
            if (sector != null) sector.Capacity -= count;
            moves.Add(new(choice.Index, front, count, route));
            if (day.Marches != null)
            {
                day.Marches.Book(column, new(front.RegionId, date.AddDays(route.Days),
                    g.Id, Route: route.Regions, LegArrivalDays: route.LegArrivalDays), Repair);
            }
            return count;
        }

        for (var i = 0; i < choices.Count; i++) Dispatch(i);

        // A formation may have enough people for a squad but have had them
        // split across several routes. Only retry its own rejected shares,
        // after preserving every legal departure and paying for its transport.
        if (skipped is { Count: > 1 } && held != null)
            foreach (var i in skipped)
            {
                var index = choices[i].Index;
                if (held[index] >= CampaignModel.SquadSize)
                    held[index] -= Dispatch(i, held[index]);
            }
        if (assembling != null)
        {
            foreach (var move in moves) assembling.Remove(move.Front.BattleId);
            foreach (var id in assembling) day.BlockDispatch(force.CountryId, id, "Assembling reinforcements");
        }
        return moves;
    }
}
