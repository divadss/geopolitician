using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    public (WorldState World, StateReceipt Receipt) Govern(WorldState world, PlayerOrder order, DateOnly? submitted = null)
    {
        if (For(world) is { } current && current != this) return current.Govern(world, order, submitted);
        if (order.Id == Guid.Empty || order.Action == null || order.Action.Length > 30 ||
            (order.Cabinet != null) != (order.Action == "standing") ||
            order.Plan != null && order.Action != "plan" ||
            order.Coalition != null && order.Action != "coalition" ||
            order.Talks != null && order.Action is not ("treaty" or "peace") ||
            order.Quality != null && order.Action != "procurement" ||
            order.Preparation != null && (order.Action != "war" || order.Preparation is not
                ("immediate" or "rapid" or "standard" or "thorough" or "covert" or "automatic")) ||
            order.WarRegions is { } warRegions && (order.Action != "war" || warRegions.Length is < 1 or > 128 ||
                warRegions.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 128)) ||
            order.Region?.Length > 128 || order.Region != null && order.Action is not ("treaty" or "war" or "peace" or "plan" or "restore" or "objective" or "front" or "procurement" or "seaPassage") ||
            order.Service != null && (order.Action != "intelligence" || !order.Confirm) ||
            order.Option?.Length > 60 || order.Target?.Length > 128 ||
            world.PlayerStates?.Find(order.StateId) is not { Status: "Founded" or "Cabinet", Office: { } office } player ||
            office.Leader.Mandate != order.Mandate)
            throw new InvalidOperationException("Tento mandát již není platný. Aktualizujte kancelář.");
        var timing = order.Action == "peace" && order.Option == "timing";
        if (order.Limits is { } limits && (!limits.Valid() || order.PeaceMode == null))
            throw new InvalidOperationException("Neplatný rozsah nebo limity války.");
        if ((order.PeaceMode != null || timing) && (order.Action != "war" && !timing ||
            !WarTermination.Valid(order.PeaceMode) || order.Talks != null))
            throw new InvalidOperationException("Vyberte platné pravidlo pro ukončení války.");
        var country = world.Countries[_countryIndex[player.Id]];
        var minister = false;
        if (order.Seat is { } seat)
        {
            if (player.Seats?.FirstOrDefault(s => s.Id == seat) is not { } member ||
                country.Bureau is { } bureau && bureau.Office == member.Role && bureau.IncapacitatedUntil > world.Date ||
                !GovernmentMarket.Valid(member, world, country, _scenario.Countries[_countryIndex[country.Id]]) ||
                !GovernmentMarket.Permitted(member.Role, order, office.Policy) ||
                member.Role == GovernmentMarket.President && !CommandLaw.PresidentialPower(country, order.Action))
                throw new InvalidOperationException("Tato funkce k rozhodnutí neopravňuje.");
            if (order.Action == "signature" && member.Role == GovernmentMarket.President)
                return PresidentialDecision(world, player, country, order);
            minister = member.Role != GovernmentMarket.Executive;
        }
        else if (player.Retired || player.Status != "Founded")
            throw new InvalidOperationException("Zakladatel už nemá mandát.");
        if (order.Action == "signature") throw new InvalidOperationException("Rozhodnutí vyžaduje prezidenta.");
        if (order.Cabinet is { Kind: "opposition" } && !minister)
            return OppositionCampaign(world, player, order);
        if (order.Action == "standing") return InstructCabinet(world, player, country, order, minister);
        var legal = PlayerAuthority.Powers(world, player, country, _scenario);
        // Only a server-side queue can carry yesterday's filing date. Recheck
        // authority and available choices against the actual execution state.
        var before = submitted is { } filed && filed.DayNumber == world.Date.DayNumber - 1 ? filed : world.Date;
        if (order.Action == "clearance") return ReviewMinistry(world, player, country, order);
        if (order.Talks?.Response is "withdraw" or "decline") return RefuseTalks(world, player, order);
        if (order.Action == "assent") return ReviewBill(world, player, order, legal);
        if (order.Action == "acknowledge")
        {
            if (order.Target != null || order.Value != 0 || order.Policy != null || order.Option != null || order.Lobby)
                throw new InvalidOperationException("Neplatné potvrzení přehledu.");
            office = office with { Checkpoint = MeasureOffice(world, player.Id) };
            return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office }),
                new(order.Id, player.Id, order.Action, before, "completed", "review", order.Mandate));
        }
        var request = order.Action == "answer"
            ? office.Agenda.FirstOrDefault(m => m.Stage == "request" && m.Action == order.Target) : null;
        if (order.Action == "answer")
        {
            if (request == null || request.Mandate != order.Mandate || !player.InOffice || order.Option is not
                ("accept" or "unfunded" or "unlawful" or "alternative") || request.Review < before || order.Policy != null)
                throw new InvalidOperationException("Dokument již nelze vyřídit.");
            office = office with { Agenda = office.Agenda.Remove(request) };
            if (order.Option != "accept")
            {
                office = Minuted(office, new(before, request.Action, "declined", order.Option, "executive", request.Sponsor, request.Target));
                return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office }),
                    new(order.Id, player.Id, order.Action, before, "declined", order.Option, order.Mandate));
            }
            order = request.Action switch
            {
                "supplies" => order with { Action = "prioritize", Target = "Emergency", Option = null },
                "inspection" => order with { Action = "audit", Target = null, Option = null },
                "corridor" => order with { Action = "treaty", Target = request.Target, Option = "transit" },
                "mission" => order with { Action = "treaty", Target = request.Target, Option = "embassy" },
                "armistice" => order with { Action = "peace", Target = request.Target, Option = "truce" },
                "protection" => order with { Action = "treaty", Target = request.Target, Option = "guarantee" },
                "joint" => order with { Action = "treaty", Target = request.Target, Option = "federation" },
                "court" => order with { Action = "treaty", Target = request.Target, Option = "union" },
                _ => throw new InvalidOperationException("Nabídka již neplatí.")
            };
        }
        var rule = legal.FirstOrDefault(x => x.Id == order.Action) ??
            throw new InvalidOperationException("Úřad nemá pro tento krok oprávnění.");
        if (rule.Obstacle != null) throw new InvalidOperationException(rule.Obstacle);
        if (world.Date.DayNumber > DateOnly.MaxValue.DayNumber - rule.Days)
            throw new InvalidOperationException("Na vyřízení již nezbývá čas.");
        if (order.Lobby && (office.Leader.Capital < 10 || rule.Approval == null || order.Option == "override"))
            throw new InvalidOperationException("K vyjednávání je potřeba deset bodů politického kapitálu a hlasování.");
        if (order.Action == "delegation") PlayerAuthority.Validate(order.Policy);
        else if (order.Policy != null) throw new InvalidOperationException("Neplatné předání pravomocí.");
        if (order.Policy == office.Policy || order.Action == "prioritize" && !minister && request == null &&
            order.Target == office.Policy.Priority && !office.Agenda.Any(m =>
                m.Stage == "request" && m.Action == "supplies" && m.Act != "prioritySet"))
            throw new InvalidOperationException("Tyto pokyny už platí.");
        var motion = new OfficialMotion(order.Id, order.Mandate, order.Action, order.Target, order.Option,
            order.Value, order.Lobby, before, LimitDate(before, rule.Days), "filed", rule.Authority, rule.Sponsor,
            order.Action == "plan" ? AvailableAppropriation(country, order.Option, order.Plan) :
                MotionCost(country, order.Action, order.Value), request?.Action, Delegation: order.Policy,
            Region: order.Region, Talks: order.Talks, Coalition: order.Coalition, Plan: order.Plan)
        {
            Seat = order.Seat,
            Quality = order.Quality,
            PeaceMode = order.PeaceMode,
            Limits = order.Limits,
            WarRegions = order.WarRegions,
            Preparation = order.Preparation,
            Service = order.Service,
            // Retain the country for the history after a case or war closes.
            // Resolve it from the authorized choice, never the submitted text.
            Counterparty = order.Action == "peace" &&
                world.Security?.Disputes.FirstOrDefault(w => w.Id == order.Target && w.Involves(player.Id)) is { } war
                    ? war.SideA == player.Id ? war.SideB : war.SideA
                    : rule.Choices?.FirstOrDefault(c => c.Target == order.Target && c.Option == order.Option &&
                        c.Region == order.Region)?.Partner,
            WarSince = timing || order.Action is "theatre" or "objective" or "front" or "nuclear"
                ? world.Security?.Disputes.FirstOrDefault(w => w.Id == order.Target)?.WarSince : null
        };
        if (order.Action == "restore" && rule.ReturnRegions is { } regions)
        {
            var region = order.Region ?? player.Region;
            if (!regions.Contains(region)) throw new InvalidOperationException("V tomto regionu nelze jednat o stažení.");
            var area = world.Security!.Occupations!.Value.First(o => o.RegionId == region);
            motion = motion with { Region = region, Withdrawal = new(area.Controller, area.BattleId) };
        }
        if (motion.Action == "war" && !order.Confirm)
            throw new InvalidOperationException("Potvrďte vyhlášení války a jeho následky.");
        if (!ValidMotion(world, player, country, motion, submitting: true) || !order.Confirm && (motion.Action is
            "reform" or "resign" or "inherit" or "career" or "plan" or "minister" || NationalDecisions.IsAction(motion.Action) ||
            motion.Talks?.Offer != null || motion.Action == "peace" && motion.Option is "return" or "civil" or "cede" or "endorse" or "timing" ||
            motion.Action == "pledge" && motion.Option != "adopt" ||
            request == null && motion.Action == "treaty" && motion.Option is "guarantee" or "federation" or "union" or
                "loan" or "settlement" or "citizenship" or "sanctions" or "embargo" or "lift"))
            throw new InvalidOperationException("Neplatné zadání nebo chybějící potvrzení rozhodnutí.");
        if (motion.Action == "procurement")
        {
            var offer = EquipmentMarket.Offers.First(e => e.Type.ToString() == motion.Option);
            var exchange = world.Currencies[_countryCurrencies[_countryIndex[player.Id]]].UnitsPerDollar;
            motion = motion with { Cost = EquipmentPurchasing.Cost(offer, motion.Quality!.Value, motion.Value, exchange) };
        }
        if (order.Lobby) office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - 10 } };
        if (minister && player.HasExecutive && !Deputized(player, country, motion, world.Date))
            motion = motion with { Stage = "clearance", Review = LimitDate(before, ResponseDays(office)) };
        office = Minuted(office with { Agenda = office.Agenda.Add(motion) },
            MotionRecord(before, motion, motion.Stage, rule.Power.ToString(), cost: motion.Cost));
        var proposed = ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office });
        if (motion.Review <= world.Date) proposed = ResolveAgenda(proposed, player.Id);
        return (proposed, new(order.Id, player.Id, order.Action, before, motion.Stage, rule.Authority, order.Mandate, motion.Review));
    }

    private (WorldState World, StateReceipt Receipt) ReviewMinistry(WorldState world, PlayerState player,
        CountryState country, PlayerOrder order)
    {
        var office = player.Office!;
        if (!player.HasExecutive || !player.InOffice || !order.Confirm || order.Option is not ("approve" or "reject") ||
            order.Value != 0 || order.Policy != null || order.Lobby || !Guid.TryParseExact(order.Target, "D", out var id) ||
            office.Agenda.FirstOrDefault(m => m.Id == id && m.Stage == "clearance") is not { Seat: { } source } item ||
            item.Mandate != order.Mandate || world.Date >= item.Review || player.Seats?.Any(s => s.Id == source) != true)
            throw new InvalidOperationException("Tento návrh ministra už nelze vyřídit.");
        office = office with { Agenda = office.Agenda.Remove(item) };
        var approved = order.Option == "approve";
        if (approved)
        {
            if (!ValidMotion(world, player with { Office = office }, country, item))
                throw new InvalidOperationException("Podmínky návrhu se mezitím změnily.");
            var rule = PlayerAuthority.Powers(world, player with { Office = office }, country, _scenario)
                .FirstOrDefault(p => p.Id == item.Action && p.Authority == item.Authority && p.Obstacle == null)
                ?? throw new InvalidOperationException("Návrh už nelze předložit ke schválení.");
            item = item with { Stage = "filed", Review = LimitDate(world.Date, rule.Days) };
            office = office with { Agenda = office.Agenda.Add(item) };
        }
        var result = approved ? "filed" : "rejected";
        office = Minuted(office, MotionRecord(world.Date, item, result, "cabinet", authority: "executive"));
        return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office }),
            new(order.Id, player.Id, item.Action, world.Date, result, "cabinet", order.Mandate, approved ? item.Review : null));
    }

    private static (WorldState World, StateReceipt Receipt) ReviewBill(WorldState world, PlayerState player,
        PlayerOrder order, ImmutableArray<LegalAction> powers)
    {
        var office = player.Office!;
        if (!order.Confirm || !player.InOffice || order.Option is not ("sign" or "return") ||
            order.Policy != null || order.Lobby || order.Value != 0 || !Guid.TryParseExact(order.Target, "D", out var id) ||
            office.Agenda.FirstOrDefault(b => b.Id == id && b.Stage == "assent") is not { } bill ||
            bill.Mandate != order.Mandate || world.Date >= bill.Review ||
            !powers.Any(a => a.Id == bill.Action && a.Authority == bill.Authority && a.MayReturn))
            throw new InvalidOperationException("Tento zákon už nelze podepsat ani vrátit.");
        var sign = order.Option == "sign";
        var next = bill with
        {
            Stage = sign ? "enacted" : "reconsider",
            Review = LimitDate(world.Date, sign ? PlayerAuthority.EnactmentDelay(bill.Action) : 7),
            Lobby = false
        };
        var reason = sign ? "signed" : "veto";
        office = Minuted(office with { Agenda = office.Agenda.Replace(bill, next) },
            MotionRecord(world.Date, bill, next.Stage, reason, authority: "executive"));
        return (ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office }),
            new(order.Id, player.Id, order.Action, world.Date, next.Stage, reason, order.Mandate, next.Review));
    }

    private static double MotionCost(CountryState country, string action, int value)
    {
        var baseAmount = country.PublicAccounts?.Law.Current.Spending / 12 ?? 0;
        return action switch
        {
            "emergency" => Math.Max(0, baseAmount * value / 100),
            "intelligence" => Math.Max(0, baseAmount * value / 10000),
            "audit" => Math.Max(0, baseAmount * .0001),
            _ => 0
        };
    }

    private bool ValidMotion(WorldState world, PlayerState player, CountryState country, OfficialMotion motion, bool submitting = false)
    {
        if (!MatchesText(world, player, motion)) return false;
        if (motion.Action is "treaty" or "admission" && (country.Mandate?.ExternalDiplomacy == true ||
            world.Countries.Any(c => c.Id == motion.Target && c.Mandate?.ExternalDiplomacy == true))) return false;
        if (country.Mandate?.ExternalDefense == true && motion.Action is "war" or "mobilization") return false;
        if (NationalDecisions.IsAction(motion.Action))
            return ValidNationalDecision(world, player, country, motion);
        var target = motion.Target;
        var choice = motion.Option;
        var value = motion.Value;
        if (motion.Action is not ("tax" or "budget" or "emergency" or "intelligence" or "pledge" or "plan") && value != 0) return false;
        if (motion.Region != null && motion.Action is not ("war" or "peace" or "plan" or "restore") &&
            (motion.Action != "treaty" || choice != "guarantee")) return false;
        if (motion.Action == "war")
        {
            var obstacle = WarObstacle(world, player, motion);
            if (submitting && obstacle != null) throw new InvalidOperationException(obstacle);
            return obstacle == null;
        }
        bool blank = target == null && choice == null;
        bool foreign = target != null && target != player.Id && world.Countries.Any(c => c.Id == target &&
            c.Institutions?.HasState == true) && world.Constitution?.Order?.Status(target)?.Lost != true;
        return motion.Action switch
        {
            "tax" => blank && value is >= 0 and <= 65 && Math.Abs(100 * country.IncomeTaxRate - value) >= .005,
            "pledge" => ValidPledge(player.Office!, motion),
            "plan" => AdmissibleGoal(world, player, country, motion),
            "budget" => PlayerAuthority.Chapters.Contains(target) && PlayerAuthority.Chapters.Contains(choice) &&
                target != choice && value is >= 1 and <= 20 && country.PublicAccounts?.Law is { Status: not "Shutdown" } law &&
                law.Current.Chapters[(int)Enum.Parse<BudgetChapter>(choice!)].Total > 0,
            "prioritize" => choice == null && PlayerAuthority.Chapters.Contains(target),
            "emergency" => target == null && choice is "power" or "food" or "services" && value is >= 1 and <= 5 &&
                !player.Office!.ReliefAt(world.Date).Any(p => p.Kind == choice) &&
                !player.Office.Agenda.Any(m => m.Id != motion.Id && m.Stage != "request" && m.Action == "emergency" && m.Option == choice),
            "intelligence" => blank && value is 0 or 10 or 25 or 30 or 50 &&
                (motion.Service?.Case == null || value == 0) && IntelligenceDirectorate.Valid(world, country, motion.Service),
            "minister" => country.Politics is { } life && life.Ministers.Any(m => m.Office == target) &&
                life.Parties.Any(p => p.Admitted && p.Id == choice) &&
                player.Office!.Agreement?.Partners.Any(p => p.Departed == null && p.Seat.Outside && p.Seat.Party == choice) != true,
            "join" => target != null && choice == null && country.Politics?.Parties.Any(p =>
                p.Id == target && PlayerAuthority.OppositionParty(country, p)) == true,
            "party" => target == null && choice is "social" or "liberal" or "conservative" or "regional" &&
                country.Politics is { Parties.Length: < 30 },
            "coalition" => CoalitionPolitics.Valid(player.Office!, country, motion),
            "reform" => ValidReform(player, country, target, choice, world.Date),
            "succession" => target == null && choice is "family" or "deputy" or "council",
            "treaty" when choice == "guarantee" => foreign && (motion.Talks?.Response == "accept" ||
                CanGuarantee(world, player, target!, motion.Region ?? player.Region)),
            "treaty" when choice is "sanctions" or "embargo" or "lift" => foreign && player.Diplomacy is { } foreignOffice &&
                (choice == "lift" ? foreignOffice.Active("sanctions", target!, world.Date) || foreignOffice.Active("embargo", target!, world.Date)
                    || TradeAccess.CanLift(world.Security, player.Id, target!, world.Date)
                    : !foreignOffice.Active(choice, target!, world.Date)),
            "treaty" when choice == "citizenship" => foreign && target == player.Parent,
            "treaty" => foreign && choice is "transit" or "embassy" or "banking" or "loan" or "federation" or
                "union" or "settlement",
            "peace" => ValidPeace(world, player, motion),
            "restore" => blank && ValidPetition(world, player, motion),
            "delegation" or "audit" or "admission" or "campaign" or "resign" or "inherit" or "career" => blank,
            _ => false
        };
    }

    private static bool ValidReform(PlayerState state, CountryState country, string? target, string? option, DateOnly on)
    {
        var model = FoundingCatalog.Forms.FirstOrDefault(f => f.Id == target);
        if (model == null || option == null) return false;
        if (target == state.Office!.Leader.Form)
            return CharterAmendment.Available(country, option, on);
        if (target == "rotating" && state.FederalPartner == null) return false;
        if (option == "override" && state.Charter.Chambers == 0) return false;
        return option is "law" or "override";
    }

    private WorldState ResolveAgenda(WorldState world, string stateId)
    {
        foreach (var request in world.PlayerStates!.Find(stateId)!.Office!.Agenda)
        {
            if (request.Review > world.Date) continue;
            var state = world.PlayerStates!.Find(stateId)!;
            var office = state.Office!;
            if (!office.Agenda.Contains(request)) continue;
            var country = world.Countries[_countryIndex[stateId]];
            office = office with { Agenda = office.Agenda.Remove(request) };
            state = state with { Office = office };
            world = ReplaceState(world, state);
            if (request.Stage == "clearance")
            {
                world = Minute(world, state, request, "expired", "cabinet");
                continue;
            }
            if (request.Seat is { } seat && request.Stage != "enacted" &&
                (state.Seats?.FirstOrDefault(s => s.Id == seat) is not { } member ||
                 !GovernmentMarket.Valid(member, world, country, _scenario.Countries[_countryIndex[country.Id]])))
            {
                world = Minute(world, state, request, "cancelled", "mandate");
                continue;
            }
            if (request.Stage == "request")
            {
                world = ResolveDefault(world, state, request);
                continue;
            }
            var enacted = request.Stage is "enacted" or "assent";
            if (request.Stage is "assent" or "reconsider" && (office.Leader.Mandate != request.Mandate ||
                !PlayerAuthority.Powers(world, state, country).Any(a => a.Id == request.Action && a.MayReturn)))
            {
                world = Minute(world, state, request, "cancelled", "mandate");
                continue;
            }
            var authority = enacted ? null : PlayerAuthority.Powers(world, state, country, _scenario).FirstOrDefault(a => a.Id == request.Action);
            if (!enacted && (office.Leader.Mandate != request.Mandate || authority == null ||
                authority.Obstacle != null || authority.Authority != request.Authority))
            {
                world = Minute(world, state, request, "cancelled", "mandate");
                continue;
            }
            if (!ValidMotion(world, state, country, request))
            {
                world = Minute(world, state, request, "cancelled", "changed");
                continue;
            }
            var bypass = request.Action == "reform" && request.Option == "override";
            var ballot = request.Stage is "signature" or "signed" or "consultation" ? new Division(true, "cabinet") :
                enacted || bypass ? new Division(true, enacted ? "law" : "override") :
                PlayerAuthority.Decide(state, country, request);
            if (!ballot.Approved)
            {
                if (Text(world, request.Talks?.Offer) is { } rejected)
                {
                    world = CloseTalks(world, rejected, "rejected", "partner");
                    state = world.PlayerStates!.Find(stateId)!;
                }
                world = Minute(world, state, request, "rejected", ballot.Reason, ballot);
                continue;
            }
            if (request.Stage != "signed" && CommandLaw.NeedsSignature(country, request))
            {
                if (request.Stage == "filed" && state.Seats?.Any(s => s.Role == GovernmentMarket.President &&
                    GovernmentMarket.Valid(s, world, country, _scenario.Countries[_countryIndex[stateId]])) == true)
                {
                    var waiting = request with { Stage = "signature", Review = LimitDate(world.Date, ResponseDays(office)) };
                    world = Minute(world, state with { Office = office with { Agenda = office.Agenda.Add(waiting) } },
                        request, "signature", "presidency", ballot);
                    continue;
                }
                if (CommandLaw.Objects(country, request))
                {
                    if (request.Stage == "consultation")
                        world = CommandDispute(world, state, request);
                    else
                    {
                        var delayed = request with { Stage = "consultation", Review = LimitDate(world.Date, 3) };
                        world = Minute(world, state with { Office = office with { Agenda = office.Agenda.Add(delayed) } },
                            request, "consultation", "presidency", ballot);
                    }
                    continue;
                }
            }
            var awaitingSignature = request.Stage == "filed" && authority?.MayReturn == true;
            var enactmentDays = awaitingSignature ? authority!.EnactmentDays : PlayerAuthority.EnactmentDelay(request.Action);
            if (!enacted && !bypass && enactmentDays > 0)
            {
                if (ReturnedByCourt(state, country, request, ballot))
                {
                    world = Minute(world, state, request, "rejected", "review", ballot);
                    continue;
                }
                if (request.Action == "reform" && !Ratifiable(state, country, request, out var objection))
                {
                    world = Minute(world, state, request, "rejected", objection, ballot);
                    continue;
                }
                var resolution = request with
                {
                    Stage = awaitingSignature ? "assent" : "enacted",
                    Review = LimitDate(world.Date, enactmentDays)
                };
                state = state with { Office = office with { Agenda = office.Agenda.Add(resolution) } };
                world = Minute(world, state, request, resolution.Stage, ballot.Reason, ballot);
                continue;
            }
            world = For(world).ImplementMotion(world, state, request, ballot);
        }
        return world;
    }

    // Keep the text of the measure alongside each division. The agenda
    // is transient and the ledger can roll past the original filing.
    private static OfficeRecord MotionRecord(DateOnly on, OfficialMotion item, string result, string reason,
        Division? division = null, double cost = 0, string? authority = null) =>
        new(on, item.Action, result, reason, authority ?? item.Authority, item.Sponsor,
            item.Action == "restore" ? item.Region : item.Target, cost,
            division?.Votes, division?.Required)
        {
            MotionId = item.Id,
            Counterparty = item.Counterparty,
            Option = item.Action is "war" or "peace" or "treaty" or "minister" or "emergency" or "pledge" or
                "party" or "succession" or "reform" || NationalDecisions.IsAction(item.Action) ? item.Option : null,
            Region = item.Action is "war" or "peace" or "treaty" || NationalDecisions.IsAction(item.Action) ? item.Region : null,
            Value = item.Action is "emergency" or "intelligence" or "pledge" || NationalDecisions.IsAction(item.Action) ? item.Value : null,
            Quality = item.Quality,
            PeaceMode = item.PeaceMode,
            Limits = item.Limits,
            WarRegions = item.WarRegions,
            Preparation = item.Preparation,
            Chambers = division?.Chambers,
            Bill = item.Action is "tax" or "budget" or "plan"
                ? new(item.Value, item.Option, item.Plan, item.Region) : null
        };

    private static WorldState Minute(WorldState world, PlayerState player, OfficialMotion item, string result,
        string reason, Division? division = null, double? cost = null)
    {
        var office = Minuted(player.Office!, MotionRecord(world.Date, item, result, reason, division, cost ?? 0));
        return ReplaceState(world, player with { Office = office });
    }
}
