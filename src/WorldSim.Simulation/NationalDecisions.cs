using System.Collections.Immutable;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A choice identifies a current legal subject, never a forecast of the result.
public sealed record DecisionChoice(string Option, string? Target = null, string? Region = null, string? Partner = null,
    int? Current = null, int? Max = null, int Min = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Passage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Instruction { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Observed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Standing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Active { get; init; }

    internal bool Unchanged(string action, int value) =>
        Standing || Instruction == value || action == "levy" && Observed == value;
}
internal sealed record NationalDecision(string Id, Power Power, string Sponsor, ImmutableArray<DecisionChoice> Choices,
    string? Obstacle = null);

internal static class NationalDecisions
{
    internal static bool EligibleFront(BattleState battle, string id, DateOnly date) =>
        battle.ClosedOn == null && !battle.Suspended && !(battle.CeasefireUntil > date) &&
        (battle.LocalParties is not { } pair || pair.SideA == id || pair.SideB == id);

    internal static bool IsAction(string action) => GeneralStaff.Instruction(action) || action is "mobilization" or "service" or "recruitment" or "doctrine"
        or "objective" or "front" or "alert" or "nuclear" or "nuclearPolicy" or "procurement" or "levy"
        or "strategy" or "border" or "rationing" or "press" or "tradeCase"
        or "seaPassage" or "prevention" or "unrestStrategy" or "unrestOnce" or "curfew" or "disasterResponse" or "emergencyRule" or "warEconomy" or "messaging";

    private static ImmutableArray<DecisionChoice> Options(params string[] ids) => [.. ids.Select(x => new DecisionChoice(x))];
    private static DecisionChoice Automatic(bool inForce) => new("automatic") { Standing = inForce };
    private static ImmutableArray<DecisionChoice> Instructions(string? standing, string? active, params string[] ids) =>
        [.. ids.Select(x => new DecisionChoice(x) { Standing = standing == x, Active = active == x }), Automatic(standing == null)];

    private static DecisionChoice Rate(string option, double current, int max = 100, int? instruction = null) =>
        new(option, Current: (int)Math.Round(100 * current), Max: max)
        {
            Instruction = instruction,
            Observed = Math.Round(100 * current, 2)
        };

    internal static int LevyLimit(string option) => option switch
    {
        "standard" or "reduced" or "social" => 40,
        "company" => 60,
        "health" => 25,
        "dividend" => 50,
        "excise" => 30,
        "property" => 10,
        _ => 100
    };

    private static DecisionChoice Levy(string option, double current) => Rate(option, current, LevyLimit(option));

    internal static IEnumerable<NationalDecision> Agenda(WorldState world, CountryState country, ExecutivePowers powers,
        Scenario? scenario)
    {
        if (country.PublicAccounts?.Law is { } law && country.Budget != null)
        {
            var t = law.Taxes;
            yield return new("levy", powers.Taxes, "finance",
            [
                Levy("standard", t.Standard) with { Min = (int)Math.Ceiling(100 * t.Reduced - 1e-8) },
                Levy("reduced", t.Reduced) with { Max = Math.Min(LevyLimit("reduced"), (int)Math.Floor(100 * t.Standard + 1e-8)) },
                Levy("company", t.Company),
                Levy("health", t.Health), Levy("social", t.Social), Levy("dividend", t.DividendRate),
                Levy("excise", t.Excise), Levy("property", t.Property), Levy("enforcement", t.Enforcement),
                Levy("pensionIndex", t.PensionIndex)
            ]);
        }
        var directives = country.Directives?.Term == country.GovernmentTerm ? country.Directives : null;
        if (country.Progress != null && country.EconomyReport != null)
            yield return new("strategy", Power.Decide, "cabinet",
                Instructions(directives?.Strategy, country.Progress.Course?.Priority,
                    "Industry", "Security", "Resilience", "Households", "Solvency", "Recovery"));
        if (country.Politics != null && country.Institutions?.Government is { Charter: not null, Suspended: false })
            yield return new("emergencyRule", powers.Cabinet, "interior",
                Instructions(directives?.Emergency, null, "lawful", "noEmergency"));
        if (scenario?.GlobalCalibration == true && country.Institutions?.HasState == true)
        {
            if (country.Politics != null && country.Institutions.Government != null)
            {
                yield return new("unrestStrategy", powers.Cabinet, "interior",
                    Instructions(directives?.UnrestStrategy, null, "dialogue", "concessions", "policing", "militaryAid"));
                yield return new("unrestOnce", powers.Cabinet, "interior",
                    Instructions(directives?.UnrestOnce, null, "dialogue", "concessions", "policing", "militaryAid"));
                yield return new("curfew", powers.Cabinet, "interior",
                    Instructions(directives?.Curfew, null, "allowCurfew", "noCurfew"));
            }
            var passages = SeaPassages.Choices(scenario, world, country, directives).ToImmutableArray();
            if (passages.Length > 0) yield return new("seaPassage", powers.Cabinet, "cabinet", passages);
            yield return new("prevention", powers.Cabinet, "interior",
                Instructions(directives?.Prevention, null, "standards", "warning", "barriers"));
            yield return new("disasterResponse", powers.Cabinet, "interior",
                Instructions(directives?.DisasterResponse, null, "local", "emergency", "reserves"));
        }
        if (country.Access != null || country is { Development: not null, EconomyReport: not null, Politics: not null })
        {
            var access = country.CivicAccess;
            yield return new("border", powers.Cabinet, "interior",
                [Rate("entry", access?.Entry ?? 0, instruction: directives?.Entry),
                    Rate("exit", access?.Exit ?? 0, instruction: directives?.Exit),
                    Rate("residence", access?.Residence ?? 0, instruction: directives?.Residence),
                    Automatic(directives?.Residence == null && directives?.Entry == null && directives?.Exit == null)]);
            yield return new("rationing", powers.Budget, "economy", [Rate("ration", access?.Rationing ?? 0, instruction: directives?.Rationing), Automatic(directives?.Rationing == null)]);
            yield return new("press", powers.Constitution, "interior", [Rate("censorship", access?.Censorship ?? 0, instruction: directives?.Censorship), Automatic(directives?.Censorship == null)]);
        }
        if (world.Security is not { } security) yield break;
        var id = country.Id;
        if (scenario?.Security is { } rules)
        {
            var trade = TradeOptions(world, rules, id, scenario.GlobalCalibration);
            if (!trade.IsEmpty) yield return new("tradeCase", powers.Treaty, "foreign", trade);
        }
        var force = security.Defense.FirstOrDefault(f => f.CountryId == id);
        if (force?.ActivePersonnel is not > 0) yield break;
        var authority = force.Governance?.CanAuthorize == false || country.Assembly?.Caretaker == true
            ? "Vláda nemá oprávnění vydat nový vojenský rozkaz." : null;
        foreach (var direction in GeneralStaff.Agenda(country, force, security, powers, authority, world.Date))
            yield return direction;
        var policy = scenario?.Security?.Defense.FirstOrDefault(f => f.CountryId == id);
        if (policy?.Mobilization != null || scenario == null && force.ServiceSystem != null)
        {
            var call = ImmutableArray.CreateBuilder<DecisionChoice>();
            var reserveOrder = force.Orders?.ReservePercent;
            if (force.Reserves > 0 && CommandLaw.Profile(country)?.Mobilization.Vote != MilitaryVote.Unavailable)
                call.Add(new("call", Current: reserveOrder ?? 25, Max: 100, Min: 1) { Instruction = reserveOrder });
            if (force.MobilizedPersonnel > 0 || reserveOrder > 0) call.Add(new("release") { Standing = reserveOrder == 0 });
            call.Add(Automatic(reserveOrder == null));
            yield return new("mobilization", powers.War, "defence", call.ToImmutable(),
                authority ?? (call.Count < 2 && reserveOrder == null ? "Země nemá k dispozici žádné zálohy." : null));
            yield return new("service", powers.War, "defence", Instructions(force.Orders?.Service, force.EffectiveService, "Conscription", "Volunteer"), authority);
        }
        if (force.Composition != null)
        {
            if (force.Service != null)
                yield return new("recruitment", powers.Budget, "defence",
                    [new("intake", Current: force.Orders?.Recruitment ?? 100, Max: 100) { Instruction = force.Orders?.Recruitment },
                        Automatic(force.Orders?.Recruitment == null)], authority);
            yield return new("doctrine", Power.Decide, "defence",
                Instructions(force.Orders?.Doctrine, force.Command?.Doctrine,
                    "Defence in depth", "Light infantry", "Combined arms", "Artillery support", "Mobile warfare"), authority);
            yield return new("procurement", powers.Budget, "defence",
                [.. EquipmentMarket.Offers.Select(e => new DecisionChoice(e.Type.ToString(), Max: 100000, Min: 1))],
                authority ?? (EquipmentMarket.AvailableBudget(force, country.PublicAccounts?.Law) <= 0 ? "Obrana nemá volné investiční prostředky." : null));
        }
        var wars = security.Disputes.Where(w => w.Involves(id) && w.WarSince <= world.Date && w.PeaceOn == null &&
            w.Surrender == null && !WarStrategyCalendar.Paused(w) && !NuclearDiplomacy.Paused(security, w, world.Date)).ToArray();
        var campaigns = wars.Select(w => WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, id, active: true))
            .OfType<WarMandate>().Where(m => m.Consent?.Permitted != false).ToArray();
        if (campaigns.Length > 0)
        {
            yield return new("warEconomy", powers.Budget, "economy",
                [Rate("conversion", campaigns.Max(m => m.WarEconomy), instruction: directives?.Conversion), Automatic(directives?.Conversion == null)], authority);
            yield return new("messaging", powers.Cabinet, "cabinet",
                [Rate("propaganda", campaigns.Max(m => m.Propaganda), instruction: directives?.Messaging), Automatic(directives?.Messaging == null)], authority);
        }
        var aims = ImmutableArray.CreateBuilder<DecisionChoice>();
        var fronts = ImmutableArray.CreateBuilder<DecisionChoice>();
        foreach (var war in wars)
        {
            var member = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, active: true);
            var side = member?.Side ?? id;
            var peer = side == war.SideA ? war.SideB : war.SideA;
            if (member?.Consent?.Permitted == false) continue;
            foreach (var battle in war.Battles.Where(b => EligibleFront(b, id, world.Date)))
                fronts.Add(new("priority", war.Id, battle.RegionId, peer) { Standing = battle.Id == force.Orders?.Front });
            if (member == null || war.DomesticOpposition != null) continue;
            void Aim(string goal, string? region = null)
            {
                if (goal != member.Primary.Goal || region != member.Primary.Region) aims.Add(new(goal, war.Id, region, peer));
            }
            Aim("Reduce threat");
            Aim("Limited action");
            if (id != side) Aim("Protect ally");
            if (side == war.Initiator)
            {
                Aim("Weaken opponent");
                Aim("Regime change");
                Aim("Capitulation");
                Aim("Economic concessions");
                Aim("Regional influence");
                if (force.Navy != null) Aim("Maritime dominance");
                foreach (var district in war.Battles.Where(b => b.ClosedOn == null && b.Administrator == peer)
                    .Select(b => b.RegionId).Distinct())
                {
                    Aim("Territorial control", district);
                    if (SeaPassages.Channels.Values.Any(c => c.Banks.Contains(district))) Aim("Control passage", district);
                    Aim("Resource access", district);
                }
            }
            else
            {
                Aim("Defend territory");
                Aim("National survival");
                foreach (var district in war.Battles.Where(b => b.Administrator == id && b.ClosedOn == null)
                    .Select(b => b.RegionId).Distinct()) Aim("Restore borders", district);
            }
            if (member.OrderedByTerm != null) aims.Add(new("automatic", war.Id, Partner: peer));
        }
        if (fronts.Count != 0 || force.Orders?.Front != null)
            yield return new("front", Power.Decide, "defence", [.. fronts.DistinctBy(o => (o.Target, o.Region)), Automatic(force.Orders?.Front == null)], authority);
        if (aims.Count != 0) yield return new("objective", powers.War, "defence", aims.ToImmutable(), authority);
        if (security.NuclearAffairs?.Countries.GetValueOrDefault(id) is not { } position) yield break;
        if (position.Doctrine is not { Reserve: > 0 } doctrine)
        {
            if (scenario?.Id == "world-2000" && position.Doctrine == null &&
                !position.Treaties.Any(t => t.Id == "npt" && (t.Status.StartsWith("Party", StringComparison.Ordinal) ||
                    t.Status is "Acceded" or "In force" or "Ratified")))
                yield return new("nuclearPolicy", powers.War, "defence", Options("strategic", "freeze", "automatic"), authority);
            yield break;
        }
        yield return new("nuclearPolicy", powers.War, "defence",
            Options(doctrine.Pledged ? "withdraw" : "pledge", "strategic", "freeze", "reduce", "automatic"), authority);
        yield return new("alert", powers.War, "defence",
            [new("readiness", Current: force.Sustainment?.Alert ?? 0,
                Max: doctrine.Available > 0 ? 3 : 0) { Instruction = force.Orders?.Alert }, Automatic(force.Orders?.Alert == null)], authority);
        var actions = NuclearDiplomacy.Choices(security, country, world.Date);
        yield return new("nuclear", powers.War, "defence", actions, authority ??
            (actions.IsEmpty ? doctrine.Available == 0 ? "Stát nemá volné jaderné zásoby." :
            doctrine.Pledged ? "Platí závazek nepoužít jaderné zbraně jako první." :
            "Chybí aktivní mezistátní válka nebo oprávnění k dalšímu rozhodnutí." : null));
    }

    private static ImmutableArray<DecisionChoice> TradeOptions(WorldState world, SecurityDefinition rules, string id, bool modeled)
    {
        var security = world.Security!;
        var cases = (rules.TradeCases ?? []).Concat(security.ModeledTradeCases ?? [])
            .Where(c => c.Complainant == id || c.Respondent == id).ToList();
        var choices = ImmutableArray.CreateBuilder<DecisionChoice>();
        foreach (var body in rules.VotingBodies ?? [])
        {
            if (body.Id != ModeledTradeCase.Forum && !cases.Any(c => c.BodyId == body.Id)) continue;
            var eligible = body.EligibleSeats(world.Date, security.Memberships ?? []).Select(s => s.CountryId).ToHashSet();
            if (!eligible.Contains(id)) continue;
            if (modeled && body.Id == ModeledTradeCase.Forum)
                foreach (var peer in world.Countries.Where(c => c.Id != id && c.Institutions?.HasState == true && eligible.Contains(c.Id)))
                    if (cases.All(c => c.Id != ModeledTradeCase.Id(id, peer.Id)))
                        choices.Add(new("trade-request", ModeledTradeCase.Id(id, peer.Id), Partner: peer.Id));
            foreach (var item in cases.Where(c => c.BodyId == body.Id && TradeCaseState.HaveStanding(body, security, c, world.Date, world.Countries)))
            {
                var stage = TradeCaseState.On(item, security, world.Date);
                foreach (var kind in new[] { "trade-request", "trade-reply", "trade-talk", "trade-agree", "trade-panel",
                    "trade-appeal", "trade-implement", "trade-review" })
                    if (TradeCaseState.Allows(kind, item, stage, id, world.Date))
                        choices.Add(new(kind, item.Id, Partner: item.Complainant == id ? item.Respondent : item.Complainant));
            }
        }
        return choices.ToImmutable();
    }
}
