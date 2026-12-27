using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct PresidentialScore(ElectionCandidate Candidate, double Votes);

// Queried only on a presidential ballot. No additional polling of regions
// or redistribution of votes takes place during ordinary daily ticks.
internal static class PresidentialBallots
{
    internal static readonly PresidentialRule Majority = new();

    internal static DateOnly NextRound(ExecutiveElectionLaw law, DateOnly first)
    {
        var days = Math.Min(law.RunoffDelayDays ?? 14, DateOnly.MaxValue.DayNumber - first.DayNumber);
        var second = first.AddDays(days);
        if (law.Voting?.LastWeekday == true)
        {
            var end = new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month));
            var final = end.AddDays(-((int)end.DayOfWeek - (int)law.PollingWeekday + 7) % 7);
            if (final > first) second = final;
        }
        else if (law.Voting?.SecondMonth is { } month && month > first.Month)
            second = ElectionCalendar.ProjectPolling(first.Year, month, law.PollingWeekday, 1, 1);
        return second;
    }

    internal static bool VotesCast(PoliticalLife? life)
    {
        if (life == null || life.Regions.IsDefaultOrEmpty) return true;
        foreach (var region in life.Regions)
            if (region.Eligible > 0 && region.Turnout > 0 && Math.Round(region.Eligible * region.Turnout / 100) > 0) return true;
        return false;
    }

    internal static PresidentialScore[] Rank(IEnumerable<ElectionCandidate> choices, ExecutiveCycle cycle,
        double support)
    {
        // At most one ticket per group. Do not assign multiple votes to an
        // elector just because a party supplied more than one nomination.
        // Acting service confers no party mandate. An independent's weight
        // already includes the response to approval in the nomination.
        var holder = cycle.Officeholder;
        var governing = holder.Acting || ExecutiveCampaigns.Unaffiliated(holder) ? null : holder.PartyId;
        return choices.DistinctBy(c => c.PartyId, StringComparer.Ordinal)
            .Select(c => new PresidentialScore(c, c.Weight *
                (governing != null && c.PartyId == governing ? (50 + support) / 100 : 1)))
            .OrderByDescending(item => item.Votes)
            .ThenBy(item => item.Candidate.PartyId, StringComparer.Ordinal).ToArray();
    }

    internal static bool HasSpread(PresidentialRule rule, PoliticalLife? life, string party, string? finalist = null)
    {
        if (life == null || life.Regions.IsDefaultOrEmpty) return false;
        int index = -1, other = -1;
        for (var i = 0; i < life.Parties.Length; i++)
            if (life.Parties[i].Id == party) index = i;
            else if (life.Parties[i].Id == finalist) other = i;
        if (index < 0 || finalist != null && other < 0) return false;
        int total = 0, qualified = 0;
        foreach (var region in life.Regions)
        {
            if (region.Eligible <= 0) continue;
            total++;
            if (region.Turnout <= 0 || region.Support.Length != life.Parties.Length) continue;
            var votes = region.Support[index];
            var valid = 0d;
            if (other >= 0) valid = votes + region.Support[other];
            else
                for (var i = 0; i < region.Support.Length; i++)
                    if (life.Parties[i].Admitted) valid += region.Support[i];
            if (valid > 0 && votes * 100 >= rule.Share * valid) qualified++;
        }
        return total > 0 && qualified * rule.Of >= total * rule.Districts;
    }

    // Some constitutions give the second place to the challenger carrying
    // the most states. National totals settle ties between those challengers.
    internal static PresidentialScore RunnerUp(PresidentialRule rule, PoliticalLife? life, PresidentialScore[] ranked)
    {
        if (!rule.RegionalFinalist || ranked.Length == 2 || life == null || life.Regions.IsDefaultOrEmpty)
            return ranked[1];
        Span<int> wins = life.Parties.Length <= 128 ? stackalloc int[life.Parties.Length] : new int[life.Parties.Length];
        wins.Clear();
        foreach (var region in life.Regions)
        {
            if (region.Eligible <= 0 || region.Turnout <= 0 || region.Support.Length != life.Parties.Length) continue;
            var best = -1;
            var high = 0d;
            var tied = false;
            for (var i = 0; i < life.Parties.Length; i++)
            {
                if (!life.Parties[i].Admitted) continue;
                if (region.Support[i] > high) (best, high, tied) = (i, region.Support[i], false);
                else if (region.Support[i] == high) tied = true;
            }
            if (!tied && best >= 0) wins[best]++;
        }
        var result = ranked[1];
        var most = 0;
        for (var i = 1; i < ranked.Length; i++)
            for (var j = 0; j < wins.Length; j++)
                if (wins[j] > most && life.Parties[j].Id == ranked[i].Candidate.PartyId)
                    (result, most) = (ranked[i], wins[j]);
        return result;
    }

    // One preferential ballot. A full ranking removes the last candidate
    // repeatedly. A limited ranking transfers directly to the top two, with
    // exhausted preferences left out of the final count.
    internal static ElectionCandidate? Preferences(PoliticalLife? life, PresidentialScore[] ranked, int preferences)
    {
        if (ranked.Length == 0) return null;
        if (ranked.Length == 1 || ranked[0].Votes * 2 > ranked.Sum(x => x.Votes)) return ranked[0].Candidate;
        var parties = Partisans(life, ranked);
        var votes = ranked.Select(x => x.Votes).ToArray();
        if (preferences > 0)
        {
            for (var i = 2; i < votes.Length; i++)
            {
                double left = Affinity(life, parties[i], parties[0]), right = Affinity(life, parties[i], parties[1]);
                var ratio = left / (left + right);
                // The voter can stop before ranking either finalist.
                var transferable = votes[i] * (1 - Math.Pow(1 - Math.Min(1, (left + right) / (votes.Length - 1)), preferences - 1));
                votes[0] += transferable * ratio;
                votes[1] += transferable * (1 - ratio);
            }
            return votes[0] == votes[1] ? null : ranked[votes[0] > votes[1] ? 0 : 1].Candidate;
        }
        Span<double> weights = votes.Length <= 128 ? stackalloc double[votes.Length] : new double[votes.Length];
        for (var remaining = votes.Length; remaining > 1; remaining--)
        {
            int best = -1, last = -1;
            var sum = 0d;
            for (var i = 0; i < votes.Length; i++)
            {
                if (votes[i] < 0) continue;
                sum += votes[i];
                if (best < 0 || votes[i] > votes[best]) best = i;
                if (last < 0 || votes[i] <= votes[last]) last = i;
            }
            if (votes[best] * 2 > sum) return ranked[best].Candidate;
            if (remaining == 2) return null;
            var freed = votes[last];
            votes[last] = -1;
            var total = 0d;
            for (var i = 0; i < votes.Length; i++)
                if (votes[i] >= 0) total += weights[i] = Affinity(life, parties[last], parties[i]);
            for (var i = 0; i < votes.Length; i++)
                if (votes[i] >= 0) votes[i] += freed * weights[i] / total;
        }
        return null;
    }

    private static PoliticalParty?[] Partisans(PoliticalLife? life, PresidentialScore[] ranked)
    {
        var parties = new PoliticalParty?[ranked.Length];
        if (life != null)
            for (var i = 0; i < ranked.Length; i++)
                parties[i] = Find(life, ranked[i].Candidate.PartyId);
        return parties;
    }

    private static PoliticalParty? Find(PoliticalLife? life, string id)
    {
        if (life != null)
            foreach (var party in life.Parties)
                if (party.Id == id) return party;
        return null;
    }

    private static double Affinity(PoliticalLife? life, PoliticalParty? source, PoliticalParty? target)
    {
        if (target == null || source == null) return 1;
        if (source == target) return 10;
        var trust = life?.PartiesDetail?.Trust(source.Id, target.Id) ?? 50;
        var relative = .24 * (target.Credibility - 50) + .16 * (target.Leader.Appeal - 50)
            + .35 * (trust - 50) - source.Program.Distance(target.Program);
        return Math.Exp(Math.Clamp(relative / 26, -3, 1.5));
    }

    internal static ElectionCandidate? SecondRound(CountryState state, ExecutiveRunoff runoff)
    {
        var life = state.Politics;
        var first = Find(life, runoff.First.PartyId);
        var second = Find(life, runoff.Second.PartyId);
        var available = Math.Max(0, 100 - runoff.FirstShare - runoff.SecondShare);
        double transfer = 0, voters = 0;
        if (life != null && available > 0)
            foreach (var party in life.Parties)
            {
                if (party == first || party == second || party.Official <= 0) continue;
                var left = Affinity(life, party, first);
                var right = Affinity(life, party, second);
                transfer += party.Official * left / (left + right);
                voters += party.Official;
            }
        var votes = runoff.FirstShare + available * (voters > 0 ? transfer / voters : .5);
        // Keep the first ballot intact. Changes of turnout and approval can
        // shift a close race in the interval between two rounds.
        // After a tied vote, take fresh support for both finalists into
        // account. Never break a genuine tie by identifier or roster order.
        if (runoff.Repetitions > 0 && first != null && second != null && first.Official + second.Official > 0)
        {
            var current = 100 * first.Official / (first.Official + second.Official);
            var prior = 100 * runoff.FirstShare / Math.Max(1, runoff.FirstShare + runoff.SecondShare);
            votes += Math.Clamp((current - prior) / 4, -5, 5);
        }
        var incumbent = state.ExecutiveCycle?.Officeholder;
        var swing = (state.GovernmentSupport - 50) / 10;
        if (incumbent is { Acting: false } && incumbent.PartyId == runoff.First.PartyId) votes += swing;
        if (incumbent is { Acting: false } && incumbent.PartyId == runoff.Second.PartyId) votes -= swing;
        if (Math.Abs(votes - 50) < 1e-8) return null;
        return votes > 50 ? runoff.First : runoff.Second;
    }

    internal static ElectionCandidate? Nominate(CountryState state, ExecutiveCycle cycle, DateOnly poll, bool canRun)
    {
        if (state.Assembly is not { Provisional: false } chamber || PoliticalBallots.Occupied(chamber) == 0) return null;
        var incumbent = cycle.Officeholder;
        var life = state.Politics;
        var caucus = life?.Parties.Where(p => p.Admitted && chamber.Seats.GetValueOrDefault(p.Id) > 0)
            .OrderByDescending(p => chamber.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        var support = life == null ? state.GovernmentSupport :
            .42 * life.Power.Loyalty + .28 * life.Power.Legitimacy + .30 * life.Power.Approval;
        var group = chamber.OpeningExecutive == null ? incumbent.PartyId : PoliticalMonth.IncumbentId(state);
        var seats = group == null ? 0 : chamber.Seats.GetValueOrDefault(group);
        if (canRun && cycle.RejectedNominee == null &&
            (seats * 2 > PoliticalBallots.Occupied(chamber) || support > 50))
            return new(incumbent.Name, incumbent.PartyId ?? "independent", incumbent.Party ?? "Independent");
        var replacement = caucus?.Leader.Name;
        if (replacement == null || replacement == incumbent.Name || replacement == cycle.RejectedNominee ||
            !ExecutiveCalendar.IsLivingCandidate(cycle, replacement))
            replacement = FormattableString.Invariant($"nomination/{state.Id}/{poll.DayNumber}");
        return new(replacement, caucus?.Id ?? "independent", caucus?.Name ?? "Independent");
    }

    internal static bool Confirmed(CountryState state, ExecutiveCycle cycle, ElectionCandidate nominee)
    {
        var life = state.Politics;
        var popular = state.GovernmentSupport;
        if (life == null) return popular > 50;
        // A new nomination faces a new vote. Capture influences the
        // certified count but is no guarantee that the referendum succeeds.
        var incumbent = PoliticalMonth.IncumbentId(state);
        var holder = cycle.Officeholder;
        var renewal = !holder.Acting && nominee.Name == holder.Name &&
            (nominee.Name != null || nominee.PartyId == holder.PartyId);
        var distortion = !holder.Acting && (nominee.PartyId == incumbent || renewal)
            ? ElectionIntegrity.For(state, life.Power, incumbent ?? nominee.PartyId).Certification : 0;
        var support = renewal ? popular :
            .40 * popular + .35 * life.Trust + .25 * (Find(life, nominee.PartyId)?.Leader.Appeal ?? life.Power.Legitimacy);
        return (1 - distortion) * support + distortion * life.Power.Declared > 50;
    }

    internal static ElectionCandidate? Congress(CountryState state, ExecutiveRunoff runoff, int attempt)
    {
        var life = state.Politics;
        if (state.Assembly is not { Provisional: false } assembly || PoliticalBallots.Occupied(assembly) < 1) return null;
        var first = Find(life, runoff.First.PartyId);
        var second = Find(life, runoff.Second.PartyId);
        int left = 0, right = 0;
        foreach (var (group, count) in assembly.Seats)
        {
            if (count < 1 || PoliticalBallots.Vacant(group)) continue;
            if (group == runoff.First.PartyId) left += count;
            else if (group == runoff.Second.PartyId) right += count;
            else
            {
                var faction = Find(life, group);
                var a = Affinity(life, faction, first);
                var b = Affinity(life, faction, second);
                var share = a / (a + b);
                var forFirst = (int)Math.Round(count * share);
                left += forFirst;
                right += count - forFirst;
            }
        }
        if (left == right) return attempt >= 3 && runoff.FirstShare > runoff.SecondShare ? runoff.First : null;
        return left > right ? runoff.First : runoff.Second;
    }
}
