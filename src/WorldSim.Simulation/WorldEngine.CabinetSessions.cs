using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Projects are real appropriations, ratified like any other transfer. Their
    // evaluation uses changes in observed outcomes, never the appropriation itself.
    public sealed record CabinetProject(string Key, string Chapter, string Metric);
    public static ImmutableArray<CabinetProject> Projects { get; } =
    [
        new("grid", "Maintenance", "power"), new("infrastructure", "Construction", "jobs"),
        new("research", "Research", "output"), new("enterprise", "Economy", "jobs"),
        new("agriculture", "Economy", "food"), new("pensions", "Benefits", "approval"),
        new("safetyNet", "Benefits", "approval"), new("evacuation", "Emergency", "services"),
        new("rebuild", "Construction", "services"), new("publicHealth", "Healthcare", "services"),
        new("security", "Defence", "readiness"), new("civilService", "Administration", "integrity")
    ];

    // A one-close authorisation, not a direct edit of the banking balance.
    // The banking model settles only the shortfall under the existing fiscal limits.
    internal static BankRecapitalization? BankMandate(WorldState world, CountryState country, DateOnly month)
    {
        if (world.PlayerStates?.Find(country.Id) is not { Office: { Continuity: { } plan } office } player ||
            !CurrentPlan(player, country, plan) || country.PublicAccounts?.Law.Status == "Shutdown" ||
            plan.Assignments.FirstOrDefault(x => x.Key == "recapitalize" && x.Status == null && x.Completed == 1 &&
                x.Review.DayNumber == month.DayNumber + DateTime.DaysInMonth(month.Year, month.Month)) is not { } consent)
            return null;
        var cap = OutputOf(country) * consent.Amount / 100;
        var cash = consent.Option == "bonds" ? 0 : Math.Min(cap, FreeCash(country, office));
        var debt = consent.Option == "cash" ? 0 : Math.Min(cap - cash, AvailableCredit(country, office));
        return new(month, 0, cash, debt);
    }

    private double ProjectObservation(WorldState world, string id, string metric, string? region)
    {
        var index = _countryIndex[id];
        var country = world.Countries[index];
        var measure = MeasureOffice(world, id);
        var areas = OfficeRegions(world, index).Select(i => world.Regions[i]).Where(r => region == null || r.Id == region).ToArray();
        if (areas.Length == 0) return 0;
        return metric switch
        {
            "power" => areas.Average(r => r.EnergyCoverage) * 100,
            "jobs" => areas.Average(r => r.Employment),
            "output" => areas.Sum(r => r.RealOutput),
            "food" => measure.Food * 100,
            "services" => areas.Average(r => (r.HealthCoverage + r.EducationCoverage) * 50),
            "integrity" => 100 - (country.Politics?.Power.Corruption ?? 100),
            "readiness" => world.Security?.Defense.FirstOrDefault(d => d.CountryId == id)?.Readiness ?? 0,
            _ => measure.Approval
        };
    }

    private (WorldState World, StateReceipt Receipt) CabinetSession(WorldState world, PlayerState player,
        CountryState country, PlayerOrder order, CabinetPlan plan)
    {
        var command = order.Cabinet!;
        var on = world.Date;
        var office = player.Office!;
        var key = command.Key ?? "";
        var leader = office.Leader;
        var item = office.Agenda.FirstOrDefault(m => m.Id == command.Item && m.Id != Guid.Empty &&
            m.Mandate == leader.Mandate && m.Stage == "filed" && m.Review > on);
        var index = _countryIndex[country.Id];
        var politics = country.Politics;
        var target = command.Partner;
        var id = order.Id;
        var due = LimitDate(on, 14);
        var result = "filed";
        var price = 3;
        var amount = command.Amount;
        var observed = 0d;
        string? status = null;
        if (command.Kind is "letter" or "reply") return Embassy(world, player, order, plan);
        if (plan.Assignments.Any(x => x.Id == id) || plan.Assignments.Count(x => x.Status == null) >= 8 ||
            plan.Assignments.Count(x => x.On == on) >= 3 || country.Assembly?.Caretaker == true)
            throw BadInstruction();
        if (command.Kind == "project" && Projects.FirstOrDefault(p => p.Key == key) is { } project &&
            command.Days is 180 or 365 or 730 or 1825 && amount is >= 1 and <= 10 &&
            command.Area is "Administration" or "Economy" or "Construction" or "Defence" or "Benefits" or "Maintenance" &&
            command.Area != project.Chapter && (target == null || OfficeRegions(world, index).Any(i => world.Regions[i].Id == target)) &&
            !plan.Assignments.Any(x => x.Status == null && x.Key == key))
        {
            var proposal = order with { Action = "budget", Cabinet = null, Target = project.Chapter, Option = command.Area, Value = amount };
            var submitted = Govern(world, proposal);
            var revised = submitted.World.PlayerStates!.Find(player.Id)!;
            var assignment = new CabinetAssignment(id, key, target, project.Metric, on, submitted.Receipt.Review!.Value,
                command.Days, Opening: ProjectObservation(world, player.Id, project.Metric, target));
            var changed = AddAssignment(plan, assignment, new(on, key, "project", "filed", project.Metric,
                assignment.Opening, id, target));
            return (StorePlan(submitted.World, revised, changed), submitted.Receipt);
        }
        if (command.Kind != "session" || plan.Assignments.Any(x => x.Key == key && (x.Status == null ||
            on.DayNumber - x.On.DayNumber < 30))) throw BadInstruction();
        switch (key)
        {
            case "fast" or "amend" or "confidence" or "negotiate" when item is { Action: "budget" or "plan" or "levy" or "tax" }:
                var revised = item;
                target = item.Id.ToString("D");
                if (key == "fast" && item.Review.DayNumber - on.DayNumber > 1)
                {
                    price = 8;
                    revised = item with { Review = LimitDate(on, 1) };
                }
                else if (key == "amend" && item.Action != "plan" && amount != item.Value)
                {
                    revised = item with { Value = amount, Review = LimitDate(item.Review, 3) };
                    if (!ValidMotion(world, player, country, revised, submitting: true)) throw BadInstruction();
                }
                else if (key == "confidence" && item.Authority == "chamber" &&
                    country.Institutions?.Government?.Charter?.Executive is ExecutiveModel.Parliamentary or ExecutiveModel.Dual)
                {
                    price = 10;
                    revised = item with { Lobby = true };
                }
                else if (key == "negotiate" && item.Authority == "chamber" && command.Partner != office.Party &&
                    politics?.Parties.Any(p => p.Admitted && p.Id == command.Partner) == true)
                {
                    target = command.Partner;
                    price = 6;
                    observed = politics.Parties.First(p => p.Id == target).Loyalty;
                }
                else throw BadInstruction();
                office = office with { Agenda = office.Agenda.Replace(item, revised) };
                due = revised.Review;
                status = key is "fast" or "amend" ? "completed" : null;
                break;
            case "analysis" when target is "food" or "power" or "approval" or "debt" or "cash" or "corruption" or "loyalty" or "stability" or "fronts":
                due = LimitDate(on, 10);
                break;
            case "speech" or "hearing" when office.Interests.Any(g => g.Id == target):
                price = key == "speech" ? 5 : 3;
                due = LimitDate(on, key == "speech" ? 1 : 14);
                break;
            case "referendum" when politics != null && PetitionRules(country) is { RepealOnly: false } && country.Assembly is { Seats.Count: > 0 } &&
                target != null && PlayerAuthority.Chapters.Contains(target):
                price = 12;
                due = LimitDate(on, 90);
                break;
            case "election" when country is { ElectionCycle.EarlyElectionCalledOn: null, Assembly: { Caretaker: false, Seats.Count: > 0 } } &&
                country.NextElection != DateOnly.MaxValue && country.NextElection > LimitDate(on, 200) && MayDissolve(country):
                price = 15;
                break;
            case "recapitalize" when country.Banking is { CapitalConstrained: true } && on.Year < 9999 &&
                command.Mode is "cash" or "bonds" or "mixed" && amount is >= 1 and <= 5 && _banking[index] != null &&
                PlayerAuthority.Powers(world, player, country, _scenario).Any(p => p.Id == "budget" && p.Obstacle == null):
                price = 7;
                target = null;
                due = LimitDate(on, 7);
                break;
            case "inquiry" when politics != null && country.Assembly?.Seats.Count > 0:
                price = 6;
                due = LimitDate(on, 45);
                break;
            case "handover" when politics?.Parties.Any(p => p.Id == target && PlayerAuthority.OppositionParty(country, p)) == true &&
                country.Institutions?.Government is { Suspended: false } regime && regime.Charter?.SovereignExecutive != true &&
                !plan.Assignments.Any(x => x.Key == key && (x.Status == null || on.DayNumber - x.Review.DayNumber < plan.Scheme.Responses)):
                price = 8;
                due = LimitDate(on, 21);
                break;
            case "campaignFocus" when politics?.Parties.Any(p => p.Id == office.Party && p.Admitted) == true &&
                office.Interests.Any(g => g.Id == target) && country.NextElection < DateOnly.MaxValue:
                price = 8;
                break;
            case "concessions" or "liberalize" or "privileges" or "purge" when politics != null &&
                politics.Power.Blocs.Any(b => b.Name == target) && (key is "concessions" or "liberalize" ||
                country.Institutions?.Government is { Suspended: false } && player.Charter.Chambers == 0):
                price = key == "purge" ? 16 : 8;
                due = LimitDate(on, 21);
                break;
            default: throw BadInstruction();
        }
        if (leader.Capital < price) throw new InvalidOperationException("Na toto jednání nezbývá dost politického kapitálu.");
        var assignmentId = key is "confidence" or "negotiate" or "amend" or "fast" ? item!.Id.ToString("D") : "";
        var task = new CabinetAssignment(id, key, target, key == "recapitalize" ? command.Mode! : assignmentId, on, due, amount, Opening: observed, Status: status);
        result = status ?? result;
        plan = AddAssignment(plan, task, new(on, key, "session", result,
            Motion: assignmentId == "" ? null : item!.Id, Subject: target));
        var state = player with { Office = office with { Continuity = plan, Leader = leader with { Capital = leader.Capital - price } } };
        return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, state),
            new(id, player.Id, order.Action, on, result, key, order.Mandate, status == null ? due : null));
    }

    private static CabinetPlan AddAssignment(CabinetPlan plan, CabinetAssignment task, CabinetEntry entry)
    {
        var tasks = plan.Assignments;
        if (tasks.Length >= 48) tasks = tasks.Remove(tasks.First(x => x.Status != null));
        return Logged(plan with { Assignments = tasks.Add(task) }, entry);
    }

    private WorldState ReviewAssignments(WorldState world, PlayerState player)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var office = player.Office!;
        var plan = office.Continuity!;
        var on = world.Date;
        foreach (var note in plan.Letters.Where(x => x.Reply == null && x.Expires <= on))
        {
            plan = Logged(plan with { Letters = plan.Letters.Replace(note, note with { Reply = "expired" }) },
                new(on, note.Topic, "letter", "expired", Subject: note.Sender == player.Id ? note.Recipient : note.Sender));
            if (note.Topic == "ultimatum" && note.Sender == player.Id)
                office = office with { Leader = office.Leader with { Standing = Math.Max(0, office.Leader.Standing - 2) } };
        }
        foreach (var task in plan.Assignments.Where(x => x.Status == null && x.Review <= on && !x.Option.StartsWith("fund/", StringComparison.Ordinal)))
        {
            var life = country.Politics;
            var leader = office.Leader;
            var outcome = "completed";
            double? observation = null;
            var id = task.Option;
            var interest = office.Interests.FirstOrDefault(g => g.Id == task.Target);
            var project = Projects.FirstOrDefault(p => p.Key == task.Key);
            if (project != null || task.Key is "confidence" or "negotiate")
            {
                var motionId = project != null ? task.Id : Guid.Parse(id);
                var motion = office.Agenda.FirstOrDefault(m => m.Id == motionId);
                if (motion != null)
                {
                    plan = plan with { Assignments = plan.Assignments.Replace(task, task with { Review = motion.Review }) };
                    continue;
                }
                var resolution = office.Minutes.LastOrDefault(m => m.MotionId == motionId);
                if (project != null && task.Completed == 0 && resolution?.Result == "implemented")
                {
                    var close = LimitDate(on, task.Amount);
                    plan = Logged(plan with
                    {
                        Assignments = plan.Assignments.Replace(task,
                        task with { Completed = 1, Paid = resolution.Cost, Review = close })
                    },
                        new(on, task.Key, "appropriation", "implemented", Motion: task.Id));
                    continue;
                }
                if (project != null && task.Completed == 1)
                {
                    observation = ProjectObservation(world, country.Id, project.Metric, task.Target);
                    outcome = observation > task.Opening ? "improved" : "unchanged";
                }
                else if (resolution?.Result != "implemented")
                {
                    outcome = resolution?.Result ?? "cancelled";
                    if (task.Key == "confidence" && outcome == "rejected" && country.Assembly != null)
                        country = country with { Assembly = country.Assembly with { ConfidenceLostOn = on, Caretaker = true } };
                }
            }
            else if (task.Key == "analysis")
            {
                var reading = MeasureOffice(world, country.Id);
                observation = task.Target switch
                {
                    "food" => reading.Food * 100,
                    "power" => reading.Power * 100,
                    "approval" => reading.Approval,
                    "debt" => reading.Debt * 100 / (12 * OutputOf(country)),
                    "cash" => reading.Cash * 100 / OutputOf(country),
                    "corruption" => life?.Power.Corruption,
                    "loyalty" => life?.Power.Loyalty,
                    "stability" => life?.Power.Stability,
                    "fronts" => reading.Fronts,
                    _ => null
                };
                if (observation == null) outcome = "unavailable";
                else if (plan.Civic.Distortion > 0 && task.Target is "corruption" or "loyalty" or "stability")
                {
                    // Reports from dependent officials drift toward favourable readings.
                    // Measured national statistics and the actual public accounts are unchanged.
                    var bias = plan.Civic.Distortion / 400d;
                    var favourable = task.Target == "corruption" ? 0 : 100;
                    observation += (favourable - observation) * bias;
                }
            }
            else if (task.Key is "speech" or "hearing" or "campaignFocus" && interest != null)
            {
                var reception = Math.Clamp((interest.Trust + leader.Standing - 85) / 12, -3, 5);
                if (task.Key == "hearing") reception = 2;
                if (reception != 0) country = country with
                {
                    PublicAffairs = Remember(country.PublicAffairs ?? new(), interest.Id, reception * .5, on)
                };
                office = office with { Interests = office.Interests.Replace(interest, interest with { Trust = Score(interest.Trust + reception) }) };
                if (task.Key == "campaignFocus" && life?.Parties.FirstOrDefault(p => p.Id == office.Party && p.Admitted) is { } party)
                    country = country with
                    {
                        Politics = life with
                        {
                            Parties = life.Parties.Replace(party,
                        party with { Campaign = Score(party.Campaign + reception) })
                        }
                    };
                if (task.Key == "speech") country = country with { GovernmentSupport = Score(country.GovernmentSupport + reception * .45) };
                observation = reception;
                if (reception < 0) outcome = "backlash";
            }
            else if (task.Key == "referendum" && life != null)
            {
                // A consultative vote produces a public commitment. It cannot change
                // the constitution, appropriate money or replace a legislative vote.
                var publicVote = 0d;
                if (PetitionRules(country) is { RepealOnly: false } rules && RatifyPriority(country, office, rules, out publicVote)) office = office with { Policy = office.Policy with { Priority = task.Target! } };
                else outcome = "rejected";
                observation = publicVote;
            }
            else if (task.Key == "election" && country is
            {
                Assembly: { Caretaker: false } chamber,
                ElectionCycle: { EarlyElectionCalledOn: null } cycle
            } && country.NextElection > LimitDate(on, 138) && MayDissolve(country))
            {
                var votes = chamber.Seats.Where(s => s.Key == office.Party || chamber.Cabinet?.Contains(s.Key) == true).Sum(s => s.Value);
                var total = chamber.Seats.Values.Sum();
                if (total > 0 && votes * 3 >= total * 2)
                    country = country with
                    {
                        NextElection = LimitDate(on, 138),
                        ElectionCycle = cycle with
                        { OrdinaryPoll = country.NextElection, EarlyElectionCalledOn = on }
                    };
                else outcome = "rejected";
                observation = votes;
            }
            else if (task.Key == "handover" && life?.Parties.FirstOrDefault(p => p.Id == task.Target &&
                PlayerAuthority.OppositionParty(country, p)) is { } opposition)
            {
                var confidence = .35 * opposition.Credibility + .3 * life.Trust + .2 * life.Power.Stability + .15 * leader.Standing;
                // Talks cannot end a mandate. The player still has to submit
                // a separate resignation through the normal constitutional path.
                outcome = confidence >= 42 ? "agreed" : "rejected";
                observation = confidence;
            }
            else if (task.Key == "recapitalize" && task.Completed == 0)
            {
                var power = PlayerAuthority.Powers(world, player, country, _scenario).FirstOrDefault(p => p.Id == "budget");
                if (power is { Obstacle: null } && country.Assembly?.Caretaker != true && country.Banking?.CapitalConstrained == true)
                {
                    var vote = new OfficialMotion(task.Id, plan.Mandate, "recapitalize", "Economy", task.Option,
                        task.Amount, false, task.On, on, "filed", power.Authority, "finance", OutputOf(country) * task.Amount / 100);
                    var division = PlayerAuthority.Decide(player, country, vote);
                    office = Minuted(office, MotionRecord(on, vote, division.Approved ? "approved" : "rejected", division.Reason, division));
                    if (division.Approved && on.Year < 9999)
                    {
                        var close = new DateOnly(on.Year, on.Month, 1).AddMonths(1);
                        plan = Logged(plan with
                        {
                            Assignments = plan.Assignments.Replace(task,
                            task with { Completed = 1, Review = close })
                        }, new(on, task.Key, "appropriation", "approved"));
                        continue;
                    }
                    outcome = "rejected";
                }
                else outcome = "cancelled";
            }
            else if (task.Key == "recapitalize")
            {
                observation = country.Budget?.BankEquityPurchase ?? 0;
                outcome = observation > 0 ? "implemented" : "unfunded";
            }
            else if (task.Key == "inquiry" && life != null)
            {
                var finding = office.ProcurementCases > 0 || life.Power.Corruption > 55;
                var correction = finding ? -4 : 1;
                office = office with { Leader = leader with { Standing = Score(leader.Standing + correction) } };
                country = country with
                {
                    Politics = life with
                    {
                        Trust = Score(life.Trust + correction),
                        Power = life.Power with { Corruption = Score(life.Power.Corruption - (finding ? 2 : 0)) }
                    }
                };
                if (finding)
                {
                    var linked = life.Ministers.Where(m => m.Integrity < 50)
                        .OrderBy(m => m.Integrity).Take(3).ToArray();
                    var trust = plan.Politics.Trust;
                    foreach (var m in linked)
                    {
                        var old = trust.FirstOrDefault(t => t.Area == m.Office);
                        trust = trust.RemoveAll(t => t.Area == m.Office).Add(new(m.Office, Math.Max(0, (old?.Trust ?? m.Integrity) - 8)));
                        plan = Logged(plan, new(on, "inquiry", "linked", "scandal", Subject: m.Office));
                    }
                    plan = plan with { Politics = plan.Politics with { Cases = Math.Min(12, plan.Politics.Cases + linked.Length), Trust = trust } };
                }
                outcome = finding ? "scandal" : "cleared";
            }
            else if (task.Key is "purge" or "privileges" or "liberalize" or "concessions" &&
                life?.Power.Blocs.FirstOrDefault(b => b.Name == task.Target) is { } group)
            {
                var power = life.Power;
                var purge = task.Key == "purge";
                var open = task.Key == "liberalize";
                var patronage = task.Key == "privileges";
                var revised = group with
                {
                    Loyalty = Score(group.Loyalty + (purge ? -12 : open ? -3 : 6)),
                    Influence = Score(group.Influence + (purge ? -8 : open ? -2 : 2))
                };
                country = country with
                {
                    Politics = life with
                    {
                        Trust = Score(life.Trust + (purge ? -5 : open ? 3 : -1)),
                        Power = power with
                        {
                            Blocs = power.Blocs.Replace(group, revised),
                            Stability = Score(power.Stability + (purge ? -5 : open ? -2 : 1)),
                            Competition = Score(power.Competition + (open ? 4 : purge ? -3 : 0)),
                            Patronage = Score(power.Patronage + (patronage ? 4 : 0)),
                            MediaControl = Score(power.MediaControl - (open ? 4 : 0))
                        }
                    }
                };
                observation = revised.Loyalty;
            }
            else outcome = "cancelled";
            plan = Logged(plan with { Assignments = plan.Assignments.Replace(task, task with { Status = outcome }) },
                new(on, task.Key, "review", outcome, task.Key == "analysis" ? task.Target : project?.Metric, observation, Subject: task.Target));
            if (task.Key is "referendum" or "election" or "inquiry" or "speech" or "confidence")
            {
                var notice = new WorldEvent($"{country.Id}/cabinet/{task.Id:N}", "cabinet_review", on, country.Id, null,
                    player.Name + " · " + (task.Key switch
                    {
                        "election" => "Předčasné volby",
                        "speech" => "Projev vlády",
                        "referendum" => "Konzultativní referendum",
                        "confidence" => "Důvěra vládě",
                        _ => "Parlamentní vyšetřování"
                    }),
                    outcome switch
                    {
                        "rejected" => "Návrh neprošel.",
                        "scandal" => "Komise zjistila pochybení.",
                        "backlash" => "Projev vyvolal nesouhlas.",
                        "cancelled" => "Jednání bylo zrušeno.",
                        _ => "Jednání skončilo."
                    }, player.PreviousEvent);
                world = world with { Events = world.Events.Add(notice) };
            }
        }
        world = world with { Countries = world.Countries.SetItem(index, country) };
        return StorePlan(world, player with { Office = office }, plan);

        static double Score(double value) => Math.Clamp(value, 0, 100);
    }
}
