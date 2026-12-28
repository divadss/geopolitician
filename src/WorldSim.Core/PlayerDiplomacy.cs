using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed partial record PlayerState
{
    public SovereigntyRelations? Diplomacy { get; init; }
    public double Paid { get; init; }
    public int Late { get; init; }
}

public sealed record SovereigntyRelations(DateOnly Reviewed, string Response, ImmutableArray<ForeignPosition> Positions,
    ImmutableArray<ForeignAgreement> Treaties, AdmissionVote? UnitedNations = null)
{
    public bool Active(string type, string partner, DateOnly at) =>
        Treaties.Any(x => x.Kind == type && x.Partner == partner && x.Ended == null && (x.Expires == null || x.Expires > at));
}

public sealed record ForeignPosition(string Country, string Basis, bool Recognition, bool Transit, bool Embassy,
    bool Settlement, bool Credit);

public sealed record ForeignAgreement(string Kind, string Partner, DateOnly On, DateOnly? Expires = null,
    DateOnly? Ended = null, double AmountUsd = 0, string? Subject = null);

public sealed record AdmissionVote(DateOnly On, int CouncilYes, int CouncilNo, ImmutableArray<string> Vetoes,
    int AssemblyYes, int AssemblyNo, int Abstentions, bool Admitted);
