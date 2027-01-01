using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    private readonly record struct Works(double Industry, double Metals, double Vehicles, double Construction,
        double Machinery, double Electronics, double Farms, double Armaments, double Uranium, double Skill, double Damage)
    {
        internal static Works Read(WorldState world, CountryState c, DefenseState? force, double damage)
        {
            var economy = c.EconomyReport;
            var point = economy?.History.LastOrDefault();
            var industrial = Math.Max(0, point?.IndustrialOutput ?? 0);
            double metals = 0, cars = 0, building = 0, equipment = 0, chips = 0, total = 0, farming = 0;
            foreach (var branch in economy?.Industries ?? [])
            {
                var value = Math.Max(0, branch.ValueAdded);
                switch (branch.Name)
                {
                    case "Agriculture": farming = value; continue;
                    case "Metals": metals = value; break;
                    case "Vehicles": cars = value; break;
                    case "Construction": building = value; break;
                    case "Machinery": equipment = value; break;
                    case "Electronics": chips = value; break;
                    default: continue;
                }
                total += value;
            }
            var scale = industrial / Math.Max(.000001, total);
            var military = force?.Industry;
            var arms = military == null ? 0 : Math.Max(0, .5 * (military.Domestic + military.Exports) + .5 * military.Firms.Sum(f => f.Capacity));
            var grid = world.Power?.Countries.GetValueOrDefault(c.Id);
            var fuel = grid?.Plants is { Length: > 3 } plants ? plants[3].FuelRequirement : 0;
            if (grid is { Nuclear: null, Plants.Length: > 3 }) fuel = Math.Max(fuel, grid.Plants[3].Output * 14);
            return new(industrial, metals * scale, cars * scale, building * scale, equipment * scale, chips * scale,
                Math.Max(0, (point?.Real ?? 0) * farming / Math.Max(.000001, point?.Nominal ?? 0)), arms, fuel,
                Math.Clamp((c.Development?.Education ?? .55) + .025 * (c.Development?.Milestones.Length ?? 0), .1, 1.3), damage);
        }

        // Relative material intensities per unit of real branch output. Normalize across the world once per ore.
        internal double Load(int k, double cells) => k switch
        {
            0 or 10 or 17 => 3 * Metals + Construction + Vehicles,
            1 or 19 => 1.5 * Electronics + Machinery + Construction + Vehicles,
            2 or 12 or 14 => (.2 + cells) * Electronics + 4 * cells * Vehicles + .2 * Metals,
            3 or 9 or 25 => 3 * Metals + Machinery + (1 + cells) * Vehicles,
            5 => .65 * Industry + .35 * Electronics,
            7 or 21 => Farms + .018 * Industry,
            8 or 26 => 3 * Vehicles + Electronics,
            11 or 15 or 16 => 3 * Machinery + Construction + Metals,
            13 => 2 * Construction + Vehicles + Machinery,
            _ => 3 * Electronics + .25 * Machinery
        };
    }

    private static double BatteryShare(CountryState c) => Math.Clamp(.045 + .032 * (c.Development?.Milestones.Length ?? 0)
        + .12 * (c.Society?.Civic?.TechCycle ?? 0), .03, .68);

    private static double DefenceIntensity(int k) => k switch
    {
        15 or 16 or 22 or 23 or 24 => 5,
        3 or 6 or 9 or 13 or 20 or 25 => 2,
        0 or 1 or 10 or 12 or 14 or 17 or 18 => 1,
        _ => 0
    };

    internal static double MilitarySupply(CountryState? c)
    {
        double need = 0, filled = 0;
        foreach (var m in c?.Progress?.Minerals ?? [])
            if (m.Mineral != "Uranium" && m.Processing is { DefenceDemand: > 0 } p)
            {
                var weight = 1 + Math.Min(1, p.ShortageMonths / 9d);
                need += weight;
                filled += weight * p.DefenceDelivered / p.DefenceDemand;
            }
        return need <= 0 ? 1 : Math.Clamp(filled / need, 0, 1);
    }

    internal static bool ResourceObjective(CountryState buyer, CountryState seller, string? region)
    {
        if (region == null || seller.Progress == null) return false;
        foreach (var input in buyer.Progress?.Minerals ?? [])
            if (input.Critical && input.Processing?.ShortageMonths >= 3 &&
                seller.Progress.Minerals.FirstOrDefault(m => m.Mineral == input.Mineral) is { Sites.IsDefaultOrEmpty: false } producer &&
                producer.Sites.Any(s => s.Region == region && s.Capacity > .12 * input.Demand && s.Economic > 12 * input.Demand)) return true;
        return false;
    }

    private static double Recovery(int k) => k switch
    {
        4 or 7 or 11 or 21 => 0,
        1 or 5 or 8 or 13 or 19 or 26 => .24,
        0 or 3 or 10 or 17 or 18 => .18,
        2 or 6 or 12 or 14 or 20 or 22 or 23 or 24 => .025,
        _ => .09
    };

    internal static double Essential(MineralAccount m) => m.Processing is { CriticalDemand: > 0 } p
        ? Math.Clamp(p.CriticalUsed / p.CriticalDemand, 0, 1) : m.Coverage;

    private static MaterialUse Prepare(Works w, MineralAccount? old, int k, double demand, double defence,
        int days, double energy, double price, double stock, double quota, bool coordinated, bool emergency)
    {
        var prior = old?.Processing;
        var recycled = Math.Min(.38 * demand, (prior?.ComponentOutput ?? demand) * Recovery(k) * w.Skill * Math.Min(1, energy));
        // Secondary material already meets feed specifications. Smelters process the primary balance.
        var installed = prior?.RefiningCapacity ?? demand * (1.04 + .17 * w.Skill);
        var target = demand * (1.08 + .13 * w.Skill);
        var capacity = installed + Math.Clamp(target - installed, -.008 * installed, .035 * installed + .025 * demand);
        var essential = k is 4 or 7 or 21 ? demand : Math.Min(demand, defence + demand * (k is 0 or 1 or 13 or 20 ? .18 : .05));
        var reserve = Math.Min(stock, prior?.StrategicStock ?? Math.Min(.5, days / 30d) * demand);
        var substitute = k is 4 or 7 or 21 ? 0 : Math.Min(demand - recycled,
            demand * Math.Min(.25, (prior?.ShortageMonths ?? 0) * .014 + .06 * Math.Max(0, price - 1)) * w.Skill);
        return new(capacity, recycled, substitute, reserve, days, 0, essential, 0, defence, 0, 0, prior?.ShortageMonths ?? 0)
        { Quota = quota, CoordinatedCut = coordinated, Emergency = emergency };
    }

    private static MineralAccount Finish(MineralAccount row, Works w, double energy, double available, double price)
    {
        var p = row.Processing!;
        var primary = Math.Max(0, row.Demand - p.Recycled - p.Substituted);
        var capacity = p.RefiningCapacity * (1 - w.Damage) * Math.Clamp(.22 + .78 * energy, 0, 1);
        var used = Math.Min(available, Math.Min(primary, capacity));
        var inventory = Math.Max(0, available - used);
        var target = p.TargetDays * row.Demand / 30d;
        var reserve = Math.Min(Math.Min(target, p.StrategicStock), inventory);
        var release = p.StrategicStock - reserve;
        if (price <= 1.06 || p.Emergency)
            reserve += Math.Min(Math.Max(0, inventory - reserve - .22 * primary), Math.Min(Math.Max(0, target - reserve), row.Demand * (p.Emergency ? .35 : .10)));
        var output = Math.Min(row.Demand, used + p.Recycled + p.Substituted);
        var critical = Math.Min(output, p.CriticalDemand);
        var military = p.CriticalDemand > 0 ? critical * p.DefenceDemand / p.CriticalDemand : 0;
        var shortage = output + .00000001 * row.Demand < row.Demand * .96;
        return row with
        {
            Inventory = inventory,
            Used = used,
            Processing = p with
            {
                StrategicStock = reserve,
                Released = release,
                CriticalUsed = critical,
                DefenceDelivered = military,
                ComponentOutput = output,
                ShortageMonths = shortage ? Math.Min(120, p.ShortageMonths + 1) : Math.Max(0, p.ShortageMonths - 1)
            }
        };
    }
}
