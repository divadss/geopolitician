using WorldSim.Core;

namespace WorldSim.Simulation;

public static class PlayerProtection
{
    public static bool National(WorldState world, string country) =>
        world.PlayerStates is { } ledger && (ledger.Protected(country) || ledger.Reserved(country));

    public static bool Territory(Scenario scenario, WorldState world, string region) =>
        Territories(scenario, world)?.Contains(region) == true;

    internal static HashSet<string>? Territories(Scenario scenario, WorldState world, bool includeReservations = true)
    {
        if (world.PlayerStates is not { } ledger) return null;
        var countries = ledger.States.Where(p => ledger.Protected(p.Id)).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var regions = scenario.Countries.Where(c => countries.Contains(c.Id)).SelectMany(c => c.Regions)
            .Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var a in world.Security?.Administration ?? [])
        {
            if (a.Sovereign != null) regions.Remove(a.RegionId);
            if (countries.Contains(a.Administrator) || countries.Contains(a.AccountingAuthority) ||
                a.Sovereign != null && countries.Contains(a.Sovereign)) regions.Add(a.RegionId);
        }
        foreach (var occupation in world.Security?.Occupations ?? [])
            if (countries.Contains(occupation.Controller) || countries.Contains(occupation.Sovereign))
                regions.Add(occupation.RegionId);
        foreach (var zone in world.Security?.ContestedControl ?? [])
            if (zone.Claims.Any(c => countries.Contains(c.CountryId))) regions.Add(zone.RegionId);
        if (includeReservations)
            foreach (var p in ledger.States)
                if (p.Status == "Preparing") regions.Add(p.Region);
        return regions;
    }

    // Rechecked by the engine on both a preview and the actual debit. A shared
    // currency rate or a service terminating in the state is also a direct target.
    internal static bool ProtectedRate(Scenario scenario, WorldState world, string currency) =>
        world.PlayerStates != null && scenario.Countries.Any(member => National(world, member.Id) &&
            (member.CurrencyId == currency || InterventionMarket.ImportedPolicyRate(scenario, world, member) == currency));

    public static bool Blocks(Scenario scenario, WorldState world, InterventionOrder order)
    {
        if (world.PlayerStates is not { } ledger) return false;
        if (ledger.Protected(order.Country) || order.Partner != null && National(world, order.Partner)) return true;
        if (order.Region == null && ledger.Reserved(order.Country)) return true;
        if (order.Metric == "interest")
        {
            var currency = scenario.Countries.FirstOrDefault(c => c.Id == order.Country)?.CurrencyId;
            if (currency != null && ProtectedRate(scenario, world, currency)) return true;
        }
        var regions = Territories(scenario, world)!;
        if (order.Region != null && regions.Contains(order.Region)) return true;
        if (order.Region == null && InterventionMarket.Catalog.GetValueOrDefault(order.Metric)?.Regional == true &&
            InterventionMarket.Territories(scenario, world).Any(x => x.Owner == order.Country && regions.Contains(x.Region.Id)))
            return true;
        if (order.Metric == "seats" && order.Target != null)
            foreach (var (i, route) in (scenario.Tourism?.Links ?? []).Index())
                if (order.Target == InterventionMarket.RouteKey(i, route)) return ProtectedRoute(regions, route);
        return false;
    }

    internal static bool ProtectedRoute(HashSet<string>? regions, PassengerLink route) =>
        regions != null && (regions.Contains(route.FromRegionId) || regions.Contains(route.ToRegionId) ||
            route.GatewayRegionId is { } gateway && regions.Contains(gateway) ||
            route.DepartureRegionId is { } departure && regions.Contains(departure) ||
            route.OperatorRegionId is { } carrier && regions.Contains(carrier));
}
