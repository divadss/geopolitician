using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private CivicRules? Franchise(ConstitutionalRules? charter) =>
            CivicCalendar.Rules(charter, institutions.Statutes?.Referenda == true,
                institutions.Statutes?.Referenda == true && charter?.Civic == null
                    ? country.Politics!.Regions.Sum(r => r.Eligible) : 0);

        private void ApplyTerritory(StateStructure old, ConstitutionalRules rules)
        {
            if (old == rules.Structure) return;
            Amend(a => a with
            {
                Decentralization = CharterRatification.Transfer(a.Decentralization, old, rules.Structure)
            });
            g = g with { Charter = rules, Form = rules.Form };
            Record(rules.Structure switch
            {
                StateStructure.Federal => "Federal charter ratified",
                StateStructure.Confederation => "Confederal compact ratified",
                StateStructure.Devolved => "Devolved government ratified",
                _ => "Unitary government ratified"
            }, "constitutional_change");
        }

        // A territorial amendment does not trigger a new executive, reset
        // terms, dissolve the chambers or displace existing civic safeguards.
        private void TerritorialAmendment()
        {
            if (g.Charter is not { } charter || g.Suspended || g.Programme != null ||
                institutions.Transition != null || g.NewConstitution && g.PartyTerms == 0 ||
                country.Assembly is not { Caretaker: false, Constituent: false, Provisional: false } ||
                country.ElectionCycle?.SuspendedOn != null ||
                country.Politics!.Regions.Length < 2) return;
            var bills = country.Politics.Bills;
            for (var i = bills.Length - 1; i >= 0; i--)
            {
                if (bills[i] is not
                    {
                        Title: "Regional powers", Status: "In force", Decided: { } vote,
                        Total: > 0
                    } bill || bill.Direction == 0) continue;
                if (vote < g.Since || vote <= g.LastRatification?.Date || vote < date.AddMonths(-12) ||
                    3L * bill.Yes < 2L * bill.Total || bill.PublicVote?.Kind == "Abrogative referendum") return;
                var target = CharterRatification.Proposal(charter.Structure, country.Politics,
                    Axes.Decentralization, Math.Sign(bill.Direction));
                if (target == charter.Structure) return;
                var support = .50 * (bill.Referendum ?? country.GovernmentSupport) +
                    .25 * power.Legitimacy + 25d * bill.Yes / bill.Total;
                var voteResult = CharterRatification.Count(country, charter.Structure, target,
                    Franchise(charter), false, support, date, Draw, bill);
                g = g with { LastRatification = voteResult };
                if (voteResult.Passed) ApplyTerritory(charter.Structure, charter with { Structure = target });
                else Record("Territorial amendment rejected", "constitutional_change");
                return;
            }
        }
    }
}
