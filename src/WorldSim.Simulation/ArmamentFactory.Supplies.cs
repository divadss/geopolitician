using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ArmamentFactory
{
    private void Supplies(Work b, DateOnly on)
    {
        var force = b.Force;
        var old = force.Armaments ?? new(on, [], [], [], [], [], 0, 0, 0, 0);
        var stock = StrikeOperations.Stock(force, on);
        var ships = NavalReadiness.SurfaceHulls(force, on, operational: false);
        var capacity = ships * (.18 + .005 * force.Readiness);
        var limit = Math.Max(0, (int)Math.Ceiling(capacity - stock.Missiles - 1e-8));
        var estimate = scenario.Security!.EquipmentEstimates?.GetValueOrDefault(b.Id);
        var technology = EquipmentTechnology.Opening(b.Id, estimate?.TechBaseline ?? 40);
        var air = AirCapabilities.For(force, on, technology.Air / 100d);
        var adoption = air.Armed + air.Loitering;
        var ceiling = (int)Math.Floor(Math.Min(800, (8 + (estimate?.Aircraft ?? 0) * .24) * adoption));
        var droneNeed = Math.Max(0, ceiling - old.Drones);
        var funds = b.Money[b.Id] * .12;
        var missiles = old.MissileWork;
        var drones = old.DroneWork;
        if (force.Governance?.CanAuthorize != false && (limit > 0 || droneNeed > 0))
            for (int i = 0; i < b.Lines.Count && funds > 0; i++)
            {
                if (b.Lines[i].Family != "Systems") continue;
                var spent = Use(b, i, Math.Min(funds, Math.Max(0, limit * .6 - missiles)));
                missiles += spent;
                funds -= spent;
                b.Money[b.Id] -= spent;
                spent = Use(b, i, Math.Min(funds, Math.Max(0, droneNeed * .09 - drones)));
                drones += spent;
                funds -= spent;
                b.Money[b.Id] -= spent;
            }
        b.Missiles = Math.Min(limit, (int)Math.Floor((missiles + 1e-9) / .6));
        b.Drones = Math.Min(droneNeed, (int)Math.Floor((drones + 1e-9) / .09));
        b.Force = force with
        {
            Strikes = force.Strikes == null && b.Missiles == 0 ? null :
                stock with { Missiles = Math.Min(capacity, stock.Missiles + b.Missiles) },
            Armaments = old with
            {
                MissileWork = Math.Max(0, missiles - b.Missiles * .6), DroneWork = Math.Max(0, drones - b.Drones * .09),
                Drones = old.Drones + b.Drones
            }
        };
    }
}
