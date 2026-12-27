using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record OfficeShares(int Cabinet, int Allies, int Opposition, int Unassigned, int Vacant, int Total);
internal sealed record PalaceView(SuccessionLaw Rule, DateOnly? Acceded, Regency Regency, bool HasHeir,
    bool RivalClaim, bool Shared, int? TermYears, bool Rotating, int? Support);
internal sealed record CommitteeView(LeadershipBasis Basis, int Seats, int ReformSeats, bool JointOffice,
    int Generations, int Vacancy, int Purges, CommitteeDivision? Decision);
internal sealed record PresidencyView(int Members, double Consensus, DateOnly ChairSince, int? RotationMonths,
    string[] Affiliations);
internal sealed record MandateView(string Conflict, string Opponent, DeploymentConsent Consent);
internal sealed record CabinetNominationView(DateOnly Requested, DateOnly Due, string Party,
    int Refusals, bool Substitute);
internal sealed record FormationView(int Rejections, DateOnly? FirstRejection, DateOnly Due);
internal sealed record PremierView(int FormationDays, PremierStage? Stage, DateOnly? Due, string? First, string? Second);
internal sealed record JointBallotView(int Terms, bool ConfidenceDissolves, string[] Nominees, LinkedResult? Result);
internal sealed record HeadTerm(int? Years, int? Limit, DateOnly? Next, bool Acting, int Round = 0, int Votes = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public JointBallotView? Joint { get; init; }

    internal static HeadTerm? Read(CountryDefinition definition, CountryState c, ConstitutionalRules rules, DateOnly date)
    {
        var g = c.Institutions?.Government;
        if (g is { Suspended: true } or { Level: RegimeState.Closed }) return null;
        static DateOnly? Scheduled(DateOnly day) => day == DateOnly.MaxValue ? null : day;
        if (g?.NewConstitution != true && rules.Representation?.ByAgreement == true &&
            definition.ElectionLaw == null && definition.ExecutiveElectionLaw == null)
            return new(null, null, Scheduled(c.NextElection), g?.Presidency?.Acting == true);
        if (g?.Presidency is { } elected)
            return new(g.Elections?.HeadYears ?? g.Elections?.TermYears ?? 4,
                g.UnlimitedTerms ? null : g.Elections?.TermLimit ?? 2, Scheduled(elected.Next), elected.Acting);
        if (g?.NewConstitution != true && c.ExecutiveCycle is { } cycle && definition.ExecutiveElectionLaw is { } law &&
            rules.Head is HeadSelection.Popular or HeadSelection.Electors or HeadSelection.Plebiscite)
        {
            var limit = law.RulesFor(date, cycle.NextElection).MaximumTerms;
            return new(cycle.CurrentTermYears ?? law.TermYears,
                limit == int.MaxValue || g?.UnlimitedTerms == true ? null : limit,
                Scheduled(cycle.NextElection), cycle.Officeholder.Acting);
        }
        var poll = g?.Indirect;
        if (g?.NewConstitution != true && rules.Representation?.Presidency is { } joint)
        {
            var pending = c.Assembly?.Nomination;
            var nominees = pending?.Candidates.Select(n => n.Party == null ? PoliticalViews.Nonpartisan :
                PoliticalViews.Party(c, definition, n.Party)).ToArray() ?? [];
            var tally = c.Assembly is { Provisional: false } house && house.PresidentialResult?.Date <= date
                ? house.PresidentialResult : null;
            return new(c.ElectionCycle?.TermYears ?? definition.ElectionLaw?.TermYears ?? 4,
                g?.UnlimitedTerms == true || joint.TermLimit == 0 ? null : joint.TermLimit,
                joint.Mode == LinkedSelection.HouseNomination ? pending?.Due : Scheduled(c.NextElection), poll?.Acting == true)
            {
                Joint = new(poll?.Terms ?? joint.OpeningTerms, joint.ConfidenceDissolves, nominees, tally)
            };
        }
        if (poll == null && rules.Head != HeadSelection.Parliament) return null;
        var years = rules.HeadTermYears(g, definition.ParliamentaryProfile);
        return new(years, null, poll == null ? null : Scheduled(poll.Next), poll?.Acting == true,
            poll?.Round ?? 0, poll?.Votes ?? 0);
    }
}

