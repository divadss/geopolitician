using WorldSim.Core;

namespace WorldSim.Simulation;

// Inputs are from the last published month. A service interruption cannot
// cause another one by reducing its own coverage in the current settlement.
internal static class RegionalDisruption
{
    internal static double Travel(RegionState region) => Math.Max(InfrastructureLedger.Transport(region), region.District is { } d &&
        (d.HealthBurden >= .30 || d.Damage >= .04)
            ? Math.Min(.8, d.HealthBurden + 3 * d.Damage) : 0);
}
