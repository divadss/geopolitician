using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectoralSafeguards
{
    internal static RegimeState SetBias(RegimeState government, double value)
    {
        var next = Math.Clamp(value, 0, 32);
        if (next == government.ElectoralBias) return government;
        var petition = government.Petition;
        if (petition != null && next < government.ElectoralBias)
        {
            // Relief granted by parliament or the cabinet can settle a case.
            // A new restriction after that relief needs its own challenge.
            var remaining = petition.Bias - (government.ElectoralBias - next);
            petition = remaining > 1e-8 ? petition with { Bias = remaining } : null;
        }
        var package = government.PendingReform;
        if (package != null && package.Bias > next) package = package with { Bias = next };
        return government with { ElectoralBias = next, Petition = petition, PendingReform = package };
    }

    internal static RegimeState Implement(RegimeState government, Bill law, double step)
    {
        if (government.Suspended || law is not { Title: "Electoral safeguards", Status: "Adopted" } ||
            step <= 0 || law.Implementation >= 1) return government;
        return SetBias(government, government.ElectoralBias - 4 * law.Direction * Math.Min(step, 1 - law.Implementation));
    }

    internal static ElectoralPetition? File(CountryState country, RegimeState g, PoliticalAxes axes, DateOnly on)
    {
        if (g.Suspended || g.Military || g.Petition != null || g.ElectoralBias < 3 || axes.ExecutiveChecks < 25)
            return null;
        var cabinet = InstitutionalReview.Cabinet(country, g);
        var transfer = g.Influence?.CabinetParty is { } previous && cabinet != null && cabinet != previous;
        if (g.LastFraud != on && !transfer || !RegimeCalendar.ContestedMandate(country, g, on)) return null;
        return new(on, Hearing(country, g, on), g.ElectoralBias, cabinet);
    }

    internal static DateOnly Hearing(CountryState country, RegimeState g, DateOnly on)
    {
        var capacity = g.Influence?.Capacity ?? (country.Society?.Administration ?? 50) / 100;
        var months = 4 + (int)Math.Round(8 * (1 - Math.Clamp(capacity, 0, 1)));
        return on.AddMonths(months);
    }

    internal static double Remedy(CountryState country, RegimeState g, PoliticalAxes axes, DateOnly on, double roll)
    {
        if (g.Petition is not { } caseFile || on < caseFile.Hearing || g.Suspended || g.Military ||
            g.Emergency is { Outcome: EmergencyOutcome.Overridden, Ended: null } ||
            !RegimeCalendar.ContestedMandate(country, g, on)) return 0;
        var autonomy = Math.Clamp((axes.ExecutiveChecks - 20) / 55, 0, 1);
        var capture = country.Politics?.Direction?.Capture ?? 0;
        var successor = InstitutionalReview.Cabinet(country, g) is { } now &&
            caseFile.Cabinet != null && now != caseFile.Cabinet;
        var pressure = Math.Clamp((g.Organization + g.Protest) / 100, 0, 1);
        var backing = .36 + .003 * g.Resilience + .18 * pressure + (successor ? .15 : 0);
        if (roll >= autonomy * (1 - capture) * backing) return 0;
        return Math.Min(caseFile.Bias, g.ElectoralBias) * (.6 + .4 * autonomy);
    }
}
