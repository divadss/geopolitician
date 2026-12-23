namespace WorldSim.Core;

internal static class EquipmentBreakdown
{
    public static IReadOnlyList<EquipmentTechGroup> Estimate(EquipmentInventoryEntry entry, EquipmentEstimate? baseline)
    {
        var total = entry.Count!.Value;
        var center = entry.Level ?? baseline?.TechBaseline ?? 50;
        var newer = 10 + center / 5;
        var older = 60 - center / 3;
        var weights = new[] { older, 100 - older - newer, newer };
        var levels = new[] { Math.Max(0, center - 18), center, Math.Min(100, center + 15) };
        return Types(entry.Category, total, baseline).Where(type => type.Count > 0).SelectMany(type =>
            Split(type.Count, weights).Zip(levels)
                .Where(group => group.First > 0)
                .GroupBy(group => group.Second)
                .Select(group => new EquipmentTechGroup(type.Type, group.Sum(part => part.First), group.Key)))
            .ToArray();
    }

    private static IEnumerable<(EquipmentType Type, int Count)> Types(EquipmentCategory category, int total,
        EquipmentEstimate? baseline) => category switch
        {
            EquipmentCategory.Tanks when baseline?.Ground is { } t && t.Main + t.Light > 0 =>
                Allocate(total, (EquipmentType.MainBattleTanks, t.Main), (EquipmentType.LightTanks, t.Light)),
            EquipmentCategory.ArmoredVehicles when baseline?.Ground is { } v && v.Fighting + v.Personnel + v.Scout > 0 =>
                Allocate(total, (EquipmentType.InfantryFightingVehicles, v.Fighting),
                    (EquipmentType.ArmoredPersonnelCarriers, v.Personnel), (EquipmentType.ArmoredReconnaissanceVehicles, v.Scout)),
            EquipmentCategory.Artillery when baseline?.Ground is { } g && g.Towed + g.SelfPropelled + g.Rocket > 0 =>
                Allocate(total, (EquipmentType.TowedArtillery, g.Towed),
                    (EquipmentType.SelfPropelledArtillery, g.SelfPropelled), (EquipmentType.RocketArtillery, g.Rocket)),
            EquipmentCategory.Tanks => Allocate(total, (EquipmentType.MainBattleTanks, 90), (EquipmentType.LightTanks, 10)),
            EquipmentCategory.ArmoredVehicles => Allocate(total, (EquipmentType.InfantryFightingVehicles, 30),
                (EquipmentType.ArmoredPersonnelCarriers, 55), (EquipmentType.ArmoredReconnaissanceVehicles, 15)),
            EquipmentCategory.Artillery => Allocate(total, (EquipmentType.TowedArtillery, 60),
                (EquipmentType.SelfPropelledArtillery, 30), (EquipmentType.RocketArtillery, 10)),
            EquipmentCategory.Aircraft when baseline?.Airframes is { Total: > 0 } mix => mix.Allocate(total),
            EquipmentCategory.Aircraft => Aircraft(total, baseline),
            EquipmentCategory.SurfaceShips => SurfaceShips(total, baseline),
            EquipmentCategory.AircraftCarriers => [(EquipmentType.AircraftCarriers, total)],
            EquipmentCategory.Submarines => [(EquipmentType.Submarines, total)],
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };

    private static IEnumerable<(EquipmentType Type, int Count)> Aircraft(int total, EquipmentEstimate? baseline)
    {
        var helicopters = baseline is { Aircraft: > 0 } ? Scale(total, baseline.AttackHelicopters, baseline.Aircraft) :
            Scale(total, 10, 100);
        var combat = baseline is { Aircraft: > 0 } ? Scale(total, baseline.CombatAircraft, baseline.Aircraft) :
            Scale(total, 50, 100);
        combat = Math.Min(combat, total - helicopters);
        var bombers = Scale(combat, baseline?.BomberShare ?? 15, 100);
        yield return (EquipmentType.Bombers, bombers);
        yield return (EquipmentType.Fighters, combat - bombers);
        foreach (var support in Allocate(total - combat - helicopters, (EquipmentType.TransportAircraft, 48),
            (EquipmentType.TrainerAircraft, 42), (EquipmentType.ReconnaissanceAircraft, 10)))
            yield return support;
        yield return (EquipmentType.AttackHelicopters, helicopters);
    }

    private static (EquipmentType Type, int Count)[] SurfaceShips(int total, EquipmentEstimate? baseline)
    {
        var combatants = baseline is { } data && data.SurfaceFleet > data.AircraftCarriers
            ? Scale(total, data.Warships - data.AircraftCarriers, data.SurfaceFleet - data.AircraftCarriers)
            : Scale(total, 50, 100);
        return [(EquipmentType.SurfaceCombatants, combatants), (EquipmentType.PatrolAndSupportShips, total - combatants)];
    }

    private static int Scale(int total, int part, int whole) => (int)(((long)total * part + whole / 2) / whole);

    private static IEnumerable<(EquipmentType Type, int Count)> Allocate(int total, params (EquipmentType Type, int Weight)[] types) =>
        types.Zip(Split(total, types.Select(item => item.Weight).ToArray()), (item, count) => (item.Type, count));

    internal static int[] Portion(int total, int[] weights, bool remainder)
    {
        var sum = weights.Sum();
        if (total == sum) return remainder ? new int[weights.Length] : weights;
        if (sum == 0)
        {
            weights[0] = total;
            return weights;
        }
        var part = Split(total, weights);
        return remainder ? weights.Zip(part, (n, used) => n - used).ToArray() : part;
    }

    internal static int[] Split(int total, IReadOnlyList<int> weights)
    {
        var sum = weights.Sum();
        var products = weights.Select(weight => (long)total * weight).ToArray();
        var counts = products.Select(product => (int)(product / sum)).ToArray();
        foreach (var index in Enumerable.Range(0, counts.Length)
            .OrderByDescending(index => products[index] % sum).Take(total - counts.Sum()))
            counts[index]++;
        return counts;
    }
}
