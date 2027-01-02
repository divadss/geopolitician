using System.Buffers;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    private const double FirstRing = .42;
    private static readonly double SecondRing = Math.Pow(FirstRing, 2);

    // One map per observer. Only known combat contacts, activity briefs and
    // friendly positions are inputs. Never consult another government's roster.
    internal sealed class PressureMap : IDisposable
    {
        private struct Cell
        {
            internal double Total;
            internal int Seen;
            internal bool Checked, Open;
        }

        private readonly FormationRoutes.Graph map;
        private readonly Cell[] cells;

        internal PressureMap(FormationRoutes.Graph map, List<(string Region, double Value)> sources,
            Func<string, bool> passable)
        {
            this.map = map;
            cells = ArrayPool<Cell>.Shared.Rent(map.Names.Length);
            Array.Clear(cells, 0, map.Names.Length);
            var adjacent = new List<int>();
            int current = 0;
            foreach (var (region, value) in sources)
            {
                // Off-map units have no links to a front or expansion target.
                if (!map.Ids.TryGetValue(region, out int origin)) continue;
                cells[origin].Seen = ++current;
                cells[origin].Total += value;
                adjacent.Clear();
                Spread(origin, value * FirstRing, true);
                foreach (int next in adjacent) Spread(next, value * SecondRing, false);
            }

            // Visit the entire first ring before the second. Parallel edges
            // and multiple approaches credit the shortest distance only once.
            void Spread(int from, double amount, bool expand)
            {
                for (int i = map.Start(from); i < map.End(from); i++)
                {
                    int to = map.Targets[i];
                    ref var cell = ref cells[to];
                    if (cell.Seen == current || map.Link(i) is { SeaCrossing: true } or { FleetOnly: true }) continue;
                    cell.Seen = current;
                    if (!cell.Checked)
                    {
                        cell.Open = passable(map.Names[to]);
                        cell.Checked = true;
                    }
                    if (!cell.Open) continue;
                    cell.Total += amount;
                    if (expand) adjacent.Add(to);
                }
            }
        }

        internal double this[string region] => cells[map.Ids[region]].Total;
        public void Dispose() => ArrayPool<Cell>.Shared.Return(cells);
    }

    internal static int Confidence(IntelligenceService? service, string enemy, DateOnly date)
    {
        if (service == null) return 0;
        double? best = null;
        foreach (var report in service.Reports)
        {
            if (report.Subject != enemy || report.On > date) continue;
            var value = report.Confidence * Math.Max(0, 1 - (date.DayNumber - report.On.DayNumber) / 60d);
            if (best == null || value > best) best = value;
        }
        var evidence = best ?? 0;
        return (int)Math.Clamp(.45 * (service.MilitaryQuality ?? service.Quality) + .55 * evidence, 0, 100);
    }

    private static FormationFront[] PlanningFronts(IEnumerable<FormationFront> requests)
    {
        static bool Active(FormationFront f) => f.Opponent != null && !f.Limited && f.Commitment > 0;
        // Most commands have a single axis or already receive an ordered
        // slice. Borrow it read-only. Compaction must never sort the caller's
        // array or displace the first eligible request for a repeated battle.
        if (requests is FormationFront[] rows)
        {
            string? last = null;
            var count = 0;
            foreach (var row in rows)
            {
                if (!Active(row)) continue;
                if (count > 0 && string.CompareOrdinal(last, row.BattleId) >= 0)
                {
                    count = -1;
                    break;
                }
                last = row.BattleId;
                count++;
            }
            if (count == rows.Length) return rows;
            if (count == 0) return [];
            if (count > 0)
            {
                var result = new FormationFront[count];
                var index = 0;
                foreach (var row in rows)
                    if (Active(row)) result[index++] = row;
                return result;
            }
        }
        var sorted = requests.Where(Active).DistinctBy(f => f.BattleId).ToArray();
        Array.Sort(sorted, static (a, b) => string.CompareOrdinal(a.BattleId, b.BattleId));
        return sorted;
    }

    internal DefenseState Plan(DefenseState force, IEnumerable<FormationFront> requests, SecurityState state, MovementDay day,
        IReadOnlySet<string>? closed = null)
    {
        bool Blocked(string region) => closed?.Contains(region) ?? day.Blocked(region);
        var previous = force.Operations;
        if (force.ActivePersonnel == 0)
            return previous == null && force.Command == null ? force : force with { Operations = null, Command = null };
        var fronts = PlanningFronts(requests);
        if (fronts.Length == 0 || force.Composition == null)
            return previous == null ? force : force with { Operations = null };

        var date = day.Date;
        var id = force.CountryId;
        if (previous != null && date.DayNumber - previous.Reviewed.DayNumber is >= 0 and < 7 &&
            previous.Orders.Length == fronts.Length && Current(previous.Orders))
            return force;

        var cycle = CampaignCommand.Review(force, fronts, state, date, scenario.EventSeed, scenario.Security);
        var service = IntelligenceCalendar.Service(state, id);
        var roster = ArmyFormations.For(force.Composition);
        var local = new Dictionary<string, int>(StringComparer.Ordinal);
        bool air = false, sea = false;
        foreach (var g in roster)
        {
            if (g.Branch == MilitaryBranch.Air && g.Personnel > 0) air = true;
            if (g.Branch == MilitaryBranch.Navy && g.Personnel > 0) sea = true;
            if (g.Branch != MilitaryBranch.Land || g.Movement != null ||
                g.Mission?.Lift is { Arrived: false } or { LandingBattle: null }) continue;
            var site = g.Mission?.Lift == null ? g.RegionId : g.Mission.RegionId;
            local[site] = checked(local.GetValueOrDefault(site) + g.Personnel);
        }
        var sources = new List<(string, double)>(fronts.Length + local.Count);
        var opponents = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in fronts)
        {
            if (!opponents.TryGetValue(f.Opponent!, out var estimate))
                opponents[f.Opponent!] = estimate = Confidence(service, f.Opponent!, date);
            var confidence = estimate / 100d;
            var observed = f.Condition == null ? 0 : f.Contact / (double)Math.Max(500, f.Condition.Engaged);
            var expected = Math.Clamp(observed, 0, 3) * confidence + (1 - confidence);
            sources.Add((f.RegionId, 35 * expected + 15 * (1 - confidence)));
        }
        foreach (var (site, people) in local)
            sources.Add((site, -Math.Min(14, people / 1800d)));

        using var influence = new PressureMap(routes.Network, sources, r => !Blocked(r) &&
            owners.TryGetValue(r, out var owner) && (owner == id || opponents.ContainsKey(owner)));
        Dictionary<string, WarMandate>? instructions = null;
        foreach (var war in state.Disputes)
        {
            if (war.Initiator != id || war.PeaceOn != null || war.WarSince == null ||
                WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true) is not { Limits: not null } member) continue;
            foreach (var b in war.Battles)
                if (b.ClosedOn == null) (instructions ??= [])[b.Id] = member;
        }
        var orders = new List<FrontOrder>(fronts.Length);
        var main = previous?.Orders.Where(o => o.Main).Select(o => o.Battle).ToHashSet();
        foreach (var f in fronts)
        {
            var home = day.Controllers.GetValueOrDefault(f.RegionId, owners[f.RegionId]) == id;
            var confidence = opponents[f.Opponent!];
            var pressure = (int)Math.Clamp(influence[f.RegionId], 0, 100);
            var blocked = Blocked(f.RegionId);
            var supply = blocked ? 0 : f.Condition?.Delivery ?? .65;
            var value = regions[f.RegionId].MonthlyOutputMillions / Math.Max(1d, regions[hubs[id]].MonthlyOutputMillions);
            var utility = 20 + 30 * f.Urgency + (f.AidRequested > 0 ? 9 : 0) + (home ? 24 : 0) + (f.Objective ? 36 : 0) + 10 * Math.Min(1, value)
                + (home ? .35 : -.15) * pressure + 16 * supply + 8 * f.Effort
                + (main?.Contains(f.BattleId) == true ? 6 : 0);
            var phase = Decompose(f, home, blocked, air, sea);
            if (instructions?.GetValueOrDefault(f.BattleId) is {} mandate)
            {
                var policy = mandate.Limits!.Directive;
                if (policy?.Priority == "secondary")
                {
                    if (f.Objective) utility -= 24;
                    if (f.RegionId == mandate.Secondary.Region) utility += 36;
                }
                if (policy?.Priority == "home") utility += home ? 26 : -12;
                if (policy?.Reinforce == "replace" && f.Reinforce || policy?.Reinforce == "expand" && f.ActiveDays < 10)
                    utility += 14;
                if (!home && (CampaignPolicy.Constrained(mandate) || CampaignPolicy.Outside(mandate, f.RegionId))) phase = mandate.Review?.Current.Action == "recover" ? "Resupply" : "Cover";
            }
            var plan = day.Theatre(force.Deployment, f.BattleId);
            foreach (var command in plan?.Commands ?? [])
            {
                if (command.MainBattle != f.BattleId) continue;
                utility += command.Objective == "Reinforce island" ? 14 : 8;
                if (command.Dispersion > .15 && !home && phase == "Advance" && !f.Objective) phase = "Cover";
                break;
            }
            if (plan?.Order is { } campaign)
            {
                if (campaign.Alternative == "Redirect" && f.Condition is { Routes: 0 }) utility *= .3;
                if (campaign.ExpectedArrivals > 0 && f.Condition is { Committed: > 0 })
                    utility *= 1 - .25 * Math.Min(1, campaign.ExpectedArrivals / (double)Math.Max(1, plan.Allocated));
                if (!home && phase == "Advance" && campaign.Phase == "Reorganize") phase = "Resupply";
            }
            if (cycle.Axis == f.BattleId)
            {
                utility += 14 * cycle.Headquarters - 22 * cycle.ExpectedLoss;
                if (!home && phase == "Advance" && (date < cycle.Execute ||
                    cycle.ExpectedLoss > .57 && f.Condition is { Delivery: < .55 })) phase = "Resupply";
            }
            if (cycle.Diversion == f.BattleId && date < cycle.Execute.AddDays(7) && !home && phase == "Advance")
            {
                phase = "Cover";
                utility *= .55;
            }
            if (home && !f.Objective && value < .18 && f.Condition is { Isolation: >= 12, Routes: > 0, Stress: > .7 })
                phase = "Withdraw";
            if (!home && phase == "Advance" && Draw(f.BattleId, date, "orders") < .12 * (1 - cycle.LocalCommand))
                phase = "Cover";
            if (!home && phase == "Advance" && f.Condition?.Report?.Decision is "Resupply" or "Reorganize")
                phase = "Resupply";
            if (force.Council is { } council)
            {
                var policy = council.Orders;
                if (home && policy.Protection == "population")
                    utility += 24 * Math.Min(1, regions[f.RegionId].Population / Math.Max(1d, regions[hubs[id]].Population));
                if (home && policy.Protection == "infrastructure") utility += 24 * Math.Min(1, value);
                if (!home && phase == "Advance" && GeneralStaff.Holding(council, date)) phase = "Cover";
                if (policy.Posture == "elastic" && f.Condition is { Routes: > 0, Stress: > .55 } &&
                    f.RegionId != hubs[id] && (!home || value < .45)) phase = "Withdraw";
                if (policy.Posture == "preserve" && f.Condition is { Delivery: < .35, Routes: > 0 } &&
                    !home) phase = "Withdraw";
                if (policy.Risk == "cautious" && !home && supply < .55 && phase == "Advance") phase = "Resupply";
                if (policy.Posture == "attrition" && f.Condition?.Ammunition < .45 && phase == "Advance") phase = "Resupply";
                if (!home) utility *= GeneralStaff.Tempo(council, date);
            }
            var expansion = phase == "Advance" && confidence >= 20 ? Expansion(f, influence) : null;
            orders.Add(new(f.BattleId, f.RegionId, false, phase == "Withdraw" ? 0 : (int)Math.Clamp(utility, 1, 100),
                confidence, pressure, phase, air && (pressure > 15 || f.Objective || !home), sea && f.Naval, 0, expansion));
        }
        // Distinct battle ids fully order equal priorities. No stable-sort
        // buffers are needed for countries with hundreds of assignments.
        orders.Sort(static (a, b) => a.Priority != b.Priority
            ? b.Priority.CompareTo(a.Priority) : string.CompareOrdinal(a.Battle, b.Battle));
        var sorted = CollectionsMarshal.AsSpan(orders);
        static double Weight(FrontOrder order, int index) => order.Priority * (index == 0 ? 1.45 : 1);
        double total = 0;
        for (int i = 0; i < sorted.Length; i++) total += Weight(sorted[i], i);
        total = Math.Max(1, total);
        var reserve = ReserveSearch.Choose(scenario.EventSeed, date, id, sorted, force.Stores?.Availability ?? 1);
        var approved = ImmutableArray.CreateBuilder<FrontOrder>(sorted.Length);
        for (int i = 0; i < sorted.Length; i++)
            approved.Add(sorted[i] with { Main = i == 0, Share = Weight(sorted[i], i) / total });
        return force with
        {
            Command = cycle,
            Operations = new(date, force.Council?.Orders.Reserve is { } keep ? keep / 100d :
                Math.Clamp(.5 * (reserve + cycle.Reserve), .25, .4), approved.MoveToImmutable())
        };

        bool Current(ImmutableArray<FrontOrder> prior)
        {
            foreach (var f in fronts)
            {
                if (f.Urgency >= .42 || f.AidRequested > 0) return false;
                var covered = false;
                foreach (var o in prior)
                {
                    if (o.Battle != f.BattleId || o.Region != f.RegionId) continue;
                    if (o.Phase != "Withdraw" &&
                        NeedsWithdrawal(f, day.Controllers.GetValueOrDefault(f.RegionId, owners[f.RegionId]) == id)) continue;
                    covered = true;
                    break;
                }
                if (!covered) return false;
            }
            return true;
        }

        string? Expansion(FormationFront front, PressureMap pressure)
        {
            string? best = null;
            var cost = 0d;
            foreach (var region in land[front.RegionId])
            {
                if (owners.GetValueOrDefault(region) != front.Opponent || Blocked(region) ||
                    day.Contested.Contains(region) || !BordersHome(region)) continue;
                var score = pressure[region] - (ports.Contains(region) || airfields.Contains(region) ? 5 : 0);
                var order = score.CompareTo(cost);
                if (best != null && (order > 0 || order == 0 && string.CompareOrdinal(region, best) >= 0)) continue;
                best = region;
                cost = score;
            }
            return best;
        }

        bool BordersHome(string region)
        {
            foreach (var neighbour in land[region])
                if (owners.GetValueOrDefault(neighbour) == id) return true;
            return false;
        }
    }

    internal static bool NeedsWithdrawal(FormationFront f, bool home) => !home && f.ActiveDays >= 14 &&
        f.Condition is { Routes: > 0, Rest: 0 } side && (side.Isolation >= 10 && side.Ammunition < .2 ||
            side.Delivery < .18 && side.Fatigue >= .8 && side.Fuel < .25);

    // Ordered HTN methods. Resolve the first unfinished prerequisite of the
    // theatre goal. Re-evaluation uses actual deliveries and support on site.
    internal static string Decompose(FormationFront front, bool home, bool blocked, bool air, bool navy)
    {
        string? Sustain() => NeedsWithdrawal(front, home) ? "Withdraw" :
            blocked || front.Condition is { Delivery: < .3 } or { Isolation: > 0 } ? "Resupply" : null;
        string? Assemble() => front.Condition is not { Committed: > 0 } ? "Deploy" :
            front.Condition is { Ammunition: < .45 } or { Fuel: < .4 } ? "Resupply" : null;
        string? Support() => front.ActiveDays < 14 && front.Condition is { } side &&
            (air && side.Aircraft == 0 || navy && front.Naval && side.Ships == 0) ? "Cover" : null;
        return Sustain() ?? Assemble() ?? (home ? "Defend" : Support() ?? "Advance");
    }
}
