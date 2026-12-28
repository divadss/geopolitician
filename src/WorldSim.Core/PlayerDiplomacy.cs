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
    public bool Active(string type, string partner, DateOnly at)
    {
        foreach (var x in Treaties)
            if (x.Kind == type && x.Partner == partner && x.On <= at && (x.Ended == null || x.Ended > at) &&
                (x.Expires == null || x.Expires > at || x.Credit is { Outstanding: > 0 })) return true;
        return false;
    }
}

public sealed record ForeignPosition(string Country, string Basis, bool Recognition, bool Transit, bool Embassy,
    bool Settlement, bool Credit);

public sealed record ForeignAgreement(string Kind, string Partner, DateOnly On, DateOnly? Expires = null,
    DateOnly? Ended = null, double AmountUsd = 0, string? Subject = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StateCredit? Credit { get; init; }
}

// Local-currency claims on the existing public debt. The advance's USD
// equivalent is recorded separately and is never revalued as another loan.
public sealed record StateCredit(double Original, double Outstanding, double Repaid = 0, double Interest = 0,
    double Relief = 0, DateOnly? Settled = null, double LatestInterest = 0, bool Overdue = false);

public sealed record AdmissionVote(DateOnly On, int CouncilYes, int CouncilNo, ImmutableArray<string> Vetoes,
    int AssemblyYes, int AssemblyNo, int Abstentions, bool Admitted);
