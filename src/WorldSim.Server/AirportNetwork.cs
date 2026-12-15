using WorldSim.Core;

namespace WorldSim.Server;

// Only fixed connections belong in the cached atlas. Traffic and available
// capacity come from the civil transport layer for the selected date.
internal sealed record AirportNetwork(string[] Connections, AirportTransfer[] Transfers)
{
    internal static Dictionary<string, AirportNetwork> For(Scenario scenario)
    {
        var airports = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "airport")
            .ToDictionary(t => t.RegionId, t => t.Id);
        var flights = new HashSet<(string Airport, string Other)>();
        var transfers = new HashSet<(string Airport, AirportTransfer Transfer)>();
        foreach (var link in scenario.Tourism?.Links ?? [])
        {
            if (link.Mode != "air" ||
                !airports.TryGetValue(link.DepartureRegionId ?? link.FromRegionId, out var from) ||
                !airports.TryGetValue(link.GatewayRegionId ?? link.ToRegionId, out var to)) continue;
            flights.Add((from, to));
            flights.Add((to, from));
            if (link.Access is { } access) transfers.Add((from, new(link.FromRegionId, access)));
            if (link.Transfer is { } transfer) transfers.Add((to, new(link.ToRegionId, transfer)));
        }
        var byAirport = flights.ToLookup(f => f.Airport, f => f.Other);
        var byRegion = transfers.ToLookup(t => t.Airport, t => t.Transfer);
        return airports.Values.ToDictionary(id => id, id => new AirportNetwork(
            [.. byAirport[id].Order(StringComparer.Ordinal)], [.. byRegion[id].OrderBy(t => t.Leg.Km)]));
    }
}

internal sealed record AirportTransfer(string RegionId, PassengerTransfer Leg);
