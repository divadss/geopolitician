using WorldSim.Core;

namespace WorldSim.Simulation;

// A political incentive to intervene and the capacity to take power are
// distinct. Both probabilities are conditional on having armed forces.
internal static class MilitaryIntervention
{
    internal static bool CoerciveSuccession(SuccessionContest? contest) =>
        contest is { Forced: true, Winner: "Senior officers" or "Security services" } &&
        contest.Winner == contest.Challenger && contest.Establishment != contest.Challenger;

    // Use the same rolling window before and after the scenario opens. A
    // new attempt cannot refresh every earlier one, or create a takeover.
    internal static InterventionHistory Include(InterventionHistory? prior, DateOnly date) =>
        prior is { } past && past.Latest >= date ? past : new(date, prior?.Latest, prior?.Previous);

    internal static double Networks(InterventionHistory? history, DateOnly date)
    {
        if (history is not { } past || past.Latest > date) return 0;
        var cutoff = date.Year > 18 ? date.AddYears(-18) : DateOnly.MinValue;
        if (past.Latest <= cutoff) return 0;
        var span = (double)(date.DayNumber - cutoff.DayNumber);
        double Remaining(DateOnly? on) => on > cutoff && on <= date ? (on.Value.DayNumber - cutoff.DayNumber) / span : 0;
        return .00055 * (Remaining(past.Latest) + Remaining(past.Previous) + Remaining(past.Earlier));
    }

    // The personnel and political contacts from an earlier seizure
    // outlast a formal handover. They lose influence as both commands
    // accept a civilian authority and the new administration endures.
    internal static double Legacy(RegimeState g, DateOnly date, int years)
    {
        if (g.LastCoup is not { } last || last > date) return 0;
        var elapsed = date.DayNumber - last.DayNumber;
        var remaining = Math.Max(0, 1 - elapsed / (365.2425 * years));
        if (remaining <= 0 || g.Suspended || g.Military || g.Since <= last) return remaining;
        var tenure = Math.Clamp((date.DayNumber - g.Since.DayNumber) / 730.485, 0, 1);
        var acceptance = Math.Clamp((Math.Min(g.ArmyLoyalty, g.SecurityLoyalty) - 30) / 50, 0, 1);
        return remaining * (1 - .75 * tenure * acceptance);
    }

    internal static double Attempt(RegimeState g, PoliticalSignals input, DateOnly date, double strain,
        double priorRisk, double capture, double propensity)
    {
        if (!input.Army || g.Cooldown > 0 || g.Authority is RegimeState.Collapse or RegimeState.Occupation) return 0;
        var vulnerability = Math.Clamp((g.OfficerAmbition + 75 - g.ArmyLoyalty - .75 * g.Resilience) / 85, 0, 1.4);
        // A recent seizure and an incumbent junta are overlapping sources of
        // access. Count decay from the actual turnover, including after a handover.
        var recent = Legacy(g, date, 6);
        var access = g.Military ? .003 + .0015 * recent : .003 * recent;
        var rate = propensity * (.0021 + strain * .00015 + priorRisk + access);
        rate *= 1 + .65 * input.CoupWave * Math.Clamp((75 - g.Resilience) / 50, 0, 1);
        // A faction that already transferred troops cannot mobilize those
        // same formations behind a rival claim in the capital.
        return Math.Clamp((rate + .012 * capture) * vulnerability *
            (1 - .5 * Math.Clamp(input.Defection, 0, 1)), 0, 1);
    }

    // Only consult the roster once an attempt occurs. Absent intelligence
    // about the location of the seat of government is neutral. Naval and air
    // detachments and units in transit cannot count as a local garrison.
    internal static double Access(CountryDefinition country, PoliticalSignals input, DateOnly on)
    {
        if (input.Force is not { ActivePersonnel: > 0, Composition: { } organization } force ||
            input.Capitals is not { Count: > 0 } capitals) return 0;
        // A state may have more than one seat of government. Ignore troops
        // operating at a foreign capital, including in an allied country.
        var seats = country.Regions.Where(r => capitals.Contains(r.Id)).Select(r => r.Id).ToArray();
        if (seats.Length == 0) return 0;
        double present = 0;
        long stationed = 0;
        if (organization.Formations is { } formations)
        {
            foreach (var group in formations)
            {
                if (group.Branch != MilitaryBranch.Land) continue;
                stationed += group.Personnel;
                if (!seats.Contains(group.RegionId) || group.Mission != null || group.Movement != null ||
                    group.RestUntil > on || group.SuppressedUntil > on || group.DispersedUntil > on) continue;
                present += group.Personnel * Math.Clamp(1 - group.Fatigue / 100, 0, 1);
            }
        }
        else
            foreach (var post in organization.Presence)
            {
                if (post.Branch != MilitaryBranch.Land) continue;
                stationed += post.Personnel;
                if (seats.Contains(post.RegionId)) present += post.Personnel;
            }
        if (stationed == 0) return 0;
        var share = present / Math.Max(stationed, .25 * force.ActivePersonnel.Value);
        return Math.Clamp(share * 10 - .3, -.3, .7);
    }

    internal static double Success(RegimeState g, PoliticalSignals input, double strain, double baseline,
        double cohesion, double access)
    {
        if (!input.Army || g.Authority is RegimeState.Collapse or RegimeState.Occupation) return 0;
        var organization = .0015 * (cohesion - 50) + .001 * ((input.Force?.Readiness ?? 50) - 50) +
            .09 * access - .20 * Math.Clamp(input.Defection, 0, 1);
        var backing = .004 * (g.OfficerAmbition - g.SecurityLoyalty) +
            .003 * (50 - g.Resilience) + .0015 * strain;
        // A loyal security service can identify the plot. A fragmented
        // command has difficulty carrying it out even in a severe crisis.
        var security = .08 * Math.Clamp(input.Intelligence / 100d, 0, 1) * (g.SecurityLoyalty / 100);
        return Math.Clamp(baseline + backing + organization - security, .04, .94);
    }
}
