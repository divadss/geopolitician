using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // A cabinet can decide only for its own side in a live interstate episode.
    // The existing crisis model alone resolves the abstract in-game outcome.
    private static Question? CabinetQuestion(SecurityState state, CountryState country, DisputeState war, DateOnly on)
    {
        var actor = country.Id;
        if (state.NuclearAffairs is not { } affairs ||
            affairs.Countries.GetValueOrDefault(actor)?.Doctrine is not { Available: > 0 } doctrine ||
            war.WarSince is not { } since || since > on || war.PeaceOn != null || war.DomesticOpposition != null ||
            war.SideA == war.SideB || actor != war.SideA && actor != war.SideB || war.Surrender != null ||
            Paused(state, war, on) || WarStrategyCalendar.Paused(war) ||
            country.Assembly?.Caretaker == true || country.Institutions is not { HasState: true, Government: { } government } ||
            government.Authority is RegimeState.Collapse or RegimeState.Occupation ||
            state.Defense.FirstOrDefault(d => d.CountryId == actor) is not
            { ActivePersonnel: > 0, Composition: not null } force || force.Governance?.CanAuthorize == false) return null;
        var peer = actor == war.SideA ? war.SideB : war.SideA;
        if (!affairs.Countries.ContainsKey(peer)) return null;
        var reports = (affairs.Reports ?? []).Where(r => r.DisputeId == war.Id &&
            r.WarSince == since && r.On <= on && (r.UsedBy != null || r.Action != null)).ToArray();
        if (reports.Length == 0) return doctrine.Pledged ? null : new(war, actor, peer, 0, false, null, 1);
        var last = reports[^1];
        if (reports.Length >= 4 || last.Action is not { Reached: > 0 } action || action.Actor != peer ||
            last.ReplyDecidedOn != null || on <= last.On || on.DayNumber - last.On.DayNumber > 21) return null;
        return new(war, actor, peer, 0, false, last, reports.Length + 1);
    }

    internal static ImmutableArray<DecisionChoice> Choices(SecurityState state, CountryState country, DateOnly date)
    {
        var choices = ImmutableArray.CreateBuilder<DecisionChoice>();
        foreach (var war in state.Disputes)
        {
            if (CabinetQuestion(state, country, war, date) is not { } question) continue;
            choices.Add(new(question.Answer == null ? "authorize" : "respond", war.Id, Partner: question.Opponent));
            if (question.Answer != null) choices.Add(new("restraint", war.Id, Partner: question.Opponent));
        }
        return choices.ToImmutable();
    }

    internal (WorldState World, string Reason) CabinetDecision(WorldState world, CountryState country, OfficialMotion order)
    {
        var state = world.Security!;
        var affairs = state.NuclearAffairs!;
        var actor = country.Id;
        var date = world.Date;
        var key = $"government/{order.Id:N}";
        var events = world.Events.ToBuilder();
        var position = affairs.Countries[actor];
        if (order.Action == "nuclearPolicy" && order.Option is "strategic" or "freeze" or "reduce" or "automatic")
        {
            var current = position.Programme ?? new("automatic", "Review", 0, 0, 0, 0, 0, 0, date);
            position = position with { Programme = current with { Policy = order.Option } };
            affairs = affairs with { Countries = affairs.Countries.SetItem(actor, position) };
            events.Add(new(key, "nuclear_programme_policy", date, actor, null, "Strategic programme reviewed", "Government decision", null));
            return (world with { Events = events.ToImmutable(), Security = state with { NuclearAffairs = affairs } }, order.Option);
        }
        var policy = position.Doctrine!;
        if (order.Action == "nuclearPolicy")
        {
            var pledge = order.Option == "pledge";
            var text = pledge ? "Pledge adopted" : "Pledge withdrawn";
            policy = policy with
            {
                PledgeOn = pledge ? date : null,
                ReviewStarted = null,
                Statement = new(date, text),
                Posture = pledge ? "No first use" : "Last resort",
                Since = date,
                Credibility = pledge ? Math.Max(.6, policy.Credibility) : Math.Max(.05, policy.Credibility * .45)
            };
            affairs = affairs with
            {
                Countries = affairs.Countries.SetItem(actor, position with { Doctrine = policy }),
                Minutes = Record(affairs.Minutes, new(key, date, actor, null, null, text, "Government decision"))
            };
            events.Add(new(key, "nuclear_doctrine", date, actor, null, text, "Government decision", null));
            return (world with { Events = events.ToImmutable(), Security = state with { NuclearAffairs = affairs } }, text);
        }
        var war = state.Disputes.First(w => w.Id == order.Target);
        if (CabinetQuestion(state, country, war, date) is not { } q) return (world, "changed");
        var council = new NuclearCouncil(actor, q.Opponent, war.Id, war.WarSince!.Value, date, 3,
            "Government decision", key, q.Answer?.EventId, true);
        if (q.Answer is { } source)
            affairs = affairs with { Reports = affairs.Reports!.Value.Replace(source, source with { ReplyDecidedOn = date }) };
        var ruling = order.Option == "restraint" ? "Restraint" : "Government authorization";
        events.Add(new(key, "nuclear_council", date, actor, null, ruling, "Government decision",
            q.Answer?.EventId, PartnerCountryId: q.Opponent));
        affairs = affairs with
        {
            Minutes = Record(affairs.Minutes, new(key, date, actor, q.Opponent, war.Id, ruling, "Government decision"))
        };
        if (order.Option != "restraint")
        {
            var before = affairs.Reports?.Length ?? 0;
            (state, affairs, ruling) = Resolve(state, affairs, q, council, state.Defense.First(f => f.CountryId == actor),
                date, new CrisisDiplomacy(scenario.History, rules), events);
            if (affairs.Reports is { } records && records.Length > before &&
                records[^1] is { Action: { Reached: > 0, RegionId: { } region } } report)
                affairs = RecordDamage(affairs, q.Opponent, region, date, report.EventId, actor, war.Id, events, true);
        }
        affairs = affairs with
        {
            Councils = (affairs.Councils ?? []).RemoveAll(c => c.Country == actor && c.DisputeId == war.Id)
                .Add(council with { Reason = ruling })
        };
        return (world with { Security = state with { NuclearAffairs = affairs }, Events = events.ToImmutable() }, ruling);
    }
}
