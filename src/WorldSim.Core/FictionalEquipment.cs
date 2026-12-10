namespace WorldSim.Core;

public static class FictionalEquipment
{
    public static bool UsesFleetRegister(EquipmentCategory category) =>
        category is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines;

    public static IReadOnlyList<GameEquipment> At(DefenseDefinition? force, IReadOnlyList<NavalInventory> inventories, DateOnly date)
    {
        if (force?.Equipment is not { IsDefaultOrEmpty: false } equipment) return [];
        var fleet = inventories.Where(item => item.CountryId == force.CountryId && item.EffectiveOn <= date)
            .MaxBy(item => item.EffectiveOn);
        return [.. equipment.Select(item => item.Count is not null ? item : item with
        {
            Count = item.Category switch
            {
                EquipmentCategory.SurfaceShips => fleet?.SurfaceFleet - fleet?.AircraftCarriers,
                EquipmentCategory.AircraftCarriers => fleet?.AircraftCarriers,
                EquipmentCategory.Submarines => fleet?.Submarines,
                _ => null
            }
        })];
    }
}
