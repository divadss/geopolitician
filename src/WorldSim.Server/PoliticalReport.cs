using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record PartyReport(string Id, string Name, Manifesto Program, Politician Leader,
    double Support, double Poll, double Campaign, double Credibility, double Cohesion, double ReformWing,
    double Loyalty, bool Admitted, long? Votes, PartyOrganization? Organization);

internal sealed record RegionalOpinion(string Id, string Name, long Eligible, double Authority,
    IReadOnlyList<double> Support, string? Council, string? Mayor, double Undecided,
    IReadOnlyList<double>? Branches, IReadOnlyDictionary<string, long>? Votes);

internal sealed record GroupReport(string Name, double Share, double Approval, string Preference, double Undecided);

internal sealed record PoliticalReport(DateOnly AsOf, PoliticalSystem System, PowerBalance Power,
    PartyReport[] Parties, RegionalOpinion[] Regions, GroupReport[] Groups, IReadOnlyList<Minister> Ministers,
    IReadOnlyList<Bill> Bills, IReadOnlyList<PoliticalRecord> History, IReadOnlyDictionary<string, int>? Senate,
    double Memory, double Trust, double Services, double Transfers, double Payroll, PresidentialPact? PresidentialPact, string Agreement, string Issue,
    DateOnly? PollDate, double? Turnout, PartySystem? PartiesDetail, FederalCongress? Congress, PresidentialResult? PresidentialElection)
{
    internal static PoliticalReport? Describe(CountryState country)
    {
        if (country.Politics is not { } life) return null;
        var ballots = country.Assembly is { Provisional: false } chamber ? chamber.Ballots : null;
        var eligible = ballots?.Sum(b => b.Eligible);
        var results = ballots?.ToDictionary(b => b.RegionId, b => b.Votes);
        return new(life.AsOf, life.System, life.Power, [.. life.Parties.Select(p =>
            new PartyReport(p.Id, PoliticalViews.PartyLabel(p.Name), p.Program, p.Leader, p.Support, p.Poll,
                p.Campaign, p.Credibility, p.Cohesion, p.ReformWing, p.Loyalty, p.Admitted,
                ballots?.Sum(b => b.Votes.GetValueOrDefault(p.Id)), p.Organization))],
            [.. life.Regions.Select(r => new RegionalOpinion(r.Id, r.Name, r.Eligible, r.Authority, r.Support, r.Council, r.Mayor, r.Undecided,
                r.Branches, results?.GetValueOrDefault(r.Id)))],
            [.. life.Groups.Select(g => new GroupReport(g.Name, g.Share, g.Approval, g.Preference, g.Undecided))],
            life.Ministers, life.Bills, life.History, life.Senate, life.Memory, life.Trust,
            life.Services, life.Transfers, life.Payroll, life.PresidentialPact, life.Agreement, life.Issue,
            ballots is null ? null : country.Assembly?.Election,
            eligible > 0 ? 100d * ballots!.Sum(b => b.Turnout) / eligible : null, life.PartiesDetail, life.Congress, country.ExecutiveCycle?.Result);
    }
}
