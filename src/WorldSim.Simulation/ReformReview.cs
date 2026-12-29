using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ReformReview
{
    private static double Score(double value) => Math.Clamp(value, 0, 100);

    // Keep only the net effect of this package. In particular, a court
    // remedy may already have rolled back some of its restrictions.
    private static ReformDelta Add(ReformDelta changes, PoliticalAxes before, PoliticalAxes after, bool opening, double share = 1)
    {
        double Remaining(double value) => opening ? Math.Max(0, value) : Math.Min(0, value);
        return new(Remaining(changes.Competition + share * (after.Competition - before.Competition)),
            Remaining(changes.Liberties + share * (after.CivilLiberties - before.CivilLiberties)),
            Remaining(changes.Checks + share * (after.ExecutiveChecks - before.ExecutiveChecks)),
            Remaining(changes.Civilian + share * (after.CivilianControl - before.CivilianControl)));
    }

    internal static PendingReform Accumulate(CountryState country, RegimeState prior, RegimeState next,
        InstitutionState before, InstitutionState after)
    {
        var opening = prior.Programme == "Political opening";
        var changes = prior.PendingReform is { } pending && pending.Opening == opening ? pending :
            new PendingReform(InstitutionalReview.Cabinet(country, prior), opening, default, default, 0, null, false);
        return changes with
        {
            Law = Add(changes.Law, before.Laws.Axes, after.Laws.Axes, opening),
            Practice = Add(changes.Practice, before.Practice.Axes, after.Practice.Axes, opening),
            Bias = Math.Max(0, changes.Bias + (next.ElectoralBias - prior.ElectoralBias)),
            Ban = next.SuppressedParty != prior.SuppressedParty ? next.SuppressedParty : changes.Ban,
            TermLimitsLifted = changes.TermLimitsLifted || !prior.UnlimitedTerms && next.UnlimitedTerms
        };
    }

    internal static RegimeState Relief(RegimeState g, RegimeState prior, InstitutionState before, InstitutionState after)
    {
        if (g.PendingReform is not { Opening: false } changes ||
            prior.PendingReform is not { } old || changes.Bias >= old.Bias || g.ElectoralBias >= prior.ElectoralBias)
            return g;
        var share = (old.Bias - changes.Bias) / (prior.ElectoralBias - g.ElectoralBias);
        return g with
        {
            PendingReform = changes with
            {
                Law = Add(changes.Law, before.Laws.Axes, after.Laws.Axes, false, share),
                Practice = Add(changes.Practice, before.Practice.Axes, after.Practice.Axes, false, share)
            }
        };
    }

    // A minority in an elected house can challenge the enacted restrictions,
    // even if it did not have the votes to stop them. An appointed bloc or
    // a purely consultative chamber cannot file on behalf of the electorate.
    internal static PendingReform? Appeal(CountryState country, RegimeState g, PoliticalAxes axes,
        PendingReform package, DateOnly on)
    {
        if (package.Opening || g.Suspended || g.Military || axes.ExecutiveChecks < 25 ||
            package is { Bias: < 3, TermLimitsLifted: false, Ban: null } ||
            country.Politics is not { } politics ||
            country.Assembly is not { Constituent: false, Provisional: false, Ballots.Count: > 0 } house ||
            !RegimeCalendar.ContestedMandate(country, g, on)) return null;
        var sponsor = package.Sponsor ?? InstitutionalReview.Cabinet(country, g);
        if (sponsor == null) return null;
        var occupied = house.Occupied();
        if (occupied == 0) return null;
        var minority = 0;
        foreach (var party in politics.Parties)
        {
            if (ElectionField.Alliance(g.Charter, party.Id) == ElectionField.Alliance(g.Charter, sponsor) ||
                InstitutionalPressure.InBloc(g, house.Cabinet, party.Id) ||
                !party.Admitted || party.Id == politics.System.Act?.ReservedParty ||
                !house.Seats.TryGetValue(party.Id, out var seats) || seats <= 0 ||
                !ElectionField.Permitted(g, g.Charter, party.Id, on, out _) ||
                !ElectionField.ReceivedVotes(house.Ballots, party.Id)) continue;
            minority += seats;
        }
        if (minority < .20 * occupied) return null;
        return package with { Hearing = ElectoralSafeguards.Hearing(country, g, on) };
    }

    internal static bool Annul(CountryState country, RegimeState g, PoliticalAxes axes,
        DateOnly on, double draw)
    {
        if (g.PendingReform is not { Opening: false, Hearing: { } due } || on < due ||
            g.Programme != null || g.Suspended || g.Military || country.Politics == null ||
            g.Emergency is { Outcome: EmergencyOutcome.Overridden, Ended: null }) return false;
        // Judicial independence at the decision date can have deteriorated
        // since filing. A change of cabinet alone does not determine the case.
        var independence = Math.Clamp((axes.ExecutiveChecks - 25) / 55, 0, 1);
        var trust = (g.Influence?.Trust.Courts ?? g.Resilience) / 100;
        var alignment = Repudiated(country, g) ? .18 : 0;
        var backing = .18 + .30 * trust + .002 * g.Resilience + alignment;
        return draw < independence * (1 - (country.Politics.Direction?.Capture ?? 0)) * backing;
    }

    internal static bool Repudiated(CountryState c, RegimeState g)
    {
        if (g.Suspended || g.Military || g.PendingReform is not { Sponsor: { } sponsor } changes ||
            c.Politics?.Direction is not { Power: >= .35 } cabinet || cabinet.Term != c.GovernmentTerm ||
            ElectionField.Alliance(g.Charter, cabinet.Party) == ElectionField.Alliance(g.Charter, sponsor) ||
            InstitutionalReview.Cabinet(c, g) != cabinet.Party ||
            c.Assembly is not { Caretaker: false, Constituent: false, Provisional: false, Pending: null } chamber ||
            InstitutionalPressure.InBloc(g, chamber.Cabinet, sponsor)) return false;
        // A reshuffle or a new partner with a compatible mandate is not a veto.
        return changes.Opening ? cabinet.Pressure > .08 :
            cabinet.Intent.Democracy > .55 && cabinet.Pressure == 0;
    }

    internal static PoliticalAxes Repeal(PoliticalAxes a, ReformDelta change) => a with
    {
        Competition = Score(a.Competition - change.Competition),
        CivilLiberties = Score(a.CivilLiberties - change.Liberties),
        ExecutiveChecks = Score(a.ExecutiveChecks - change.Checks),
        CivilianControl = Score(a.CivilianControl - change.Civilian)
    };

    internal static RegimeState Repeal(RegimeState g, PendingReform changes)
    {
        // Revoke the newest restrictions. A petition challenging older
        // rules is still valid for the portion that remains in force.
        var bias = Math.Max(0, g.ElectoralBias - changes.Bias);
        var claim = g.Petition;
        if (claim != null && claim.Bias > bias) claim = bias > 1e-8 ? claim with { Bias = bias } : null;
        return g with
        {
            PendingReform = null,
            ElectoralBias = bias,
            Petition = claim,
            // An opposition list restored during an opening needs a fresh
            // prohibition before it can be excluded from a later election.
            SuppressedParty = g.SuppressedParty == changes.Ban ? null : g.SuppressedParty,
            UnlimitedTerms = g.UnlimitedTerms && !changes.TermLimitsLifted
        };
    }
}

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void RepealReform(PendingReform changes, string reason)
        {
            Amend(a => ReformReview.Repeal(a, changes.Law), a => ReformReview.Repeal(a, changes.Practice));
            g = ReformReview.Repeal(g, changes);
            Record(reason, "constitutional_change");
        }

        private void DecideAppeal()
        {
            if (g.PendingReform is not { Hearing: { } due } package || date < due) return;
            if (ReformReview.Annul(result, g, Axes, date, Draw("constitutional appeal")))
                RepealReform(package, "Constitutional restrictions annulled");
            else
            {
                g = g with { PendingReform = null };
                Record("Constitutional challenge dismissed");
            }
        }

        private void HaltReform(bool repeal)
        {
            if (repeal && g.PendingReform is { } changes)
            {
                RepealReform(changes, "Provisional constitutional changes repealed");
            }
            g = g with { Programme = null, ReformMonths = 0, PendingReform = null, Cooldown = 6 };
            Record("Institutional changes halted");
        }
    }
}
