using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectoralAlliances
{
    internal static bool Allied(PoliticalParty a, PoliticalParty b) =>
        a.Organization?.Bloc is { } bloc && b.Organization?.Bloc == bloc;

    // The local ballot and post-election talks must see the same pact.
    // Defections, loss of eligibility and policy distance can all end it.
    internal static bool Active(DistrictPact pact, IReadOnlyList<PoliticalParty> parties, PartySystem? memory)
    {
        PoliticalParty? a = null, b = null;
        for (var i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            if (!p.Admitted) continue;
            if (p.Id == pact.Main) a = p;
            if (p.Id == pact.Partner) b = p;
        }
        return a != null && b != null && (memory?.Trust(a.Id, b.Id) ?? 50) > 25 &&
            a.Program.Distance(b.Program) <= 29 && !PoliticalDirection.Incompatible(a, b);
    }

    internal static void EndorsePair(List<PoliticalParty> parties, PartySystem? memory, DistrictPact? pact)
    {
        var active = pact != null && Active(pact, parties, memory);
        for (var i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            var bloc = active && (p.Id == pact!.Main || p.Id == pact.Partner) ? "Joint district candidates" : null;
            if (p.Organization is { } org && org.Bloc != bloc)
                parties[i] = p with { Organization = org with { Bloc = bloc } };
        }
    }

    // Endorse a common district candidate without merging membership, manifestos or list votes.
    internal static void Endorse(List<PoliticalParty> parties, PartySystem? memory, ElectoralBloc[] alliances)
    {
        var index = new Dictionary<string, int>(parties.Count, StringComparer.Ordinal);
        for (var i = 0; i < parties.Count; i++) index[parties[i].Id] = i;
        var membership = new string?[parties.Count];
        foreach (var bloc in alliances)
        {
            var grouped = new List<int>(bloc.Members.Length);
            foreach (var i in bloc.Members.Select(id => index.GetValueOrDefault(id, -1))
                .Where(i => i >= 0 && parties[i].Admitted).OrderByDescending(i => parties[i].Support))
            {
                var p = parties[i];
                if (grouped.Any(other => (memory?.Trust(parties[other].Id, p.Id) ?? 50) < 25 ||
                    p.Program.Distance(parties[other].Program) > 29 || PoliticalDirection.Incompatible(p, parties[other]))) continue;
                grouped.Add(i);
            }
            if (grouped.Count > 1)
                foreach (var i in grouped) membership[i] = bloc.Name;
        }
        for (var i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            if (p.Organization is not { } organization || organization.Bloc == membership[i]) continue;
            parties[i] = p with { Organization = organization with { Bloc = membership[i] } };
        }
    }

    internal static int DistrictCount(PoliticalSystem system, int seats)
    {
        if (system.Act?.Districts is { } districts) return Math.Clamp(districts, 0, seats);
        return system.Method switch
        {
            "Plurality" or "Two rounds" or "Alternative vote" or "Transferable vote" or CandidateDistricts.SingleChoiceMethod => seats,
            "Parallel" or "Mixed compensatory" => seats / 2,
            _ => 0
        };
    }

    // Count nominations from a fixed party roster. The caller consumes
    // the returned candidate weights before counting the next district.
    internal sealed class Nominations(PoliticalParty[] parties)
    {
        private readonly (string Name, string[] Members)[] blocs = parties.Where(p => p.Organization?.Bloc != null)
            .GroupBy(p => p.Organization!.Bloc!, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => (g.Key, g.Select(p => p.Id).ToArray())).ToArray();
        private readonly Dictionary<string, double> candidates = new(parties.Length, StringComparer.Ordinal);
        private readonly string[] keys = new string[parties.Length];
        private string? lastRegion;

        internal Dictionary<string, double> Candidates(Dictionary<string, double> weights, string region, DateOnly date, int district = 0)
        {
            if (blocs.Length == 0) return weights;
            if (lastRegion != region)
            {
                for (var i = 0; i < blocs.Length; i++) keys[i] = region + blocs[i].Name;
                lastRegion = region;
            }
            candidates.Clear();
            foreach (var (id, value) in weights) candidates.Add(id, value);
            for (var i = 0; i < blocs.Length; i++)
            {
                var members = blocs[i].Members;
                double votes = 0;
                foreach (var id in members)
                    if (candidates.Remove(id, out var share)) votes += share;
                var draw = RandomEventCalendar.Sample(district, date, "nomination", keys[i]) * votes;
                var nominee = members[0];
                foreach (var id in members)
                {
                    draw -= weights.GetValueOrDefault(id);
                    if (draw >= 0) continue;
                    nominee = id;
                    break;
                }
                candidates[nominee] = votes;
            }
            return candidates;
        }
    }

    internal static Dictionary<string, int> ItalianLists(Dictionary<string, double> votes, PoliticalParty[] parties,
        Dictionary<string, int> district, int seats, string listRule, double threshold = 4)
    {
        var total = votes.Values.Sum();
        if (listRule == "Offset")
        {
            // Approximate scorporo with district seat shares where individual runner-up votes are unavailable.
            var discount = .55 * total / Math.Max(1, district.Values.Sum());
            var lists = votes.Where(x => x.Value >= threshold / 100 * total)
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
                var cutoff = (listRule == "Majority bonus" ? .02 : .03) * total;
                var lists = members.Where(x => x.Value >= cutoff).ToDictionary();
                if (listRule == "Majority bonus" && lists.Count < members.Count)
                {
                    var runnerUp = members.Where(x => x.Value < cutoff).MaxBy(x => x.Value);
                    lists[runnerUp.Key] = runnerUp.Value;
                }
                if (lists.Count == 0) continue;
                listsByGroup[group.Key] = lists;
                eligible[group.Key] = listRule == "Majority bonus" ? combined :
                    members.Values.Where(x => x >= .01 * total).Sum();
            }
            else
                foreach (var (id, value) in members.Where(x => x.Value >= (listRule == "Majority bonus" ? .04 : .03) * total))
                {
                    eligible[id] = value;
                    listsByGroup[id] = new() { [id] = value };
                }
        }
        if (eligible.Count == 0) return PoliticalBallots.Divide(votes, seats, 0);
        var allocation = PoliticalBallots.Divide(eligible, seats, 0);
        if (listRule == "Majority bonus" && eligible.Count > 1)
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
