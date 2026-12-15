using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalPorts
{
    internal sealed record Port(string Id, string Name, string RegionId, double Longitude, double Latitude, bool Landing = false);

    internal static Scenario AddSites(Scenario scenario, Dictionary<string, string> assignments,
        HistoricalInfrastructure atlas, Port[] islands)
    {
        var network = scenario.CivilTransport!;
        var regions = scenario.Countries.SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
        var terminals = network.Terminals.ToBuilder();
        var occupied = network.Terminals.Where(t => t.Mode == "port").Select(t => t.RegionId).ToHashSet();
        var ports = atlas.Sites.Where(s => s.Kind == "port").ToDictionary(s => s.Id);
        // Route keys contain regions. Use a single representative port per
        // region and retain the scenario's existing dedicated terminals.
        foreach (var group in assignments.GroupBy(p => p.Value))
        {
            var site = group.Select(p => ports[p.Key])
                .OrderByDescending(s => s.ContainerVesselCalls ?? 0)
                .ThenByDescending(s => s.CargoThroughput?.CargoTonnes ?? 0).First();
            Add(new(site.Id, site.Name, group.Key, site.Longitude, site.Latitude));
        }
        foreach (var port in islands) Add(port);
        return scenario with { CivilTransport = network with { Terminals = terminals.ToImmutable() } };

        void Add(Port port)
        {
            if (!regions.Contains(port.RegionId)) throw new InvalidDataException($"Unknown port region {port.RegionId}.");
            if (occupied.Add(port.RegionId))
                terminals.Add(new(port.Id, port.Name, "port", port.RegionId, port.Longitude, port.Latitude,
                    new(0, 0, 0), Estimated: true)
                { SmallLanding = port.Landing });
        }
    }
}
