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
        {
            foreach (var prior in plan.Dilemmas.Where(d => d.Issue == "strike" && d.Result == null && d.Choice == null))
                if (country.PublicAffairs?.Unions.Any(b => b.Sector == prior.Subject && b.Opened <= prior.On) != true)
                    plan = plan with { Dilemmas = plan.Dilemmas.Replace(prior, prior with { Result = "cancelled" }) };
            var candidates = new List<CabinetDilemma>();
            var m = MeasureOffice(world, player.Id);
            var worst = OfficeRegions(world, index).Select(i => world.Regions[i]).MinBy(r => r.Satisfaction);
            var bloc = life?.Power.Blocs.Where(b => b.Influence >= 15).MinBy(b => b.Loyalty);
            var minister = life?.Ministers.MinBy(x => x.Integrity);
            var opposition = life?.Parties.Where(x => PlayerAuthority.OppositionParty(country, x)).MaxBy(x => x.Poll);
            var faction = life?.Parties.FirstOrDefault(x => x.Id == office.Party);
            void Propose(string topic, string? who, double observed, int level = 0)
            {
                var open = plan.Dilemmas.FirstOrDefault(x => x.Issue == topic && x.Result == null &&
                    (topic != "strike" || x.Subject == who));
                var worsening = open == null ? 0 : (topic == "warCouncil" ? observed - open.Opening : open.Opening - observed);
                var severity = topic switch
                {
                    "warCouncil" => 78 + 3 * observed,
                    "shortage" => 55 + 1.4 * (85 - observed),
                    "coupRisk" => 100 - observed / 2,
                    "recession" => country.Budget?.PaymentArrears > 0 ? 85 : 65,
                    "disaster" => 100 - observed / 2,
                    "strike" => 100 - observed * .65,
                    "opposition" => observed,
                    _ => 75 - observed / 2
                };
                var urgency = (int)Math.Clamp(severity + (topic == "recession" ? 0 : Math.Clamp(worsening, -15, 20)), 1, 100);
                if (open != null)
                {
                    plan = plan with { Dilemmas = plan.Dilemmas.Replace(open, open with { Urgency = urgency, Current = observed, Level = level }) };
                    return;
                }
                if (plan.Dilemmas.Any(x => x.Issue == topic && x.Subject == who &&
                    on.DayNumber - x.On.DayNumber < (urgency >= 80 ? 90 : 365))) return;
                candidates.Add(new(CabinetId(on, index, 820 + candidates.Count), topic, who, on,
                    LimitDate(on, ResponseDays(office)), Opening: observed, Urgency: urgency, Current: observed,
                    Demand: topic switch
                    {
                        "strike" => "wages",
                        "petition" or "disaster" => "maintenance",
                        "faction" => "confidence",
                        "ministerCrisis" => "inquiry",
                        _ => topic
                    },
                    Level: level,
                    Rival: topic == "petition" ? OfficeRegions(world, index).Select(r => world.Regions[r])
                        .Where(r => r.Id != who && r.Satisfaction < 60).MinBy(r => r.Satisfaction)?.Id : null));
            }
            if (m.Fronts > 0) Propose("warCouncil", null, m.Fronts);
            if (bloc is { Loyalty: < 38 } && life?.Power.Stability < 55) Propose("coupRisk", bloc.Name, bloc.Loyalty);
            if (Math.Min(m.Food, m.Power) < .85) Propose("shortage", null, 100 * Math.Min(m.Food, m.Power));
            if (minister != null && (office.ProcurementCases > 0 || life?.Power.Corruption >= 65 && minister.Integrity < 40))
                Propose("ministerCrisis", minister.Office, minister.Integrity);
            if (country.Banking?.CapitalConstrained == true || country.Budget?.PaymentArrears > 0 ||
                country.EconomyReport?.AnnualGrowth < -.03) Propose("recession", null, m.Cash);
            foreach (var b in country.PublicAffairs?.Unions ?? [])
                if (b.Opened != null && b.Contract == null)
                    Propose("strike", b.Sector, 100 - b.Pressure, b.Demand);
            if (faction is { Cohesion: < 45 }) Propose("faction", faction.Id, faction.Cohesion);
            if (life != null && worst != null && (worst.Satisfaction < 45 || worst.Infrastructure?.Services > .1))
                Propose(worst.Infrastructure?.Services > .1 ? "disaster" : "petition", worst.Id, worst.Satisfaction);
            if (opposition != null && opposition.Poll > 20 && m.Approval < 45)
                Propose("opposition", opposition.Id, opposition.Poll);
            foreach (var item in candidates.OrderByDescending(c => c.Urgency))
                if (item.Urgency >= 75 || plan.Dilemmas.Count(x => x.Result == null) < 3)
                    plan = AddDilemma(plan, item);
        }
        world = StorePlan(world, player, plan);
        return InvitePartner(world, world.PlayerStates!.Find(player.Id)!);
    }

    private static CabinetPlan AddDilemma(CabinetPlan plan, CabinetDilemma issue)
    {
        var list = plan.Dilemmas;
        if (list.Length >= 20 && list.FirstOrDefault(x => x.Result != null) is { } oldest) list = list.Remove(oldest);
        return Logged(plan with { LastCouncil = issue.On, Dilemmas = list.Add(issue) },
            new(issue.On, issue.Issue, "council", "received", Observed: issue.Opening, Subject: issue.Subject));
    }

    private (WorldState World, StateReceipt Receipt) CouncilOrder(WorldState world, PlayerState player,
        PlayerOrder order, CabinetPlan plan, bool delegated = false)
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
            if (key is not ("concede" or "hold" or "defer") || request.Amount is < 0 or > 10) throw BadInstruction();
            var approach = request.Mode ?? "raise";
            int years = request.Days == 0 ? 1 : request.Days;
            if (issue.Issue == "strike" && key == "concede" &&
                (approach is not ("raise" or "leave" or "hours" or "levy") || years is < 1 or > 3 ||
                    request.Amount < 1 || approach == "levy" && request.Amount > 3 ||
                    country.Assembly?.Caretaker == true || country.PublicAffairs?.Unions
                        .Any(b => b.Sector == issue.Subject && b.Opened <= issue.On && b.Contract == null) != true))
                throw BadInstruction();
            price = key == "concede" ? 6 : key == "defer" ? 0 : 3;
            due = LimitDate(date, 3);
            plan = Logged(plan with
            {
                Dilemmas = plan.Dilemmas.Replace(issue, issue with
                {
                    Choice = key,
                    Due = due,
                    Offer = request.Amount,
                    Approach = issue.Issue == "strike" ? approach : null,
                    Years = years,
                    Delegated = delegated
                })
            },
                new(date, issue.Issue, "council", key, Subject: issue.Subject));
        }
        else
        {
            var target = request.Partner;
            if (country.Assembly?.Caretaker == true || !ValidMeasure(world, country, key, target) ||
                request.Days != 0 && (!CapitalWorks(key) || request.Days is not (4 or 8 or 12)) ||
                plan.Assignments.Count(x => x.Status == null && x.Option.StartsWith("fund/", StringComparison.Ordinal)) >= CapacityOf(country) ||
                request.Amount is < 1 or > 10 || request.Mode is not ("cash" or "bonds" or "mixed") ||
                plan.Assignments.Any(x => x.Id == order.Id || x.Key == key && (x.Status == null || date.DayNumber - x.On.DayNumber < 90)) ||
                plan.Assignments.Count(x => x.Status == null) >= 8 || plan.Assignments.Count(x => x.On == date) >= 3)
                throw BadInstruction();
            price = key is "electionBias" or "nationalize" or "privatize" ? 15 : 6;
            if (key is "electionBias" or "media" && player.Charter.Chambers > 0) throw BadInstruction();
            if (key == "evacuate") due = LimitDate(date, 1);
            var stages = Math.Max(1, request.Days);
            plan = AddAssignment(plan, new(order.Id, key, target, "fund/" + request.Mode, date, due, request.Amount,
                Opening: ReadOutcome(world, country, key, target), Stages: stages,
                Contract: CapitalWorks(key) ? OutputOf(country) * request.Amount / 1000 : 0),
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
                    case "ministerCrisis" when life.Ministers.FirstOrDefault(x => x.Office == subject) is { } post:
                        if (cooperate)
                        {
                            Minister replacement;
                            if (post.Party == "Independent")
                            {
                                double Draw(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, on,
                                    "minister/" + key, id + "/" + post.Office);
                                replacement = PoliticalMonth.IndependentMinister(post.Office, 20 + 60 * Draw("experience"),
                                    country.Society?.Administration ?? power.Legitimacy, power.Patronage, Draw("integrity"));
                            }
                            else if (life.MinistryParty(post) is { } party)
                                replacement = CoalitionPolitics.Appoint(post, party, power.Corruption);
                            else
                            {
                                result = "cancelled";
                                break;
                            }
                            life = life with { Ministers = life.Ministers.Replace(post, replacement) };
                            office = office with { ProcurementCases = Math.Max(0, office.ProcurementCases - 1) };
                            power = power with { Corruption = Score(power.Corruption - 2) };
                        }
                        else if (!plan.Dilemmas.Any(d => d.Issue == "inquiryVote" && d.Result == null))
                            plan = AddDilemma(plan, new(CabinetId(on, index, 811), "inquiryVote", subject, on,
                                LimitDate(on, ResponseDays(office)), Opening: power.Corruption));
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
                    case "strike" when country.PublicAffairs is { } society &&
                        society.Unions.FirstOrDefault(b => b.Sector == subject && b.Opened <= issue.On && b.Contract == null) is { } branch:
                        var offer = issue.Offer ?? 0;
                        var kind = issue.Approach ?? "raise";
                        var cost = IndustrialRelations.Cost(branch, kind, offer);
                        if (cooperate && (country.Assembly?.Caretaker == true || on.Year >= 9997 ||
                            !IndustrialRelations.Agreement(country, branch, kind, offer, issue.Years, FreeCash(country, office)) ||
                            cost > 0 && (country.PublicAccounts?.Law.Status == "Shutdown" ||
                                !CabinetConsent(world, player, issue.Id, "budget", "Economy", offer, cost)) ||
                            issue.Delegated && !AllowedSettlement(plan, country, branch, kind, offer, issue.Years, on)))
                        {
                            result = "rejected";
                            response = -1;
                            cooperate = false;
                        }
                        if (cooperate)
                        {
                            var agreed = IndustrialRelations.Sign(branch, kind, offer, issue.Years, on, office.Leader.Mandate);
                            society = society with { Unions = society.Unions.Replace(branch, agreed) };
                        }
                        country = country with { PublicAffairs = Remember(society, "labour", 4 * response, on) };
                        office = office with
                        {
                            Interests = [.. office.Interests.Select(g => g.Id == "labour" ?
                            g with { Trust = Score(g.Trust + 5 * response) } : g)]
                        };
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
                        if (cooperate && issue.Rival != null && _regionIndex.TryGetValue(issue.Rival, out var competitor) &&
                            OfficeRegions(world, index).Contains(competitor))
                        {
                            var neglected = world.Regions[competitor];
                            world = world with
                            {
                                Regions = world.Regions.SetItem(competitor,
                                neglected with { Satisfaction = Score(neglected.Satisfaction - 1) })
                            };
                        }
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
            if (issue.Delegated && result != "cancelled")
                plan = Learn(plan, issue.Issue, issue.Approach ?? issue.Choice!, result is "hold" or "concede", on);
            if (country.PublicAffairs is { } affairs && result is "hold" or "concede" &&
                issue.Issue is "opposition" or "ministerCrisis" or "petition" or "coupRisk")
            {
                var interest = issue.Issue switch
                {
                    "opposition" => "chamber",
                    "ministerCrisis" => "courts",
                    "coupRisk" => "military",
                    _ => "regions"
                };
                country = country with { PublicAffairs = Remember(affairs, interest, 3 * response, on) };
            }
            plan = Logged(plan with { Dilemmas = plan.Dilemmas.Replace(issue, issue with { Result = result }) },
                new(on, issue.Issue, "council", result, Subject: subject));
        }
        world = world with { Countries = world.Countries.SetItem(index, country) };
        foreach (var task in plan.Assignments.Where(x => x.Status == null && x.Review <= on &&
            x.Option.StartsWith("fund/", StringComparison.Ordinal)))
        {
            (world, plan, office) = AdvanceMeasure(world, player, plan, office, task);
        }
        return ReplaceState(world, player with { Office = office with { Continuity = plan } });
    }
}
