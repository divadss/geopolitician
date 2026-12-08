namespace WorldSim.Core;

public sealed record AssemblyDefinition(IReadOnlyDictionary<string, AssemblyParty> Parties, AssemblyBaseline Opening,
    IReadOnlyDictionary<int, AssemblyBaseline> Results, string? Chamber = null, DateOnly? ConvenesOn = null,
    string? ConveningSource = null);

public sealed record AssemblyParty(string Name, int? Family = null, bool Unaffiliated = false);

public sealed record AssemblyBaseline(DateOnly Date, int Size, IReadOnlyDictionary<string, int> Seats,
    IReadOnlyList<string>? Cabinet = null, DateOnly? Appointed = null, bool Estimated = false, string? Source = null,
    ConfidenceAgreement? Confidence = null);

public sealed record ConfidenceAgreement(IReadOnlyList<string> Parties, string Source, DateOnly? EffectiveOn = null);

public sealed record AssemblyState(DateOnly Election, IReadOnlyDictionary<string, int> Seats,
    IReadOnlyList<string>? Cabinet = null, CabinetAppointment? Pending = null, ConfidenceAgreement? Confidence = null);

public sealed record CabinetAppointment(DateOnly Date, IReadOnlyList<string> Parties, ElectionCandidate Nominee,
    ConfidenceAgreement? Confidence = null);
