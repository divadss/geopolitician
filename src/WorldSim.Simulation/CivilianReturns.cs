using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CivilianReturns
{
    // Use conditions in the home region, with the most recently published
    // service accounts. Vacant homes and admissions are separate hard limits.
    internal static double Readiness(RegionState region, double exposure)
    {
        if (exposure > .01) return 0;
        var food = region.Accounts?.StapleCoverage ?? 1;
        if (food < .5 || region.EnergyCoverage < .25) return 0;
        var services = .3 * region.EnergyCoverage + .25 * region.HealthCoverage +
            .25 * food + .2 * region.Employment;
        var access = 1 - .5 * (InfrastructureLedger.Transport(region) + InfrastructureLedger.Services(region));
        // Perceived safety lags the physical end of hostilities. Housing,
        // entry permits and current combat remain independent hard limits.
        var confidence = 1 - .55 * (region.District?.Recovery?.Insecurity ?? 0);
        return Math.Clamp(services * access * confidence, 0, 1);
    }

    internal static (RefugeeGroup Group, int Requested) Plan(RefugeeGroup group, double readiness)
    {
        var next = group with { Arrived = 0, Returned = 0 };
        if (readiness <= 0) return (next with { QuietMonths = 0, ReturnRemainder = 0 }, 0);
        var quiet = Math.Min(6, group.QuietMonths + 1);
        var expected = group.Away * (.01 + .05 * quiet / 6) * readiness + group.ReturnRemainder;
        var demand = (int)Math.Floor(expected);
        return (next with { QuietMonths = quiet, ReturnRemainder = expected - demand }, demand);
    }

    internal static int MonthlyLimit(DisplacementLedger group, DateOnly date, double readiness, long rooms)
    {
        if (group.LastActiveOn is not { } last || rooms <= 0 || readiness <= 0) return 0;
        var quiet = date.DayNumber - last.DayNumber;
        var share = .03 + .13 * Math.Clamp(quiet / 180d, 0, 1);
        return (int)Math.Min(rooms, Math.Ceiling(group.Away * share * readiness));
    }

    internal static int Remaining(DisplacementLedger group, MigrationState? settled)
    {
        if (settled?.MonthlyReturnLimits is not { } limits ||
            group.LastActiveOn >= settled.Month.AddMonths(1)) return 0;
        return (int)Math.Max(0, limits.GetValueOrDefault(group.OriginRegionId) - group.ReturnedThisMonth);
    }
}
