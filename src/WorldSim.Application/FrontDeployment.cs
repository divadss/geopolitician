using WorldSim.Core;

namespace WorldSim.Application;

// A map inspection needs the opening strength and serviceable land equipment,
// not procurement orders, workshop history or units that have yet to arrive.
public sealed record DeployedUnit(string? Country, string? Formation, string? Home, GroundMobility? Mobility,
    double? Readiness, int Present, int Arrived, FieldPosition Position, IReadOnlyDictionary<string, int>? Equipment);

public sealed record DeployedSide(string Name, double Delivery, double Ammunition, double Fuel, int CutOffDays,
    IReadOnlyList<DeployedUnit> Units)
{
    public static DeployedSide From(string name, FieldForce side)
    {
        var units = new List<DeployedUnit>();
        if (side.Report is { } report)
        {
            var gear = new Dictionary<(string, string), Dictionary<string, int>>();
            foreach (var lot in report.Lots)
            {
                if (lot.Ready <= 0 || lot.Category == EquipmentCategory.Aircraft) continue;
                var key = (lot.Country, lot.Formation);
                if (!gear.TryGetValue(key, out var equipment)) gear[key] = equipment = new(StringComparer.Ordinal);
                equipment[lot.Role] = checked(equipment.GetValueOrDefault(lot.Role) + lot.Ready);
            }
            foreach (var u in report.Units)
            {
                if (u.Present <= 0 || u.Position is not { } position) continue;
                units.Add(new(u.Country, u.Formation, u.Home, u.Mobility, u.Readiness, u.Present, u.Arrived, position,
                    gear.GetValueOrDefault((u.Country, u.Formation))));
            }
            if (report.Unassigned is { } aggregate)
                units.Add(new(null, null, null, null, null, aggregate.Present, 0, aggregate, null));
        }
        return new(name, side.Delivery, side.Ammunition, side.Fuel, side.CutOffDays, units);
    }
}

public sealed record FrontDeployment(string Id, DateOnly On, DateOnly OpenedOn, string Status, string Phase, double Bearing,
    double WidthKm, double Intensity, DeployedSide Left, DeployedSide Right, IReadOnlyList<ContactSector> Sectors);
