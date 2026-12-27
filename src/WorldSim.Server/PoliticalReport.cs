using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record PartyReport(string Id, string Name, Manifesto Program, Politician Leader,
    double Support, double Poll, double Campaign, double Credibility, double Cohesion, double ReformWing,
    double Loyalty, bool Admitted, long? Votes, PartyOrganization? Organization);

internal sealed record RegionalOpinion(string Id, string Name, long Eligible, double Authority,
    IReadOnlyList<double> Support, string? Council, string? Mayor, double Undecided,
    IReadOnlyList<double>? Branches, IReadOnlyDictionary<string, long>? Votes, IReadOnlyDictionary<string, int>? Seats,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LocalMandate? RegionalVote,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LocalMandate? MunicipalVote,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SharedCouncil);

internal sealed record GroupReport(string Name, double Share, double Approval, string Preference, double Undecided);

internal sealed record TransitionTarget(DateOnly Review, bool Flexible);

internal sealed record GovernmentReport(string Level, string Form, string System, string Authority, bool Suspended,
    DateOnly Since, double ArmyLoyalty, double OfficerAmbition, double SecurityLoyalty, double Resilience,
    double Protest, double Organization, int StrikeMonths, double RivalControl, double Recognition, bool Exile,
    string? SuppressedParty, bool UnlimitedTerms, double ElectoralBias, IReadOnlyList<RegimeChange> History)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Settlement { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TransitionTarget? TransitionTerm { get; init; }

    internal static string? ExplainTransition(CountryState country, RegimeState order)
    {
        if (order.Authority != RegimeState.Interim) return null;
        return CivilSettlement.Stage(country, order) switch
        {
            ProvisionalStage.Waiting => "Preparations for constitutional talks",
            ProvisionalStage.Mandate => "The interim administration is serving its agreed term",
            ProvisionalStage.Protests => "Public protests during the transition",
            ProvisionalStage.Insecure => "Waiting for a stable security situation",
            ProvisionalStage.Capacity => "Insufficient access to the electorate",
            ProvisionalStage.Strike => "Voting postponed during a general strike",
            ProvisionalStage.Negotiating => "Constitutional talks amid protests",
            ProvisionalStage.PublicVote => "The constitution requires a public vote",
            ProvisionalStage.NoDelegates => "Negotiations to convene delegates",
            ProvisionalStage.Draft => "Constituent assembly drafting a charter",
            _ => null
        };
    }
}

internal sealed record MandateReport(double Polarization, double Resistance, double Militias, bool Veto,
    bool? Draft, int CrisisMonths);

