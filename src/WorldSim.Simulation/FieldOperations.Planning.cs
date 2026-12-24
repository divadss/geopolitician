using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // One map per observer. Only known combat contacts, activity briefs and
    // friendly positions are inputs. Never consult another government's roster.
    internal static Dictionary<string, double> Influence(IEnumerable<(string Region, double Value)> sources,
        Func<string, IEnumerable<string>> neighbours, Func<string, bool> passable)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        var queue = new Queue<(string Id, int Depth)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (region, value) in sources)
        {
            seen.Clear();
            seen.Add(region);
            queue.Enqueue((region, 0));
            while (queue.TryDequeue(out var cell))
            {
                result[cell.Id] = result.GetValueOrDefault(cell.Id) + value * Math.Pow(.42, cell.Depth);
                if (cell.Depth == 2) continue;
                foreach (var next in neighbours(cell.Id))
                    if (seen.Add(next) && passable(next)) queue.Enqueue((next, cell.Depth + 1));
            }
        }
        return result;
    }

    internal static int Confidence(IntelligenceService? service, string enemy, DateOnly date)
    {
        if (service == null) return 0;
        var evidence = service.Reports.Where(r => r.Subject == enemy && r.On <= date)
            .Select(r => r.Confidence * Math.Max(0, 1 - (date.DayNumber - r.On.DayNumber) / 60d))
            .DefaultIfEmpty().Max();
        return (int)Math.Clamp(.45 * service.Quality + .55 * evidence, 0, 100);
    }

    internal DefenseState Plan(DefenseState force, IEnumerable<FormationFront> requests, SecurityState state, MovementDay day,
        IReadOnlySet<string>? closed = null)
    {
        bool Blocked(string region) => closed?.Contains(region) ?? day.Blocked(region);
        var previous = force.Operations;
        var fronts = requests.Where(f => f.Opponent != null && !f.Limited && f.Commitment > 0)
            .DistinctBy(f => f.BattleId).OrderBy(f => f.BattleId, StringComparer.Ordinal).ToArray();
        if (fronts.Length == 0 || force.Composition == null)
            return previous == null ? force : force with { Operations = null };

        var date = day.Date;
        var id = force.CountryId;
        if (previous != null && date.DayNumber - previous.Reviewed.DayNumber is >= 0 and < 7 &&
            !fronts.Any(f => f.Urgency >= .42 || f.AidRequested > 0) && previous.Orders.Length == fronts.Length && fronts.All(f => previous.Orders.Any(o =>
                o.Battle == f.BattleId && o.Region == f.RegionId && (o.Phase == "Withdraw" || !Withdraw(f)))))
            return force;

        var cycle = CampaignCommand.Review(force, fronts, state, date, scenario.EventSeed, scenario.Security);
        var service = state.Intelligence?.FirstOrDefault(s => s.CountryId == id);
        var roster = ArmyFormations.For(force.Composition);
        var sources = new List<(string, double)>();
        foreach (var f in fronts)
        {
            var confidence = Confidence(service, f.Opponent!, date) / 100d;
            var observed = f.Condition == null ? 0 : f.Contact / (double)Math.Max(500, f.Condition.Engaged);
            var expected = Math.Clamp(observed, 0, 3) * confidence + (1 - confidence);
            sources.Add((f.RegionId, 35 * expected + 15 * (1 - confidence)));
        }
        foreach (var local in roster.Where(g => g.Branch == MilitaryBranch.Land && g.Movement == null &&
            g.Mission?.Lift is not { Arrived: false } && g.Mission?.Lift is not { LandingBattle: null })
            .GroupBy(g => g.Mission?.Lift == null ? g.RegionId : g.Mission.RegionId))
            sources.Add((local.Key, -Math.Min(14, local.Sum(g => g.Personnel) / 1800d)));

        var influence = Influence(sources, r => land[r], r => !Blocked(r) &&
            (owners.GetValueOrDefault(r) == id || fronts.Any(f => f.Opponent == owners.GetValueOrDefault(r))));
        var orders = new List<FrontOrder>();
        var air = roster.Any(g => g.Branch == MilitaryBranch.Air && g.Personnel > 0);
        var sea = roster.Any(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0);
        foreach (var f in fronts)
        {
            var home = day.Controllers.GetValueOrDefault(f.RegionId, owners[f.RegionId]) == id;
            var confidence = Confidence(service, f.Opponent!, date);
            var pressure = (int)Math.Clamp(influence.GetValueOrDefault(f.RegionId), 0, 100);
            var supply = Blocked(f.RegionId) ? 0 : f.Condition?.Delivery ?? .65;
            var value = regions[f.RegionId].MonthlyOutputMillions / Math.Max(1d, regions[hubs[id]].MonthlyOutputMillions);
            var utility = 20 + 30 * f.Urgency + (f.AidRequested > 0 ? 9 : 0) + (home ? 24 : 0) + (f.Objective ? 36 : 0) + 10 * Math.Min(1, value)
                + (home ? .35 : -.15) * pressure + 16 * supply + 8 * f.Effort
                + (previous?.Orders.Any(o => o.Battle == f.BattleId && o.Main) == true ? 6 : 0);
            var phase = Decompose(f, home, Blocked(f.RegionId), air, sea);
            var plan = force.Deployment?.Theatres.FirstOrDefault(t => t.Sectors.Any(s => s.Battle == f.BattleId));
            if (plan?.Commands?.FirstOrDefault(c => c.MainBattle == f.BattleId) is { } command)
            {
                utility += command.Objective == "Reinforce island" ? 14 : 8;
                if (command.Dispersion > .15 && !home && phase == "Advance" && !f.Objective) phase = "Cover";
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
            var expansion = phase == "Advance" && confidence >= 20
                ? land[f.RegionId].Where(r => owners.GetValueOrDefault(r) == f.Opponent &&
                    !Blocked(r) && !day.Contested.Contains(r) && land[r].Any(n => owners.GetValueOrDefault(n) == id))
                    .OrderBy(r => influence.GetValueOrDefault(r) - (ports.Contains(r) || airfields.Contains(r) ? 5 : 0))
                    .ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault() : null;
            orders.Add(new(f.BattleId, f.RegionId, false, phase == "Withdraw" ? 0 : (int)Math.Clamp(utility, 1, 100),
                confidence, pressure, phase, air && (pressure > 15 || f.Objective || !home), sea && f.Naval, 0, expansion));
        }
        var sorted = orders.OrderByDescending(o => o.Priority).ThenBy(o => o.Battle, StringComparer.Ordinal).ToArray();
        double Weight(FrontOrder o) => o.Priority * (o == sorted[0] ? 1.45 : 1);
        var total = Math.Max(1, sorted.Sum(Weight));
        var reserve = ReserveSearch.Choose(scenario.EventSeed, date, id, sorted, force.Stores?.Availability ?? 1);
        return force with
        {
            Command = cycle,
            Operations = new(date, Math.Clamp(.5 * (reserve + cycle.Reserve), .25, .4), [.. sorted.Select((o, i) => o with { Main = i == 0, Share = Weight(o) / total })])
        };

        bool Withdraw(FormationFront f) => NeedsWithdrawal(f, day.Controllers.GetValueOrDefault(f.RegionId, owners[f.RegionId]) == id);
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
