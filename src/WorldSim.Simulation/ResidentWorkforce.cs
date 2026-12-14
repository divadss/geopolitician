using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ResidentWorkforce
{
    // Foreign-born communities proxy non-citizens where nationality stocks are absent.
    // Split already settled residents, jobs and payroll without adding new entitlements.
    internal static ResidentLabour Split(LabourMarket labour, long population, long foreignBorn,
        ExporterProfile profile, double publicOwnership)
    {
        var foreign = Math.Clamp(foreignBorn, 0, population);
        var citizens = population - foreign;
        var contracts = Math.Min(labour.Mobility?.TemporaryWorkers ?? 0, foreign);
        var other = foreign - contracts;
        var workers = Math.Clamp(contracts + .32 * other, Math.Max(0, labour.Workforce - citizens),
            Math.Max(0, Math.Min(labour.Workforce, foreign)));
        var local = labour.Workforce - workers;
        var jobless = Math.Clamp(labour.Unemployed * workers * .26 / Math.Max(1, local + workers * .26),
            Math.Max(0, labour.Unemployed - local), Math.Min(labour.Unemployed, workers));
        var employed = labour.Workforce - labour.Unemployed;
        var civil = Math.Clamp((local - labour.Unemployed + jobless) * (.35 + .4 * publicOwnership)
            + .06 * (workers - jobless), 0, employed);
        var premium = 1 + .6 * (1 - profile.ContractWage);
        var wage = employed > 0 ? employed / (employed + civil * (premium - 1)) : 1;
        return new(citizens, contracts, other, local, workers, labour.Unemployed - jobless, jobless,
            civil, employed - civil, wage * premium, wage);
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
