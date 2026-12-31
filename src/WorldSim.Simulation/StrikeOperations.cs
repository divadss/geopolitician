using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class StrikeOperations
{
    internal static readonly int CombatantCrew = EquipmentMarket.Offers.First(o => o.Type == EquipmentType.SurfaceCombatants).CrewPerUnit;

    internal static bool RestingOrSuppressed(ArmyFormation group, DateOnly date) =>
        group.RestUntil > date || group.SuppressedUntil >= date;

    internal static bool OnDuty(ArmyFormation group, DateOnly date) =>
        group.Personnel > 0 && group.Mission?.Lift == null && !RestingOrSuppressed(group, date) && !(group.DispersedUntil >= date);

    // RestUntil is the first day back on duty. Air-raid effects include the
    // last indicated day. A second, lighter raid cannot hasten recovery.
    internal static ArmyFormation Disrupt(ArmyFormation group, DateOnly date, int hits, double severity)
    {
        if (hits <= 0) return group;
        DateOnly Until(DateOnly? prior, int days)
        {
            var end = date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
            return prior > end ? prior.Value : end;
        }
        return group with
        {
            Fatigue = Math.Min(100, group.Fatigue + severity * 55),
            SuppressedUntil = Until(group.SuppressedUntil, hits >= 4 ? 2 : 1),
            DispersedUntil = Until(group.DispersedUntil, 3)
        };
    }

    internal static bool ReadyAircrew(ArmyFormation group, DateOnly date) =>
        group is { Branch: MilitaryBranch.Air, Movement: null } && OnDuty(group, date);

    internal static bool ReadySailors(ArmyFormation group, DateOnly date) =>
        group is { Branch: MilitaryBranch.Navy, Movement: null } && OnDuty(group, date);

    internal static int CrewedCombatants(DefenseState force, DateOnly date)
    {
        if (force.Composition is not { } pool) return 0;
        var personnel = 0;
        foreach (var group in ArmyFormations.For(pool))
            personnel += NavalReadiness.CombatCrew(force, group, date);
        return personnel / CombatantCrew;
    }

    internal static double Shipping(DefenseState force, DateOnly date) => force.SealiftDamage is { } loss ?
        1 - Math.Max(0, loss.Damage - Math.Max(0, date.DayNumber - loss.On.DayNumber) *
            .012 * (force.Stores?.Availability ?? 1)) : 1;

    internal static DefenseState HitLift(DefenseState force, DateOnly date, double severity) =>
        force with { SealiftDamage = new("sea", date, Math.Min(.85, 1 - Shipping(force, date) + severity)) };

    internal static MilitaryDisruption Damage(DefenseState force, string region, DateOnly date)
    {
        var site = force.Disruptions?.FirstOrDefault(d => d.Region == region);
        if (site == null) return new(region, date, 0, 0);
        var repair = Math.Max(0, date.DayNumber - site.On.DayNumber) * (.005 + .02 * force.Readiness / 100) *
            (force.Stores?.Availability ?? 1) * (.5 + .5 * (force.Stores?.Conversion ?? 1));
        if (force.Sustainment is { } works)
            repair *= (.6 + .4 * works.PartsCoverage) * (1 - .25 * works.TransportLoad);
        return new(region, date, Math.Max(0, site.Port - repair), Math.Max(0, site.Transit - 2 * repair));
    }

    internal static DefenseState Disrupt(DefenseState force, string region, DateOnly date, bool port, double amount)
    {
        var old = Damage(force, region, date);
        var site = port ? old with { Port = Math.Min(.9, old.Port + amount) } :
            old with { Transit = Math.Min(.9, old.Transit + amount) };
        return force with { Disruptions = [.. (force.Disruptions ?? []).Where(x => x.Region != region), site] };
    }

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
        var aircraft = force.Composition?.Services.Sum(x => x.Plan.Aircraft ?? 0) ?? 0;
        var ships = NavalReadiness.SurfaceHulls(force, date, operational: false);
        var missiles = ships * (.18 + .005 * force.Readiness);
        var rotations = Math.Max(1, aircraft * .35);
        var stores = force.Stores;
        var funding = force.ApprovedMonthlyBudget > 0 ? Math.Clamp((force.LastMonthlySpending ??
            force.ApprovedMonthlyBudget.Value) / force.ApprovedMonthlyBudget.Value, 0, 1) : 0;
        var inputs = funding * (stores?.Availability ?? 1);
        return new(date, force.Conventional?[MissileKind.Cruise].Quantity ?? Math.Min(missiles, (old?.Missiles ?? missiles) + (force.Armaments == null ? days : 0) * inputs * missiles *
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
        var personnel = 0;
        if (!sea && force.Composition is { } composition)
            foreach (var group in ArmyFormations.For(composition))
                if (group.RegionId == site && ReadyAircrew(group, date))
                    personnel += group.Personnel;
        var serviceable = Math.Min(ready, sea ? CrewedCombatants(force, date) : personnel / 2);
        if (serviceable == 0 || supply <= 0 || weather <= 0) return 0;
        var sustained = Math.Clamp((effort - .5) * 2, 0, 1) * supply * Math.Clamp(force.Readiness / 100, 0, 1);
        var tempo = (sea ? .014 + .05 * effort + .025 * sustained : .04 + .14 * effort + .1 * sustained) * supply * weather * (sea ? 1 : Availability(force, site, date))
            * (.3 + .007 * force.Readiness) / (1 + Math.Min(stock.ConsecutiveDays, 7) * .12);
        return (int)Math.Min(sea ? stock.Missiles : stock.Sorties, Math.Ceiling(serviceable * tempo));
    }

    internal static DefenseState Spend(DefenseState force, DateOnly date, int amount, bool sea, StrikeReserve? available = null, string? region = null)
    {
        var stock = available ?? Stock(force, date);
        if (sea) force = MissileLogistics.Spend(force, MissileKind.Cruise, amount, region);
        return force with
        {
            Strikes = stock with
            {
                Missiles = Math.Max(0, stock.Missiles - (sea ? amount : 0)),
                Sorties = Math.Max(0, stock.Sorties - (sea ? 0 : amount)),
                ConsecutiveDays = stock.ConsecutiveDays + (force.Strikes?.On == date ? 0 : 1)
            }
        };
    }
}
