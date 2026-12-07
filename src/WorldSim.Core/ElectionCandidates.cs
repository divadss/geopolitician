namespace WorldSim.Core;

public sealed record ElectionCandidate(string? Name, string PartyId, string Party, int Weight = 1);

public sealed record ElectionRoster(string? OpeningPartyId, string? OpeningParty, IReadOnlyDictionary<int, ElectionCandidate[]> Ballots)
{
    public ElectionCandidate[] Candidates(int year) =>
        Ballots.TryGetValue(year, out var candidates) || Ballots.TryGetValue(year - 1, out candidates) ? candidates : [];
}

public sealed record CompetitiveElections(ElectionRoster? Legislature, ElectionRoster? Presidency);
