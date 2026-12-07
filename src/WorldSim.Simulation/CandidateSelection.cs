using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CandidateSelection
{
    public static ElectionCandidate? Choose(ElectionRoster? roster, DateOnly poll, string countryId,
        string? incumbentPartyId, bool incumbentFavored, Predicate<ElectionCandidate>? eligible = null)
    {
        if (roster is null) return null;
        var candidates = roster.Candidates(poll.Year);

        var total = 0;
        foreach (var candidate in candidates)
        {
            if (eligible is not null && !eligible(candidate)) continue;
            if (candidate.PartyId != incumbentPartyId) total += candidate.Weight;
            else if (incumbentFavored) return candidate;
        }
        if (total == 0) return null;

        var seed = (uint)poll.DayNumber;
        foreach (var character in countryId) seed = unchecked(seed * 16777619u ^ character);
        var ticket = (int)(seed % (uint)total);
        foreach (var candidate in candidates)
        {
            if (candidate.PartyId == incumbentPartyId || (eligible is not null && !eligible(candidate))) continue;
            if (ticket < candidate.Weight) return candidate;
            ticket -= candidate.Weight;
        }
        return null;
    }

    public static string Describe(ElectionCandidate winner) =>
        winner.Name is { } name ? $"{name} ({winner.Party})" : winner.Party;
}
