using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalAirTraffic
{
    internal sealed record Catalog(int Year, CivilTerminal[] Terminals, PassengerLink[] Links);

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
