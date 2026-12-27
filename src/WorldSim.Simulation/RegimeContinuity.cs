using System.Numerics;
using WorldSim.Core;

namespace WorldSim.Simulation;

// One bit per completed year, newest first. Only the two year-end levels
// matter. A short-lived government is still in the political event ledger.
internal static class RegimeContinuity
{
    internal const int Horizon = 20;
    private const uint Mask = (1u << Horizon) - 1;

    private static uint Older(uint shifts, int years) => years >= Horizon ? 0 : (shifts << years) & Mask;

    // Pre-window saves stored a total for the original historical sample.
    // Recover only known dates. Missing in-game years are never invented.
    internal static RegimeState Advance(RegimeState g, string id, DateOnly on)
    {
        if (g.Window is null)
        {
            var historical = g.PriorChanges > 0 ? RegimeLegacy.Before2000(id) : default;
            var known = BitOperations.PopCount(historical.Shifts) == g.PriorChanges ? historical.Shifts : 0;
            var shifts = Older(known, Math.Max(0, g.Reviewed.Year - RegimeLegacy.StartYear));
            g = g with
            {
                PriorYears = g.Since.Year > RegimeLegacy.StartYear || g.NewConstitution ? 0 : g.PriorYears,
                PriorChanges = BitOperations.PopCount(shifts),
                Window = new(shifts, g.Level)
            };
        }
        var years = on.Year - g.Reviewed.Year;
        if (years <= 0) return g;
        var last = g.Window.Value;
        var changed = g.Level != last.ClosingLevel && Comparable(last.ClosingLevel) && Comparable(g.Level);
        var next = Older(last.Shifts, years);
        // A gap in observation cannot identify the year of a transition.
        if (years == 1 && changed) next |= 1;
        return g with { Window = new(next, g.Level), PriorChanges = BitOperations.PopCount(next) };
    }

    private static bool Comparable(string level) => level is
        RegimeState.Closed or RegimeState.Restricted or RegimeState.Electoral or RegimeState.Liberal;

    internal static double Maturity(RegimeState g, DateOnly date) =>
        Math.Clamp((g.PriorYears + (date.DayNumber - g.Since.DayNumber) / 365.2425) / Horizon, 0, 1);

    // Prior turnover and a recent change both matter. The larger effect
    // of recency fades month by month. Unknown history conveys no shock.
    internal static double Contested(RegimeState g, DateOnly on)
    {
        if (g.Window is not { } last) return 1;
        var months = last.Shifts == 0 ? int.MaxValue :
            12 * BitOperations.TrailingZeroCount(last.Shifts) + on.Month - 1;
        if (last.ClosingLevel != g.Level && Comparable(last.ClosingLevel) && Comparable(g.Level))
            months = 0;
        var recent = Math.Clamp(1 - months / 96d, 0, 1);
        return .77 + .10 * Math.Min(3, g.PriorChanges) + .62 * recent;
    }

    // Time under the new civilian authority must survive a change in
    // electoral classification, but not a suspension of civilian control.
    internal static DateOnly? CivilianControl(RegimeState g, DateOnly on)
    {
        if (g.LastCoup is not { } last || g.Suspended || g.Military || last > on) return null;
        if (g.CivilianSince is { } start && start > last && start <= on) return start;
        return g.Since > last && g.Since <= on ? g.Since : null;
    }
}
