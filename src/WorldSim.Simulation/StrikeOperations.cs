using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class StrikeOperations
{
    internal static double Availability(DefenseState force, string region, DateOnly date)
    {
        if (force.Bases?.FirstOrDefault(b => b.Region == region) is not { } site) return 1;
        var days = Math.Max(0, date.DayNumber - site.On.DayNumber);
        var repair = (.003 + .018 * force.Readiness / 100) * (force.Stores?.Availability ?? 1);
        return 1 - Math.Max(0, site.Damage - repair * days);
    }

    internal static DefenseState Hit(DefenseState force, string region, DateOnly date, int impacts)
    {
        if (impacts <= 0) return force;
        var residual = 1 - Availability(force, region, date);
        var damage = Math.Min(.95, residual + .045 * Math.Sqrt(impacts) * (1 - residual));
        return force with
        {
            Bases = [.. (force.Bases ?? []).Where(b => b.Region != region &&
            Availability(force, b.Region, date) < 1), new(region, date, damage)]
        };
    }

    // One national pool across bases and concurrent wars. Capacity follows the physical
    // force, regeneration follows funding, industrial conversion and available inputs.
    internal static StrikeReserve Stock(DefenseState force, DateOnly date)
    {
        var old = force.Strikes;
        var days = old == null ? 0 : Math.Max(0, date.DayNumber - old.On.DayNumber);
        var fleet = force.Composition?.Services.Sum(x => x.Plan.SurfaceFleet ?? 0) ?? 0;
        var aircraft = force.Composition?.Services.Sum(x => x.Plan.Aircraft ?? 0) ?? 0;
        var ships = Math.Max(0, fleet - (force.FieldInventory?.FirstOrDefault(x => x.Category == EquipmentCategory.SurfaceShips)?.Destroyed ?? 0));
        var missiles = ships * (.18 + .005 * force.Readiness);
        var rotations = Math.Max(1, aircraft * .35);
        var stores = force.Stores;
        var funding = force.ApprovedMonthlyBudget > 0 ? Math.Clamp((force.LastMonthlySpending ??
            force.ApprovedMonthlyBudget.Value) / force.ApprovedMonthlyBudget.Value, 0, 1) : 0;
        var inputs = funding * (stores?.Availability ?? 1);
        return new(date, Math.Min(missiles, (old?.Missiles ?? missiles) + days * inputs * missiles *
            (.001 + .004 * (stores?.Conversion ?? 0))),
            Math.Min(rotations, (old?.Sorties ?? rotations) + days * inputs * rotations * .12),
            days <= 1 ? old?.ConsecutiveDays ?? 0 : 0);
    }

    internal static int Capacity(DefenseState force, string site, DateOnly date, double effort, int ready,
        double weather = 1, bool sea = false)
    {
        if (ready <= 0 || force.ActivePersonnel <= 0) return 0;
        var stock = Stock(force, date);
        var supply = force.Stores?.Availability ?? 1;
        var personnel = (force.Composition?.Formations ?? []).Where(g => g.Movement == null &&
            (sea ? g.Branch == MilitaryBranch.Navy : g.Branch == MilitaryBranch.Air && g.RegionId == site)).Sum(g => g.Personnel);
        var serviceable = Math.Min(ready, personnel / (sea ? 20 : 2));
        if (serviceable == 0 || supply <= 0 || weather <= 0) return 0;
        var tempo = (sea ? .014 + .05 * effort : .04 + .14 * effort) * supply * weather * (sea ? 1 : Availability(force, site, date))
            * (.3 + .007 * force.Readiness) / (1 + stock.ConsecutiveDays * .12);
        return (int)Math.Min(sea ? stock.Missiles : stock.Sorties, Math.Ceiling(serviceable * tempo));
    }

    internal static DefenseState Spend(DefenseState force, DateOnly date, int amount, bool sea)
    {
        var stock = Stock(force, date);
        return force with
        {
            Strikes = stock with
            {
                Missiles = Math.Max(0, stock.Missiles - (sea ? amount : 0)),
                Sorties = Math.Max(0, stock.Sorties - (sea ? 0 : amount)),
                ConsecutiveDays = stock.ConsecutiveDays + 1
            }
        };
    }
}
