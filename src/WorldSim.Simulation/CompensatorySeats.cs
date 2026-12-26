using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CompensatorySeats
{
    internal static bool Applies(PoliticalLife life, CompensationDistricts plan, int seats)
    {
        if (life.System.Method is not ("Sainte-Laguë" or "D’Hondt") ||
            life.System.Act is { Allocation: not null } or { ReservedParty: not null } ||
            life.Power.CharterAdopted != null) return false;
        // A separate delegation can leave without invalidating the
        // apportionment of the other districts.
        var ordinary = 0;
        var total = plan.Total;
        foreach (var region in life.Regions)
        {
            if (plan.Areas.ContainsKey(region.Id)) ordinary++;
            else if (plan.Separate.TryGetValue(region.Id, out var n)) total += n;
            else return false;
        }
        return ordinary == plan.Areas.Count && total == seats;
    }

    // Only the seats exclusively elected by the departing electorate expire.
    // Keep the historical ballots intact. Pending votes use the new majority.
    internal static AssemblyState? Release(CountryState country, CountryDefinition definition, IReadOnlySet<string> leaving)
    {
        var chamber = country.Assembly;
        if (chamber == null || definition.Assembly?.Map?.Compensation is not { } plan ||
            country.Politics is not { } life || !Applies(life, plan, chamber.Seats.Values.Sum())) return chamber;
        Dictionary<string, int>? remaining = null;
        foreach (var region in life.Regions)
        {
            if (!leaving.Contains(region.Id) || !plan.Separate.TryGetValue(region.Id, out var count)) continue;
            remaining ??= chamber.Seats.ToDictionary(StringComparer.Ordinal);
            var held = chamber.Ballots?.FirstOrDefault(r => r.RegionId == region.Id)?.Seats;
            if (held != null)
            {
                foreach (var (id, number) in held) Deduct(id, number);
            }
            else if (HomeRule.Find(region.Id) is { } home)
            {
                Deduct(home.First.Id, count);
                Deduct(home.Second.Id, count);
                Deduct(home.Autonomy.Id, count);
            }
            Deduct("vacant", count);

            void Deduct(string id, int number)
            {
                if (count <= 0 || !remaining.TryGetValue(id, out var old)) return;
                var remove = Math.Min(old, Math.Min(number, count));
                if (remove == old) remaining.Remove(id);
                else remaining[id] = old - remove;
                count -= remove;
            }
        }
        return remaining == null ? chamber : chamber with { Seats = remaining.ToFrozenDictionary(StringComparer.Ordinal) };
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life,
        CompensationDistricts plan)
    {
        var mainland = life.Regions.Where(r => plan.Areas.ContainsKey(r.Id)).ToArray();
        var sainte = life.System.Method == "Sainte-Laguë";
        var districts = RegionalVoting.Apportion(mainland.ToDictionary(r => r.Id, r => (double)r.Eligible), plan.Districts);
        var national = new Dictionary<string, double>();
        var seats = new Dictionary<string, int>();
        var ballots = new List<RegionalBallot>(life.Regions.Length);
        var groups = plan.Areas.Values.Max() + 1;
        var areas = Enumerable.Range(0, groups).Select(_ => new Dictionary<string, double>()).ToArray();
        var votesCast = new long[groups];
        var mandates = new int[groups];
        foreach (var r in mainland)
        {
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, r), turnout);
            var count = (int)districts.GetValueOrDefault(r.Id);
            var area = plan.Areas[r.Id];
            mandates[area] += count;
            foreach (var (id, value) in votes)
            {
                national[id] = national.GetValueOrDefault(id) + value;
                areas[area][id] = areas[area].GetValueOrDefault(id) + value;
                votesCast[area] += value;
            }
            // Only a change of electoral law can replace the divisor.
            var local = PoliticalBallots.Divide(votes.ToDictionary(v => v.Key, v => (double)v.Value),
                count, 0, sainte, firstDivisor: sainte ? plan.FirstDivisor : 1);
            foreach (var (id, n) in local) seats[id] = seats.GetValueOrDefault(id) + n;
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, local));
        }
        var total = national.Values.Sum();
        var eligible = national.Where(p => Qualifies(p.Value, total, seats.ContainsKey(p.Key),
            Enumerable.Range(0, groups).Count(i => mandates[i] > 0 && votesCast[i] > 0 &&
                areas[i].GetValueOrDefault(p.Key) * mandates[i] >= votesCast[i]), life.System.Threshold, plan.RequiredAreas))
            .ToDictionary();
        // Allocate the national entitlement by largest remainders. Keep district
        // overhangs and repeat the quota calculation for the other parties.
        var remaining = plan.Total;
        while (eligible.Count > 0)
        {
            var allocation = RegionalVoting.Apportion(eligible, remaining);
            var overhang = eligible.Keys.Where(id => seats.GetValueOrDefault(id) > allocation.GetValueOrDefault(id)).ToArray();
            if (overhang.Length == 0)
            {
                foreach (var (id, n) in allocation)
                    if (n > 0) seats[id] = (int)n;
                break;
            }
            foreach (var id in overhang)
            {
                remaining -= seats[id];
                eligible.Remove(id);
            }
        }
        var vacant = plan.Total - seats.Values.Sum();
        if (vacant > 0) seats["vacant"] = vacant;
        foreach (var r in life.Regions)
        {
            if (!plan.Separate.TryGetValue(r.Id, out var size)) continue;
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var weights = HomeRule.Find(r.Id)?.Poll(r.LocalSupport) ?? PoliticalBallots.Weights(life, r);
            var votes = RegionalVoting.Apportion(weights, turnout);
            var winners = votes.Count == 0 ? new Dictionary<string, int> { ["vacant"] = size } :
                PoliticalBallots.Divide(votes.ToDictionary(v => v.Key, v => (double)v.Value), size, 0);
            foreach (var (id, n) in winners) seats[id] = seats.GetValueOrDefault(id) + n;
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, winners));
        }
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static bool Qualifies(double votes, double total, bool district, int areas, double threshold, int minimumAreas) =>
        district || areas >= minimumAreas || total > 0 && votes * 100 >= threshold * total;
}
