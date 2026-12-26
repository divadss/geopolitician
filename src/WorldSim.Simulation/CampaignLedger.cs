using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The observer gets only posted movements and completed deliveries. A
// campaign shared with a second dispute must not count its entire roster twice.
internal sealed class CampaignLedger(Scenario scenario)
{
    private readonly Dictionary<string, string> terminals = (scenario.CivilTransport?.Terminals ?? [])
        .ToDictionary(t => t.Id, t => t.RegionId);

    public ConflictHistory Record(DisputeState war, ConflictHistory history, ConflictHistory? yesterday,
        SecurityState state, Dictionary<string, DefenseState> forces, DateOnly date)
    {
        if (history.Operation is not { } op) return history;
        var battles = war.Battles.Select(b => b.Id).ToHashSet();
        var paths = ImmutableArray.CreateBuilder<SupplyPath>();
        var seen = new HashSet<(string, string, string, string)>();
        void Route(string id, string mode, IEnumerable<string> steps)
        {
            var route = steps.Distinct().ToImmutableArray();
            if (route.Length >= 2 && seen.Add((id, mode, route[0], route[^1]))) paths.Add(new(id, mode, route));
        }
        var records = ImmutableArray.CreateBuilder<DeploymentRecord>();
        foreach (var id in WarProduction.Participants(war).Order(StringComparer.Ordinal))
        {
            if (!forces.TryGetValue(id, out var force)) continue;
            var t = force.Deployment?.Theatres.FirstOrDefault(x => x.War == ForcePlanning.Key(war));
            int present = 0, transit = 0, queue = 0, cargo = 0;
            foreach (var g in force.Composition?.Formations ?? [])
            {
                if (g.Mission is not { } m || m.Lift?.Returning == true ||
                    !(battles.Contains(m.Lift?.LandingBattle ?? m.BattleId) ||
                    m.BattleId == war.Id || m.BattleId == war.ActiveWarId ||
                    m.Lift?.LandingBattle == null && war.Campaign?.Owns(m.BattleId) == true)) continue;
                if (m.Lift is { } lift)
                {
                    if (lift.Loaded > 0 && !lift.Equipped && terminals.TryGetValue(lift.Terminal, out var from))
                    {
                        var dest = lift.ReceivingTerminal != null ? terminals.GetValueOrDefault(lift.ReceivingTerminal) : m.RegionId;
                        if (dest != null) Route(id, lift.Mode, [from, dest]);
                    }
                    if (lift.Freight is { Remaining: > 0 } freight)
                    {
                        cargo += freight.Loaded;
                        if (freight.Loaded > 0 && terminals.TryGetValue(freight.Terminal, out var dock))
                            Route(id, "freight", [dock, terminals.GetValueOrDefault(freight.ReceivingTerminal ?? "", m.RegionId)]);
                    }
                    else if (!lift.Arrived) cargo += Math.Max(0, lift.Loaded - g.Personnel);
                    if (!lift.Arrived)
                    {
                        var moving = Math.Min(lift.Loaded, g.Personnel);
                        transit += moving;
                        queue += g.Personnel - moving;
                        continue;
                    }
                }
                if (g.Movement?.WaitingDays > 0) queue += g.Personnel;
                else if (g.Movement != null) transit += g.Personnel;
                else if (g.Branch == MilitaryBranch.Land) present += g.Personnel;
            }
            var supply = 0d;
            foreach (var shipment in state.FieldLogistics?.Shipments ?? [])
            {
                if (shipment.Country != id || !battles.Contains(shipment.Battle)) continue;
                supply += shipment.Load;
                Route(id, "land", shipment.Path.Append(war.Battles.First(b => b.Id == shipment.Battle).RegionId));
            }
            records.Add(new(id, present, transit, queue, t?.Constraint, force.Deployment?.MovementUsed ?? 0,
                force.Deployment?.MovementCapacity ?? 0, cargo, supply));
        }
        var deployed = records.Sum(r => r.Front);
        var month = new DateOnly(date.Year, date.Month, 1);
        var activity = op.Activity;
        if (activity.IsEmpty || activity[^1].Month != month) activity = activity.Add(new(month, 0, 0, 0));
        var last = activity[^1];
        var fronts = war.Battles.Count(b => b.Line?.On == date && !b.Line.Unopposed && b.Line.Sectors.Any(s => s.Hours > 0));
        activity = activity.SetItem(activity.Length - 1, new(month,
            last.Killed + Math.Max(0, history.ServiceDeaths - (yesterday?.ServiceDeaths ?? 0)),
            Math.Max(deployed, last.PeakDeployed), Math.Max(fronts, last.Fronts)));
        var events = op.Milestones;
        if (events.IsEmpty && war.WarSince is { } since) events = events.Add(new(since, "Opening", war.Initiator));
        if (history.FirstContact == date) events = events.Add(new(date, "Contact", null));
        if (op.Command?.Leader != yesterday?.Operation?.Command?.Leader)
            events = events.Add(new(date, "Command", op.Command?.Leader));
        if (op.Stage != yesterday?.Operation?.Stage && op.Stage != null) events = events.Add(new(date, "Stage", op.Stage));
        if (war.PeaceOn == date) events = events.Add(new(date, "Ended", null));
        if (events.Length > 64) events = events.RemoveRange(1, events.Length - 64);
        var aid = (state.WarRelations?.Missions ?? []).Where(m => m.Delivered && m.Arrival == date &&
            m.War == (war.ActiveWarId ?? war.Id)).ToArray();
        return history with
        {
            Operation = op with
            {
                SettlementBarrier = war.PeaceOn != null || history.LastContact == date ? null : op.SettlementBarrier,
                Deployed = deployed,
                EnRoute = records.Sum(r => r.Travelling),
                Waiting = records.Sum(r => r.Waiting),
                Deployments = records.ToImmutable(),
                Activity = activity,
                Milestones = events,
                Paths = paths.ToImmutable(),
                Volunteers = op.Volunteers + aid.Sum(m => m.Volunteers),
                DeliveredKits = op.DeliveredKits + aid.Sum(m => m.Kits)
            }
        };
    }
}
