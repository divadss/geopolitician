using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RegionalBalance
{
    internal static double VisitorLoad(TourismAccounts? t, long people)
    {
        if (t == null || people <= 0) return 0;
        return Math.Clamp((t.BedNights + .5 * t.DayTrips) / (30 * (double)people), 0, 2);
    }

    internal static double Congestion(RegionState region, long people)
    {
        var visitors = VisitorLoad(region.Accounts?.Tourism, people);
        var access = region.Transport is { } t ? .005 * (t.MotorwayAccess + t.RailAccess) : .5;
        return Math.Clamp((visitors - .025 - .1 * access) * 2.5, 0, 1);
    }

    // Only the part of service jobs supported by visitors follows occupancy swings.
    internal static double SeasonalJobs(RegionState region)
    {
        if (region.Accounts is not { Tourism: { } t } a || a.Production.Services.RealOutput <= 0) return 0;
        var share = t.VisitorValueAdded / Math.Max(.001, a.Production.Services.RealOutput * region.PriceIndex);
        return .055 * Math.Clamp(share, 0, .8) * ((t.Occupancy ?? 0) - .32);
    }

    // Demand and value added in a branch use the same local currency. Compare only shares across borders.
    internal static double Recruitment(EconomicReport? home, EconomicReport? destination)
    {
        if (home == null || destination == null || home.Labour.Workforce <= 0) return 0;
        var pull = 0d;
        foreach (var sector in destination.Industries)
        {
            if (sector.ValueAdded <= 0 || sector.Workers <= 0) continue;
            var gap = Math.Clamp(sector.Demand / sector.ValueAdded - 1, 0, .5);
            if (gap == 0) continue;
            var transferable = home.Industries.FirstOrDefault(b => b.Name == sector.Name)?.Workers ?? 0;
            pull += gap * transferable / home.Labour.Workforce;
        }
        var vacancies = (destination.Labour.Vacancies + destination.Labour.SkillShortage) /
            Math.Max(1, destination.Labour.Workforce);
        return Math.Clamp(1.5 * pull + Math.Min(.5, pull * 10) * vacancies, 0, .18);
    }

    // Transfer a share of the existing public service envelope. Weight by the exact pre-transfer
    // budget in the collecting authority's currency, including regions administered after a transfer.
    internal static void Equalize(int[] ids, double[] funding, Func<int, double> budget, Func<int, double> residents)
    {
        if (ids.Length < 2) return;
        var amounts = ids.Select(budget).ToArray();
        var people = ids.Select(residents).ToArray();
        var total = amounts.Sum();
        var population = people.Sum();
        if (total <= 0 || population <= 0) return;
        var factors = new double[ids.Length];
        double cost = 0;
        for (int j = 0; j < ids.Length; j++)
        {
            var need = total * people[j] / population;
            factors[j] = Math.Clamp(.84 + .16 * need / Math.Max(.000001, amounts[j]), .85, 1.4);
            cost += factors[j] * amounts[j];
        }
        for (int j = 0; j < ids.Length; j++) funding[ids[j]] *= factors[j] * total / cost;
    }
}
