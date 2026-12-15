using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    // Proxies for relative leverage, not seat counts. The latter come from the assembly.
    private void LocalBlocs(string[] names, double[] weights)
    {
        switch (country.Id)
        {
            case "PLW":
                names[1] = "Traditional leaders";
                names[2] = "State delegates";
                weights[2] *= 1.65;
                break;
            case "FSM":
                names[2] = "State delegations";
                weights[2] *= 1.8;
                break;
            case "TON":
                names[1] = "Nobles";
                names[2] = "People’s representatives";
                weights[1] = weights[2] = 30;
                break;
            case "MCO":
                names[1] = "National Council";
                names[2] = "Municipal council";
                weights[1] *= 1.6;
                break;
            case "VAT":
                names[1] = "College of Cardinals";
                names[2] = "Pontifical Commission";
                weights[1] *= 2;
                break;
            case "PSX":
                names[1] = "Legislative Council";
                names[2] = "Local councils";
                break;
        }
    }

    private bool CongressRenewal(Politician leader, double support, double approval)
    {
        if (state.Assembly is not { Provisional: false } chamber || country.ElectionLaw is not { } law ||
            chamber.Election <= (prior?.AsOf ?? law.PreviousElection)) return false;
        // Ten district seats are contested every two years. The four at-large
        // members eligible for the presidency are elected every second poll.
        bool full = (chamber.Election.Year - law.PreviousElection.Year) % 4 == 0;
        if (!full)
        {
            Record("Partial renewal", "Ten district seats renewed in Congress.");
            return false;
        }
        int yes = MembersSupporting("president", 14, .55 * support + .45 * approval);
        bool renew = yes >= 8 && leader.Health >= 23;
        Record("Congressional election", $"{leader.Name} received {yes}/14 votes. " +
            (renew ? "Mandate renewed." : "Congress selected another at-large member."), true);
        return !renew;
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
        if (chamber == null) return (yes, total, null, null, passed);
        var key = $"division/{bill.Title}/{bill.Proposed:yyyy-MM-dd}";
        var court = .6 * power.Loyalty + .4 * power.Legitimacy;
        var local = .7 * power.Approval + .3 * power.Legitimacy;
        if (country.Id is "TON" or "FSM" or "VAT" or "NRU" or "TUV" or "PLW")
        {
            total = chamber.Seats.Values.Sum();
            yes = 0;
            division.Clear();
            foreach (var (group, seats) in chamber.Seats)
            {
                // Palau elects one delegate per state. The atlas groups the
                // sixteen constituencies into four economic regions.
                if (country.Id == "PLW" && seats == 16 && prior is { Regions.Length: 4 })
                {
                    int votes = 0;
                    foreach (var r in prior.Regions)
                    {
                        var count = r.Id switch { "PW-227" => 5, "PW-224" => 3, _ => 4 };
                        votes += MembersSupporting(key + group + r.Id, count, .75 * local + .25 * r.Authority);
                    }
                    yes += division[group] = votes;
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
            if (country.Id == "FSM")
            {
                int? states = 3 * yes >= 2 * total ? MembersSupporting(key + "/states", 4, local + 5) : null;
                return (yes, total, states, null, states >= 3);
            }
            passed = 2 * yes > total;
        }
        if (passed && country.Id is "MCO" or "TON")
        {
            var tension = bill.Title == "Electoral safeguards" ? 22 : 0;
            bool assent = Draw(key + "/assent") * 100 < Score(46 + .8 * court - tension);
            return (yes, total, null, assent, assent);
        }
        return (yes, total, null, null, passed);
    }
}
