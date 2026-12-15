using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalAirTraffic
{
    internal sealed record Catalog(int Year, CivilTerminal[] Terminals, PassengerLink[] Links);

    internal static Scenario AddSites(Scenario scenario, Dictionary<string, string> assignments, HistoricalInfrastructure atlas)
    {
        var transport = scenario.CivilTransport!;
        var occupied = transport.Terminals.Where(t => t.Mode == "airport").Select(t => t.RegionId).ToHashSet();
        var sites = atlas.Sites.Where(s => s.Kind == "airport").ToDictionary(s => s.Id);
        var regions = scenario.Countries.SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
        if (assignments.Any(p => !sites.ContainsKey(p.Key) || !regions.Contains(p.Value)))
            throw new InvalidDataException("Unknown airport or region in the transport atlas.");
        // The network has one passenger terminal per region. Preserve the explicitly
        // calibrated airports and use the largest recorded site elsewhere.
        static long Volume(HistoricalTransportSite s) => s.Traffic?.Passengers ??
            (s.Traffic?.PassengerBoardings * 2L) ?? s.Traffic?.InternationalPassengers ?? 0;
        var terminals = transport.Terminals.ToBuilder();
        foreach (var group in assignments.GroupBy(p => p.Value))
        {
            if (occupied.Contains(group.Key)) continue;
            var site = group.Select(p => sites[p.Key]).MaxBy(Volume)!;
            var capacity = Math.Round(Volume(site) * 1.25 / 12);
            terminals.Add(new(site.Id, site.Name, "airport", group.Key, site.Longitude, site.Latitude,
                new(capacity, 0, 0), Estimated: true));
        }
        return scenario with { CivilTransport = transport with { Terminals = terminals.ToImmutable() } };
    }

    public static Scenario Apply(Scenario scenario, Catalog catalog)
    {
        if (catalog.Year != scenario.Start.Year || scenario.CivilTransport is not { } transport ||
            scenario.Tourism is not { } tourism || catalog.Terminals is not { Length: > 0 } ||
            catalog.Links is not { Length: > 0 })
            throw new InvalidDataException("Opening air traffic requires the matching year, airports and passenger routes.");

        // Bind both ends before WorldCalibration supplies estimated airports and other routes.
        var airports = transport.Terminals.Where(t => t.Mode == "airport").Select(t => t.RegionId).ToHashSet();
        foreach (var terminal in catalog.Terminals)
        {
            if (terminal is not { Mode: "airport", MonthlyCapacity: { Passengers: > 0, Energy: 0, Food: 0 } } ||
                !airports.Add(terminal.RegionId))
                throw new InvalidDataException("Opening air traffic requires one passenger airport per new region.");
        }

        var routes = tourism.Links.Select(l => (l.FromRegionId, l.ToRegionId)).ToHashSet();
        foreach (var link in catalog.Links)
        {
            if (link is not { Mode: "air", FareUsd: > 0 } || !airports.Contains(link.FromRegionId) ||
                !airports.Contains(link.ToRegionId) || !routes.Add((link.FromRegionId, link.ToRegionId)))
                throw new InvalidDataException("Opening air routes must connect two known airports once per direction.");
        }
        return scenario with
        {
            CivilTransport = transport with { Terminals = [.. transport.Terminals, .. catalog.Terminals] },
            Tourism = tourism with { Links = [.. tourism.Links, .. catalog.Links] }
        };
    }
}
