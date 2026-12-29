using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void ReviewSafeguards()
        {
            DecideAppeal();
            if (g.Petition is { } petition && date >= petition.Hearing)
            {
                var remedy = ElectoralSafeguards.Remedy(result, g, Axes, date, Draw("electoral petition"));
                g = g with { Petition = null };
                if (remedy > 0)
                {
                    // A judgment strikes down the contested rules. It cannot
                    // change votes already counted or designate a government.
                    var prior = g;
                    var before = institutions;
                    g = ElectoralSafeguards.SetBias(g, g.ElectoralBias - remedy);
                    Shift(.78 * remedy, .68 * remedy, .85 * remedy);
                    g = ReformReview.Relief(g, prior, before, institutions);
                    Record("Partisan electoral rules annulled", "constitutional_change");
                }
                else Record("Electoral challenge dismissed");
            }
            if (g.ElectoralBias >= 3 && g.Petition == null &&
                ElectoralSafeguards.File(result, g, Axes, date) is { } filed)
            {
                g = g with { Petition = filed };
                Record("Electoral rules challenged");
            }

            // The first civilian term can implement the guarantees it won.
            // Only close a gap with the ratified law, never rewrite the law.
            if (institutions.Transition != null || !SecureAccess || g.Programme != null ||
                !g.NewConstitution || g.PartyTerms == 0 || g.Elections?.FoundingCharter is not { } adopted ||
                adopted > date || date >= adopted.AddYears(g.Elections.TermYears) ||
                result.Assembly is not { Caretaker: false } house || house.Election < adopted ||
                !ContestedMandate(result, g, date)) return;
            var practice = CharterDraft.Enforce(result, g, Axes, institutions.Laws.Axes);
            if (practice != Axes) institutions = institutions with { Practice = institutions.Practice with { Axes = practice } };
        }
    }
}
