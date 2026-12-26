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

            // Review a single slate before a contest. A later year, a new
            // election and a repeal must not inherit a permanent blacklist.
            if (g.Suspended || charter?.Procedure.GuardianReview != true)
            {
                if (g.Vetting != null) g = g with { Vetting = null };
                return;
            }
            var expiry = g.Vetting?.Expires;
            if (expiry > date) return;
            var legislative = result.NextElection;
            var presidential = result.ExecutiveCycle?.NextElection ?? g.Presidency?.Next ?? DateOnly.MaxValue;
            var election = legislative < presidential ? legislative : presidential;
            if (election < date || election > date.AddMonths(3))
            {
                if (g.Vetting != null) g = g with { Vetting = null };
                return;
            }
            var life = result.Politics!;
            var review = PowerSharing.Screen(life.Parties, date, election, Axes, life.Power, Draw);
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
            Record("Candidates excluded by constitutional council", "candidate_review");
        }
    }
}
