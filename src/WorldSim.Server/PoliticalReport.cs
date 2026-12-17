using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record PartyReport(string Id, string Name, Manifesto Program, Politician Leader,
    double Support, double Poll, double Campaign, double Credibility, double Cohesion, double ReformWing,
    double Loyalty, bool Admitted, long? Votes, PartyOrganization? Organization);

internal sealed record RegionalOpinion(string Id, string Name, long Eligible, double Authority,
    IReadOnlyList<double> Support, string? Council, string? Mayor, double Undecided,
    IReadOnlyList<double>? Branches, IReadOnlyDictionary<string, long>? Votes, IReadOnlyDictionary<string, int>? Seats);

internal sealed record GroupReport(string Name, double Share, double Approval, string Preference, double Undecided);

internal sealed record PoliticalReport(DateOnly AsOf, string OfficeParty, bool? DefenseMandate, PoliticalSystem System, PowerBalance Power,
    PartyReport[] Parties, RegionalOpinion[] Regions, GroupReport[] Groups, IReadOnlyList<Minister> Ministers,
    IReadOnlyList<Bill> Bills, IReadOnlyList<PoliticalRecord> History, IReadOnlyDictionary<string, int>? Senate,
    double Memory, double Trust, double Services, double Transfers, double Payroll, PresidentialPact? PresidentialPact, string Agreement, string Issue,
    DateOnly? PollDate, double? Turnout, PartySystem? PartiesDetail, FederalCongress? Congress, PresidentialResult? PresidentialElection)
{
    internal static PoliticalReport? Describe(CountryState country, CountryDefinition? definition = null)
    {
        if (country.Politics is not { } life) return null;
        var ballots = country.Assembly is { Provisional: false } chamber ? chamber.Ballots : null;
        var eligible = ballots?.Sum(b => b.Eligible);
        var results = ballots?.ToDictionary(b => b.RegionId);
        string Party(string id) => PoliticalViews.PartyLabel(life.Parties.FirstOrDefault(p => p.Id == id)?.Name ??
            life.PartiesDetail?.Archive.FirstOrDefault(p => p.Id == id)?.Name ??
            definition?.Assembly?.Parties.GetValueOrDefault(id)?.Name ?? PoliticalViews.Nonpartisan);
        PartyOrganization? Organization(PoliticalParty p) => p.Organization is not { } org ? null : org with
        {
            Wings = [.. org.Wings.Select(wing => wing with { Candidate = Party(p.Id) })],
            Congress = org.Congress is { } congress ? congress with { Chair = Party(p.Id) } : null
        };
        var detail = life.PartiesDetail is not { } model ? null : model with
        {
            Cabinets = [.. model.Cabinets.Select(c => c with
                { Premier = c.Parties.Count > 0 && country.Id != "CHE" ? Party(c.Parties[0]) : null })],
            Archive = [.. model.Archive.Select(p => p with { Name = PoliticalViews.PartyLabel(p.Name) })]
        };
        var federal = life.Congress is not { } federalState ? null : federalState with
        {
            Primaries = federalState.Primaries?.Select(p => p with { Name = Party(p.Party) }).ToArray()
        };
        var presidential = country.ExecutiveCycle?.Result is not { } election ? null : election with
        {
            Candidates = election.Candidates.Keys.ToDictionary(id => id, Party)
        };
        var power = life.Power with { Leader = life.Power.Leader with { Name = PoliticalViews.OfficeParty(country, definition) } };
        return new(life.AsOf, power.Leader.Name, country.Id is "CHE" or "AUT" or "IRL" ? life.DefenseMandate : null,
            life.System, power, [.. life.Parties.Select(p =>
            new PartyReport(p.Id, PoliticalViews.PartyLabel(p.Name), p.Program, p.Leader with { Name = Party(p.Id) }, p.Support, p.Poll,
                p.Campaign, p.Credibility, p.Cohesion, p.ReformWing, p.Loyalty, p.Admitted,
                ballots?.Sum(b => b.Votes.GetValueOrDefault(p.Id)), Organization(p)))],
            [.. life.Regions.Select(r => new RegionalOpinion(r.Id, r.Name, r.Eligible, r.Authority, r.Support,
                r.Council == null ? null : PoliticalViews.PartyLabel(r.Council), r.Mayor == null ? null : PoliticalViews.PartyLabel(r.Mayor), r.Undecided,
                r.Branches, results?.GetValueOrDefault(r.Id)?.Votes, results?.GetValueOrDefault(r.Id)?.Seats))],
            [.. life.Groups.Select(g => new GroupReport(g.Name, g.Share, g.Approval, g.Preference, g.Undecided))],
            [.. life.Ministers.Select(m => m with { Name = "", Party = PoliticalViews.PartyLabel(m.Party) })], life.Bills,
            [.. life.History.Select(r => r with { Detail = PoliticalViews.Detail(r.Kind, r.Detail) })], life.Senate, life.Memory, life.Trust,
            life.Services, life.Transfers, life.Payroll, life.PresidentialPact, life.Agreement, life.Issue,
            ballots is null ? null : country.Assembly?.Election,
            eligible > 0 ? 100d * ballots!.Sum(b => b.Turnout) / eligible : null, detail, federal, presidential);
    }
}
