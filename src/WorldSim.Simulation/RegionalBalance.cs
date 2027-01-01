using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RegionalBalance
{
    // A dominant industry exposes local employment to its national order book.
    // These are region-level estimates of dependence, not individual firms.
    internal static (string Sector, double Share)? Employer(string region) => region switch
    {
        "RU-KEM" or "RU-KHM" or "RU-YAN" or "RU-MAG" or "RU-NEN" or "RU-SAK" or "KZ-KAR"
            or "CA-AB" or "AU-WA" or "BR-PA" => ("Mining", .38),
        "RU-CHE" or "RU-LIP" or "RU-VLG" or "RU-SVE" => ("Metals", .29),
        "RU-SAM" or "RU-ULY" or "CA-ON" or "US-MI" => ("Vehicles", .24),
        _ => null
    };

    internal static double EmployerShock(string region, EconomicReport? report)
    {
        if (report == null || Employer(region) is not { } employer ||
            report.Industries.FirstOrDefault(b => b.Name == employer.Sector) is not { ValueAdded: > 0 } branch) return 0;
        var orders = Math.Clamp(branch.Demand / branch.ValueAdded - 1, -.65, .35);
        var margin = Math.Clamp(branch.Profit / branch.ValueAdded, -.5, .2);
        return employer.Share * (.28 * orders + .10 * Math.Min(0, margin));
    }

    // Slow adjustment to lost industrial orders and creation of jobs in new clusters.
    // Labour still has to move through the migration market to change residence.
    internal static double FarmHiringLoss(FarmMonth farm, double workforce) =>
        workforce > 0 ? Math.Min(.06 * farm.Failures, farm.AffectedJobs / workforce) : 0;

    internal static double JobTransition(RegionDefinition region, RegionState state, EconomicReport report, double previous)
    {
        var sector = RegionalProfile.Specialization(region.Id);
        var branch = report.Industries.FirstOrDefault(b => b.Name == sector);
        var orders = branch is { ValueAdded: > 0 } ? Math.Clamp(branch.Demand / branch.ValueAdded - 1, -.4, .4) : 0;
        // A shortage affects the share of workers in industry. An industrial
        // district with full orders does not lose jobs just because of its ID.
        var exposureShare = region.Labor?.IndustrialJobShare ?? region.IndustrialShare;
        var slack = Math.Max(0, .96 - (report.External.Other?.InputCoverage ?? 1));
        var training = state.EducationCoverage * (state.Community?.Delivery ?? .6);
        var target = .035 * orders - exposureShare * .12 * slack
            + (sector is "IT and communications" or "Finance" ? .014 * training : 0);
        return Math.Clamp(.94 * previous + .06 * target, -.035, .02);
    }

    internal static double RecoveryHiring(string country, double openingEmployment, double years, double shortage)
    {
        // Fraction of spare labour reabsorbed over the first four years.
        // Transition economies differ in how quickly export recovery creates jobs.
        var absorption = country switch
        {
            "DZA" => .51,
            "IRN" => .19,
            "RUS" => .82,
            "KAZ" or "UKR" or "AZE" or "UZB" or "TKM" or "TJK" or "LTU" => .46,
            "BLR" or "LVA" or "EST" or "MDA" => .20,
            _ => 0
        };
        var slack = Math.Clamp(.96 - openingEmployment, 0, country == "DZA" ? .26 : .095);
        return absorption * slack * Math.Clamp(years / 4, 0, 1) * Math.Clamp(1 - 2 * shortage, 0, 1);
    }

    internal static double Isolation(RegionDefinition region)
    {
        var density = region.Population / Math.Max(1, region.AreaKm2);
        return Math.Clamp((Math.Abs(region.Latitude) - 48) / 18, 0, 1) *
            Math.Clamp(1 - Math.Log10(1 + density) / 1.6, 0, 1);
    }

    internal static double VisitorLoad(TourismAccounts? t, long people)
    {
        if (t == null || people <= 0) return 0;
        return Math.Clamp((t.BedNights + .5 * t.DayTrips) / (30 * (double)people), 0, 2);
    }

    internal static double IslandTransfer(RegionState port, RegionState destination)
    {
        static double Capacity(RegionState r) => Math.Clamp(
            .72 + .005 * (r.Transport?.MotorwayQuality ?? 60)
            - .45 * (r.Community?.Resilience?.Congestion ?? 0)
            - .55 * (r.Community?.Resilience?.Risk ?? 0), 0, 1);
        return Math.Min(Capacity(port), Capacity(destination));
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
    internal static void Equalize(int[] ids, double[] funding, Func<int, double> budget, Func<int, double> residents, double share = .16)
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
            factors[j] = Math.Clamp(1 - share + share * need / Math.Max(.000001, amounts[j]), 1 - share, 1 + 2.5 * share);
            cost += factors[j] * amounts[j];
        }
        for (int j = 0; j < ids.Length; j++) funding[ids[j]] *= factors[j] * total / cost;
    }
}
