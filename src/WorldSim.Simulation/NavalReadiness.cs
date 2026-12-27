using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class NavalReadiness
{
    private static readonly int SupportCrew = EquipmentMarket.Offers.First(o => o.Type == EquipmentType.PatrolAndSupportShips).CrewPerUnit;

    // The branch plan includes carriers. The two damage ledgers are disjoint.
    // Repairs and resting crews limit operations but do not erase stocks ashore.
    internal static int SurfaceHulls(DefenseState force, DateOnly date, bool operational)
    {
        if (force.Composition is not { } roster) return 0;
        var hulls = 0;
        foreach (var service in roster.Services)
            if (service.Plan.Branch == MilitaryBranch.Navy) hulls += service.Plan.SurfaceFleet ?? 0;
        foreach (var row in force.FieldInventory ?? [])
        {
            if (row.On > date || row.Category is not (EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers)) continue;
            foreach (var lot in row.Workshops ?? []) hulls += lot.Captured;
            hulls -= Unavailable(row, date, operational);
        }
        hulls = Math.Max(0, hulls);
        // A plan gives no hull classes. Even the smallest support ship needs
        // its complement. Firing and escort orders apply the combatant minimum.
        if (operational && hulls > 0) hulls = Math.Min(hulls, Sailors(null) / SupportCrew);
        foreach (var purchase in force.EquipmentPurchases ?? [])
        {
            if (purchase.Status != ProcurementStatus.Delivered || purchase.SettledOn is not { } settled || settled > date ||
                EquipmentRoster.CategoryOf(purchase.Type) is not (EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers)) continue;
            var ready = Math.Max(0, purchase.Quantity - Unavailable(purchase.FieldLoss, date, operational));
            if (operational) ready = purchase.CrewPerUnit > 0 ? Math.Min(ready, Sailors(purchase.Id) / purchase.CrewPerUnit) : 0;
            hulls += ready;
        }
        return hulls;

        int Sailors(Guid? purchase)
        {
            var crew = 0;
            foreach (var g in ArmyFormations.For(roster))
                if (g.EquipmentPurchaseId == purchase && StrikeOperations.ReadySailors(g, date)) crew += g.Personnel;
            return crew;
        }
    }

    private static int Unavailable(FieldInventory? row, DateOnly date, bool operational) =>
        row != null && row.On <= date ? Math.Max(0, row.Destroyed + row.Abandoned - row.Replaced)
            + (operational ? row.InRepair : 0) : 0;

    internal static int CombatCrew(DefenseState force, ArmyFormation group, DateOnly date)
    {
        if (!StrikeOperations.ReadySailors(group, date)) return 0;
        if (group.EquipmentPurchaseId is not { } id) return group.Personnel;
        foreach (var order in force.EquipmentPurchases ?? [])
            if (order.Id == id && order.Type == EquipmentType.SurfaceCombatants && order.CrewPerUnit > 0 &&
                order.Status == ProcurementStatus.Delivered && order.SettledOn <= date)
                return StrikeOperations.CombatantCrew * Math.Min(group.Personnel / order.CrewPerUnit,
                    Math.Max(0, order.Quantity - Unavailable(order.FieldLoss, date, true)));
        return 0;
    }
}
