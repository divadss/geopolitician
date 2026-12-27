using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Application;

// The graph and the equipment ledger use changes over time. Only the day
// selected for inspection needs individual formations and equipment lots.
public sealed record BattleTimelineEntry(DateOnly Date, string Status, double Score, string Decision, FrontTrend? Line)
{
    public static BattleTimelineEntry From(BattleDay day) =>
        new(day.Date, day.Status, day.Score, day.Decision, day.Line is { } line
            ? new(line.On, line.Phase, line.ControlA, line.ControlB, FlankTrend.From(line.Left), FlankTrend.From(line.Right))
            : null);
}

public sealed record FrontTrend(DateOnly On, string Phase, double ControlA, double ControlB,
    FlankTrend Left, FlankTrend Right);

public sealed record FlankTrend(int CutOffDays, double Delivery, int Rest, double Fatigue, string? Posture,
    FieldChanges? Report)
{
    internal static FlankTrend From(FieldForce side) =>
        new(side.CutOffDays, side.Delivery, side.Rest, side.Fatigue, side.Posture,
            side.Report is { } report ? FieldChanges.From(report) : null);
}

public readonly record struct FieldArrivals(string Country, long Arrived);

public sealed record FieldChanges(ImmutableArray<FieldIncident> Incidents, FieldArrivals[] Units, FieldArrivals[] Lots)
{
    internal static FieldChanges From(FieldReport report) =>
        new(report.Incidents, Totals(report.Units, unit => unit.Country, unit => unit.Arrived),
            Totals(report.Lots, lot => lot.Country, lot => lot.Arrived));

    // Keep the first occurrence of every country, even if its first lot
    // brought nothing in today. This is the order used in the arrival log.
    private static FieldArrivals[] Totals<T>(ImmutableArray<T> rows, Func<T, string> country, Func<T, int> arrived)
    {
        if (rows.IsEmpty) return [];
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var id = country(row);
            totals[id] = totals.GetValueOrDefault(id) + arrived(row);
        }
        return [.. totals.Select(pair => new FieldArrivals(pair.Key, pair.Value))];
    }
}
