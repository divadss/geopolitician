using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // Attribute each destroyed vehicle to its own country and battlefield.
    internal static Dictionary<(string Country, string Region), double> DestroyedCrews(
        SecurityState state)
    {
        var result = new Dictionary<(string, string), double>();
        if (state.BattleUpdates.IsDefaultOrEmpty) return result;
        foreach (var update in state.BattleUpdates)
        {
            if (update.Calculation == null || update.RegionId == null || update.Line is not { Unopposed: false } line) continue;
            foreach (var loss in (line.Left.Report?.Incidents ?? []).Concat(line.Right.Report?.Incidents ?? []))
            {
                var key = (loss.Country, update.RegionId);
                result[key] = result.GetValueOrDefault(key) + loss.CrewCases;
            }
        }
        return result;
    }
}
