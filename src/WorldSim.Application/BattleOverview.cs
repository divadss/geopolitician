using WorldSim.Core;

namespace WorldSim.Application;

// The theatre view only needs the outcome and the last observed line. A quiet
// report can carry an older line, so its date is independent of the report date.
public readonly record struct BattleOverview(string Status, double Score, DateOnly? On, string? Phase,
    double? Disputed, double? Supply, bool Contact)
{
    public static BattleOverview Opening => new("Active", 0, null, null, null, null, false);

    public static BattleOverview From(BattleDay? day) =>
        day == null ? Opening : From(day.Status, day.Score, day.Line);

    public static BattleOverview From(BattleState state) => From(state.Status, state.Score, state.Line);

    private static BattleOverview From(string status, double score, FieldFront? line) =>
        new(status, score, line?.On, line?.Phase, line?.Disputed,
            line == null || line.Unopposed ? null : Math.Min(line.Left.Delivery, line.Right.Delivery),
            line != null && line.FoughtOn(line.On));

    public bool FoughtOn(DateOnly date) => Contact && On == date;
}
