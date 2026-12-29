using WorldSim.Core;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Simulation;

internal static class CharterReturn
{
    // A military council can suspend an existing multiparty settlement.
    // The last certified poll supplies standing, never a future winner.
    internal static InterruptedCharter? Suspend(CountryDefinition definition, CountryState c, RegimeState g, DateOnly on)
    {
        if (g.Military || g.Suspended || g.Level is not (Restricted or Electoral or Liberal) ||
            c.Politics is not { } life || c.Institutions?.Laws.Axes is not { } axes ||
            c.ElectionCycle is not { TermYears: > 0 } cycle || c.Assembly is not { } house ||
            !RegimeCalendar.ContestedMandate(c, g, on)) return null;
        var system = life.System;
        var ballot = (system.Act ?? new ElectoralAct()) with
        {
            Method = system.Method,
            Seats = house.OrdinarySize(null),
            Threshold = system.Threshold,
            Upper = system.UpperSeats,
            Preferential = system.Preferential
        };
        var election = g.Elections is { } old ? old with { FoundingCharter = null } :
            new ElectionSettlement(cycle.TermYears, definition.ExecutiveElectionLaw?.TermYears ?? cycle.TermYears,
                definition.ExecutiveElectionLaw?.MaximumConsecutiveTerms ?? 2, ballot);
        var expires = ElectionCalendar.AddYears(on, cycle.TermYears);
        return new(on, expires, election, new(axes.Competition, axes.ExecutiveChecks, axes.CivilLiberties),
            g.ElectoralBias, g.UnlimitedTerms, g.SuppressedParty);
    }

    internal static bool Valid(RegimeState g, DateOnly on) =>
        g is { Authority: Junta, Interrupted: { } agreement, LastCoup: { } coup } &&
        coup == agreement.SuspendedOn && coup <= on && on < agreement.Expires &&
        g.FormerLevel is Restricted or Electoral or Liberal &&
        g.Charter?.Executive is ExecutiveModel.Parliamentary or ExecutiveModel.Dual or
            ExecutiveModel.Presidential or ExecutiveModel.AssemblyPresident or ExecutiveModel.Directory;

    internal static bool Ready(CountryState c, RegimeState g, DateOnly on, bool secure) =>
        secure && Valid(g, on) && g.EmergencyMonths >= 6 && g.StrikeMonths == 0 &&
        CivilSettlement.Barrier(c, g) == null && (g.CalmMonths >= 4 || g.Organization >= 36);
}

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void MilitaryWithdrawal()
        {
            var eligible = CharterReturn.Ready(country, g, date, SecureAccess);
            if (!eligible && g.EmergencyMonths < 9) return;
            var pressure = .012 + .00045 * g.Protest + .00018 * g.Resilience +
                .0003 * Math.Min(72, g.EmergencyMonths);
            // A viable civilian alternative reduces the cost of returning
            // to barracks. Voters can still reject the old constitution.
            if (eligible) pressure += .06 * Math.Clamp((g.Resilience + g.Organization) / 100, 0, 1);
            if (Draw("barracks") >= pressure) return;
            if (eligible && g.Interrupted is { } prior && g.Charter is { } charter)
            {
                var vote = CharterRatification.Count(country, charter.Structure, charter.Structure,
                    Franchise(charter), true, CharterSupport(), date, Draw);
                g = g with { LastRatification = vote, LastConvention = date };
                if (vote.Passed)
                {
                    var competitive = g.FormerLevel is Liberal or Electoral;
                    Replace(g.Monarchy ? "Constitutional monarchy" : Civil, competitive ? Electoral : Restricted,
                        "Civilian charter reinstated", false, firstMandate: competitive, restored: prior.Elections);
                    // Restore political rights in law. Implementation and
                    // certification still have to happen under civilian rule.
                    var rights = prior.Rights;
                    Amend(a => a with
                    {
                        Competition = rights.Competition,
                        ExecutiveChecks = rights.Checks,
                        CivilLiberties = rights.Liberties
                    }, a => a);
                    g = g with
                    {
                        Exile = null,
                        ExileHost = null,
                        FormerLevel = null,
                        FormerAuthority = null,
                        ElectoralBias = prior.Bias,
                        UnlimitedTerms = prior.UnlimitedTerms,
                        SuppressedParty = prior.Ban
                    };
                    Record("Constitutional referendum passed", "constitutional_change");
                    return;
                }
                Record("Draft constitution rejected");
            }
            Replace(Interim, Restricted, "Army relinquished power", false);
        }
    }
}
