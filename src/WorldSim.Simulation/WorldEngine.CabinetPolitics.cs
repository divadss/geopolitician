using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double PledgeValue(OfficeCheckpoint facts, CountryState country, string key) => key switch
    {
        "approval" => facts.Approval,
        "food" => facts.Food * 100,
        "power" => facts.Power * 100,
        "debt" => 100 * facts.Debt / (OutputOf(country) * 12),
        "cash" => 100 * facts.Cash / OutputOf(country),
        _ => throw BadInstruction()
    };

    private (WorldState World, StateReceipt Receipt) PoliticalOrder(WorldState world, PlayerState player,
        PlayerOrder order, CabinetPlan plan)
    {
        var cmd = order.Cabinet!;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var office = player.Office!;
        var on = world.Date;
        var state = plan.Politics;
        var life = country.Politics;
        if (country.Assembly?.Caretaker == true || office.Leader.Capital < 8) throw BadInstruction();
        if (cmd.Kind == "manifesto" && cmd.Days is 365 or 730 or 1095 && cmd.Message != null &&
            !state.Promises.Any(x => x.Judged == null))
        {
            var today = MeasureOffice(world, player.Id);
            var promises = ImmutableArray.CreateBuilder<PublicPromise>();
            foreach (var item in cmd.Message.Split(','))
            {
                if (item.Split('=') is not [var metric, var goal] || !int.TryParse(goal, out var value) ||
                    value is < 0 or > 500 || metric is "approval" or "food" or "power" && value > 100 ||
                    promises.Any(p => p.Metric == metric)) throw BadInstruction();
                var start = PledgeValue(today, country, metric);
                if (metric == "debt" ? value > Math.Ceiling(start) : value < Math.Floor(Math.Min(start, 100))) throw BadInstruction();
                promises.Add(new(metric, start, value, LimitDate(on, cmd.Days)));
            }
            if (promises.Count is < 3 or > 5) throw BadInstruction();
            if (cmd.Key != null && !promises.Any(p => p.Metric == cmd.Key)) throw BadInstruction();
            plan = plan with
            {
                Civic = plan.Civic with
                {
                    Weights = [.. promises.Select(p =>
                new PromiseWeight(p.Metric, p.Metric == cmd.Key ? 2 : 1))]
                }
            };
            state = state with { Promises = promises.ToImmutable() };
            world = world with
            {
                Events = [new($"{player.Id}/manifesto/{order.Id:N}", "cabinet_review", on, player.Id,
                null, "Vládní prohlášení", string.Join(" · ", promises.Select(p => $"{PledgeName(p.Metric)} {p.Target:G} %")), null)]
            };
        }
        else if (cmd.Kind == "bargain" && life != null && country.Assembly is { } chamber &&
            cmd.Item is { } first && Guid.TryParse(cmd.Key, out var second) && second != first &&
            new[] { first, second }.All(key => office.Agenda.Any(m => m.Id == key && m.Review > on &&
                m.Stage == "filed" && m.Authority == "chamber" && m.Action is "budget" or "plan" or "levy" or "tax")) &&
            life.Parties.FirstOrDefault(x => x.Admitted && x.Id == cmd.Partner && x.Id != office.Party &&
                chamber.Seats.GetValueOrDefault(x.Id) > 0) is { } partner &&
            !plan.SideAgreements.Any(d => d.Party == partner.Id && (d.Bill == first || d.Bill == second)) &&
            !state.Deals.Any(d => d.Until >= on && (d.Party == partner.Id || d.Area == cmd.Area)))
        {
            if (cmd.Area != null)
            {
                var post = life.Ministers.FirstOrDefault(m => m.Office == cmd.Area && life.MinistryParty(m)?.Id == office.Party && office.Party != null);
                if (post == null || player.Seats?.Any(s => s.Role == cmd.Area) == true ||
                    !CabinetConsent(world, player, order.Id, "minister", cmd.Area, 0, 0)) throw BadInstruction();
                life = life with { Ministers = life.Ministers.Replace(post, CoalitionPolitics.Appoint(post, partner, life.Power.Corruption)) };
                country = country with { Politics = life };
            }
            else if (partner.Loyalty < 30) throw BadInstruction();
            var until = office.Agenda.Where(x => x.Id == first || x.Id == second).Max(x => x.Review);
            state = state with { Deals = state.Deals.RemoveAll(x => x.Until < on).Add(new(partner.Id, cmd.Area ?? "", first, second, until)) };
            world = world with { Events = [] };
        }
        else throw BadInstruction();
        plan = Logged(plan with { Politics = state }, new(on, cmd.Kind, "session", "agreed", Subject: cmd.Partner));
        office = office with { Continuity = plan, Leader = office.Leader with { Capital = office.Leader.Capital - 8 } };
        return (ReplaceState(world with { Countries = world.Countries.SetItem(index, country), Revision = world.Revision + 1 },
            player with { Office = office }), new(order.Id, player.Id, order.Action, on, "agreed", cmd.Kind, order.Mandate));
    }

    private static string PledgeName(string key) => key switch
    {
        "power" => "Pokrytí spotřeby energie",
        "food" => "Dostupnost potravin",
        "debt" => "Dluh vůči HDP",
        "cash" => "Hotovost vůči měsíčnímu produktu",
        _ => "Podpora vlády"
    };

    private WorldState ReviewProgrammePolitics(WorldState world, PlayerState player)
    {
        var office = player.Office!;
        var plan = office.Continuity!;
        var state = plan.Politics;
        var on = world.Date;
        if (state.Reviewed >= on) return world;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var life = country.Politics;
        static double Score(double x) => Math.Clamp(x, 0, 100);
        foreach (var promise in state.Promises.Where(p => p.Closing == null && p.Due <= on))
        {
            var achieved = PledgeValue(MeasureOffice(world, player.Id), country, promise.Metric);
            var met = promise.Metric == "debt" ? achieved <= promise.Target : achieved >= promise.Target;
            var importance = plan.Civic.Weights.FirstOrDefault(x => x.Metric == promise.Metric)?.Importance ?? 1;
            var change = (met ? 1 : -2) * importance;
            var constituency = promise.Metric switch
            {
                "food" => "labour",
                "power" => "regions",
                "debt" => "business",
                "cash" => "chamber",
                _ => "media"
            };
            office = office with
            {
                Interests = [.. office.Interests.Select(x => x.Id == constituency
                ? x with { Trust = Score(x.Trust + 2 * change) } : x)]
            };
            var leader = office.Leader;
            office = office with { Leader = leader with { Standing = Score(leader.Standing + change), Popularity = Score(leader.Popularity + change) } };
            country = country with
            {
                PublicAffairs = Remember(country.PublicAffairs ?? new(), constituency, change, on),
                GovernmentSupport = Score(country.GovernmentSupport + change),
                CrisisInvestmentRisk = Math.Clamp(country.CrisisInvestmentRisk - change * .008, 0, .4)
            };
            if (life != null) life = life with { Trust = Score(life.Trust + change) };
            state = state with { Promises = state.Promises.Replace(promise, promise with { Closing = achieved, Judged = on }) };
            plan = Logged(plan, new(on, "manifesto", promise.Metric, met ? "kept" : "broken", promise.Metric, achieved));
            world = world with
            {
                Events = world.Events.Add(new($"{player.Id}/pledge/{on.DayNumber}/{promise.Metric}",
                "cabinet_review", on, player.Id, null, met ? "Splněný veřejný slib" : "Nesplněný veřejný slib",
                PledgeName(promise.Metric), null))
            };
        }
        if (life != null)
        {
            var trust = life.Ministers.Select(m =>
            {
                var before = state.Trust.FirstOrDefault(t => t.Area == m.Office)?.Trust ?? m.Integrity;
                var target = .45 * m.Integrity + .25 * m.Skill + .30 * life.Trust;
                return new DepartmentTrust(m.Office, Score(.82 * before + .18 * target));
            }).ToImmutableArray();
            var restless = trust.OrderBy(x => x.Trust).FirstOrDefault();
            var governing = life.Parties.FirstOrDefault(p => p.Id == office.Party && p.Admitted);
            var wings = governing?.Organization?.Wings ?? [];
            var weight = wings.Sum(w => w.Share);
            var loyal = weight > 0 ? wings.Sum(w => w.Share * w.Loyalty) / weight : governing?.Loyalty ?? 100;
            var dissent = governing == null ? 0 : Score(.35 * (100 - governing.Cohesion) + .10 * (100 - governing.Loyalty) +
                .15 * (100 - loyal) + .2 * (100 - office.Leader.Standing) + .2 * (100 - life.Trust) + 2 * state.Cases);
            var risk = restless == null ? 0 : Math.Max(0, 55 - restless.Trust) * .001 + dissent * .0003;
            if (restless != null && (state.Leak == null || on.DayNumber - state.Leak.Value.DayNumber > 180) &&
                RandomEventCalendar.Sample(_scenario.EventSeed, on, "cabinet/leak", player.Id) < risk)
            {
                state = state with { Leak = on };
                plan = Logged(plan, new(on, "leak", "session", "scandal", Subject: restless.Area));
                life = life with { Trust = Score(life.Trust - 1) };
                world = world with
                {
                    Events = world.Events.Add(new($"{player.Id}/leak/{on.DayNumber}", "cabinet_review", on,
                    player.Id, null, "Únik informací z vlády", "Neshody ve vládě pronikly na veřejnost.", null))
                };
            }
            var challenge = governing != null && dissent > 65 && office.Leader.Standing < 35 &&
                country.Institutions?.Government?.PermitsElections(country) == true && country.Assembly?.Cabinet?.Contains(governing.Id) == true;
            if (challenge && state.Challenge is { } since && on.DayNumber - since.DayNumber >= 90 &&
                country.Institutions?.Government?.Charter?.Executive == ExecutiveModel.Parliamentary)
                return EndTenure(world, player, "opposition", "leadership", null);
            state = state with { Trust = trust, Dissent = dissent, Challenge = challenge ? state.Challenge ?? on : null };
        }
        plan = plan with { Politics = state with { Reviewed = on } };
        return ReplaceState(world with { Countries = world.Countries.SetItem(index, country with { Politics = life }) },
            player with { Office = office with { Continuity = plan } });
    }

    private (WorldState World, StateReceipt Receipt) OppositionCampaign(WorldState world, PlayerState player, PlayerOrder order)
    {
        var office = player.Office!;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var on = world.Date;
        if (office.Leader.Status != "opposition" || !order.Confirm || office.Leader.Capital < 5 ||
            order.Cabinet?.Key is not ("oversight" or "outreach") || country.Politics is not { } life ||
            life.Parties.FirstOrDefault(p => p.Id == office.Party && p.Admitted) is not { } party ||
            office.Minutes.Any(m => m.Action == "opposition" && on.DayNumber - m.On.DayNumber < 92)) throw BadInstruction();
        var oversight = order.Cabinet.Key == "oversight";
        var shift = oversight ? Math.Clamp((life.Power.Corruption - 40) / 15, -1, 2) : 1;
        life = life with
        {
            Parties = life.Parties.Replace(party, party with
            {
                Campaign = Math.Clamp(party.Campaign + shift, 0, 100),
                Cohesion = Math.Min(100, party.Cohesion + (oversight ? 0 : 1))
            })
        };
        office = Minuted(office with { Leader = office.Leader with { Capital = office.Leader.Capital - 5, Campaigning = true } },
            new(on, "opposition", "implemented", order.Cabinet.Key, "party", "party"));
        return (ReplaceState(world with
        {
            Revision = world.Revision + 1,
            Events = [],
            Countries = world.Countries.SetItem(index, country with { Politics = life })
        }, player with { Office = office }),
            new(order.Id, player.Id, order.Action, on, "implemented", order.Cabinet.Key, order.Mandate));
    }
}
