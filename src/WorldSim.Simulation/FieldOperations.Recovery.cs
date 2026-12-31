using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Transfer the last observed hazard just once. Reopening a front consumes
    // this balance, so that old battle reports cannot restore cleared mines.
    internal static SecurityState ClearMines(SecurityState state, DateOnly date)
    {
        if (state.Clearance == null && !state.Disputes.Any(w => w.PeaceOn == date ||
            w.Battles.Any(b => b.ClosedOn == date && b.Line != null))) return state;
        var hazards = (state.Clearance ?? []).ToDictionary(x => x.Region);
        foreach (var war in state.Disputes)
            foreach (var b in war.Battles)
                if ((b.ClosedOn == date || b.ClosedOn == null && war.PeaceOn == date) &&
                    b.Line is { Mines: > 0 } line)
                    hazards[b.RegionId] = new(b.RegionId, date, Math.Max(line.Mines, hazards.GetValueOrDefault(b.RegionId)?.Hazard ?? 0));
        foreach (var war in state.Disputes)
            if (war.PeaceOn == null)
                foreach (var b in war.Battles)
                    if (b.ClosedOn == null && b.Line?.On == date) hazards.Remove(b.RegionId);
        if (date.Day == 1)
            foreach (var h in hazards.Values.ToArray())
            {
                if (h.On >= date || state.Disputes.Any(w => w.PeaceOn == null && w.Battles.Any(b =>
                    b.ClosedOn == null && b.RegionId == h.Region))) continue;
                var occupation = state.Occupations?.FirstOrDefault(o => o.RegionId == h.Region);
                var rate = occupation == null ? .02 : occupation.Disrupted ? .004 : .014 * (1 - .5 * occupation.Resistance);
                var remaining = h.Hazard - rate * Math.Min(1, (date.DayNumber - h.On.DayNumber) / 30d);
                if (remaining <= 0) hazards.Remove(h.Region);
                else hazards[h.Region] = h with { On = date, Hazard = remaining };
            }
        return state with { Clearance = hazards.Count == 0 ? null : [.. hazards.Values.OrderBy(x => x.Region, StringComparer.Ordinal)] };
    }

    internal static Dictionary<string, double> CollectionLoss(SecurityState? security)
    {
        var loss = new Dictionary<string, double>();
        if (security == null) return loss;
        foreach (var war in security.Disputes)
            if (war.PeaceOn == null)
                foreach (var b in war.Battles)
                    if (b.ClosedOn == null && b.Line is { } line)
                    {
                        var homeA = b.Administrator == (b.LocalParties?.SideA ?? war.SideA);
                        var displaced = homeA ? line.PopulationB : line.PopulationA;
                        loss[b.RegionId] = Math.Max(loss.GetValueOrDefault(b.RegionId), .4 * displaced +
                            .25 * (homeA ? line.InfrastructureB : line.InfrastructureA) + .2 * line.Disputed);
                    }
        foreach (var o in security.Occupations ?? [])
            loss[o.RegionId] = o.Disrupted ? .85 : .65 + .2 * o.Resistance;
        return loss;
    }
}
