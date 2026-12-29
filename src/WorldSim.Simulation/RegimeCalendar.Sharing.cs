using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void Participation()
        {
            var charter = g.Charter;
            var rules = PowerSharing.Rules(charter);
            if (g.Suspended || rules is not { Members: >= 2 })
            {
                if (g.College != null) g = g with { College = null };
            }
            else
            {
                var old = g.College;
                var directory = charter!.Executive == ExecutiveModel.Directory;
                var college = PowerSharing.Elect(rules, old, result.Politics!, result.Assembly, directory, date);
                if (old != null && old.Elected != college.Elected)
                    Record("Collective presidency renewed", "executive_appointed");
                else if (old != null && old.ChairSince != college.ChairSince)
                    Record("Chair of the presidency rotated", "executive_appointed");
                g = g with { College = college };
                if (directory && rules.RotationMonths > 0)
                {
                    var id = college.Delegates[college.Chair].Party;
                    var affiliation = result.Politics!.Parties.FirstOrDefault(p => p.Id == id)?.Name ?? "Independent";
                    result = result with { NationalOffice = new(null, college.ChairSince, affiliation) };
                }
            }

            // Preserve registration across a temporary exclusion, but only
            // for the ballot to which the decision actually applied.
            if (g.Vetting != null || g.Registration != null)
            {
                var standing = ElectionCommission.Standing(result, g);
                if (standing != g.Registration) g = g with { Registration = standing };
            }
            if (g.Suspended || charter == null)
            {
                if (g.Vetting != null) g = g with { Vetting = null };
                return;
            }
            var guardian = charter.Procedure.GuardianReview;
            var legislative = result.NextElection;
            var presidential = result.ExecutiveCycle?.NextElection ?? g.Presidency?.Next ?? DateOnly.MaxValue;
            var election = legislative < presidential ? legislative : presidential;
            var upcoming = election >= date && election <= date.AddMonths(guardian ? 3 : 1);
            var prior = g.Vetting;
            if (!guardian && !upcoming && prior == null) return;
            var sponsor = guardian ? null : ElectionCommission.Sponsor(result, g, Axes, date);
            if (prior != null && prior.Expires > date && prior.CommissionParty == sponsor &&
                (guardian || sponsor != null)) return;
            if (!upcoming || !guardian && sponsor == null)
            {
                if (prior != null) g = g with { Vetting = null };
                return;
            }
            var life = result.Politics!;
            var review = sponsor == null
                ? PowerSharing.Screen(life.Parties, date, election, Axes, life.Power, Draw)
                : ElectionCommission.Screen(life, g, sponsor, date, election, Draw);
            g = g with { Vetting = review };
            if (review.Excluded.IsEmpty) return;
            var parties = life.Parties.ToBuilder();
            double total = 0;
            for (var i = 0; i < parties.Count; i++)
            {
                var party = parties[i];
                if (review.Bars(party.Id, date))
                    parties[i] = party with { Admitted = false, Campaign = 0, Official = 0 };
                else if (party.Admitted)
                    total += party.Official;
            }
            if (total > 0)
                for (var i = 0; i < parties.Count; i++)
                    if (parties[i].Admitted)
                        parties[i] = parties[i] with { Official = 100 * parties[i].Official / total };
            result = result with { Politics = life with { Parties = parties.ToImmutable() } };
            g = g with { Protest = Clamp(g.Protest + 2.5 * review.Excluded.Length / Math.Max(1, parties.Count)) };
            Record(sponsor == null ? "Candidates excluded by constitutional council" :
                "Electoral commission rejected opposition lists", "candidate_review");
        }
    }
}
