using WorldSim.Core;

namespace WorldSim.Application;

// A map inspection needs the opening strength and serviceable land equipment,
// not procurement orders, workshop history or units that have yet to arrive.
public sealed record DeployedUnit(string? Country, string? Formation, string? Home, GroundMobility? Mobility,
    double? Readiness, int Present, int Arrived, FieldPosition Position, IReadOnlyDictionary<string, int>? Equipment);

public sealed record DeployedSide(string Name, double Delivery, double Ammunition, double Fuel, int CutOffDays,
    IReadOnlyList<DeployedUnit> Units, string[]? SupplyRoute)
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
        return new(name, side.Delivery, side.Ammunition, side.Fuel, side.CutOffDays, units, side.SupplyRoute);
    }
}

// The administrator at the start of a counterattack may be the occupying
// army. Compare the local parties to sovereignty on the day of the report.
public sealed record FrontControl(ConflictSide? NonSovereign, bool Domestic, bool Limited)
{
    public static FrontControl From(WorldState world, string? openingOwner, DisputeState dispute,
        BattleState battle, FieldFront line)
    {
        if (dispute.DomesticOpposition != null) return new(ConflictSide.B, true, line.LimitedTheatre);
        var id = battle.RegionId;
        var owner = world.Security?.SovereignAt(id, line.On)
            ?? world.Security?.Occupations?.FirstOrDefault(r => r.RegionId == id && r.Since <= line.On)?.Sovereign
            ?? world.Constitution?.States.LastOrDefault(s => s.Since <= line.On && s.Regions.Contains(id))?.Id
            ?? openingOwner;
        var a = battle.LocalParties?.SideA ?? dispute.SideA;
        var b = battle.LocalParties?.SideB ?? dispute.SideB;
        ConflictSide? other = owner == a ? ConflictSide.B : owner == b ? ConflictSide.A : null;
        return new(other, false, line.LimitedTheatre);
    }
}

public sealed record FrontDeployment(string Id, DateOnly On, DateOnly OpenedOn, string Status, string Phase, double Bearing,
    double WidthKm, double Intensity, DeployedSide Left, DeployedSide Right, IReadOnlyList<ContactSector> Sectors,
    FrontControl Control, string CountryA, string? CountryB);
