using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class IslandDefence
{
    // An inhabited, isolated transport hub has operational value even when
    // its small population does not materially change national output.
    internal static IEnumerable<(string Country, string Region)> Hubs(Scenario scenario)
    {
        var connected = (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.FleetOnly && !l.SeaCrossing)
            .SelectMany(l => new[] { l.From, l.To }).ToHashSet();
        var terminals = (scenario.CivilTransport?.Terminals ?? []).Where(t =>
            !t.SmallLanding && !t.Caspian && t.Mode is "port" or "airport").ToLookup(t => t.RegionId);
        foreach (var c in scenario.Countries.Where(c => c.Regions.Length > 1))
            foreach (var r in c.Regions.Where(r => r.Population >= 1000 && !connected.Contains(r.Id)))
                if (terminals[r.Id].Any(t => t.Mode == "airport" && t.MonthlyCapacity.Passengers >= 500) &&
                    (terminals[r.Id].Any(t => t.Mode == "port") || PopulationScope.Separate(c.Id, r.Id)))
                    yield return (c.Id, r.Id);
    }
}
