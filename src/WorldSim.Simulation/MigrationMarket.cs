using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class MigrationMarket(Scenario scenario, MigrationDefinition definition, IReadOnlyDictionary<string, int> indexes)
{
    private readonly Dictionary<string, long> _opening = scenario.Countries.SelectMany(item => item.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly MigrationRegion[] _regions = definition.Regions.Where(item => indexes.ContainsKey(item.RegionId)).ToArray();
    private readonly MigrationRoute[] _routes = definition.Routes
        .Where(item => indexes.ContainsKey(item.FromRegionId) && indexes.ContainsKey(item.ToRegionId))
        .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();

    public MigrationState Close(WorldState world, SecurityState? security, DateOnly month, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var change = DisplacementLedger.PresenceChanges(security, world.Migration);
        var guests = (security?.Displacement ?? []).ToLookup(item => item.HostRegionId);
        var residents = _regions.ToDictionary(item => item.RegionId,
            item => Math.Max(0, _opening[item.RegionId] + change.GetValueOrDefault(item.RegionId)), StringComparer.Ordinal);
        var available = _regions.ToDictionary(item => item.RegionId, item =>
        {
            var eligible = Math.Max(0, residents[item.RegionId] - guests[item.RegionId].Sum(guest => (long)guest.Away));
            return Math.Min(Math.Max(0, eligible - 1), (long)Math.Floor(eligible * item.MonthlyDepartureShare));
        }, StringComparer.Ordinal);
        var housing = _regions.ToDictionary(item => item.RegionId,
            item => Math.Max(0, item.HousingCapacity - residents[item.RegionId]), StringComparer.Ordinal);
        var admission = (definition.EntryRules ?? []).Where(item => item.From <= month && (item.Until is null || item.Until > month))
            .ToDictionary(item => item.CountryId, item => (long)item.MonthlyAdmissions, StringComparer.Ordinal);
        var ownership = (world.Security?.Administration ?? []).ToDictionary(item => item.RegionId,
            item => item.Sovereign ?? item.RecognizedTerritory, StringComparer.Ordinal);
        var exposure = (world.Security?.CivilianImpacts ?? []).ToDictionary(item => item.RegionId, item => item.LastExposure, StringComparer.Ordinal);
        var plans = _routes.Select(route =>
        {
            var origin = world.Regions[indexes[route.FromRegionId]];
            var target = world.Regions[indexes[route.ToRegionId]];
            var pay = (target.PurchasingPower - origin.PurchasingPower) / Math.Max(100, Math.Max(target.PurchasingPower, origin.PurchasingPower));
            var safety = exposure.GetValueOrDefault(origin.Id) - exposure.GetValueOrDefault(target.Id);
            var attractiveness = Math.Clamp(target.Employment - origin.Employment + pay * 0.25 + safety, 0, 1);
            var remainingCapacity = route.MonthlyCapacity - route.BaseMonthlyDemand;
            var requested = route.BaseMonthlyDemand + (int)Math.Floor(remainingCapacity * attractiveness);
            return new Offer(route, Owner(origin.Id), Owner(target.Id), requested, requested);
        }).ToArray();

        foreach (var group in plans.GroupBy(item => item.Route.FromRegionId))
            Limit(group, available[group.Key]);
        foreach (var group in plans.Where(item => item.FromCountry != item.ToCountry).GroupBy(item => item.ToCountry))
            if (admission.TryGetValue(group.Key, out var ceiling)) Limit(group, ceiling);
        foreach (var group in plans.GroupBy(item => item.Route.ToRegionId))
            Limit(group, housing[group.Key]);

        var flows = plans.Select(item =>
        {
            string? cause = null;
            if (item.Moved > 0)
            {
                const string type = "residential_migration";
                cause = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.Route.Id}");
                events.Add(new(cause, type, date, item.ToCountry, item.Route.ToRegionId, "Residents relocate",
                    FormattableString.Invariant($"{item.Moved:N0} residents moved from {item.Route.FromRegionId} to {item.Route.ToRegionId}."), null));
            }
            return new MigrationFlow(item.Route.Id, item.Route.FromRegionId, item.Route.ToRegionId,
                item.FromCountry, item.ToCountry, item.Requested, item.Moved, cause);
        }).ToImmutableArray();
        var previous = world.Migration?.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal) ?? [];
        var arrivals = flows.ToLookup(item => item.ToRegionId, StringComparer.Ordinal);
        var departures = flows.ToLookup(item => item.FromRegionId, StringComparer.Ordinal);
        var totals = _regions.Select(item =>
        {
            var inbound = arrivals[item.RegionId].Sum(flow => (long)flow.Moved);
            var outbound = departures[item.RegionId].Sum(flow => (long)flow.Moved);
            var old = previous.GetValueOrDefault(item.RegionId);
            return new RegionalMigration(item.RegionId, (old?.TotalArrivals ?? 0) + inbound,
                (old?.TotalDepartures ?? 0) + outbound, inbound, outbound);
        }).ToImmutableArray();
        return new(month, totals, flows);

        string Owner(string region) => ownership.GetValueOrDefault(region, _owners[region]);
    }

    private static void Limit(IEnumerable<Offer> items, long capacity)
    {
        var total = items.Sum(item => (long)item.Moved);
        if (total <= capacity) return;
        long allocated = 0;
        var shares = items.Select(item =>
        {
            var share = (decimal)item.Moved * capacity / total;
            item.Moved = (int)share;
            allocated += item.Moved;
            return (Item: item, Remainder: share - item.Moved);
        }).ToArray();
        foreach (var row in shares.OrderByDescending(row => row.Remainder).Take((int)(capacity - allocated)))
            row.Item.Moved++;
    }

    private sealed record Offer(MigrationRoute Route, string FromCountry, string ToCountry, int Requested, int Initial)
    {
        public int Moved { get; set; } = Initial;
    }
}
