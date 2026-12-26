using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    // One observer profile supplies the opening leverage of local bodies.
    // Transfers of power discard it. Seat counts live only in the assembly.
    private void LocalBlocs(string[] names, double[] weights, double competition)
    {
        if (country.Authority?.Groups is not { } groups) return;
        foreach (var group in groups)
        {
            var index = group.Role switch { BlocRole.Local => 2, BlocRole.Public => 5, _ => 1 };
            names[index] = group.Name;
            weights[index] = (group.Influence ?? weights[index]) * group.Scale +
                group.Competition * competition + group.Checks * axes.ExecutiveChecks;
        }
    }

    private int MembersSupporting(string key, int seats, double backing)
    {
        int count = 0;
        for (int i = 0; i < seats; i++)
            if (Draw($"{key}/{i}") * 100 < Score(backing)) count++;
        return count;
    }

    private (int Yes, int Total, int? Delegations, bool? Assent, bool Passed) ChamberVote(
        Bill bill, PowerBalance power, AssemblyState? chamber, Dictionary<string, int> division,
        int yes, int total, bool passed)
    {
        if (chamber == null || Representation?.MemberVotes != true) return (yes, total, null, null, passed);
        var key = $"division/{bill.Title}/{bill.Proposed:yyyy-MM-dd}";
        var court = .6 * power.Loyalty + .4 * power.Legitimacy;
        var local = .7 * power.Approval + .3 * power.Legitimacy;
        total = PoliticalBallots.Occupied(chamber);
        yes = 0;
        division.Clear();
        foreach (var (group, seats) in chamber.Seats)
        {
            if (PoliticalBallots.Vacant(group)) continue;
            // Grouping small regions in the atlas never changes the number
            // of delegates. Use the national backing for missing districts.
            if (Representation.Constituencies is { } weights && seats == total && prior != null)
            {
                int votes = 0, represented = 0;
                foreach (var r in prior.Regions)
                {
                    var count = Math.Min(seats - represented, weights.GetValueOrDefault(r.Id));
                    votes += MembersSupporting(key + group + r.Id, count, .75 * local + .25 * r.Authority);
                    represented += count;
                }
                yes += division[group] = votes + MembersSupporting(key + group, seats - represented, local);
                continue;
            }
            var backing = group switch
            {
                "nobles-representatives" => court + 6,
                "appointed-ministers" or "appointed-commissioners" => court + 28,
                _ => local
            };
            yes += division[group] = MembersSupporting(key + group, seats, backing);
        }
        // Separate readings. The state delegations ratify only after the
        // specified supermajority of individual members has approved.
        var groups = Representation.Delegations;
        if (groups > 0)
        {
            int? states = total > 0 && 3 * yes >= 2 * total ? MembersSupporting(key + "/states", groups, local + 5) : null;
            return (yes, total, states, null, 3 * states >= 2 * groups);
        }
        return (yes, total, null, null, 2 * yes > total);
    }
}
