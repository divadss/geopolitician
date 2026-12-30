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
            if (x.Kind == type && x.Partner == partner && x.InForce(at)) return true;
        return false;
    }
}

// Availability reflects restrictions from either side. Ownership and the right to lift
// a measure are recorded in the issuing government's treaties.
public sealed record ForeignPosition(string Country, string Basis, bool Recognition, bool Transit, bool Embassy,
    bool Settlement, bool Credit)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Sanctions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Embargo { get; init; }
}

public sealed record ForeignAgreement(string Kind, string Partner, DateOnly On, DateOnly? Expires = null,
    DateOnly? Ended = null, double AmountUsd = 0, string? Subject = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StateCredit? Credit { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? CouponBps { get; init; }

    public bool InForce(DateOnly at) => !Suspended && On <= at && (Ended == null || Ended > at) &&
        (Expires == null || Expires > at || Credit is { Outstanding: > 0 });

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Pact { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Suspended { get; init; }
}

// Local-currency claims on the existing public debt. The advance's USD
// equivalent is recorded separately and is never revalued as another loan.
public sealed record StateCredit(double Original, double Outstanding, double Repaid = 0, double Interest = 0,
    double Relief = 0, DateOnly? Settled = null, double LatestInterest = 0, bool Overdue = false);

public sealed record AdmissionVote(DateOnly On, int CouncilYes, int CouncilNo, ImmutableArray<string> Vetoes,
    int AssemblyYes, int AssemblyNo, int Abstentions, bool Admitted);

// A single private text is shared by the two governments. It contains no
// account or session identifiers. A counterproposal replaces its identifier.
public sealed record TreatyReply(Guid? Offer = null, string? Response = null, int Years = 0, int Share = 100);

public sealed record OfficialSignature(string Country, long Mandate, int Term, string Form, string Authority, int Chambers, string Assent);

public sealed record JointProposal(Guid Id, string Topic, string Clause, string Applicant, OfficialSignature Sender,
    OfficialSignature Recipient, DateOnly Offered, DateOnly Expires, int Round, int Years, int Share, double AmountUsd,
    string? Region = null, string? Dispute = null, string? Episode = null, string? Battle = null)
{
    public bool Involves(string country) => Sender.Country == country || Recipient.Country == country;
    public string Other(string country) => Sender.Country == country ? Recipient.Country : Sender.Country;
}