internal sealed record PoliticalReport(DateOnly AsOf, string OfficeParty, bool? DefenseMandate, PoliticalSystem System, PowerBalance Power,
    PartyReport[] Parties, RegionalOpinion[] Regions, GroupReport[] Groups, IReadOnlyList<Minister> Ministers,
    IReadOnlyList<Bill> Bills, IReadOnlyList<PoliticalRecord> History, IReadOnlyDictionary<string, int>? Senate,
    double Memory, double Trust, double Services, double Transfers, double Payroll, PresidentialPact? PresidentialPact, string Agreement, string Issue,
    DateOnly? PollDate, double? Turnout, PartySystem? PartiesDetail, FederalCongress? Congress, PresidentialResult? PresidentialElection)
{
    public MandateReport? Mandate { get; init; }
    public GovernmentReport? Order { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DistrictThreshold { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RoundedThreshold { get; init; }

    internal static PoliticalReport? Describe(CountryState country, CountryDefinition? definition = null)
    {
        if (country.Politics is not { } life) return null;
        var ballots = country.Assembly is { Provisional: false } chamber ? chamber.Ballots : null;
        var eligible = ballots?.Sum(b => b.Eligible);
        var results = ballots?.ToDictionary(b => b.RegionId);
        var rules = PoliticalViews.Rules(country, definition);
        string Party(string id) => PoliticalViews.Party(country, definition, id);
        var detail = life.PartiesDetail is not { } model ? null : model with
        {
            Cabinets = [.. model.Cabinets.Select(c => c with
                { Premier = c.Parties.Count > 0 && rules?.Executive != ExecutiveModel.Directory ? Party(c.Parties[0]) : null })],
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
        var order = country.Institutions?.Government;
        var power = life.Power with
        {
            Regime = order?.Level ?? life.Power.Regime,
            Leader = life.Power.Leader with { Name = PoliticalViews.OfficeParty(country, definition) }
        };
        var system = order?.Suspended == true ? new PoliticalSystem("Internal appointment", 0, 0, false) : life.System;
        return new(life.AsOf, power.Leader.Name, rules is { Neutrality: not NeutralityRule.None } ? life.DefenseMandate : null,
            system, power, DescribeParties(life, ballots),
            [.. life.Regions.Select(r => new RegionalOpinion(r.Id, r.Name, r.Eligible, r.Authority, r.Support,
                r.Council == null ? null : PoliticalViews.PartyLabel(r.Council), r.Mayor == null ? null : PoliticalViews.PartyLabel(r.Mayor), r.Undecided,
                r.Branches, results?.GetValueOrDefault(r.Id)?.Votes, results?.GetValueOrDefault(r.Id)?.Seats,
                r.RegionalVote, r.MunicipalVote, r.SharedCouncil))],
            [.. life.Groups.Select(g => new GroupReport(g.Name, g.Share, g.Approval, g.Preference, g.Undecided))],
            order?.Suspended == true ? [] : [.. life.Ministers.Select(m => m with { Name = "", Party = PoliticalViews.PartyLabel(m.Party) })], life.Bills,
            [.. life.History.Select(r => r with { Detail = PoliticalViews.Detail(r.Kind, r.Detail) })], order?.Suspended == true ? null : life.Senate, life.Memory, life.Trust,
            life.Services, life.Transfers, life.Payroll, life.PresidentialPact, life.Agreement, life.Issue,
            ballots is null ? null : country.Assembly?.Election,
            eligible > 0 ? 100d * ballots!.Sum(b => b.Turnout) / eligible : null, detail, order is { NewConstitution: true } or { Suspended: true } ? null : federal, presidential)
        {
            RoundedThreshold = order?.NewConstitution != true && power.CharterAdopted == null &&
                rules?.Representation?.RoundsThreshold(system) == true,
            DistrictThreshold = system.Threshold > 0 && order?.NewConstitution != true && power.CharterAdopted == null &&
                definition?.Assembly?.Map?.ClosedLists is { } plan && country.Assembly is { } house &&
                plan.Applies(system, life.Regions, house.OrdinarySize(system.Act)),
            Mandate = life.Direction is { } d && d.Term == country.GovernmentTerm && order?.Suspended != true
                ? new(d.Polarization, d.Resistance, d.Militias, d.Veto, d.Draft, d.CrisisMonths) : null,
            Order = order is { } g ? new(g.Level, g.Form, g.System, g.Authority, g.Suspended, g.Since,
                g.ArmyLoyalty, g.OfficerAmbition, g.SecurityLoyalty, g.Resilience, g.Protest, g.Organization,
                g.StrikeMonths, g.RivalControl, g.Recognition, g.Exile != null,
                g.SuppressedParty is { } id ? Party(id) : null, g.UnlimitedTerms, g.ElectoralBias, g.History)
            {
                Settlement = GovernmentReport.ExplainTransition(country, g),
                TransitionTerm = g.Authority == RegimeState.Interim && g.TransitionTerm is { } term
                    ? new(term.Review, term.Flexible) : null
            } : null
        };
    }

    private static PartyReport[] DescribeParties(PoliticalLife life, IReadOnlyList<RegionalBallot>? ballots)
    {
        // Every role in one organisation uses the same public label. Avoid
        // searching the full party list again for each faction and office.
        var parties = new PartyReport[life.Parties.Length];
        for (var i = 0; i < parties.Length; i++)
        {
            var p = life.Parties[i];
            var label = PoliticalViews.PartyLabel(p.Name);
            PartyOrganization? organization = null;
            if (p.Organization is { } org)
            {
                var wings = new PartyWing[org.Wings.Count];
                for (var j = 0; j < wings.Length; j++) wings[j] = org.Wings[j] with { Candidate = label };
                organization = org with
                {
                    Wings = wings,
                    Congress = org.Congress is { } congress ? congress with { Chair = label } : null
                };
            }
            long? votes = null;
            if (ballots != null)
            {
                long sum = 0;
                for (var j = 0; j < ballots.Count; j++) sum = checked(sum + ballots[j].Votes.GetValueOrDefault(p.Id));
                votes = sum;
            }
            parties[i] = new(p.Id, label, p.Program, p.Leader with { Name = label }, p.Support, p.Poll,
                p.Campaign, p.Credibility, p.Cohesion, p.ReformWing, p.Loyalty, p.Admitted, votes, organization);
        }
        return parties;
    }
}