// Both columns of a comparison are built from the same immutable revision.
// No personal officeholders, candidate ids, simulation targets or source data.
internal sealed record ConstitutionalSummary(string Id, string Level, string Form, string? System, string? Authority,
    string? Succession, StateStructure? Structure, bool Suspended, bool Emergency,
    InstitutionalWeights? Legal, InstitutionalWeights? Actual, InstitutionalWeights? Trust,
    ExecutiveRelationship? Relationship, OfficeShares? Chamber, double? Legitimacy, double? Stability,
    double? Capacity, double? Distortion)
{
    internal static ConstitutionalSummary Read(CountryDefinition definition, CountryState c,
        InstitutionalProfile opening, DateOnly on)
    {
        var order = c.Institutions?.Government;
        var state = c.Institutions?.HasState != false;
        var rule = PoliticalViews.Rules(c, definition);
        var influence = state ? order?.Influence : null;
        var power = state ? c.Politics?.Power : null;
        var legal = influence?.Legal ?? (rule == null ? (InstitutionalWeights?)null :
            InstitutionalWeights.Constitutional(rule, (c.Institutions?.Laws ?? opening.Laws).Axes));
        return new(c.Id, InstitutionViews.Regime(definition, c.Institutions),
            state ? order?.Form ?? opening.Form : "Stateless administration",
            state ? order?.System ?? rule?.System ?? opening.Executive : null,
            state ? order?.Authority ?? power?.Regime : null,
            state ? rule?.Succession ?? opening.Succession : null, rule?.Structure,
            state && order?.Suspended == true, state && order?.Emergency?.Applies(on) == true,
            Round(legal), Round(influence?.Actual), Round(influence?.Trust), influence?.Relationship,
            state && order?.Suspended != true ? Tally(c, definition, on) : null,
            RoundScore(power?.Legitimacy), RoundScore(power?.Stability),
            RoundScore(influence?.Capacity * 100), RoundScore(influence?.Distortion * 100));
    }

    private static double? RoundScore(double? score) => score == null ? null : Math.Round(score.Value, 1);

    private static InstitutionalWeights? Round(InstitutionalWeights? scores)
    {
        if (scores is not { } x) return null;
        return new(Math.Round(x.Head, 1), Math.Round(x.Cabinet, 1), Math.Round(x.Parliament, 1),
            Math.Round(x.Courts, 1), Math.Round(x.Regions, 1), Math.Round(x.Military, 1),
            Math.Round(x.Party, 1), Math.Round(x.Clergy, 1), Math.Round(x.Business, 1),
            Math.Round(x.Communities, 1));
    }

    private static OfficeShares? Tally(CountryState c, CountryDefinition definition, DateOnly on)
    {
        if (c.Assembly is not { Constituent: false, Provisional: false } house) return null;
        var agreement = house.Confidence is { AbstainOnly: false } deal && deal.Active(on) ? deal : null;
        var pact = c.Politics?.PresidentialPact;
        var government = c.Institutions?.Government;
        var governing = government == null ? definition.Charter?.Representation?.Presidency?.OpeningParty :
            government.GoverningParty;
        if (pact != null && pact.President != (government?.Presidency?.Party ?? c.ExecutiveCycle?.Officeholder.PartyId ??
            government?.Indirect?.Party ?? governing)) pact = null;
        if (house.Cabinet is [var premier, ..] && government?.Charter?.Executive == ExecutiveModel.Dual)
        {
            governing = premier;
            pact = null;
        }
        var cabinet = !house.IndependentCaretaker && (house.Cabinet?.Count > 0 || governing != null || pact != null);
        var members = 0;
        var allies = 0;
        var opposition = 0;
        var unassigned = 0;
        var vacant = 0;
        foreach (var (id, number) in house.Seats)
        {
            if (AssemblyState.Vacant(id)) vacant += number;
            else if (!cabinet) unassigned += number;
            else if (house.Cabinet?.Contains(id) == true || id == governing || id == pact?.President)
                members += number;
            else if (agreement?.Parties.Contains(id) == true || pact?.Partners.Contains(id) == true)
                allies += number;
            else if (definition.Assembly?.Parties.GetValueOrDefault(id) is { Unaffiliated: true }) unassigned += number;
            else opposition += number;
        }
        return new(members, allies, opposition, unassigned, vacant, members + allies + opposition + unassigned + vacant);
    }
}

