using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectoralAlliances
{
    internal static string? Origin(string id) => id switch
    {
        "IT-DS" or "IT-PPI" or "IT-VERDI" or "IT670" => "Olive Tree",
        "IT-FI" or "IT-AN" or "IT-CCD" or "IT660" => "House of Freedoms",
        _ => null
    };

    internal static bool Allied(PoliticalParty a, PoliticalParty b) =>
        a.Organization?.Bloc is { } bloc && b.Organization?.Bloc == bloc;

    // Endorse a common district candidate without merging membership, manifestos or list votes.
    internal static void Endorse(List<PoliticalParty> parties, PartySystem? memory, DateOnly date)
    {
        var blocs = new Dictionary<string, List<PoliticalParty>>();
        foreach (var p in parties.Where(x => x.Admitted).OrderByDescending(x => x.Support))
        {
            var origin = Origin(p.Id);
            var name = origin ?? (p.Id == "IT47" && date.Year >= 2001 ? "House of Freedoms" : null);
            if (name == null) continue;
            if (!blocs.TryGetValue(name, out var group)) blocs[name] = group = [];
            if (group.Any(q => (memory?.Trust(q.Id, p.Id) ?? 50) < 25 || p.Program.Distance(q.Program) > 29)) continue;
            group.Add(p);
        }
        for (int i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            if (p.Organization is not { } organization) continue;
            var bloc = blocs.FirstOrDefault(b => b.Value.Count > 1 && b.Value.Contains(p)).Key;
            parties[i] = p with { Organization = organization with { Bloc = bloc } };
        }
    }

    internal static int DistrictCount(PoliticalSystem system, string id, DateOnly date, int seats)
    {
        if (id == "ITA")
        {
            if (date.Year <= 2005) return (int)Math.Round(seats * 475d / 630);
            if (date.Year < 2018) return 0;
            return (int)Math.Round(seats * (date.Year < 2022 ? 232d / 630 : 147d / 400));
        }
        return system.Method switch
        {
            "Plurality" or "Two rounds" or "Alternative vote" or "Transferable vote" => seats,
            "Parallel" or "Mixed compensatory" => seats / 2,
            _ => 0
        };
    }

    internal static Dictionary<string, double> Candidates(PoliticalParty[] parties,
        Dictionary<string, double> weights, string region, DateOnly date)
    {
        var nominations = new Dictionary<string, double>(weights);
        foreach (var bloc in parties.Where(p => p.Organization?.Bloc != null).GroupBy(p => p.Organization!.Bloc))
        {
            var votes = bloc.Sum(p => weights.GetValueOrDefault(p.Id));
            var draw = RandomEventCalendar.Sample(0, date, "nomination", region + bloc.Key) * votes;
            var nominee = bloc.First().Id;
            foreach (var p in bloc)
            {
                draw -= weights.GetValueOrDefault(p.Id);
                if (draw >= 0) continue;
                nominee = p.Id;
                break;
            }
            foreach (var p in bloc) nominations.Remove(p.Id);
            nominations[nominee] = votes;
        }
        return nominations;
    }

    internal static Dictionary<string, int> ItalianLists(Dictionary<string, double> votes, PoliticalParty[] parties,
        Dictionary<string, int> district, int seats, DateOnly date)
    {
        var total = votes.Values.Sum();
        if (date.Year <= 2005)
        {
            // Approximate scorporo with district seat shares where individual runner-up votes are unavailable.
            var discount = .55 * total / Math.Max(1, district.Values.Sum());
            var lists = votes.Where(x => x.Value >= .04 * total)
                .ToDictionary(x => x.Key, x => Math.Max(.05 * x.Value, x.Value - district.GetValueOrDefault(x.Key) * discount));
            return PoliticalBallots.Divide(lists.Count > 0 ? lists : votes, seats, 0);
        }
        var groups = parties.Where(p => votes.ContainsKey(p.Id)).GroupBy(p => p.Organization?.Bloc ?? p.Id).ToArray();
        var listsByGroup = new Dictionary<string, Dictionary<string, double>>();
        var eligible = new Dictionary<string, double>();
        // Thresholds refer to the national vote, including for members of a qualifying bloc.
        foreach (var group in groups)
        {
            var members = group.ToDictionary(p => p.Id, p => votes[p.Id]);
            var combined = members.Values.Sum();
            if (members.Count > 1 && combined >= .10 * total)
            {
                var cutoff = (date.Year < 2018 ? .02 : .03) * total;
                var lists = members.Where(x => x.Value >= cutoff).ToDictionary();
                if (date.Year < 2018 && lists.Count < members.Count)
                {
                    var runnerUp = members.Where(x => x.Value < cutoff).MaxBy(x => x.Value);
                    lists[runnerUp.Key] = runnerUp.Value;
                }
                if (lists.Count == 0) continue;
                listsByGroup[group.Key] = lists;
                eligible[group.Key] = date.Year < 2018 ? combined :
                    members.Values.Where(x => x >= .01 * total).Sum();
            }
            else
                foreach (var (id, value) in members.Where(x => x.Value >= (date.Year < 2018 ? .04 : .03) * total))
                {
                    eligible[id] = value;
                    listsByGroup[id] = new() { [id] = value };
                }
        }
        if (eligible.Count == 0) return PoliticalBallots.Divide(votes, seats, 0);
        var allocation = PoliticalBallots.Divide(eligible, seats, 0);
        if (date.Year < 2018 && eligible.Count > 1)
        {
            var winner = eligible.MaxBy(x => x.Value).Key;
            var floor = (int)Math.Round(seats * 340d / 630);
            if (allocation.GetValueOrDefault(winner) < floor)
            {
                eligible.Remove(winner);
                allocation = PoliticalBallots.Divide(eligible, seats - floor, 0);
                allocation[winner] = floor;
            }
        }
        var result = new Dictionary<string, int>();
        foreach (var (id, count) in allocation)
            foreach (var item in PoliticalBallots.Divide(listsByGroup[id], count, 0))
                result[item.Key] = item.Value;
        return result;
    }
}
