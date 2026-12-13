namespace WorldSim.Core;

/// <summary>Restricts the annual country series for counterfactual runs, preserving the opening year.</summary>
public static class ScenarioCalibration
{
    public static bool IsValid(string mode) => mode is "historical" or "free" or "no-migration" or "no-vitals";

    public static Scenario Apply(Scenario scenario, string mode)
    {
        if (!IsValid(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == "historical") return scenario;
        var start = scenario.Start.Year;
        return scenario with
        {
            Countries = [.. scenario.Countries.Select(c => c with
            {
                Historical = c.Historical?.Where(r => mode != "free" || r.Year <= start)
                    .Select(r => r.Year <= start ? r : mode == "no-migration"
                        ? r with { NetMigration = null }
                        : r with { BirthRate = null, DeathRate = null }).ToArray()
            })]
        };
    }
}
