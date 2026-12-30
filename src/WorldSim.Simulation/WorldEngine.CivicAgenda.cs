using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static CivicRules? PetitionRules(CountryState c) => CivicCalendar.Rules(c.Institutions?.Government?.Charter,
        c.Institutions?.Statutes?.Referenda == true, c.Politics?.Regions.Sum(r => r.Eligible) ?? 0);

    private static bool MayDissolve(CountryState c)
    {
        if (c.Institutions?.Government?.Charter is not { } charter) return false;
        return ConstitutionalProcedure.For(charter).Dissolution is DissolutionRule.Discretionary or DissolutionRule.CabinetAdvice;
    }

    private static bool RatifyPriority(CountryState c, GovernmentOffice office, CivicRules rules, out double support)
    {
        var life = c.Politics!;
        var national = .45 * c.GovernmentSupport + .35 * life.Trust + .2 * office.Leader.Popularity;
        double eligible = 0, votes = 0, yes = 0, regions = 0, total = 0;
        foreach (var r in life.Regions)
        {
            var weight = CivicCalendar.Weight(rules, r.Id);
            if (weight <= 0) continue;
            var approval = .7 * national + .3 * (r.LocalSupport ?? r.Authority);
            var active = r.Eligible * Math.Clamp(r.Turnout / 100, 0, 1);
            votes += active;
            eligible += r.Eligible;
            yes += approval * active;
            total += weight;
            if (approval > 50 && active > 0) regions += weight;
        }
        support = yes / Math.Max(1, votes);
        return CivicCalendar.Accepted(support, regions, total, rules.DoubleMajority, votes / Math.Max(1, eligible), rules.Quorum);
    }

    private static CivicAgenda TrackMatter(CivicAgenda agenda, CivicCase item)
    {
        var list = agenda.Matters;
        if (list.Length >= 36) list = list.Remove(list.First(x => x.Result != null));
        return agenda with { Matters = list.Add(item) };
    }

    private (WorldState World, StateReceipt Receipt) CivicOrder(WorldState world, PlayerState player, PlayerOrder order,
        CabinetPlan plan, CountryState country)
    {
        var cmd = order.Cabinet!;
        var on = world.Date;
        var office = player.Office!;
        var agenda = plan.Civic;
        var life = country.Politics ?? throw BadInstruction();
        var govt = country.Institutions?.Government ?? throw BadInstruction();
        var key = cmd.Key ?? "";
        var partner = cmd.Partner;
        var party = life.Parties.FirstOrDefault(p => p.Admitted && p.Id == partner);
        var motion = office.Agenda.FirstOrDefault(m => m.Id == cmd.Item && m.Stage == "filed" && m.Review > on);
        if (country.Assembly?.Caretaker == true || agenda.Matters.Count(x => x.Result == null) >= 10 ||
            agenda.Matters.Any(x => x.Id == order.Id || x.Kind == key &&
                (key is "contest" or "opening" or "successor" or "safeExit" || x.Target == partner) &&
                (x.Result == null || on.DayNumber - x.On.DayNumber < 92))) throw BadInstruction();
        var days = 30;
        var price = 6;
        string? status = null;
        var guarded = country.Institutions.Practice.Axes.Competition < 55 || govt.Suspended;
        if (key is "leaveParty" or "contest" or "opening" or "refile" or "petition") partner = null;
        switch (key)
        {
            case "refile" when office.Minutes.LastOrDefault(m => m.MotionId == cmd.Item && m.Result == "rejected" &&
                m.Action is "budget" or "tax" && m.On >= office.Leader.Since) is { Bill: { } prior } old &&
                prior.Value != cmd.Amount:
                return Govern(world, order with
                {
                    Action = old.Action,
                    Target = old.Target,
                    Option = prior.Option,
                    Value = cmd.Amount,
                    Region = prior.Region,
                    Plan = prior.Plan,
                    Cabinet = null
                });
            case "concession" when motion?.Authority == "chamber" && party != null && party.Id != office.Party &&
                cmd.Area != null && PlayerAuthority.Chapters.Contains(cmd.Area) &&
                !plan.SideAgreements.Any(d => d.Bill == motion.Id && d.Party == party.Id) &&
                !agenda.Compromises.Any(x => x.Bill == motion.Id && x.Party == party.Id):
                agenda = agenda with { Compromises = agenda.Compromises.Add(new(motion.Id, party.Id, cmd.Area, LimitDate(motion.Review, 184))) };
                status = "agreed";
                days = 0;
                break;
            case "contest" when office.Party != null && life.Parties.Any(p => p.Admitted && p.Id == office.Party)
                && (agenda.LastContest == null || on.DayNumber - agenda.LastContest.Value.DayNumber >= 365):
                agenda = agenda with { LastContest = on };
                partner = office.Party;
                days = ResponseDays(office);
                break;
            case "leaveParty" when office.Party != null && office.Movement == null && office.Agreement == null:
                office = office with { Party = null, Leader = office.Leader with { Standing = Math.Max(0, office.Leader.Standing - 8) } };
                status = "completed";
                days = 0;
                break;
            case "petition" when agenda.Matters.FirstOrDefault(x => x.Id == cmd.Item && x.Kind == "demand" && x.Result == null &&
                x.Due > on) is { } demand && cmd.Mode is "accept" or "decline":
                partner = demand.Target;
                status = cmd.Mode == "accept" ? "agreed" : "declined";
                days = 0;
                price = 0;
                if (status == "agreed") office = office with { Policy = office.Policy with { Priority = partner! } };
                life = life with { Trust = Math.Clamp(life.Trust + (status == "agreed" ? 1 : -2), 0, 100) };
                agenda = agenda with { Matters = agenda.Matters.Replace(demand, demand with { Result = status }) };
                break;
            case "patron" when guarded && partner is "military" or "business" or "security" &&
                office.Interests.Any(g => g.Id == partner):
                break;
            case "factionTalks" or "successor" or "safeExit" when guarded && life.Power.Blocs.Any(b => b.Name == partner):
                price = key == "factionTalks" ? 6 : 12;
                days = 60;
                break;
            case "local" when life.Regions.Any(r => r.Id == partner):
                days = 45;
                break;
            case "opening" when guarded && agenda.Liberalisation == 0 && !govt.Suspended:
                days = 90;
                price = 15;
                break;
            default: throw BadInstruction();
        }
        if (price > office.Leader.Capital) throw BadInstruction();
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - price } };
        agenda = TrackMatter(agenda, new(order.Id, key, partner, cmd.Area, cmd.Amount, on, LimitDate(on, days), status));
        plan = Logged(plan with { Civic = agenda }, new(on, "civic", key, status ?? "filed", Subject: partner));
        country = country with { Politics = life };
        world = world with { Countries = world.Countries.SetItem(_countryIndex[player.Id], country), Revision = world.Revision + 1, Events = [] };
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, on, status ?? "filed", key, order.Mandate));
    }

    private WorldState ReviewCivic(WorldState world, PlayerState player, bool monthly)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var office = player.Office!;
        var plan = office.Continuity!;
        var on = world.Date;
        if (country.Politics is not { } life || country.Institutions?.Government is not { } govt ||
            !CurrentPlan(player, country, plan)) return world;
        var agenda = plan.Civic;
        var axes = country.Institutions.Practice.Axes;
        var power = life.Power;
        static double Bound(double value) => Math.Clamp(value, 0, 100);
        foreach (var item in agenda.Matters.Where(x => x.Result == null && x.Due <= on))
        {
            var leader = office.Leader;
            var result = "completed";
            var target = item.Target;
            var bloc = power.Blocs.FirstOrDefault(b => b.Name == target);
            switch (item.Kind)
            {
                case "demand":
                    result = office.Policy.Priority == target ? "kept" : "expired";
                    if (result == "expired") life = life with { Trust = Bound(life.Trust - 1) };
                    break;
                case "contest" when office.Party == target && life.Parties.FirstOrDefault(x => x.Id == target && x.Admitted) is { } party:
                    var retained = .3 * leader.Popularity + .3 * leader.Standing + .25 * party.Loyalty + .15 * party.Cohesion >= 48;
                    var delta = retained ? 4 : -12;
                    life = life with { Parties = life.Parties.Replace(party, party with { Loyalty = Bound(party.Loyalty + delta) }) };
                    office = office with
                    {
                        Leader = leader with { Standing = Bound(leader.Standing + delta) },
                        Party = retained ? office.Party : null
                    };
                    if (!retained)
                    {
                        result = "lost";
                        if (govt.Charter?.Executive == ExecutiveModel.Parliamentary && country.Assembly?.Cabinet?.Contains(party.Id) == true)
                        {
                            agenda = agenda with { Matters = agenda.Matters.Replace(item, item with { Result = result }) };
                            plan = Logged(plan with { Civic = agenda }, new(on, "civic", item.Kind, result, Subject: target));
                            world = StorePlan(world with { Countries = world.Countries.SetItem(index, country with { Politics = life }) },
                                player with { Office = office }, plan);
                            return EndTenure(world, world.PlayerStates!.Find(player.Id)!, "opposition", "leadership", null);
                        }
                    }
                    break;
                case "local" when life.Regions.FirstOrDefault(r => r.Id == target) is { } region:
                    var agreed = .45 * region.Authority + .35 * leader.Standing + .2 * axes.Decentralization >= 36;
                    life = life with
                    {
                        Regions = life.Regions.Replace(region, region with
                        {
                            LocalSupport = Bound((region.LocalSupport ?? region.Authority) + (agreed ? 7 : -2)),
                            Authority = Bound(region.Authority + (agreed ? 2 : 0))
                        })
                    };
                    if (!agreed) result = "declined";
                    break;
                case "patron":
                    govt = govt with
                    {
                        ArmyLoyalty = Bound(govt.ArmyLoyalty + (target == "military" ? 5 : -1)),
                        SecurityLoyalty = Bound(govt.SecurityLoyalty + (target == "security" ? 5 : -1))
                    };
                    office = office with
                    {
                        Interests = [.. office.Interests.Select(g => g.Id is "military" or "security" or "business"
                        ? g with { Trust = Bound(g.Trust + (target == g.Id ? 7 : -2)) } : g)]
                    };
                    power = power with { Patronage = Bound(power.Patronage + 2), Corruption = Bound(power.Corruption + 1) };
                    break;
                case "factionTalks" when bloc != null:
                    power = power with { Blocs = [.. power.Blocs.Select(b => b with { Loyalty = Bound(b.Loyalty + (b == bloc ? 7 : -1)) })] };
                    break;
                case "successor" when bloc != null:
                    agenda = agenda with { Successor = target };
                    power = power with { Blocs = [.. power.Blocs.Select(b => b with { Ambition = Bound(b.Ambition + (b == bloc ? -6 : 3)) })] };
                    break;
                case "safeExit" when bloc != null:
                    if (bloc.Loyalty + bloc.Influence + leader.Standing - bloc.Ambition >= 65)
                        agenda = agenda with { SafePassage = LimitDate(on, 276) };
                    else result = "declined";
                    break;
                case "opening" when !govt.Suspended:
                    agenda = agenda with { Liberalisation = 12 };
                    break;
                default: result = "cancelled"; break;
            }
            agenda = agenda with { Matters = agenda.Matters.Replace(item, item with { Result = result }) };
            plan = Logged(plan, new(on, "civic", item.Kind, result, Subject: target));
        }
        if (monthly)
        {
            foreach (var deal in plan.SideAgreements.Where(d => d.Result == null))
            {
                var passed = office.Minutes.Any(m => m.MotionId == deal.Bill && m.Result == "implemented");
                var kept = passed && office.Policy.Priority == deal.Chapter;
                var risk = .01 + .001 * power.Corruption + .0007 * axes.CivilLiberties;
                var leaked = RandomEventCalendar.Sample(_scenario.EventSeed, on, "backchannel/" + deal.Party,
                    deal.Bill.ToString("N")) < risk;
                if (!leaked && !kept && deal.Until > on) continue;
                var outcome = leaked ? "exposed" : kept ? "kept" : passed ? "broken" : "expired";
                if (leaked)
                {
                    life = life with { Trust = Bound(life.Trust - 5) };
                    govt = govt with { Protest = Bound(govt.Protest + 4) };
                    world = world with
                    {
                        Events = world.Events.Add(new($"{player.Id}/leak/{deal.Bill:N}/{deal.Party}",
                        "cabinet_review", on, player.Id, null, "Únik informací z parlamentu",
                        "Na veřejnost se dostala dohoda o podpoře zákona výměnou za rozpočtový příslib.", null))
                    };
                }
                if ((passed || leaked) && life.Parties.FirstOrDefault(p => p.Id == deal.Party) is { } party)
                {
                    life = life with
                    {
                        Parties = life.Parties.Replace(party, party with
                        {
                            Loyalty =
                        Bound(party.Loyalty + (leaked ? -6 : kept ? 4 : -10))
                        })
                    };
                    country = country with
                    {
                        PublicAffairs = Remember(country.PublicAffairs ?? new(), "chamber",
                        leaked ? -6 : kept ? 2 : -5, on)
                    };
                }
                plan = Logged(plan with
                {
                    SideAgreements = plan.SideAgreements.Replace(deal, deal with
                    { Exposed = leaked ? on : null, Result = outcome })
                },
                    new(on, "backchannel", "civic", outcome, Subject: deal.Party));
            }
            foreach (var deal in agenda.Compromises)
            {
                var passed = office.Minutes.Any(m => m.MotionId == deal.Bill && m.Result == "implemented");
                var kept = passed && office.Policy.Priority == deal.Chapter;
                if (!kept && deal.Until > on) continue;
                if (passed && life.Parties.FirstOrDefault(p => p.Id == deal.Party) is { } party)
                {
                    life = life with { Parties = life.Parties.Replace(party, party with { Loyalty = Bound(party.Loyalty + (kept ? 3 : -8)) }) };
                    plan = Logged(plan, new(on, "civic", "concession", kept ? "kept" : "broken", Subject: deal.Party));
                }
                agenda = agenda with { Compromises = agenda.Compromises.Remove(deal) };
            }
            if (agenda.Liberalisation > 0)
            {
                if (!govt.Suspended)
                {
                    axes = axes with
                    {
                        Competition = Bound(axes.Competition + .7),
                        CivilLiberties = Bound(axes.CivilLiberties + .6),
                        ExecutiveChecks = Bound(axes.ExecutiveChecks + .4)
                    };
                    power = power with
                    {
                        MediaControl = Bound(power.MediaControl - .7),
                        ReformPressure = Bound(power.ReformPressure + 1),
                        Loyalty = Bound(power.Loyalty - .25)
                    };
                }
                agenda = agenda with { Liberalisation = agenda.Liberalisation - 1 };
            }
            var guarded = axes.Competition < 55 || govt.Suspended;
            var rival = guarded ? power.Blocs.Where(b => b.Name != agenda.Successor)
                .MaxBy(b => b.Influence * (100 + b.Ambition - b.Loyalty)) : null;
            var rivalry = rival == null ? 0 : Math.Max(0, rival.Ambition - rival.Loyalty) * rival.Influence / 100;
            var control = .3 * govt.ArmyLoyalty + .3 * govt.SecurityLoyalty + .2 * power.Loyalty + .2 * power.Stability;
            var drift = guarded ? Math.Max(0, 50 - control + rivalry) : 0;
            agenda = agenda with
            {
                Rival = rival?.Name,
                Control = Bound(agenda.Control + Math.Clamp(1 - drift / 6, -5, 1)),
                Distortion = (int)Math.Round(Bound(.45 * power.Corruption + .45 * power.MediaControl - .35 * axes.ExecutiveChecks +
                    (100 - agenda.Control) * .2 - (office.LastAudit >= on.AddDays(-184) ? 15 : 0)))
            };
            var facts = MeasureOffice(world, player.Id);
            var chapter = facts.Food < .88 || facts.Power < .88 ? "Emergency" : facts.Approval < 40 ? "Healthcare" : null;
            if (chapter != null && office.Policy.Priority != chapter && (agenda.LastPetition == null || on.DayNumber - agenda.LastPetition.Value.DayNumber >= 365) &&
                PetitionRules(country) is { Initiative: { } floor, RepealOnly: false } rules)
            {
                var voters = life.Regions.Sum(r => r.Eligible);
                var signatures = CivicCalendar.Collect(0, voters, rules.InitiativeMonths * 30, (100 - facts.Approval) / 100, true);
                if (signatures >= floor)
                {
                    agenda = TrackMatter(agenda, new(CabinetId(on, index, 1550), "demand", chapter, null, floor,
                        on, LimitDate(on, ResponseDays(office)), Value: signatures)) with
                    { LastPetition = on };
                    plan = Logged(plan, new(on, "civic", "demand", "filed", Subject: chapter));
                }
            }
        }
        country = country with
        {
            Politics = life with { Power = power },
            Institutions = country.Institutions with
            { Government = govt, Practice = country.Institutions.Practice with { Axes = axes } }
        };
        return StorePlan(world with { Countries = world.Countries.SetItem(index, country) }, player with { Office = office },
            plan with { Civic = agenda });
    }
}
