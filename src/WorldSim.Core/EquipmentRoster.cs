namespace WorldSim.Core;

public static class EquipmentRoster
{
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
        return [.. entries.OrderBy(item => item.Key).Select(item => item.Value)];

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
