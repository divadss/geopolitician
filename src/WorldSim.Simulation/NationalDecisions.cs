using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A choice identifies a current legal subject, never a forecast of the result.
public sealed record DecisionChoice(string Option, string? Target = null, string? Region = null, string? Partner = null,
    int? Current = null, int? Max = null, int Min = 0);
internal sealed record NationalDecision(string Id, Power Power, string Sponsor, ImmutableArray<DecisionChoice> Choices,
    string? Obstacle = null);

internal static class NationalDecisions
{
    internal static bool IsAction(string action) => action is "mobilization" or "service" or "recruitment" or "doctrine"
        or "objective" or "front" or "alert" or "nuclear" or "nuclearPolicy" or "procurement" or "levy"
        or "strategy" or "border" or "rationing" or "press" or "tradeCase"
        or "emergencyRule" or "warEconomy" or "messaging";

    private static ImmutableArray<DecisionChoice> Options(params string[] ids) => [.. ids.Select(x => new DecisionChoice(x))];
    private static DecisionChoice Rate(string option, double current, int max = 100) =>
        new(option, Current: (int)Math.Round(100 * current), Max: max);

    internal static IEnumerable<NationalDecision> Agenda(WorldState world, CountryState country, ExecutivePowers powers,
        Scenario? scenario)
    {
        if (country.PublicAccounts?.Law is { } law && country.Budget != null)
        {
            var t = law.Taxes;
            yield return new("levy", powers.Taxes, "finance",
            [
                Rate("standard", t.Standard, 40), Rate("reduced", t.Reduced, 40), Rate("company", t.Company, 60),
                Rate("health", t.Health, 25), Rate("social", t.Social, 40), Rate("dividend", t.DividendRate, 50),
                Rate("excise", t.Excise, 30), Rate("property", t.Property, 10), Rate("enforcement", t.Enforcement),
                Rate("pensionIndex", t.PensionIndex)
            ]);
        }
        if (country.Progress != null && country.EconomyReport != null)
            yield return new("strategy", Power.Decide, "cabinet",
                Options("Industry", "Security", "Resilience", "Households", "Solvency", "Recovery", "automatic"));
        if (country.Politics != null && country.Institutions?.Government is { Charter: not null, Suspended: false })
            yield return new("emergencyRule", powers.Cabinet, "interior",
                Options("lawful", "noEmergency", "automatic"));
        if (country.Access is { } access)
        {
            yield return new("border", powers.Cabinet, "interior",
                [Rate("entry", access.Entry), Rate("exit", access.Exit), Rate("residence", access.Residence), new("automatic")]);
            yield return new("rationing", powers.Budget, "economy", [Rate("ration", access.Rationing), new("automatic")]);
            yield return new("press", powers.Constitution, "interior", [Rate("censorship", access.Censorship), new("automatic")]);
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
        var policy = scenario?.Security?.Defense.FirstOrDefault(f => f.CountryId == id);
        if (policy?.Mobilization != null || scenario == null && force.ServiceSystem != null)
        {
            var call = ImmutableArray.CreateBuilder<DecisionChoice>();
            if (force.Reserves > 0) call.Add(new("call", Current: force.Orders?.ReservePercent ?? 25, Max: 100, Min: 1));
            if (force.MobilizedPersonnel > 0 || force.Orders?.ReservePercent > 0) call.Add(new("release"));
            call.Add(new("automatic"));
            yield return new("mobilization", powers.War, "defence", call.ToImmutable(),
                authority ?? (call.Count < 2 ? "Země nemá k dispozici žádné zálohy." : null));
            yield return new("service", powers.War, "defence", Options("Conscription", "Volunteer", "automatic"), authority);
        }
        if (force.Composition != null)
        {
            if (force.Service != null)
                yield return new("recruitment", powers.Budget, "defence",
                    [new("intake", Current: force.Orders?.Recruitment ?? 100, Max: 100), new("automatic")], authority);
            yield return new("doctrine", Power.Decide, "defence",
                Options("Defence in depth", "Light infantry", "Combined arms", "Artillery support", "Mobile warfare", "automatic"), authority);
            yield return new("procurement", powers.Budget, "defence",
                [.. EquipmentMarket.Offers.Select(e => new DecisionChoice(e.Type.ToString(), Max: 100000, Min: 1))],
                authority ?? (EquipmentMarket.AvailableBudget(force) <= 0 ? "Obrana nemá volné investiční prostředky." : null));
        }
        var wars = security.Disputes.Where(w => w.Involves(id) && w.WarSince <= world.Date && w.PeaceOn == null &&
            w.Surrender == null && !WarStrategyCalendar.Paused(w) && !NuclearDiplomacy.Paused(security, w, world.Date)).ToArray();
        var campaigns = wars.Select(w => WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, id, active: true))
            .OfType<WarMandate>().Where(m => m.Consent?.Permitted != false).ToArray();
        if (campaigns.Length > 0)
        {
            yield return new("warEconomy", powers.Budget, "economy",
                [Rate("conversion", country.Directives?.Conversion / 100d ?? campaigns.Max(m => m.WarEconomy)), new("automatic")], authority);
            yield return new("messaging", powers.Cabinet, "cabinet",
                [Rate("propaganda", country.Directives?.Messaging / 100d ?? campaigns.Max(m => m.Propaganda)), new("automatic")], authority);
        }
        var aims = ImmutableArray.CreateBuilder<DecisionChoice>();
        var fronts = ImmutableArray.CreateBuilder<DecisionChoice>();
        foreach (var war in wars)
        {
            var member = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, active: true);
            var side = member?.Side ?? id;
            var peer = side == war.SideA ? war.SideB : war.SideA;
            if (member?.Consent?.Permitted == false) continue;
            foreach (var b in war.Battles.Where(b => b.ClosedOn == null && !b.Suspended && !(b.CeasefireUntil > world.Date)))
            {
                if (b.LocalParties is { } local && local.SideA != id && local.SideB != id) continue;
                fronts.Add(new("priority", war.Id, b.RegionId, peer));
            }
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
            yield return new("front", Power.Decide, "defence", [.. fronts.Distinct(), new("automatic")], authority);
        if (aims.Count != 0) yield return new("objective", powers.War, "defence", aims.ToImmutable(), authority);
        if (security.NuclearAffairs?.Countries.GetValueOrDefault(id)?.Doctrine is not { Reserve: > 0 } doctrine) yield break;
        yield return new("nuclearPolicy", powers.War, "defence", Options(doctrine.Pledged ? "withdraw" : "pledge"), authority);
        yield return new("alert", powers.War, "defence",
            [new("readiness", Current: force.Sustainment?.Alert ?? 0, Max: 3), new("automatic")], authority);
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
