namespace WorldSim.Core;

public static class EquipmentRoster
{
    public static IReadOnlyList<EquipmentInventoryEntry> ForRegion(IReadOnlyList<EquipmentInventoryEntry> inventory,
        MilitaryCompositionState composition, string regionId)
    {
        var national = inventory.ToLookup(item => item.Category);
        var personnel = composition.Presence.Where(item => item.Personnel > 0).ToLookup(item => item.Branch);
        var services = composition.Services.ToDictionary(item => item.Plan.Branch, item => item.Plan);
        var result = new List<EquipmentInventoryEntry>();
        foreach (var category in Enum.GetValues<EquipmentCategory>())
        {
            var branch = category switch
            {
                EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles => MilitaryBranch.Land,
                EquipmentCategory.Aircraft => MilitaryBranch.Air,
                _ => MilitaryBranch.Navy
            };
            var regions = personnel[branch].ToArray();
            if (!regions.Any(item => item.RegionId == regionId)) continue;

            var service = services.GetValueOrDefault(branch);
            var entries = national[category].DefaultIfEmpty(new(category, category switch
            {
                EquipmentCategory.Aircraft => service?.Aircraft,
                EquipmentCategory.Submarines => service?.Submarines,
                _ => null
            }, null));
            foreach (var entry in entries)
                result.Add(entry with { Count = entry.Count is { } count ? RegionalCount(count, regions, service?.Personnel, regionId) : null });
        }
        return result;
    }

    private static int RegionalCount(int count, MilitaryPresence[] regions, int? servicePersonnel, string regionId)
    {
        var personnel = regions.Sum(item => (long)item.Personnel);
        var total = Math.Max(personnel, servicePersonnel ?? 0);
        var shares = regions.GroupBy(item => item.RegionId)
            .Select(group => Share(group.Key, group.Sum(item => (long)item.Personnel))).ToList();
        if (total > personnel) shares.Add(Share(null, total - personnel));

        // Distribute indivisible units by largest remainder, including the unassigned share.
        var remaining = count - shares.Sum(item => item.Units);
        var share = shares.Single(item => item.Region == regionId);
        return share.Units + (shares.OrderByDescending(item => item.Remainder).ThenBy(item => item.Region is null)
            .ThenBy(item => item.Region, StringComparer.Ordinal).Take(remaining).Any(item => item.Region == regionId) ? 1 : 0);

        (string? Region, int Units, long Remainder) Share(string? region, long weight)
        {
            var product = count * weight;
            return (region, (int)(product / total), product % total);
        }
    }

    public static bool UsesFleetRegister(EquipmentCategory category) =>
        category is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines;

    public static IReadOnlyList<EquipmentInventoryEntry> At(SecurityDefinition rules, DefenseDefinition? force, DateOnly date)
    {
        if (force is null) return [];
        var fleet = (rules.NavalInventories ?? []).Where(item => item.CountryId == force.CountryId && item.EffectiveOn <= date)
            .MaxBy(item => item.EffectiveOn);
        var entries = (force.Equipment ?? []).ToDictionary(item => item.Category,
            item => new EquipmentInventoryEntry(item.Category, item.Count, item.Level));
        if (fleet is not null)
        {
            FleetEntry(EquipmentCategory.SurfaceShips, fleet.SurfaceFleet - fleet.AircraftCarriers);
            FleetEntry(EquipmentCategory.AircraftCarriers, fleet.AircraftCarriers);
            FleetEntry(EquipmentCategory.Submarines, fleet.Submarines);
        }
        foreach (var category in (rules.EquipmentInventories ?? []).Where(item => item.CountryId == force.CountryId &&
            item.EffectiveOn <= date).GroupBy(item => item.Category))
        {
            var observation = category.MaxBy(item => item.EffectiveOn)!;
            if (UsesFleetRegister(observation.Category))
            {
                if (entries.GetValueOrDefault(category.Key) is { } inventory)
                    entries[category.Key] = inventory with { Level = observation.Level, LevelSource = observation.Source };
                continue;
            }
            entries[category.Key] = new(observation.Category, observation.Count, observation.Level,
                observation.ObservedOn ?? observation.EffectiveOn, observation.Evidence, observation.Source);
        }
        var models = (rules.EquipmentModelInventories ?? [])
            .Where(item => item.CountryId == force.CountryId && item.EffectiveOn <= date)
            .GroupBy(item => item.Category)
            .ToDictionary(group => group.Key, group => group.GroupBy(item => item.Model, StringComparer.OrdinalIgnoreCase)
                .Select(model => model.MaxBy(item => item.EffectiveOn)!).OrderBy(item => item.Model, StringComparer.Ordinal).ToArray());
        var result = new List<EquipmentInventoryEntry>();
        foreach (var category in entries.Keys.Union(models.Keys).Order())
        {
            var aggregate = entries.GetValueOrDefault(category);
            if (!models.TryGetValue(category, out var variants))
            {
                result.Add(aggregate!);
                continue;
            }

            // Preserve a documented total without counting the named models twice.
            var detailedCount = variants.Sum(item => (long)item.Count);
            if (aggregate?.Count is { } total && total > detailedCount)
                result.Add(aggregate with { Count = (int)(total - detailedCount), Level = null, LevelSource = null });
            result.AddRange(variants.Select(item => new EquipmentInventoryEntry(category, item.Count, item.Level,
                item.ObservedOn ?? item.EffectiveOn, item.Evidence, item.Source, item.LevelSource, item.Model)));
        }
        return result;

        void FleetEntry(EquipmentCategory category, int? count)
        {
            var basis = entries.GetValueOrDefault(category);
            if (basis is null && count is null) return;
            var source = Uri.TryCreate(fleet.Source, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
                ? fleet.Source : null;
            entries[category] = new(category, count, basis?.Level, fleet.ObservedOn ?? fleet.EffectiveOn, fleet.Evidence, source);
        }
    }
}
