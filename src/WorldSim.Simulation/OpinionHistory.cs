using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    // Coupling two consecutive distributions gives the minimum net movement
    // consistent with both. Match close programmes first. No individual tracking.
    internal static IReadOnlyList<VoterFlow> Transfers(OpinionSample? last, OpinionSample current,
        IReadOnlyList<PoliticalParty> parties)
    {
        if (last == null) return [];
        const string undecided = "undecided";
        const double epsilon = 1e-10;
        // The two sample dictionaries normally have the same ordering as
        // the roster. A split or merger can introduce or retire an ID.
        var capacity = last.Support.Count + current.Support.Count + 1;
        var entries = new (string Id, Manifesto? Policy, double Delta)[capacity];
        var n = 0;
        var index = parties.Count > 64 ? parties.ToDictionary(p => p.Id, p => p.Program) : null;
        Manifesto? Policy(string id)
        {
            if (n < parties.Count && parties[n].Id == id) return parties[n].Program;
            if (index != null) return index.GetValueOrDefault(id);
            for (var i = 0; i < parties.Count; i++)
                if (parties[i].Id == id) return parties[i].Program;
            return null;
        }
        var before = 1 - last.Undecided / 100;
        var after = 1 - current.Undecided / 100;
        foreach (var (id, prior) in last.Support)
        {
            var change = current.Support.GetValueOrDefault(id) * after - prior * before;
            entries[n] = (id, Policy(id), change);
            n++;
        }
        foreach (var (id, points) in current.Support)
        {
            if (last.Support.ContainsKey(id)) continue;
            entries[n] = (id, Policy(id), points * after);
            n++;
        }
        entries[n++] = (undecided, null, current.Undecided - last.Undecided);

        // Sort by amount or distance, then by original union order for
        // stable ties. Reuse the same recipient buffer for every donor.
        Span<(double Score, int Index)> order = n <= 128
            ? stackalloc (double, int)[n] : new (double, int)[n];
        int donors = 0, firstRecipient = n;
        for (var i = 0; i < n; i++)
        {
            var delta = entries[i].Delta;
            if (delta < -epsilon) order[donors++] = (delta, i);
            else if (delta > epsilon) order[--firstRecipient] = (0, i);
        }
        if (donors == 0 || firstRecipient == n) return [];
        var losses = order[..donors];
        losses.Sort();
        var gains = order[firstRecipient..];
        List<VoterFlow> paths = new(donors + gains.Length - 1);
        foreach (var (_, source) in losses)
        {
            ref var from = ref entries[source];
            foreach (ref var candidate in gains)
            {
                var policy = entries[candidate.Index].Policy;
                candidate.Score = from.Policy != null && policy != null ? from.Policy.Distance(policy) : 18;
            }
            gains.Sort();
            foreach (var (_, target) in gains)
            {
                ref var to = ref entries[target];
                var amount = Math.Min(to.Delta, -from.Delta);
                if (amount <= epsilon) continue;
                paths.Add(new(from.Id, to.Id, amount));
                to.Delta -= amount;
                from.Delta += amount;
                if (from.Delta >= -epsilon) break;
            }
        }
        return paths;
    }

    private static T[] AppendRecent<T>(IReadOnlyList<T> history, T item, int limit)
    {
        var retained = Math.Min(limit - 1, history.Count);
        var next = new T[retained + 1];
        for (int i = 0, start = history.Count - retained; i < retained; i++)
            next[i] = history[start + i];
        next[retained] = item;
        return next;
    }
    // Regime review follows the political close. End the old ministry
    // immediately, including its privileges, while retaining the historical
    // record and the enacted budget until a successor can amend it.
    internal static PartySystem? TerminateCabinet(PartySystem? records, DateOnly on, int term, string authority)
    {
        if (records == null) return null;
        return records with
        {
            Pact = new(term, 0, 0, records.Pact.Budget, null, [], []),
            Cabinets = AppendRecent(records.Cabinets, new(on, term, authority, [], null), 40)
        };
    }

    private PartySystem Report(ImmutableArray<PoliticalParty> parties, string agreement, ImmutableArray<Bill> bills)
    {
        var current = new OpinionSample(date, parties.ToDictionary(p => p.Id, p => p.Support), deciding);
        var last = Previous?.Samples is { Count: > 0 } samples ? samples[^1] : null;
        var changes = parties.Select((p, i) =>
        {
            var diff = p.Support - (last?.Support.GetValueOrDefault(p.Id) ?? p.Support);
            return last == null ? new SupportChange(p.Id, 0, 0, 0, 0, 0) : new(p.Id, diff, response[i], organization[i],
                ideology[i], diff - response[i] - organization[i] - ideology[i]);
        });
        IReadOnlyList<CabinetRecord> cabinets = Previous?.Cabinets ?? [];
        var recent = cabinets.Count > 0 ? cabinets[^1] : null;
        if (recent == null || recent.Term != state.GovernmentTerm || recent.Arrangement != agreement ||
            !recent.Parties.SequenceEqual(pact.Partners))
            cabinets = AppendRecent(cabinets, new(date, state.GovernmentTerm, agreement, pact.Partners,
                pact.Partners.Count > 0 ? parties.FirstOrDefault(p => p.Id == pact.Partners[0])?.Name : null), 40);
        else if (cabinets.Count > 40) cabinets = [.. cabinets.TakeLast(40)];
        var archived = (Previous?.Archive ?? []).Concat(retired).Where(a => parties.All(p => p.Id != a.Id));
        return new(deciding, Relations(parties, bills), [.. archived.TakeLast(24)],
            AppendRecent(Previous?.Samples ?? [], current, 60), Transfers(last, current, parties), [.. changes],
            cabinets, pact, pledges, enacted);
    }
}
