using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ImplementMotion(WorldState world, PlayerState player, OfficialMotion motion, Division division)
    {
        if (NationalDecisions.IsAction(motion.Action))
            return ExecuteNationalDecision(world, player, motion, division);
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var cabinet = player.Office!;
        var leader = cabinet.Leader;
        var date = world.Date;
        var cost = 0d;
        var reason = division.Reason;
        var basis = country.PublicAccounts?.Law;
        var funds = country.Budget;
        WorldState Denied(string obstacle) => Minute(world, player, motion, "failed", obstacle, division);
        if (motion.Action is "tax" or "budget" or "plan" or "emergency" or "intelligence" && (basis == null || funds == null))
            return Denied("treasury");
        var target = motion.Target;
        var choice = motion.Option;
        var life = country.Politics;
        switch (motion.Action)
        {
            case "delegation":
            case "prioritize":
                var policy = motion.Delegation ?? cabinet.Policy with { Priority = target! };
                // A petition may still be signed, but its default cannot undo a
                // newer budget instruction, including one in a wider delegation.
                if (motion.Origin == null && (motion.Action == "prioritize" || policy.Priority != cabinet.Policy.Priority) &&
                    cabinet.Agenda.FirstOrDefault(x => x.Stage == "request" && x.Action == "supplies" &&
                        x.Filed <= motion.Filed) is { } petition)
                    cabinet = cabinet with { Agenda = cabinet.Agenda.Replace(petition, petition with { Act = "prioritySet" }) };
                cabinet = cabinet with { Policy = policy };
                break;
            case "plan":
                return SignProgramme(world, player, country, motion, division);
            case "pledge":
                return ReviseProgramme(world, player, motion, division);
            case "tax":
                country = country with { IncomeTaxRate = motion.Value / 100d };
                break;
            case "budget":
                var from = Enum.Parse<BudgetChapter>(choice!);
                var to = Enum.Parse<BudgetChapter>(target!);
                var lines = basis!.Current.Chapters.ToArray();
                var movement = lines[(int)from].Total * motion.Value / 100;
                if (movement <= 0 || basis.Status == "Shutdown") return Denied("appropriation");
                BudgetProcess.Transfer(lines, from, to, movement);
                var revised = ReviseBudget(basis, lines, date, target!);
                country = country with { PublicAccounts = country.PublicAccounts! with { Law = revised } };
                cost = movement;
                reason = "transfer";
                break;
            case "emergency":
                var existing = cabinet.ReliefAt(date).ToArray();
                if (existing.Any(x => x.Kind == choice)) return Denied("emergency");
                var amount = MotionCost(country, motion.Action, motion.Value);
                var available = FreeCash(country, cabinet);
                var headroom = AvailableCredit(country, cabinet);
                if (amount <= 0 || amount + existing.Sum(x => x.Monthly) > available + headroom || basis!.Status == "Shutdown")
                    return Denied("funds");
                cabinet = cabinet with
                {
                    AdditionalRelief = existing.Length == 0 ? default : [.. existing],
                    Emergency = choice,
                    EmergencyUntil = date.Year == 9999 && date.Month >= 11 ? DateOnly.MaxValue :
                        new DateOnly(date.Year, date.Month, 1).AddMonths(2).AddDays(1),
                    MonthlyEmergency = amount / 2
                };
                cost = amount;
                reason = "authorized";
                break;
            case "intelligence":
                if (!IntelligenceDirectorate.Valid(world, country, motion.Service)) return Denied("changed");
                if (motion.Service?.Case != null)
                {
                    if (world.Security == null) return Denied("changed");
                    world = RespondToCase(world, country, motion.Service);
                    return Minute(world, player, motion, "implemented", division.Reason, division);
                }
                var authorization = MotionCost(country, motion.Action, motion.Value);
                if (authorization > basis!.Current.Chapters[(int)BudgetChapter.Administration].Total / 24 ||
                    authorization > AdministrationPaid(country) ||
                    authorization > 0 && (funds!.PaymentArrears > 0 || basis.Status == "Shutdown")) return Denied("funds");
                var salary = Math.Max(.000001, OutputOf(country) / Math.Max(1, country.Development!.Observation.Population) * 2.4);
                var staff = (int)Math.Min(50000, Math.Floor(authorization / salary));
                if (staff == 0 && motion.Value > 0) return Denied("staff");
                cabinet = cabinet with
                {
                    IntelligenceDirected = true,
                    IntelligenceStaff = staff,
                    IntelligenceSpending = authorization,
                    IntelligenceSince = staff > 0 ? cabinet.IntelligenceSince ?? date : null
                };
                var bureau = Bureau.Open(country);
                country = country with
                {
                    Bureau = bureau with { Policy = motion.Service?.Policy ?? bureau.Policy, Allocation = motion.Value }
                };
                cost = authorization;
                reason = "authorized";
                break;
            case "audit":
                if (country.Safety == null && country.Institutions!.Practice.Axes.ExecutiveChecks < 25)
                    return Denied("oversight");
                cabinet = cabinet with { AuditDue = LimitDate(date, 30) };
                reason = "investigation";
                break;
            case "minister":
                var minister = life!.Ministers.First(m => m.Office == target);
                var partner = life.Parties.First(p => p.Id == choice);
                var post = CoalitionPolitics.Appoint(minister, partner, life.Power.Corruption);
                if (player.Seats is { } seats && seats.Any(s => s.Role == target))
                {
                    player = CloseVacancies(player with { Seats = seats.RemoveAll(s => s.Role == target) }, date);
                    cabinet = player.Office!;
                }
                if (life.MinistryParty(minister) is { } previous && country.Assembly?.Cabinet?.Contains(previous.Id) == true &&
                    previous.Id != partner.Id && cabinet.Coalition == previous.Id)
                    cabinet = cabinet with { Coalition = null, Leader = leader with { Capital = Math.Max(0, leader.Capital - 5) } };
                country = country with { Politics = life with { Ministers = life.Ministers.Replace(minister, post) } };
                break;
            case "join":
                cabinet = cabinet with { Party = target, Coalition = null, PlatformSigned = null, Agreement = null };
                break;
            case "party":
                if (leader.Capital < 15 || life == null || cabinet.Movement != null) return Denied("capital");
                var registered = AddMovement(country, cabinet, choice!, date);
                country = registered.Country;
                cabinet = registered.Office;
                break;
            case "coalition":
                (country, cabinet) = CoalitionPolitics.Sign(country, cabinet, motion, date);
                if (leader.Status == "opposition")
                {
                    world = world with { Countries = world.Countries.SetItem(index, country) };
                    world = Minute(world, player with { Office = cabinet }, motion, "implemented", division.Reason, division);
                    return EnterOffice(world, world.PlayerStates!.Find(player.Id)!, "coalition", false);
                }
                break;
            case "succession":
                if (choice == "family" && country.Institutions?.Government?.Crown?.Heir == null && leader.Form != "personal")
                    return Denied("heir");
                if (cabinet.AppointedHeir == null && country.Institutions?.Government is { Crown.Heir: { } heir } royal && choice == "family")
                {
                    // Endorsement affects a later challenge, never the line
                    // of succession or the age at which a regent steps down.
                    var endorsement = .5 * leader.Popularity + .3 * leader.Standing + .2 * royal.ArmyLoyalty;
                    country = country with
                    {
                        Institutions = country.Institutions with
                        {
                            Government = royal with
                            {
                                Crown = royal.Crown with
                                {
                                    Heir = heir with { Support = Math.Clamp(heir.Support + .2 * (endorsement - 40), 0, 100) }
                                }
                            }
                        }
                    };
                }
                cabinet = cabinet with { AppointedHeir = choice };
                break;
            case "reform":
                return Reform(world, player, motion, division);
            case "admission":
                world = ConsiderAdmission(world, player);
                player = world.PlayerStates!.Find(player.Id)!;
                return Minute(world, player, motion, player.Diplomacy?.UnitedNations?.Admitted == true ? "approved" : "rejected",
                    player.Diplomacy?.UnitedNations?.Vetoes.Length > 0 ? "veto" : "vote", division);
            case "treaty":
                return NegotiateStatus(world, player, motion, division);
            case "war":
                if (motion.Option == "standDown")
                {
                    var pendingCampaign = world.Security!.Preparations!.Value.Single(p => p.Country == player.Id && p.Opponent == target);
                    return Minute(EndPreparation(world, pendingCampaign, null), player, motion, "implemented", "deployment", division);
                }
                var consent = DeploymentAuthorization.Decide(country, country.Institutions?.Government?.Charter ??
                    (country.Institutions?.Government?.NewConstitution == true ? null : _scenario.Countries[index].Charter),
                    date, DeploymentMission.Expedition, executiveOrder: true);
                if (consent?.Permitted == false || CommandLaw.DefensiveOnly(country)) return Denied("deployment");
                if (motion.Preparation is { } mode && mode != "immediate")
                {
                    var aim = RequestedAim(world, player.Id, motion) ?? new WarObjective("Limited action", null, 36, 0);
                    var campaignPlan = new WarPreparation(player.Id, target!, country.GovernmentTerm, date,
                        mode, motion, aim);
                    var security = world.Security!;
                    world = world with { Security = security with { Preparations = (security.Preparations ?? []).Add(campaignPlan) } };
                    return Minute(world, player, motion, "implemented", "deployment", division);
                }
                var beforeDeclaration = world;
                world = Declare(world, player.Id, target!, player.PreviousEvent, consent, "Rozhodnutí vlády", RequestedAim(world, player.Id, motion));
                var declared = world.Security!.Disputes.FirstOrDefault(d => d.Opposes(player.Id, target!));
                if (declared == null) return Denied("deployment");
                if (motion.PeaceMode is "manual" or "objective" or "urgent" || motion.Limits != null)
                {
                    if (WarTermination.Mode(declared, country) == null)
                        return Minute(beforeDeclaration, player, motion, "failed", "deployment", division);
                    world = WarTermination.Set(world, declared, country, motion.PeaceMode ?? "automatic", motion.Limits);
                }
                return Minute(world, player, motion, "implemented", "deployment", division);
            case "peace":
                return SeekPeace(world, player, motion, division);
            case "campaign":
                var nominee = life?.Parties.FirstOrDefault(p => p.Id == cabinet.Party && p.Admitted);
                if (nominee == null || life == null) return Denied("candidate");
                var backing = .38 * leader.Popularity + .25 * leader.Standing +
                    .2 * nominee.Credibility + .17 * nominee.Cohesion + (cabinet.Movement == nominee.Id ? 12 : 0);
                if (backing < 38) return Denied("nomination");
                var endorsed = nominee with
                {
                    Leader = nominee.Leader with
                    {
                        Name = nominee.Name,
                        Appeal = leader.Popularity,
                        Health = leader.Health,
                        Age = leader.Age(date)
                    }
                };
                country = country with { Politics = life with { Parties = life.Parties.Replace(nominee, endorsed) } };
                cabinet = cabinet with { Leader = leader with { Campaigning = true } };
                break;
            case "resign":
                if (cabinet.Continuity is { } plan && CurrentPlan(player, country, plan) &&
                    plan.Assignments.LastOrDefault(a => a.Key == "handover") is { Status: "agreed" } pact &&
                    LimitDate(pact.Review, plan.Scheme.Responses) > date && country.Politics is { } transition &&
                    transition.Parties.FirstOrDefault(p => p.Id == pact.Target && PlayerAuthority.OppositionParty(country, p)) is { } signatory)
                {
                    var balance = transition.Power;
                    transition = transition with
                    {
                        Trust = Math.Min(100, transition.Trust + 3),
                        Power = balance with { Stability = Math.Min(100, balance.Stability + 4) },
                        Parties = transition.Parties.Replace(signatory, signatory with { Credibility = Math.Min(100, signatory.Credibility + 2) })
                    };
                    world = world with { Countries = world.Countries.SetItem(index, country with { Politics = transition }) };
                }
                if (cabinet.Continuity?.Civic.SafePassage >= date && world.Countries[index].Politics is { } parties)
                {
                    var current = world.Countries[index] with
                    {
                        Politics = parties with
                        {
                            Power = parties.Power with
                            {
                                Stability = Math.Min(100, parties.Power.Stability + 5),
                                ReformPressure = Math.Max(0, parties.Power.ReformPressure - 4)
                            }
                        }
                    };
                    world = world with { Countries = world.Countries.SetItem(index, current) };
                }
                return EndTenure(world, player, "opposition", "resignation", null);
            case "inherit":
                return EnterOffice(world, player, "succession", true);
            case "career":
                var fresh = leader with
                {
                    Status = "opposition",
                    Generation = leader.Generation + 1,
                    Mandate = leader.Mandate + 1,
                    Born = date.AddYears(-Math.Min(date.Year - 1, 36)),
                    Since = date,
                    Health = 93,
                    Capital = 15,
                    Popularity = 32,
                    Standing = 35,
                    Campaigning = false,
                    LeaveUntil = null,
                    LastElection = country.Assembly?.Election,
                    LastCoup = country.Institutions?.Government?.LastCoup,
                    Elected = 0,
                    Dead = null,
                    Cause = "career",
                    GovernmentTerm = country.GovernmentTerm,
                    Acceded = null,
                    Host = null
                };
                cabinet = cabinet with
                {
                    Leader = fresh,
                    Party = null,
                    Movement = null,
                    Coalition = null,
                    Policy = new(),
                    AppointedHeir = null,
                    PlatformSigned = null,
                    Interests = [],
                    Checkpoint = MeasureOffice(world, player.Id)
                };
                break;
            case "restore":
                return RestoreMandate(world, player, motion, division);
            default: return Denied("changed");
        }
        world = world with { Countries = world.Countries.SetItem(index, country) };
        if (motion.Action is "tax" or "budget" or "minister" or "coalition" or "party")
        {
            var title = motion.Action switch
            {
                "tax" => "Změna daně z příjmu",
                "budget" => "Přesun prostředků mezi kapitolami",
                "minister" => "Změna složení kabinetu",
                "party" => "Vznik politické strany",
                _ => "Koaliční dohoda"
            };
            var notice = new WorldEvent($"{player.Id}/act/{motion.Id:N}", "government_decision", date, player.Id, null,
                title, motion.Action == "tax" ? FormattableString.Invariant($"Sazba {motion.Value} %") :
                    "Rozhodnutí nabylo účinnosti.", player.PreviousEvent);
            world = world with { Events = world.Events.Add(notice) };
        }
        return Minute(world, player with { Office = cabinet }, motion, "implemented", reason, division, cost);
    }

    private static double OutputOf(CountryState country) => Math.Max(.000001,
        country.PublicAccounts?.Law.ReferenceOutput / 12 ?? country.Budget?.Revenue * 3 ?? 0);

    private static double FreeCash(CountryState country, GovernmentOffice cabinet) => country.Budget is not { } b ? 0 :
        Math.Max(0, b.Cash - b.StabilizationFund - OutputOf(country) * cabinet.Policy.Reserve / 100);

    private static double AvailableCredit(CountryState country, GovernmentOffice cabinet) => country.Budget is not { } b ? 0 :
        Math.Max(0, Math.Min(b.BorrowingLimit ?? 0, OutputOf(country) * cabinet.Policy.Borrowing / 100) - b.NewBorrowing);

    private static (CountryState Country, GovernmentOffice Office) AddMovement(CountryState country,
        GovernmentOffice cabinet, string type, DateOnly on)
    {
        var politics = country.Politics!;
        var id = FormattableString.Invariant($"movement-{country.Id}-{cabinet.Leader.Generation}");
        var (name, market, reform) = type switch
        {
            "liberal" => ("Liberal Alliance", 76, 80),
            "conservative" => ("Conservative Union", 63, 34),
            "social" => ("Social Alliance", 36, 68),
            _ => ("Regional Initiative", 54, 51)
        };
        var platform = new Manifesto(market, 100 - market, 100 - market, reform, reform, reform, 58, 55,
            type == "regional" ? 90 : 50, reform, reform, 100 - reform);
        var leader = cabinet.Leader;
        var share = Math.Clamp(leader.Popularity * .18, 2, 15);
        var retained = 1 - share / 100;
        var party = new PoliticalParty(id, name, null, platform,
            new(name, leader.Age(on), leader.Health, 48, 65, leader.Popularity),
            share, share, share, 0, leader.Standing, 67, 45, 70, share, true);
        var parties = politics.Parties.Select(p => p with
        {
            Support = p.Support * retained,
            Base = p.Base * retained,
            Poll = p.Poll * retained,
            Official = p.Official * retained
        }).Append(party).ToImmutableArray();
        // Keep the new national and constituency vectors aligned. A new
        // organization cannot take any of an incumbent's parliamentary seats.
        var regions = politics.Regions.Select(r => r with
        {
            Support = [.. r.Support.Select(x => x * retained), share],
            Branches = r.Branches == null ? null : [.. r.Branches, 0]
        }).ToImmutableArray();
        return (country with { Politics = politics with { Parties = parties, Regions = regions } },
            cabinet with { Party = id, Movement = id, Leader = leader with { Capital = leader.Capital - 15 } });
    }
}
