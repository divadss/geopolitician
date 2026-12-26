using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<Regency>))]
public enum Regency { None, Minority, Incapacity, Disputed, Interregnum }

// Candidates are positions in a line of succession. The calendar neither
// generates individual names nor consults a table of future reigns.
public sealed record Claimant(int Age, bool Female, bool Collateral, double Support);
public sealed record CrownState(DateOnly Reviewed, DateOnly? Acceded, int Age, bool Female, double Health,
    int MandateMonths, int Generation, Claimant? Heir, Claimant? Challenger = null,
    Regency Regency = Regency.None, int Rounds = 0, int? CouncilSupport = null);

public sealed record CrownMemory(DateOnly Since, double Support, SuccessionLaw Law, DateOnly? LastBallot = null);
