using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class SwissInstitutions
{
    private static readonly string[] Portfolios =
        ["Finance", "Social affairs", "Administration", "Education", "Foreign affairs", "Defence", "Transport"];
    private static readonly string[] Opening = ["CH6", "CH5", "CH4", "CH4", "CH1", "CH5", "CH1"];

    // Council slots persist across presidencies. The next legislature may change the balance.
    internal static ImmutableArray<Minister> Council(AssemblyState? assembly, ImmutableArray<PoliticalParty> parties)
    {
        var ranked = parties.Where(p => p.Admitted).OrderByDescending(p => assembly?.Seats.GetValueOrDefault(p.Id) ?? 0)
            .ThenByDescending(p => p.Support).ThenBy(p => p.Id, StringComparer.Ordinal).Take(4).ToArray();
        if (ranked.Length == 0) ranked = [parties.MaxBy(p => p.Support)!];
        int[] slots = [3, 0, 1, 1, 2, 0, 2];
        return [.. Portfolios.Select((office, i) =>
        {
            var party = assembly?.Election.Year < 2000 ? parties.FirstOrDefault(p => p.Id == Opening[i]) : null;
            party ??= ranked[slots[i] % ranked.Length];
            return new Minister(office, party.Name, "", .6 * party.Cohesion + .4 * party.Credibility, party.Credibility);
        })];
    }

    internal static string Chair(ImmutableArray<Minister> council, int year) =>
        council[((year - 2000) % 7 + 7) % 7].Party;

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        CountryDefinition definition, PoliticalLife life)
    {
        var populations = definition.Regions.ToDictionary(r => r.Id, r => (double)r.Population);
        var weights = life.Regions.ToDictionary(r => r.Id, r => populations.GetValueOrDefault(r.Id, Math.Max(1, r.Eligible)));
        var sizes = new Dictionary<string, int>();
        var remaining = 200;
        // Guarantee one seat to each small canton before largest-remainder apportionment.
        while (weights.Count > 0)
        {
            var quota = weights.Values.Sum() / remaining;
            var small = weights.Where(x => x.Value < quota).Select(x => x.Key).ToArray();
            if (small.Length == 0) break;
            foreach (var id in small)
            {
                sizes[id] = 1;
                weights.Remove(id);
                remaining--;
            }
        }
        foreach (var (id, count) in RegionalVoting.Apportion(weights, remaining)) sizes[id] = (int)count;
        Dictionary<string, int> totals = [];
        List<RegionalBallot> ballots = [];
        foreach (var canton in life.Regions)
        {
            var seats = sizes[canton.Id];
            var preferences = PoliticalBallots.Weights(life, canton);
            var turnout = (long)Math.Round(canton.Eligible * canton.Turnout / 100);
            var votes = RegionalVoting.Apportion(preferences, turnout);
            Dictionary<string, int> local = [];
            // Highest averages implement Hagenbach–Bischoff, with plurality in one-seat cantons.
            for (var i = 0; i < seats; i++)
            {
                var winner = votes.OrderByDescending(x => x.Value / (1d + local.GetValueOrDefault(x.Key)))
                    .ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
                local[winner] = local.GetValueOrDefault(winner) + 1;
                totals[winner] = totals.GetValueOrDefault(winner) + 1;
            }
            ballots.Add(new(canton.Id, canton.Eligible, turnout, votes, local));
        }
        return (totals.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static double Weight(string id) => id is "CH-AI" or "CH-AR" or "CH-BL" or "CH-BS" or "CH-OW" or "CH-NW" ? .5 : 1;

    internal static bool Accepted(double popular, double cantons, double total, bool constitutional) =>
        popular > 50 && (!constitutional || cantons > total / 2);
}

internal sealed partial class PoliticalMonth
{
    private Bill Consult(Bill bill, ImmutableArray<PoliticalParty> parties, ImmutableArray<Constituency> regions)
    {
        var ballot = bill.PublicVote!;
        var initiative = ballot.Kind == "Popular initiative";
        var mandatory = ballot.Kind == "Constitutional referendum";
        var threshold = initiative ? 100000 : 50000;
        var signatures = ballot.Signatures;
        if (!mandatory && ballot.Deadline >= date.AddMonths(-1))
        {
            var days = Math.Clamp(ballot.Deadline.DayNumber - date.AddMonths(-1).DayNumber, 0, date.DayNumber - date.AddMonths(-1).DayNumber);
            var backing = initiative ? parties.FirstOrDefault(p => p.Id == bill.Sponsor)?.Support ?? 10 :
                100d * (bill.Total - bill.Yes) / Math.Max(1, bill.Total);
            var mobilized = (.3 + Draw("petition/" + bill.Title)) * (.3 + backing / 35);
            signatures += (int)Math.Round(regions.Sum(r => (double)r.Eligible) * days * mobilized *
                (initiative ? .000075 : .000115));
            ballot = ballot with { Signatures = signatures };
        }
        if (date < ballot.Deadline) return bill with { PublicVote = ballot };
        if (!mandatory && signatures < threshold)
            return bill with { PublicVote = ballot, Status = initiative ? "Rejected" : "Adopted", Decided = date };

        double yes = 0, votes = 0, cantons = 0, total = 0;
        foreach (var region in regions)
        {
            double preference = 0, support = 0;
            for (var j = 0; j < parties.Length; j++)
            {
                var position = Position(parties[j].Program, bill.Title);
                preference += region.Support[j] * (bill.Direction < 0 ? 100 - position : position);
                support += region.Support[j];
            }
            var local = Score(.75 * preference / Math.Max(.001, support) + .25 * (region.LocalSupport ?? state.GovernmentSupport)
                + 18 * (Draw("ballot/" + bill.Title + region.Id) - .5));
            var cast = region.Eligible * region.Turnout / 100;
            yes += cast * local;
            votes += cast;
            total += SwissInstitutions.Weight(region.Id);
            if (local > 50) cantons += SwissInstitutions.Weight(region.Id);
        }
        var result = yes / Math.Max(1, votes);
        var passed = SwissInstitutions.Accepted(result, cantons, total, country.Id == "CHE" && (initiative || mandatory));
        Record(ballot.Kind, bill.Title + (passed ? " · Adopted" : " · Rejected"), true);
        return bill with
        {
            Status = passed ? "Adopted" : "Rejected",
            Decided = date,
            Referendum = result,
            PublicVote = ballot with { CantonsYes = country.Id == "CHE" ? cantons : null, CantonsTotal = country.Id == "CHE" ? total : null }
        };
    }
}
