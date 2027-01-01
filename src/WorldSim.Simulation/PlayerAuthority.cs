using System.Collections.Immutable;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record LegalAction(string Id, Power Power, string Authority, string Sponsor, int Days, string? Obstacle)
{
    public ApprovalRule? Approval { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ApprovalRule? Reconsider { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? ReturnRegions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? NextRequestOn { get; init; }
    public int EnactmentDays { get; init; } = PlayerAuthority.EnactmentDelay(Id);
    public bool MayReturn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DecisionChoice>? Choices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Amendments { get; init; }
}

public sealed record ApprovalRule(string Body, int Members, int Required, int? UpperMembers, int? UpperRequired);
public sealed record Division(bool Approved, string Reason, int? Votes = null, int? Required = null,
    BicameralVote? Chambers = null);

public static partial class PlayerAuthority
{
    internal static int EnactmentDelay(string action) => action switch
    {
        "reform" => 7,
        "tax" or "budget" or "plan" or "levy" => 1,
        _ => 0
    };

    internal static readonly string[] Chapters = ["Education", "Healthcare", "PublicOrder", "Administration", "Research",
        "Economy", "Maintenance", "Construction", "Defence", "Benefits", "Emergency"];

    public static bool OppositionParty(CountryState country, PoliticalParty party) => party.Admitted &&
        country.Institutions?.Government?.GoverningParty != party.Id &&
        country.Assembly?.Cabinet?.Contains(party.Id) != true;

    internal static void Validate(Delegation? policy)
    {
        if (policy == null || policy.Reserve is < 0 or > 20 || policy.Borrowing is < 0 or > 25 ||
            !Chapters.Contains(policy.Priority) || policy.Defence is not ("territorial" or "collective" or "guard") ||
            policy.Peace is not ("hold" or "talks" or "ceasefire") ||
            policy.Diplomacy is not ("trade" or "security" or "cooperation") ||
            policy.Scope is not ("advice" or "routine" or "emergency"))
            throw new InvalidOperationException("Neplatné meze pověření vlády.");
    }

    public static GovernmentForm Model(PlayerState state)
    {
        var id = state.Office?.Leader.Form ?? state.Form;
        foreach (var form in FoundingCatalog.Forms)
            if (form.Id == id) return form;
        throw new InvalidOperationException("Neznámá forma vlády.");
    }

    internal const int RestorationInterval = 90;

    // Older offices shared a timer for incoming cabinet business and
    // diplomatic petitions. Only a recorded decision can delay an exile.
    internal static GovernmentOffice SeparatePetitionDates(GovernmentOffice office, DateOnly on)
    {
        if (office.NextRestoration != null || office.NextPetition is not { } next || next <= on) return office;
        foreach (var m in office.Minutes)
            if (m.Action == "restore" && m.Result is "implemented" or "failed" && m.On <= on &&
                Math.Min(DateOnly.MaxValue.DayNumber, m.On.DayNumber + RestorationInterval) == next.DayNumber)
                return office with { NextPetition = null, NextRestoration = next };
        return office;
    }

    // Recognition may support a withdrawal, never reverse a legal cession.
    // Recheck the current title when a petition comes up for decision.
    internal static bool MaySeekWithdrawal(WorldState world, string country, RegionalOccupation area)
    {
        var security = world.Security!;
        if (area.Sovereign != country || area.Controller == country || area.Since > world.Date ||
            area.CessionOn != null || area.WithdrawalOn != null ||
            security.ContestedControl?.Any(r => r.RegionId == area.RegionId) == true ||
            security.Disputes.Any(d => d.Opposes(country, area.Controller))) return false;
        var transfer = security.Administration?.FirstOrDefault(r => r.RegionId == area.RegionId && r.EffectiveOn <= world.Date);
        return transfer?.Sovereign == null || transfer.Sovereign == country;
    }

    public static bool UnitedNationsMember(WorldState world, PlayerState player, Scenario? scenario)
    {
        var title = world.Constitution?.Order?.Status(player.Id);
        if (title?.Status == "Dissolved") return false;
        return title?.UnitedNations == true || scenario != null && OrganizationPolicy.Roster(scenario, world, "UN").Contains(player.Id);
    }

    public static ImmutableArray<LegalAction> Powers(WorldState world, PlayerState state, CountryState country, Scenario? scenario = null)
    {
        if (state.Retired && state.Seats is not { Length: > 0 }) return [];
        var office = state.Office!;
        var leader = office.Leader;
        var model = Model(state);
        var powers = model.Powers;
        var list = ImmutableArray.CreateBuilder<LegalAction>();
        var status = world.Constitution?.Order?.Status(state.Id);
        var regime = country.Institutions?.Government;
        var lower = country.Assembly?.Seats.Values.Sum() ?? 0;
        var upper = state.Charter.Chambers == 2 ? country.Politics?.Senate?.Values.Sum() ?? 0 : (int?)null;
        var chamber = lower > 0 && country.Politics != null && country.Assembly is { Provisional: false, Constituent: false }
            ? null : "Sněmovna dosud nemá platné složení.";
        var succession = leader.Status == "deceased";
        var post = leader.Status is "exile" or "opposition";
        var crisis = regime is { Authority: RegimeState.Collapse or RegimeState.Occupation };
        var lacksMandate = status?.Lost == true || !state.InOffice || crisis ||
            country.Institutions?.HasState != true || regime == null || leader.GovernmentTerm != country.GovernmentTerm;
        var council = model.Id switch
        {
            "junta" => "military",
            "party" => "committee",
            "clerics" => "clerics",
            "elective" => "electors",
            "councilCrown" => "family",
            "directory" => "directory",
            _ => "chamber"
        };
        void Add(string id, Power power, string actor, string? reason = null, string? basis = null,
            ImmutableArray<string>? returnRegions = null, DateOnly? nextRequestOn = null)
        {
            var military = CommandLaw.Act(country, id);
            if (country.Mandate?.ExternalDefense == true && (military != null || actor == "defence"))
                reason = "O vojenském nasazení nerozhoduje místní správa.";
            if (country.Mandate?.ExternalDiplomacy == true && actor == "foreign" && id != "peace")
                reason = "Místní správa nemůže samostatně uzavírat mezinárodní smlouvy.";
            if (military != null)
            {
                basis = CommandLaw.Authority(military);
                power = basis == "executive" ? Power.Decide : Power.Consent;
                if (military.Vote == MilitaryVote.Unavailable)
                    reason = id == "war" ? "Ústava neumožňuje samostatné vyhlášení války." : "Země nemá pravomoc vyhlásit mobilizaci.";
            }
            if (power == Power.Excluded) return;
            var authority = basis ?? (power == Power.Decide ? "executive" : power == Power.Negotiate ? "diplomacy" : council);
            var delay = power == Power.Decide ? 1 : power == Power.Negotiate ? 8 : authority == "chamber" ? 7 : 4;
            if (id == "reform") delay += 7;
            ApprovalRule? approval = null;
            if (military != null && authority != "executive")
            {
                approval = MilitaryApproval(country, military, authority);
                if (military.Parliamentary) reason ??= chamber;
            }
            else if (authority != "executive" && id != "restore")
            {
                var body = VotingBody(model, authority);
                var members = body == "chamber" ? lower : CouncilSeats(country);
                var senate = body == "chamber" && NeedsUpperHouse(id) ? upper : null;
                if (body == "chamber")
                {
                    reason ??= chamber;
                    if (country.Assembly?.Caretaker == true && id != "coalition")
                        reason ??= "Dočasná vláda nemá důvěru sněmovny.";
                    if (senate == 0) reason ??= "Horní komora dosud nemá platné složení.";
                }
                approval = new(body, members, Threshold(id, members), senate,
                    senate is { } count ? Threshold(id, count) : null);
            }
            if (id != "emergency" && office.Agenda.Any(m => m.Action == id && m.Stage != "request")) reason ??= "O tomto návrhu už se jedná.";
            if (id is "delegation" or "prioritize" && office.Agenda.Any(m =>
                m.Stage != "request" && m.Action != id && m.Action is "delegation" or "prioritize"))
                reason ??= "Vyčkejte na vyřízení pokynu k výdajové prioritě.";
            if (office.Agenda.Length >= 12) reason ??= "Nejprve vyřiďte otevřené záležitosti.";
            var mayReturn = authority == "chamber" && id is "budget" or "tax" or "plan" or "levy" &&
                state.Charter.Assent is "return" or "qualified" && FoundingMarket.HoldsVeto(model);
            list.Add(new(id, power, authority, actor, delay, reason)
            {
                Approval = approval,
                ReturnRegions = returnRegions,
                Amendments = id == "reform" ? CharterAmendment.Options(country, world.Date) : null,
                NextRequestOn = nextRequestOn,
                Reconsider = mayReturn && approval != null ? approval with
                {
                    Required = Threshold(id, approval.Members, state.Charter.Assent),
                    UpperRequired = approval.UpperMembers is { } seats ? Threshold(id, seats, state.Charter.Assent) : null
                } : null,
                MayReturn = mayReturn,
                EnactmentDays = mayReturn ? WorldEngine.ResponseDays(office) : EnactmentDelay(id)
            });
        }

        if (status?.Status == "Dissolved")
        {
            const string reason = "Stát zanikl. Návrat vyžaduje obnovení svrchovanosti alespoň nad jedním regionem.";
            if (succession) Add("career", Power.Decide, "citizens", reason);
            else if (leader.Status == "exile") Add("restore", Power.Negotiate, "foreign", reason);
            return list.ToImmutable();
        }
        if (succession)
        {
            if (regime?.Monarchy == true && model.Executive == ExecutiveModel.Royal && leader.Cause == "crown")
                Add("inherit", Power.Decide, "court",
                    status?.Lost == true || crisis || regime.Crown is not { Regency: Regency.None, Acceded: { } since } ||
                    since <= leader.Acceded || since < leader.Dead || since > world.Date ||
                    regime.Charter?.SovereignExecutive != true ? "Nástupce zatím nepřevzal korunu." : null);
            Add("career", Power.Decide, "citizens");
            return list.ToImmutable();
        }
        if (post)
        {
            if (leader.Status == "exile")
            {
                var next = SeparatePetitionDates(office, world.Date).NextRestoration;
                var waiting = next > world.Date;
                ImmutableArray<string>? districts = status?.Status == "In exile" ?
                    [.. (world.Security?.Occupations ?? []).Where(o => MaySeekWithdrawal(world, state.Id, o))
                        .OrderByDescending(o => o.RegionId == state.Region).ThenBy(o => o.RegionId, StringComparer.Ordinal)
                        .Select(o => o.RegionId)] : null;
                Add("restore", Power.Negotiate, "foreign", waiting ? "Od vyřízení předchozí žádosti musí uplynout 90 dnů." :
                    districts is { Length: 0 } ? "O stažení lze jednat po ukončení války v dosud okupovaném regionu bez sporu o kontrolu a bez dohody o stažení nebo předání." :
                    null, returnRegions: districts, nextRequestOn: waiting ? next : null);
            }
            else
            {
                var electoral = regime?.PermitsElections(country) == true && !regime.Military && status?.Lost != true;
                var member = country.Politics?.Parties.Any(p => p.Admitted && p.Id == office.Party) == true;
                var spent = state.Charter.Terms > 0 && leader.Elected >= state.Charter.Terms;
                if (electoral && !leader.Campaigning && !spent)
                {
                    if (!member && country.Politics?.Parties.Any(p => OppositionParty(country, p)) == true)
                        Add("join", Power.Decide, "citizens");
                    if (office.Movement == null && country.Politics is { Parties.Length: < 30 })
                        Add("party", Power.Decide, "citizens", leader.Capital < 15 ?
                            "Založení strany vyžaduje patnáct bodů politického kapitálu." : null);
                }
                Add("campaign", Power.Decide, "citizens", !electoral ? "Ústava neumožňuje volby." :
                    spent ? "Byl vyčerpán limit mandátů." : leader.Campaigning ? "Kampaň už probíhá." :
                    !member ? "Nejprve vstupte do strany nebo založte vlastní." : null);
                if (!spent && electoral && member && regime?.Charter?.Executive == ExecutiveModel.Parliamentary)
                    Add("coalition", Power.Propose, "parties", chamber, "chamber");
            }
            return list.ToImmutable();
        }
        if (lacksMandate) return [];
        var noBudget = country.PublicAccounts == null || country.Budget == null ? "Pokladna nemá schválené účty." : null;
        Add("delegation", Power.Decide, "cabinet");
        if (office.Goals.Any(g => g.Status == "open" && g.Deadline.DayNumber > world.Date.DayNumber &&
            (g.Decision == null || g.Mandate != leader.Mandate)))
            Add("pledge", Power.Decide, "cabinet");
        Add("prioritize", Power.Decide, "cabinet");
        Add("tax", powers.Taxes, "finance", noBudget);
        var closed = noBudget ?? (country.PublicAccounts?.Law.Status == "Shutdown" ? "Čerpání rozpočtu je pozastaveno." : null);
        Add("budget", powers.Budget, "finance", closed);
        Add("plan", powers.Budget, "finance", noBudget);
        Add("emergency", powers.Budget, "interior", closed ??
            (office.ReliefAt(world.Date).Count() >= 3 ? "Všechny druhy pomoci už probíhají." : null));
        Add("minister", powers.Cabinet, "cabinet", country.Politics?.Ministers.IsEmpty != false ? "Kabinet se sestavuje." : null);
        Add("audit", Power.Decide, "court", office.AuditDue != null ? "Kontrola už probíhá." : null);
        Add("intelligence", powers.Budget, "interior", noBudget);
        Add("reform", powers.Constitution, "cabinet");
        Add("succession", powers.Succession, "court");
        if (regime!.PermitsElections(country) && !regime.Military)
        {
            Add("party", Power.Decide, "citizens", office.Movement != null ? "Vlastní strana už byla založena." :
                country.Politics == null ? "Dosud neexistuje stranický systém." : null);
            Add("coalition", Power.Propose, "parties", chamber, "chamber");
        }
        Add("treaty", powers.Treaty, "foreign");
        Add("admission", powers.Treaty, "foreign", UnitedNationsMember(world, state, scenario) ? "Stát už je členem OSN." :
            status == null && (state.Status != "Cabinet" || scenario == null ||
                OrganizationPolicy.Roster(scenario, world, "UN").Count == 0) ? "Chybí mezinárodní status státu." :
            state.Diplomacy?.UnitedNations is { } vote && world.Date.DayNumber - vote.On.DayNumber < 180
                ? "Po neúspěšné žádosti platí půlroční lhůta." : null);
        Add("war", powers.War, "defence", CommandLaw.DefensiveOnly(country) ?
            "Ústava připouští válku pouze při napadení nebo společné obraně." :
            state.Charter.Alignment == "neutral" ?
            "Neutralita nepřipouští útočnou válku." :
            world.Security?.Defense.Any(d => d.CountryId == state.Id && d.ActivePersonnel > 0) != true ?
                "Země nemá dostupné ozbrojené síly." : null);
        Add("peace", powers.Treaty, "foreign", (world.Security?.Disputes ?? []).Any(d =>
            d.Involves(state.Id) && d.WarSince != null && d.PeaceOn == null) ? null : "Země není ve válce.");
        foreach (var decision in NationalDecisions.Agenda(world, country, powers, scenario))
        {
            if (decision.Power == Power.Excluded && CommandLaw.Act(country, decision.Id) == null) continue;
            Add(decision.Id, decision.Power, decision.Sponsor, decision.Obstacle);
            list[^1] = list[^1] with { Choices = decision.Choices };
        }
        Add("resign", Power.Decide, "cabinet");
        return list.ToImmutable();
    }
}
