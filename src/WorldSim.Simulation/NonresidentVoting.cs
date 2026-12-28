using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class NonresidentVoting
{
    // One vote per resident. Regions may span several equal-size districts.
    // The external register is a separate electorate and never increases
    // resident turnout or the population used to apportion domestic seats.
    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        CountryDefinition definition, NonresidentDistricts plan, DateOnly poll, List<RegionalBallot> ballots,
        double threshold, Dictionary<string, string> partners, long residentsAbroad, out NonresidentTally tally)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(Dictionary<string, int> seats)
        {
            foreach (var (id, count) in seats) result[id] = result.GetValueOrDefault(id) + count;
        }
        var domestic = new Dictionary<string, double>(StringComparer.Ordinal);
        long total = 0, eligible = 0;
        foreach (var ballot in ballots)
        {
            eligible += ballot.Eligible;
            foreach (var (id, votes) in ballot.Votes)
            {
                total += votes;
                domestic[id] = domestic.GetValueOrDefault(id) + votes;
            }
        }

        if (plan.Areas is { } areas)
        {
            var votes = areas.Select(_ => new Dictionary<string, long>(StringComparer.Ordinal)).ToArray();
            foreach (var ballot in ballots)
            {
                // A whole county needs no rounding. For split counties use
                // cumulative remainders so every integer party vote is conserved.
                var fractions = new List<(int District, double Fraction)>();
                for (var i = 0; i < areas.Length; i++)
                    if (areas[i].TryGetValue(ballot.RegionId, out var share))
                        fractions.Add((i, share));
                foreach (var (id, count) in ballot.Votes)
                {
                    double cumulative = 0;
                    long assigned = 0;
                    for (var j = 0; j < fractions.Count; j++)
                    {
                        var (slot, share) = fractions[j];
                        cumulative += share;
                        var through = j + 1 == fractions.Count ? count : (long)Math.Round(count * cumulative);
                        votes[slot][id] = votes[slot].GetValueOrDefault(id) + through - assigned;
                        assigned = through;
                    }
                }
            }
            foreach (var district in votes)
                Add(RegionalLists.Allocate(district, plan.DomesticSeats / areas.Length, partners, threshold));
        }
        else
        {
            // Where administrative regions match the constituencies, preserve
            // the registered voter distribution and let population change it.
            var population = definition.Regions.ToDictionary(r => r.Id, r => (double)r.Population, StringComparer.Ordinal);
            // A district can rejoin the voting roll after a territorial
            // settlement even though the opening census is now held by the
            // successor. Use the same electorate-to-population ratio as
            // the remaining districts for that district's live electorate.
            var roll = plan.Electorate!;
            double? ratio = null;
            double Weight(RegionalBallot ballot)
            {
                if (population.TryGetValue(ballot.RegionId, out var residents) &&
                    roll.TryGetValue(ballot.RegionId, out var registered))
                    return registered * (ballot.Eligible / Math.Max(1, residents));
                if (ratio == null)
                {
                    double known = 0, voters = 0;
                    foreach (var (region, count) in population)
                        if (count > 0 && roll.TryGetValue(region, out var openingRoll))
                        {
                            known += count;
                            voters += openingRoll;
                        }
                    ratio = known > 0 && voters > 0 ? voters / known : 1;
                }
                return ballot.Eligible * ratio.Value;
            }
            var weights = ballots.ToDictionary(b => b.RegionId, Weight, StringComparer.Ordinal);
            var sizes = PoliticalBallots.Divide(weights, plan.DomesticSeats, 0);
            for (var i = 0; i < ballots.Count; i++)
            {
                var ballot = ballots[i];
                var won = RegionalLists.Allocate(new(ballot.Votes, StringComparer.Ordinal),
                    sizes.GetValueOrDefault(ballot.RegionId), partners, threshold);
                Add(won);
                ballots[i] = ballot with { Seats = won.ToFrozenDictionary(StringComparer.Ordinal) };
            }
            var empty = plan.DomesticSeats - result.Values.Sum();
            if (empty > 0) result["vacant"] = result.GetValueOrDefault("vacant") + empty;
        }
        if (plan.ReservedGroup is { } group) result[group] = plan.Reserved;

        var opening = definition.Assembly!.Opening.Date;
        var memory = Math.Exp(-Math.Max(0, poll.DayNumber - opening.DayNumber) / (8 * 365.25));
        var mobilization = Math.Clamp(1 + .6 * (total / (double)Math.Max(1, eligible) - plan.DomesticTurnout / 100), .65, 1.25);
        var register = plan.Abroad.Sum(r => (long)r.Registered);
        long registered = 0, cast = 0;
        var mandates = 0;
        foreach (var district in plan.Abroad)
        {
            // Migration networks accumulate post-start residents. Only a
            // fraction of new arrivals are adults and registered to vote.
            var enrollment = district.Registered + (long)Math.Round(.5 * Math.Max(0, residentsAbroad) *
                district.Registered / register);
            var participation = district.ValidVotes / (double)district.Registered;
            var valid = (long)Math.Round(enrollment * Math.Min(1, participation * mobilization));
            var weights = Opinion(district, domestic, total, memory);
            var votes = RegionalVoting.Apportion(weights, valid);
            valid = votes.Values.Sum();
            var places = plan.ByTurnout ? Quota(plan, total, valid) : district.Seats;
            Add(RegionalLists.Allocate(votes, places, partners, threshold));
            registered += enrollment;
            cast += valid;
            mandates += places;
        }
        tally = new(registered, cast, mandates, plan.Reserved, plan.ByTurnout);
        return (result.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static int Quota(NonresidentDistricts plan, long domestic, long external) =>
        domestic <= 0 || external <= 0 ? 0 : (int)Math.Min(plan.Abroad[0].Seats,
            Math.Round((double)external * plan.DomesticSeats / domestic, MidpointRounding.AwayFromZero));

    private static Dictionary<string, double> Opinion(NonresidentRegister prior,
        Dictionary<string, double> home, long total, double memory)
    {
        var scores = new Dictionary<string, double>(home.Count, StringComparer.Ordinal);
        var known = prior.Support.Where(p => home.ContainsKey(p.Key)).Sum(p => p.Value);
        var rest = home.Where(p => !prior.Support.ContainsKey(p.Key)).Sum(p => p.Value);
        foreach (var (id, vote) in home)
        {
            var observed = prior.Support.TryGetValue(id, out var share) ? share :
                rest <= 0 ? 0 : (100 - known) * vote / rest;
            // A party no longer on the ballot cannot retain its external seats.
            scores[id] = memory * observed + (1 - memory) * 100 * vote / Math.Max(1, total);
        }
        return scores;
    }

    internal static List<RegionalBallot> Ballots(PoliticalLife life)
    {
        var result = new List<RegionalBallot>(life.Regions.Length);
        foreach (var region in life.Regions)
        {
            var valid = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, region), valid);
            result.Add(new(region.Id, region.Eligible, votes.Values.Sum(), votes));
        }
        return result;
    }
}
