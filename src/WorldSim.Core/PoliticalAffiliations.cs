namespace WorldSim.Core;

public sealed record PoliticalAffiliations(string? Leader = null, string? HeadOfState = null, string? Executive = null,
    IReadOnlyDictionary<string, string>? IndependentCandidates = null);