internal sealed record ConstitutionalReport(ConstitutionalSummary Summary, ConstitutionalProcedure Procedure,
    bool Confidence, WarChamber WarChamber, int? RatificationDays, bool TerritorialDefence,
    string? Head, string? Cabinet, int? RelationshipMonths, double? Friction, double? SecurityShare,
    bool CommunityVeto, ChiefsRole Chiefs, bool MandatoryBallot, int Excluded, bool Oligarchic,
    int Districts, bool Constituent)
{
    public HeadTerm? Mandate { get; init; }
    public PremierView? Premier { get; init; }
    public InvestitureResult? Investiture { get; init; }
    public InvestitureResult? UpperInvestiture { get; init; }
    public MinistryDivision? Censure { get; init; }
    public CabinetNominationView? Nomination { get; init; }
    public EarlyElectionVote? EarlyVote { get; init; }
    public FormationView? Formation { get; init; }
    public DateOnly? OrdinaryPoll { get; init; }
    public LegislativeCrisis? Legislature { get; init; }
    public EmergencyDeclaration? Emergency { get; init; }
    public CharterDecision? Ratification { get; init; }
    public PalaceView? Crown { get; init; }
    public CommitteeView? Committee { get; init; }
    public PresidencyView? College { get; init; }
    public MandateView[]? Deployments { get; init; }

    internal static ConstitutionalReport Describe(CountryDefinition definition, CountryState c,
        InstitutionalProfile opening, ConstitutionalRules rule, WorldState world)
    {
        var g = c.Institutions?.Government;
        var influence = g?.Influence;
        var summary = ConstitutionalSummary.Read(definition, c, opening, world.Date);
        string Party(string id) => PoliticalViews.Party(c, definition, id);
        var law = rule.Crown;
        var chamber = g?.Legislature;
        if (chamber?.Case is { Party: { } affiliation } charge)
            chamber = chamber with { Case = charge with { Party = Party(affiliation) } };
        var current = g?.Vetting;
        var excluded = current != null && current.On <= world.Date && current.Expires > world.Date
            ? current.Excluded.Length : 0;
        var joint = rule.Representation?.Presidency != null && g?.NewConstitution != true;
        // The power index is monthly. Office transfers, including a change
        // of cohabitation, take effect on the actual appointment day.
        var head = g?.Presidency is { } elected ? elected.Acting ? null : elected.Party :
            c.ExecutiveCycle?.Officeholder is { } holder ? holder.Acting ? null : holder.PartyId :
            g?.Indirect is { } indirect ? indirect.Acting ? null : indirect.Party : influence?.HeadParty;
        var cabinet = rule.Executive == ExecutiveModel.Presidential ? head :
            c.Assembly?.IndependentCaretaker == true ? null :
            c.Assembly?.Cabinet is [var incumbent, ..] ? incumbent : influence?.CabinetParty;
        var directOffice = joint && !summary.Suspended && g?.Indirect?.Acting != true ?
            PoliticalViews.OfficeParty(c, definition) : null;
        var palace = g?.Crown;
        var contest = c.Assembly?.Premier;
        var ministry = !summary.Suspended && g?.Level != RegimeState.Closed &&
            rule.Articles?.Ministry != null && c.Assembly is { Provisional: false, Constituent: false };
        var sharing = rule.Sharing;
        return new(summary, rule.Procedure, rule.Confidence,
            rule.Articles?.WarChamber ?? WarChamber.Assembly, rule.Articles?.RatificationDays,
            rule.Articles?.TerritorialDefence == true,
            joint ? directOffice : head == null || summary.Suspended ? null : Party(head),
            joint ? directOffice : cabinet == null || summary.Suspended ? null : Party(cabinet),
            influence?.Months, influence?.Friction, influence?.SecurityShare,
            sharing?.VitalInterest == true, sharing?.Chiefs ?? ChiefsRole.None,
            rule.Civic?.MandatoryCharter == true, excluded, c.Politics?.Power.Interests?.Oligarchic == true,
            g?.Districts.Length ?? 0, c.Assembly?.Constituent == true)
        {
            Mandate = HeadTerm.Read(definition, c, rule, world.Date),
            Premier = rule.Representation?.Premier is { } direct && !summary.Suspended && g?.Level != RegimeState.Closed
                ? new(direct.FormationDays, contest?.Stage, contest?.Due,
                    contest?.First is { } first ? Party(first) : null, contest?.Second is { } second ? Party(second) : null)
                : null,
            Investiture = c.Assembly?.Investiture is { } recorded && recorded.On <= world.Date &&
                !summary.Suspended && (rule.Confidence || ministry) ? recorded : null,
            UpperInvestiture = ministry && c.Assembly?.UpperInvestiture is { } upper &&
                upper.On <= world.Date ? upper : null,
            Censure = ministry && c.Assembly?.Censure is { } motion && motion.On <= world.Date ? motion : null,
            Nomination = ministry && c.Assembly?.Pending is { Presidential: { } proposal } appointment &&
                proposal.Requested <= world.Date && appointment.Date >= world.Date
                ? new(proposal.Requested, appointment.Date, Party(appointment.Nominee.PartyId),
                    proposal.Refusals, proposal.Substitute) : null,
            EarlyVote = c.Assembly?.EarlyVote is { } vote && vote.On <= world.Date &&
                !summary.Suspended && rule.Articles?.EarlyVote != null ? vote : null,
            Formation = !summary.Suspended && g?.Level != RegimeState.Closed && rule.Articles?.Formation != null &&
                c.Assembly is { Caretaker: true, Provisional: false, Formation: { } round } && round.Due >= world.Date
                ? new(round.Rejections, round.FirstRejection, round.Due) : null,
            OrdinaryPoll = !summary.Suspended && rule.Articles?.Limits?.RetainCalendar == true &&
                c.ElectionCycle?.OrdinaryPoll > world.Date ? c.ElectionCycle.OrdinaryPoll : null,
            Legislature = chamber,
            Emergency = g?.Emergency,
            Ratification = g?.LastRatification,
            Crown = law == null ? null : new(law.Rule, palace?.Acceded ?? law.Acceded,
                palace?.Regency ?? Regency.None, palace == null ? law.HeirAge.HasValue : palace.Heir != null,
                palace?.Challenger != null, law.SharedHouse != null, law.TermYears > 0 ? law.TermYears : null,
                law.Rotating, palace?.CouncilSupport),
            Committee = g?.Committee is { } council ? new(council.Basis, council.Seats, council.ReformSeats,
                council.JointOffice, council.Generations, council.Vacancy, council.Purges, council.Decision) : null,
            College = g?.College is { } college ? new(college.Delegates.Length, college.Consensus, college.ChairSince,
                sharing?.RotationMonths, [.. college.Delegates.Select(d => d.Party == null ?
                    PoliticalViews.Nonpartisan : Party(d.Party))]) : null,
            Deployments = Missions(world.Security, c.Id)
        };
    }

    private static MandateView[]? Missions(SecurityState? security, string id)
    {
        if (security == null) return null;
        List<MandateView>? result = null;
        foreach (var war in security.Disputes)
        {
            if (war.PeaceOn != null || war.WarSince == null || war.Chronicle?.Strategy is not { } strategy) continue;
            foreach (var member in strategy.Members)
            {
                if (member.Country != id || member.Left != null || member.Consent is not { } consent) continue;
                (result ??= []).Add(new(war.Id, member.Side == war.SideA ? war.SideB : war.SideA, consent));
                break;
            }
        }
        return result?.ToArray();
    }

    internal static IResult Compare(string id, Worlds worlds, string first, string second, DateOnly? date,
        HttpResponse response)
    {
        if (first == second) return Results.BadRequest();
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Observe().State;
        if (run == null) return Results.NotFound();
        var world = run.World;
        var scenario = runner.Scenario.At(world);
        ConstitutionalSummary? Read(string key)
        {
            if (world.Countries.FirstOrDefault(c => c.Id == key) is not { } country ||
                scenario.Countries.FirstOrDefault(d => d.Id == key) is not { } definition) return null;
            return ConstitutionalSummary.Read(definition, country, InstitutionProfiles.Opening(definition), world.Date);
        }
        if (Read(first) is not { } left || Read(second) is not { } right) return Results.NotFound();
        response.Headers.CacheControl = "private,no-store";
        return Results.Ok(new { run.BranchId, world.Date, world.Revision, Left = left, Right = right });
    }
}
