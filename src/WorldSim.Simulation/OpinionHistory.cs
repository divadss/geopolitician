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
        var lookup = parties.ToDictionary(p => p.Id, p => p.Program);
        var ids = last.Support.Keys.Union(current.Support.Keys).Append(undecided).ToArray();
        double Level(OpinionSample sample, string id) => id == undecided ? sample.Undecided :
            sample.Support.GetValueOrDefault(id) * (1 - sample.Undecided / 100);
        var delta = ids.ToDictionary(id => id, id => Level(current, id) - Level(last, id));
        List<VoterFlow> paths = [];
        var recipients = ids.Where(id => delta[id] > 1e-10).ToArray();
        foreach (var from in ids.Where(id => delta[id] < -1e-10).OrderBy(id => delta[id]))
        {
            double Cost(string to) => lookup.TryGetValue(from, out var a) && lookup.TryGetValue(to, out var b)
                ? a.Distance(b) : 18;
            foreach (var to in recipients.OrderBy(Cost))
            {
                var amount = Math.Min(delta[to], -delta[from]);
                if (amount <= 1e-10) continue;
                paths.Add(new(from, to, amount));
                delta[to] -= amount;
                delta[from] += amount;
            }
        }
        return paths;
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
        var cabinets = Previous?.Cabinets.ToList() ?? [];
        var recent = cabinets.LastOrDefault();
        if (recent == null || recent.Term != state.GovernmentTerm || recent.Arrangement != agreement ||
            !recent.Parties.SequenceEqual(pact.Partners))
            cabinets.Add(new(date, state.GovernmentTerm, agreement, pact.Partners,
                state.ParliamentaryOffices?.HeadOfGovernment.Name ?? state.ExecutiveCycle?.Officeholder.Name ?? state.NationalOffice?.Name));
        var archived = (Previous?.Archive ?? []).Concat(retired).Where(a => parties.All(p => p.Id != a.Id));
        return new(deciding, Relations(parties, bills), [.. archived.TakeLast(24)],
            [.. (Previous?.Samples ?? []).Append(current).TakeLast(60)], Transfers(last, current, parties), [.. changes],
            [.. cabinets.TakeLast(40)], pact, pledges, enacted);
    }
}
