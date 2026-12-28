using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class LearningRecovery
{
    internal const int Grades = 12;
    private const double Small = .00001;

    // Fractions of the local reference population. New arrivals can pressure
    // receiving schools, while departures disrupt classes where they started.
    internal static SchoolRecovery? Close(SchoolRecovery? previous, RegionState region, DateOnly month,
        PublicAccounts? accounts, AgeStructure ages, ConflictImpactState? impact, CivilianCasualtyLedger? civilians,
        long displaced, long arrivals, long returned, long residents, double normalCoverage, double? openingIntake = null)
    {
        if (residents <= 0) return null;
        if (impact?.LastSettledMonth != month) impact = null;
        var fighting = Math.Clamp(impact?.LastExposure ?? 0, 0, 1);
        var services = Math.Clamp(impact?.ServiceDisruption ?? 0, 0, 1);
        var disaster = Math.Clamp((region.District?.Damage ?? 0) * 2, 0, .8);
        var population = Math.Max(1d, residents + displaced);
        var movement = Math.Clamp((2.5 * displaced + arrivals + .5 * returned) / population, 0, .6);
        var injury = Math.Clamp(50d * ((civilians?.LastMonthInjuries ?? 0) +
            (civilians?.LastMonthDeaths ?? 0)) / population, 0, .5);
        var delay = accounts?.Delay(BudgetChapter.Education) ?? 0;
        var interruption = Math.Max(fighting, Math.Max(.7 * services, Math.Max(injury, movement)));
        var coverage = Math.Clamp(region.EducationCoverage, 0, 1);
        // Chronic differences at opening are already part of local output.
        // Count only the additional interruption. A missed intake is recorded
        // for its actual duration, including after classes become safe again.
        var entering = -1;
        double lostPlaces = 0;
        if (region.PublicServices?.Education is { Coverage: { } intakeRate } intake &&
            intake.IntakeMonth <= month && month < intake.IntakeMonth.AddYears(1))
        {
            // A shortfall measured at entry concerns just that incoming class.
            // On 1 January it moves to the next age slot, even if the school
            // year continues until September. Ignore sub-seat rounding.
            var shortfall = (openingIntake ?? normalCoverage) - intakeRate;
            if (shortfall >= .005 && shortfall * intake.Capacity.Demand >= .5)
            {
                lostPlaces = shortfall;
                entering = month.Year - intake.IntakeMonth.Year;
            }
        }
        var shocked = interruption > Small || disaster > Small || delay > .01;
        if (previous == null && !shocked && lostPlaces == 0) return null;
        var physical = InfrastructureLedger.Services(region);
        var damage = Math.Max(physical, disaster);
        var quiet = fighting > .01 || injury > .01 ? 0 : Math.Min(120, (previous?.QuietMonths ?? 0) + 1);
        var medicine = Math.Clamp(region.HealthCoverage, 0, 1) * (1 - (accounts?.Delay(BudgetChapter.Healthcare) ?? 0));
        var reach = Math.Clamp(region.Community?.Delivery ?? 1, 0, 1);
        var calm = Math.Min(1, quiet / 6d);
        var decay = .018 + calm * (.025 + .08 * medicine + .045 * reach) * (1 - damage);
        var insecurity = (previous?.Insecurity ?? 0) * (1 - decay);
        insecurity += (1 - insecurity) * Math.Max(fighting, injury);
        if (insecurity < .001) insecurity = 0;
        var disrupted = Math.Max(.85 * interruption, Math.Max(.75 * damage, .25 * insecurity));
        // Some unfilled places are exactly the places blocked by the shock.
        // Use the larger share instead of charging for both mechanisms.
        var missed = Math.Clamp(Math.Max(.35 * delay, disrupted) * normalCoverage, 0, 1);
        if (missed < .005) missed = 0;
        if (previous == null && missed == 0 && lostPlaces == 0 && insecurity == 0) return null;
        var relief = Math.Clamp(region.District?.Assistance ?? 0, 0, .08);
        var access = Math.Min(coverage, Math.Clamp(region.EnergyCoverage, 0, 1)) *
            (1 - delay) * (1 - damage) * (1 - insecurity);
        // Make-up instruction uses spare teaching capacity. It never gives
        // credit for a month in the future or repays the same pupil twice.
        var speed = quiet == 0 || missed > .1 ? 0 :
            (.035 + .07 * reach + relief) * access * (1 - 10 * missed);
        return Advance(previous, ages, month.Month == 12, missed, speed, insecurity, quiet, access, entering, lostPlaces);
    }

    internal static SchoolRecovery? Advance(SchoolRecovery? previous, AgeStructure ages, bool december,
        double missed, double speed, double insecurity, int quiet, double access, int entering = -1, double lostPlaces = 0)
    {
        if (previous == null && missed == 0 && lostPlaces == 0 && insecurity == 0) return null;
        var prior = previous?.Cohorts ?? [];
        var next = ImmutableArray.CreateBuilder<double>(Grades);
        if (december) next.Add(0);
        double total = 0, caughtUp = 0, graduates = 0, missedTotal = 0;
        for (var i = 0; i < Grades; i++)
        {
            var gap = prior.Length == Grades ? prior[i] : 0;
            var unavailable = i == entering ? Math.Max(missed, lostPlaces) : missed;
            missedTotal += unavailable;
            var recovered = i == entering && lostPlaces > missed ? 0 : Math.Min(gap, speed);
            caughtUp += recovered;
            var remaining = Math.Clamp(gap - recovered + unavailable, 0, 12 * (i + 1));
            if (december && i == Grades - 1) graduates = remaining;
            else
            {
                next.Add(remaining);
                total += remaining;
            }
        }
        // A gradual return to training and replacement by younger workers
        // repair a cohort's shortfall after graduation. No new people are
        // generated. The same population ledger supplies the age weights.
        var workers = (previous?.WorkerGap ?? 0) * (1 - .003 * access);
        if (december)
        {
            var share = Entrants(ages);
            workers += (graduates - workers) * share;
        }
        if (workers < Small) workers = 0;
        if (total == 0 && workers == 0 && insecurity == 0 && caughtUp == 0) return null;
        return new(next.MoveToImmutable(), total / Grades, workers, missedTotal / Grades, caughtUp / Grades, insecurity, quiet);
    }

    private static double Entrants(AgeStructure ages)
    {
        if (ages.WorkingAge <= 0) return 0;
        if (ages.YearCohorts is not { Length: 102 } birthYears) return 1d / 47;
        // December has rolled the 15–19 bucket. Index 0 is now vacant
        // and indices 1 through 5 hold the surviving birth years.
        const int offset = 3 * 6;
        var adults = ages.WorkingAge - birthYears[offset + 1] - birthYears[offset + 2] - birthYears[offset + 3];
        return adults <= 0 ? 0 : Math.Clamp(birthYears[offset + 4] / adults, 0, 1);
    }
}
