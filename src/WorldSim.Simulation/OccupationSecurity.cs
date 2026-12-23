using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class OccupationSecurity
{
    internal static int Required(RegionDefinition region, double resistance)
    {
        var patrols = Math.Sqrt(region.AreaKm2) * 3 + .0015 * region.Population;
        return (int)Math.Clamp(Math.Ceiling(patrols * (1 + 2 * resistance)), 20, 120000);
    }

    internal static int Present(DefenseState force, string region) =>
        (force.Composition?.Formations ?? []).Where(g => g.Branch == MilitaryBranch.Land &&
            g.Movement == null && (g.Mission?.Lift == null ? g.RegionId == region :
                g.Mission.RegionId == region && g.Mission.Lift is { Arrived: true, LandingBattle: not null }))
            .Sum(g => g.Personnel);

    internal static double Coverage(DefenseState force, RegionalOccupation zone, RegionDefinition region)
    {
        var supply = force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == region.Id)?.Coverage ??
            (force.DeploymentSupply == null ? 1 : .25);
        return Math.Min(1, (double)Present(force, region.Id) / Required(region, zone.Resistance)) *
            Math.Clamp(supply, 0, 1) * (zone.Disrupted ? .65 : 1);
    }

    internal static double Erosion(double prior, double share, double resistance) =>
        Math.Clamp(prior + ((.55 - share) * (1 + resistance) / 18), 0, 1);
}
