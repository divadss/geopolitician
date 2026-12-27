using WorldSim.Core;

namespace WorldSim.Simulation;

// Exclusive parts of a single monthly draw. Changing the mix of actors
// without changing the total cannot create or remove an attempt.
internal readonly record struct InterventionRisk(double Command, double Total)
{
    internal InterventionOrigin? Select(double roll) =>
        roll >= Total ? null : roll < Command ? InterventionOrigin.Command : InterventionOrigin.Dissidents;
}

// A political incentive to intervene and the capacity to take power are
// distinct. Both probabilities are conditional on having armed forces.
internal static class MilitaryIntervention
{
    internal const int AfterDefeat = 6;
    internal const int AfterTransfer = 10;
    internal const double NetworkRate = .0065;
    internal const double AcuteRate = .018;
    // Distress already raises officer ambition and weakens loyalty.
    // Avoid multiplying both effects by another unbounded linear factor.
    internal static double Background(double strain) => .78 * (.0021 + .00015 * strain / (1 + strain / 32));

    // Rivals may move during consolidation. Keep the moratorium on
    // conventions and other changes intact. Only open a review if the
    // remaining lock is exactly the one imposed by the last attempt.
    internal static bool Blocked(RegimeState g, DateOnly on)
    {
        if (g.InterventionAttempts is not { } past) return g.Cooldown > 0;
        var months = (on.Year - past.Latest.Year) * 12 + on.Month - past.Latest.Month;
        if (months <= 0) return true;
        if (g.Cooldown <= 0) return false;
        if (past.Latest < g.Since) return true;
        var takeover = g.LastCoup == past.Latest;
        return takeover && !g.Military || months + g.Cooldown != (takeover ? AfterTransfer : AfterDefeat);
    }

    internal static bool CoerciveSuccession(SuccessionContest? contest) =>
        contest is { Forced: true, Winner: "Senior officers" or "Security services" } &&
        contest.Winner == contest.Challenger && contest.Establishment != contest.Challenger;

    // Use the same rolling window before and after the scenario opens. A
    // new attempt cannot refresh every earlier one, or create a takeover.
    internal static InterventionHistory Include(InterventionHistory? prior, DateOnly date,
        InterventionOrigin origin = InterventionOrigin.Unknown) =>
        prior is { } past && past.Latest >= date ? past : new(date, prior?.Latest, prior?.Previous) { Origin = origin };

    internal static double Networks(InterventionHistory? history, DateOnly date)
    {
        if (history is not { } past || past.Latest > date) return 0;
        var cutoff = date.Year > 18 ? date.AddYears(-18) : DateOnly.MinValue;
        if (past.Latest <= cutoff) return 0;
        var span = (double)(date.DayNumber - cutoff.DayNumber);
        double Remaining(DateOnly? on) => on > cutoff && on <= date ? (on.Value.DayNumber - cutoff.DayNumber) / span : 0;
        // Successive factions draw on much the same personnel. Only a
        // fraction of older contacts is additional to the newest group.
        // Each network still expires relative to its own intervention.
        var older = Remaining(past.Previous) + .25 * Remaining(past.Earlier);
        return NetworkRate * Math.Sqrt(Remaining(past.Latest) + .25 * older);
    }

    // A divided command may still organize a second attempt. A failed
    // attempt and a takeover can both leave rival groups on alert. The
    // observed excess risk drops quickly after the first 18 months.
    internal static double Divisions(InterventionHistory? history, DateOnly on)
    {
        if (history is not { } past || past.Latest >= on) return 0;
        var months = (on.Year - past.Latest.Year) * 12 + on.Month - past.Latest.Month;
        return months switch
        {
            <= 18 => 1,
            <= 36 => 1 - (months - 18) / 30d,
            < 72 => (72 - months) / 90d,
            _ => 0
        };
    }

