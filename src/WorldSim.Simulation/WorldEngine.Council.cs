using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ConveneCouncil(WorldState world, PlayerState player)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var on = world.Date;
        var office = player.Office!;
        var plan = InstructionsFor(world, player, country);
        var life = country.Politics;
        if (plan.Dilemmas.Count(x => x.Result == null) < 3 &&
            (plan.LastCouncil == null || on.DayNumber - plan.LastCouncil.Value.DayNumber >= 60))
        {
            var m = MeasureOffice(world, player.Id);
            var worst = OfficeRegions(world, index).Select(i => world.Regions[i]).MinBy(r => r.Satisfaction);
            var bloc = life?.Power.Blocs.Where(b => b.Influence >= 15).MinBy(b => b.Loyalty);
            var interest = office.Interests.MinBy(g => g.Trust);
            var minister = life?.Ministers.MinBy(x => x.Integrity);
            var opposition = life?.Parties.Where(x => PlayerAuthority.OppositionParty(country, x)).MaxBy(x => x.Poll);
            var faction = life?.Parties.FirstOrDefault(x => x.Id == office.Party);
            void Propose(string topic, string? who, double observed)
            {
                if (plan.LastCouncil == on || plan.Dilemmas.Any(x => x.Issue == topic &&
                    (x.Result == null || on.DayNumber - x.On.DayNumber < 365))) return;
                plan = AddDilemma(plan, new(CabinetId(on, index, 810), topic, who, on,
                    LimitDate(on, plan.Scheme.Responses), Opening: observed));
            }
            if (m.Fronts > 0) Propose("warCouncil", null, m.Fronts);
            if (bloc is { Loyalty: < 38 } && life?.Power.Stability < 55) Propose("coupRisk", bloc.Name, bloc.Loyalty);
            if (Math.Min(m.Food, m.Power) < .85) Propose("shortage", null, 100 * Math.Min(m.Food, m.Power));
            if (minister != null && (office.ProcurementCases > 0 || life?.Power.Corruption >= 65 && minister.Integrity < 40))
                Propose("ministerCrisis", minister.Office, minister.Integrity);
            if (country.Banking?.CapitalConstrained == true || country.Budget?.PaymentArrears > 0 ||
                country.EconomyReport?.AnnualGrowth < -.03) Propose("recession", null, m.Cash);
            if (life != null && interest != null && (interest.Trust < 35 || country.Development?.Pressure?.Severity > .35))
                Propose("strike", interest.Id, interest.Trust);
            if (faction is { Cohesion: < 45 }) Propose("faction", faction.Id, faction.Cohesion);
            if (life != null && worst != null && (worst.Satisfaction < 45 || worst.Infrastructure?.Services > .1))
                Propose(worst.Infrastructure?.Services > .1 ? "disaster" : "petition", worst.Id, worst.Satisfaction);
            if (opposition != null && opposition.Poll > 20 && m.Approval < 45)
                Propose("opposition", opposition.Id, opposition.Poll);
        }
        world = StorePlan(world, player, plan);
        return InvitePartner(world, world.PlayerStates!.Find(player.Id)!);
    }

    private static CabinetPlan AddDilemma(CabinetPlan plan, CabinetDilemma issue)
    {
        var list = plan.Dilemmas;
        if (list.Length >= 20) list = list.Remove(list.First(x => x.Result != null));
        return Logged(plan with { LastCouncil = issue.On, Dilemmas = list.Add(issue) },
            new(issue.On, issue.Issue, "council", "received", Observed: issue.Opening, Subject: issue.Subject));
    }

    private (WorldState World, StateReceipt Receipt) CouncilOrder(WorldState world, PlayerState player,
        PlayerOrder order, CabinetPlan plan)
    {
        var request = order.Cabinet!;
        var office = player.Office!;
        var date = world.Date;
        var country = world.Countries[_countryIndex[player.Id]];
        var price = 4;
        var key = request.Key ?? "";
        var due = LimitDate(date, 14);
        if (request.Kind == "council")
        {
            var issue = plan.Dilemmas.FirstOrDefault(x => x.Id == request.Item && x.Result == null &&
                x.Choice == null && x.Due > date) ?? throw BadInstruction();
            if (key is not ("concede" or "hold" or "defer")) throw BadInstruction();
            price = key == "concede" ? 6 : key == "defer" ? 0 : 3;
            due = LimitDate(date, 3);
            plan = Logged(plan with { Dilemmas = plan.Dilemmas.Replace(issue, issue with { Choice = key, Due = due }) },
                new(date, issue.Issue, "council", key, Subject: issue.Subject));
        }
        else
        {
            var target = request.Partner;
            if (country.Assembly?.Caretaker == true || !ValidMeasure(world, country, key, target) ||
                request.Amount is < 1 or > 10 || request.Mode is not ("cash" or "bonds" or "mixed") ||
                plan.Assignments.Any(x => x.Id == order.Id || x.Key == key && (x.Status == null || date.DayNumber - x.On.DayNumber < 90)) ||
                plan.Assignments.Count(x => x.Status == null) >= 8 || plan.Assignments.Count(x => x.On == date) >= 3)
                throw BadInstruction();
            price = key is "electionBias" or "nationalize" or "privatize" ? 15 : 6;
            if (key is "electionBias" or "media" && player.Charter.Chambers > 0) throw BadInstruction();
            if (key == "evacuate") due = LimitDate(date, 1);
            plan = AddAssignment(plan, new(order.Id, key, target, "fund/" + request.Mode, date, due, request.Amount),
                new(date, key, "measure", "filed", Subject: target));
        }
        if (office.Leader.Capital < price) throw new InvalidOperationException("Nezbývá dost politického kapitálu.");
        office = office with { Continuity = plan, Leader = office.Leader with { Capital = office.Leader.Capital - price } };
        return (ReplaceState(world with { Events = [], Revision = world.Revision + 1 }, player with { Office = office }),
            new(order.Id, player.Id, order.Action, date, "filed", key, order.Mandate, due));
    }

    private WorldState ReviewCouncil(WorldState world, string id)
    {
        static double Score(double value) => Math.Clamp(value, 0, 100);
        var on = world.Date;
        var player = world.PlayerStates!.Find(id)!;
        var office = player.Office!;
        var plan = office.Continuity!;
        var index = _countryIndex[id];
        var country = world.Countries[index];
        foreach (var issue in plan.Dilemmas.Where(x => x.Result == null && x.Due <= on))
        {
            var result = issue.Choice ?? "expired";
            var cooperate = result == "concede";
            var response = cooperate ? 1 : -1;
            var subject = issue.Subject;
            // A newly proclaimed government may not have a party register
            // until its first political close. Supply and defence cannot wait.
            if (result is "concede" or "hold" && issue.Issue is "warCouncil" or "recession" or "shortage")
            {
                var priority = issue.Issue switch
                {
                    "warCouncil" => cooperate ? "Emergency" : "Defence",
                    "recession" => cooperate ? "Benefits" : "Economy",
                    _ => cooperate ? "Emergency" : "Maintenance"
                };
                office = office with { Policy = office.Policy with { Priority = priority } };
            }
            else if (result is "concede" or "hold" && country.Politics is { } life)
            {
                var power = life.Power;
                var leader = office.Leader;
                switch (issue.Issue)
                {
                    case "ministerCrisis" when life.Ministers.FirstOrDefault(x => x.Office == subject) is { } post &&
                        life.MinistryParty(post) is { } party:
                        if (cooperate)
                        {
                            life = life with { Ministers = life.Ministers.Replace(post, CoalitionPolitics.Appoint(post, party, power.Corruption)) };
                            office = office with { ProcurementCases = Math.Max(0, office.ProcurementCases - 1) };
                            power = power with { Corruption = Score(power.Corruption - 2) };
                        }
                        else if (!plan.Dilemmas.Any(d => d.Issue == "inquiryVote" && d.Result == null))
                            plan = AddDilemma(plan, new(CabinetId(on, index, 811), "inquiryVote", subject, on,
                                LimitDate(on, plan.Scheme.Responses), Opening: power.Corruption));
                        break;
                    case "inquiryVote":
                        power = power with { Corruption = Score(power.Corruption - 2 * response) };
                        leader = leader with { Standing = Score(leader.Standing - (cooperate ? 2 : 5)) };
                        break;
                    case "coupRisk" when power.Blocs.FirstOrDefault(x => x.Name == subject) is { } bloc:
                        power = power with
                        {
                            Blocs = power.Blocs.Replace(bloc, bloc with
                            { Loyalty = Score(bloc.Loyalty + 6 * response), Influence = Score(bloc.Influence + 3 * response) }),
                            Patronage = Score(power.Patronage + 3 * response)
                        };
                        break;
                    case "strike" when office.Interests.FirstOrDefault(x => x.Id == subject) is { } group:
                        office = office with { Interests = office.Interests.Replace(group, group with { Trust = Score(group.Trust + 5 * response) }) };
                        power = power with { Stability = Score(power.Stability + 2 * response) };
                        break;
                    case "opposition" or "faction" when life.Parties.FirstOrDefault(p => p.Id == subject && p.Admitted) is { } side:
                        life = life with
                        {
                            Parties = life.Parties.Replace(side, side with
                            {
                                Loyalty = Score(side.Loyalty + response * 4),
                                Cohesion = Score(side.Cohesion + response * 3),
                                Campaign = Score(side.Campaign + (issue.Issue == "opposition" ? 2 * response : -response))
                            })
                        };
                        break;
                    case "disaster" or "petition" when subject != null && _regionIndex.TryGetValue(subject, out var district) &&
                        OfficeRegions(world, index).Contains(district):
                        var area = world.Regions[district];
                        world = world with
                        {
                            Regions = world.Regions.SetItem(district,
                            area with { Satisfaction = Score(area.Satisfaction + 2 * response) })
                        };
                        if (cooperate) office = office with { Policy = office.Policy with { Priority = "Maintenance" } };
                        break;
                    default: result = "cancelled"; break;
                }
                if (result != "cancelled")
                {
                    life = life with { Trust = Score(life.Trust + 1.5 * response), Power = power };
                    country = country with { Politics = life };
                    office = office with { Leader = leader with { Standing = Score(leader.Standing - response) } };
                    if (issue.Issue is "ministerCrisis" or "inquiryVote" or "strike")
                        world = world with
                        {
                            Events = world.Events.Add(new($"{id}/council/{issue.Id:N}", "cabinet_review", on,
                            id, null, issue.Issue == "strike" ? "Jednání se sociálními partnery" : "Odpovědnost vlády",
                            issue.Issue == "ministerCrisis" && cooperate ? "Vláda vyměnila vedení resortu." :
                            cooperate ? "Vláda přijala kompromis." : "Vláda odmítla ústupky.", null))
                        };
                }
            }
            else if (result is "concede" or "hold") result = "cancelled";
            plan = Logged(plan with { Dilemmas = plan.Dilemmas.Replace(issue, issue with { Result = result }) },
                new(on, issue.Issue, "council", result, Subject: subject));
        }
        world = world with { Countries = world.Countries.SetItem(index, country) };
        foreach (var task in plan.Assignments.Where(x => x.Status == null && x.Review <= on &&
            x.Option.StartsWith("fund/", StringComparison.Ordinal)))
        {
            var (changed, status, paid) = SettleMeasure(world, player, task);
            world = changed;
            plan = Logged(plan with { Assignments = plan.Assignments.Replace(task, task with { Paid = paid, Status = status }) },
                new(on, task.Key, "measure", status, "cash", paid, Subject: task.Target));
        }
        return ReplaceState(world, player with { Office = office with { Continuity = plan } });
    }
}
