namespace WorldSim.Core;

// Organisation balances are in member-month equivalents, outside the national accounts.
public sealed record PartyOrganization(string Ideology, string Character, string? Home, DateOnly Since,
    string Origin, string Status, string Evidence, long Members, long Activists, double MemberAge,
    double Dues, double PublicGrant, double Donations, double Spending, double Cash, double Debt,
    double Reputation, double Core, double Opposition, int WeakMonths,
    IReadOnlyList<PartyWing> Wings, Congress? Congress, string? ListPartner = null,
    string? Parent = null, int Defectors = 0, string? Bloc = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double ActivistAdjustment = 0);
public sealed record PartyWing(string Name, double Share, string Candidate, int Rank, string Patron, double Loyalty);
public sealed record Congress(DateOnly Held, string Winner, double Votes, string Chair);
public sealed record PartyTie(string A, string B, double Trust, double Rivalry = 0);
public sealed record FormerParty(string Id, string Name, int? Family, Manifesto Platform,
    string Reason, DateOnly Since, DateOnly Until);
public sealed record OpinionSample(DateOnly Date, IReadOnlyDictionary<string, double> Support, double Undecided);
public sealed record VoterFlow(string From, string To, double Points);
public sealed record SupportChange(string Party, double Change, double Performance, double Organization,
    double Programme, double Other);
public sealed record CabinetRecord(DateOnly Since, int Term, string Arrangement, IReadOnlyList<string> Parties,
    string? Premier);
public sealed record Commitment(string Sponsor, string Policy, double Start, double Target, double Actual,
    DateOnly Announced, string Status, string? Reason, int Term, bool Agreed);
public sealed record LegislativeTerm(int Term, int Months, int Disputes, string Budget, int? ConfidenceVotes,
    IReadOnlyList<string> Partners, IReadOnlyList<string> Priorities)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SupplyDivision? Supply { get; init; }
}
public sealed record PartySystem(
    double Undecided, IReadOnlyList<PartyTie> Relations, IReadOnlyList<FormerParty> Archive,
    IReadOnlyList<OpinionSample> Samples, IReadOnlyList<VoterFlow> Flows, IReadOnlyList<SupportChange> Changes,
    IReadOnlyList<CabinetRecord> Cabinets, LegislativeTerm Pact, IReadOnlyList<Commitment> Commitments,
    IReadOnlyDictionary<string, double> Policies)
{
    public double Trust(string a, string b) => a == b ? 100 : Relation(a, b)?.Trust ?? 50;

    public PartyTie? Relation(string a, string b)
    {
        for (var i = 0; i < Relations.Count; i++)
        {
            var link = Relations[i];
            if (link.A == a && link.B == b || link.A == b && link.B == a) return link;
        }
        return null;
    }
}

// Units are bounded, signed implementation levels. Existing saves have no additional effects.
public static class EnactedPolicy
{
    public static double Effect(this CountryState country, string policy) =>
        country.Institutions?.HasState == true ? country.Politics?.PartiesDetail?.Policies.GetValueOrDefault(policy) ?? 0 : 0;
}