    // The personnel and political contacts from an earlier seizure
    // outlast a formal handover. They lose influence as both commands
    // accept a civilian authority and the new administration endures.
    internal static double Legacy(RegimeState g, DateOnly date, int years)
    {
        if (g.LastCoup is not { } last || last > date) return 0;
        var elapsed = date.DayNumber - last.DayNumber;
        var remaining = Math.Max(0, 1 - elapsed / (365.2425 * years));
        if (remaining <= 0 || RegimeContinuity.CivilianControl(g, date) is not { } civilian) return remaining;
        var tenure = Math.Clamp((date.DayNumber - civilian.DayNumber) / 730.485, 0, 1);
        var acceptance = Math.Clamp((Math.Min(g.ArmyLoyalty, g.SecurityLoyalty) - 30) / 50, 0, 1);
        return remaining * (1 - .75 * tenure * acceptance);
    }

    internal static InterventionRisk Attempt(RegimeState g, PoliticalSignals input, DateOnly date, double strain,
        double priorRisk, double capture, double propensity)
    {
        if (!input.Army || Blocked(g, date) || g.Authority is RegimeState.Collapse or RegimeState.Occupation) return default;
        var vulnerability = Math.Clamp((g.OfficerAmbition + 75 - g.ArmyLoyalty - .75 * g.Resilience) / 85, 0, 1.4);
        // A recent seizure and an incumbent junta are overlapping sources of
        // access. Count decay from the actual turnover, including after a handover.
        var recent = Legacy(g, date, 6);
        var access = g.Military ? .003 + .0015 * recent : .003 * recent;
        // The initial contest and the long-term networks overlap. A
        // functioning transfer reduces the influence of former commanders.
        var divisions = Divisions(g.InterventionAttempts, date);
        var contested = AcuteRate * divisions;
        if (divisions > 0 && g.LastCoup == g.InterventionAttempts?.Latest && !g.Military)
        {
            var since = date.DayNumber - g.LastCoup!.Value.DayNumber;
            var raw = Math.Max(0, 1 - since / (6 * 365.2425));
            if (raw > 0) contested *= recent / raw;
        }
        var wave = 1 + .65 * input.CoupWave * Math.Clamp((75 - g.Resilience) / 50, 0, 1);
        // A faction that already transferred troops cannot mobilize those
        // same formations behind a rival claim in the capital.
        var available = vulnerability * (1 - .5 * Math.Clamp(input.Defection, 0, 1));
        var ordinary = Background(strain) + access;
        var extra = Math.Max(priorRisk, contested - access);
        // The group just defeated or installed cannot immediately repeat
        // the operation. Only surviving rival networks remain available.
        var command = g.Cooldown > 0 ? 0 : Math.Clamp((propensity * ordinary * wave + .012 * capture) * available, 0, 1);
        var total = Math.Clamp(command + propensity * extra * wave * available, command, 1);
        return new(command, total);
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
        double cohesion, double access, bool dissidents = false)
    {
        if (!input.Army || g.Authority is RegimeState.Collapse or RegimeState.Occupation) return 0;
        // An intact chain of command helps senior leadership mobilize units
        // and makes it harder for dissidents to obtain the same backing.
        var organization = (dissidents ? -.0015 : .0015) * (cohesion - 50) + .001 * ((input.Force?.Readiness ?? 50) - 50) +
            .09 * access - .20 * Math.Clamp(input.Defection, 0, 1);
        var backing = .004 * (g.OfficerAmbition - g.SecurityLoyalty) +
            .003 * (50 - g.Resilience) + .0015 * strain;
        // A loyal security service can identify the plot. A fragmented
        // command has difficulty carrying it out even in a severe crisis.
        var security = .08 * Math.Clamp(input.Intelligence / 100d, 0, 1) * (g.SecurityLoyalty / 100);
        // Rival organizations and loyal units can defeat a second
        // challenge even where an attempted intervention is likely.
        var division = .19 * Divisions(g.InterventionAttempts, g.Reviewed);
        var loyal = (dissidents ? .002 : .001) * Math.Max(0, g.ArmyLoyalty - 20);
        return Math.Clamp(baseline + backing + organization - security - division - loyal, .04, .94);
    }
}
