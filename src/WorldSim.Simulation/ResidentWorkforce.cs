using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ResidentWorkforce
{
    // Opening private pay already reflects the initial mix. Weight new
    // positions by paid jobs, not population. The employment risk is from
    // the previous settlement, before the current payroll is calculated.
    internal static double ContractPay(CountryState? host, long positions, double jobs)
    {
        if (positions <= 0 || jobs <= 0 || host == null) return 1;
        var residents = host.EconomyReport?.Labour.Residents;
        var employment = residents is { ForeignWorkforce: > 0 }
            ? Math.Clamp(1 - residents.ForeignUnemployed / residents.ForeignWorkforce, 0, 1) : 1;
        var share = Math.Min(1, positions * employment / jobs);
        return 1 - share * (1 - WorkPermits.WageRatio(host.Id));
    }

    // Foreign-born communities proxy non-citizens where nationality stocks are absent.
    // Split already settled residents, jobs and payroll without adding new entitlements.
    internal static LabourMarket Split(LabourMarket labour, long population, long foreignBorn,
        double contractWage, double publicOwnership)
    {
        // Payroll covers the month, whereas the population is a closing stock.
        // Following exits or border changes, scale the resident headcounts together
        // without clawing back wages earned by people who have since left.
        if (labour.Workforce > population)
        {
            var weight = population / labour.Workforce;
            labour = labour with
            {
                Workforce = population,
                Unemployed = Math.Min(population, labour.Unemployed * weight),
                LongTerm = labour.LongTerm * weight,
                Retrained = labour.Retrained * weight,
                ProgrammeTraining = labour.ProgrammeTraining * weight
            };
        }
        var foreign = Math.Clamp(foreignBorn, 0, population);
        var citizens = population - foreign;
        var contracts = Math.Min(labour.Mobility?.TemporaryWorkers ?? 0, foreign);
        var other = foreign - contracts;
        var workers = Math.Clamp(contracts + .32 * other, Math.Max(0, labour.Workforce - citizens),
            Math.Max(0, Math.Min(labour.Workforce, foreign)));
        var local = labour.Workforce - workers;
        var maxJobless = Math.Min(labour.Unemployed, workers);
        var jobless = Math.Clamp(labour.Unemployed * workers * .26 / Math.Max(1, local + workers * .26),
            Math.Clamp(labour.Unemployed - local, 0, maxJobless), maxJobless);
        var employed = labour.Workforce - labour.Unemployed;
        var civil = Math.Clamp((local - labour.Unemployed + jobless) * (.35 + .4 * publicOwnership)
            + .06 * (workers - jobless), 0, employed);
        var premium = 1 + .6 * (1 - contractWage);
        var wage = employed > 0 ? employed / (employed + civil * (premium - 1)) : 1;
        return labour with
        {
            Residents = new(citizens, contracts, other, local, workers, labour.Unemployed - jobless, jobless,
                civil, employed - civil, wage * premium, wage)
        };
    }

    internal static double CitizenShare(ResidentLabour r) =>
        r.Citizens / Math.Max(1d, r.Citizens + r.OtherResidents + r.ContractWorkers);

    internal static double CitizenApproval(ResidentLabour r, double common, double arrears)
    {
        var protectedJobs = r.PublicJobs / Math.Max(1, r.CitizenWorkforce);
        var unemployment = r.CitizenUnemployed / Math.Max(1, r.CitizenWorkforce);
        return Math.Clamp(common + 12 * Math.Min(1, protectedJobs) - 48 * unemployment -
            15 * Math.Clamp(arrears, 0, 1), 0, 100);
    }
}
