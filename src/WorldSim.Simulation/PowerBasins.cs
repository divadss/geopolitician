using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // Each country's historical fleet already contains its share of Itaipu.
    // The treaty covers only surplus Paraguayan generation sold across the grid.
    private const double ItaipuMonthly = 3.2;

    private double Itaipu(Book b, WorldState world)
    {
        if (b.Id != "BRA" || !world.Countries.Any(c => c.Id == "PRY") ||
            !_paths[(4, b.Id)].Any(p => p.Supplier == "PRY" && p.Legs.Length == 1)) return 0;
        if (b.Old == null) return ItaipuMonthly;
        return b.Old.Contracts?.FirstOrDefault(c => c.Carrier == 4 && c.Supplier == "PRY" && c.Months > 1)?.Minimum ?? 0;
    }

    private void DispatchBasins(Book b, WorldState world, DateOnly month)
    {
        var plant = b.Plants[4];
        var available = Math.Max(0, plant.Capacity - plant.Offline);
        // Both entitlements see the same rainfall and catchment drought. Offline
        // turbines limit release, not inflow. Store water in energy equivalents.
        HydroBasin Balance(string name, double share, double peak, params string[] regions)
        {
            var old = b.Old?.Basins?.FirstOrDefault(x => x.Name == name);
            var dry = regions.Where(_regions.ContainsKey)
                .Select(id => world.Regions[_regions[id]].Community?.DroughtStress ?? 0).DefaultIfEmpty().Average();
            var noise = RandomEventCalendar.Sample(_scenario.EventSeed, month, "basin-water", name);
            var drought = Math.Clamp(.79 * (old?.Drought ?? 0) + .21 * dry + .17 * (.5 - noise), 0, 1);
            var normal = plant.Capacity * share;
            var season = Math.Cos(2 * Math.PI * (month.Month - peak) / 12);
            var opening = old?.Stored ?? 2 * normal;
            var inflow = normal * (1.04 + .30 * season + .22 * (noise - .5)) * (1 - .72 * drought);
            var conserve = Math.Clamp(.08 * (2 - opening / Math.Max(.001, normal)) + .38 * drought, 0, .42);
            var release = Math.Min(available * share * (1 - conserve), inflow + .60 * opening);
            var stored = Math.Clamp(opening + inflow - release, 0, 4 * normal);
            return new(name, opening, inflow, release, Math.Max(0, opening + inflow - release - stored), stored, drought);
        }

        var parana = Balance("Paraná", b.Id == "BRA" ? .63 : 1, 2, "BR-PR", "BR-SP", "BR-MS", "BR-GO");
        b.Basins = b.Id == "PRY" ? [parana] : [parana,
            Balance("São Francisco", .16, 1, "BR-MG", "BR-BA", "BR-PE"),
            Balance("Amazonas", .21, 5, "BR-AM", "BR-PA", "BR-RO")];
        b.Reservoir = b.Basins.Sum(x => x.Stored);
        b.Plants[4] = plant with { Output = b.Basins.Sum(x => x.Release) };
    }
}
