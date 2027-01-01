using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool OpenAccord(CabinetAccord a) => a.Status is "pending" or "ratifying" or "active";

    private static CabinetPlan RecordAccord(CabinetPlan plan, CabinetAccord? previous, CabinetAccord a, string id, DateOnly on)
    {
        var list = plan.Accords;
        if (previous != null) list = list.Replace(previous, a);
        else
        {
            if (list.Any(x => x.Id == a.Id || OpenAccord(x) && (x.From == id ? x.To : x.From) == (a.From == id ? a.To : a.From)) ||
                list.Count(OpenAccord) >= 8) throw BadInstruction();
            if (list.Length >= 24) list = list.Remove(list.First(x => !OpenAccord(x)));
            list = list.Add(a);
        }
        var result = a.Status == "pending" ? a.Proposer == id ? "sent" : "received" : a.Status;
        return Logged(plan with { Accords = list }, new(on, a.Kind, "accord", result,
            Subject: a.From == id ? a.To : a.From));
    }

    private static bool CivilPartner(WorldState world, string a, string b) =>
        a != b && world.Security is { } security && !security.AtWar(a, b, world.Date) &&
        !new[] { (a, b), (b, a) }.Any(pair => world.PlayerStates?.Find(pair.Item1)?.Diplomacy?.Positions.Any(
            p => p.Country == pair.Item2 && (p.Embargo || p.Sanctions)) == true);

    private (WorldState World, StateReceipt Receipt) NegotiateAccord(WorldState world, PlayerState player,
        PlayerOrder order, CabinetPlan plan)
    {
        var cmd = order.Cabinet!;
        var on = world.Date;
        var id = player.Id;
        if (cmd.Kind == "reliefPolicy" && cmd.Mode is "on" or "off")
        {
            var updated = Logged(plan with { ReceiveRelief = cmd.Mode == "on" }, new(on, "aid", "reliefPolicy", cmd.Mode));
            return (StorePlan(world, player, updated) with { Revision = world.Revision + 1, Events = [] },
                new(order.Id, id, order.Action, on, "completed", "reliefPolicy", order.Mandate));
        }
        var old = cmd.Kind == "answer" ? plan.Accords.FirstOrDefault(x => x.Id == cmd.Item && x.Due > on &&
            (cmd.Mode == "withdraw" ? x.Status == "pending" && x.Proposer == id || x.Status == "active" :
                x.Status == "pending" && x.Proposer != id)) ?? throw BadInstruction() : null;
        var peer = old == null ? cmd.Partner : old.From == id ? old.To : old.From;
        if (cmd.Kind == "accord" && cmd.Mode is not (null or "secret")) throw BadInstruction();
        var relief = (old?.Kind ?? cmd.Key) == "liftSanctions";
        if (peer == null || !_countryIndex.TryGetValue(peer, out var index) ||
            (!CivilPartner(world, id, peer) && !(relief && !world.Security!.AtWar(id, peer, on)) && cmd.Mode != "withdraw") ||
            world.Countries[index].Institutions is { HasState: false } || world.Countries[_countryIndex[id]].Assembly?.Caretaker == true)
            throw BadInstruction();
        var other = world.PlayerStates!.Find(peer) is { InOffice: true, HasExecutive: true } p ? p : null;
        var theirs = other == null ? null : InstructionsFor(world, other, world.Countries[index]);
        if (old?.Status == "active" && cmd.Mode == "withdraw")
        {
            var broken = old with { Status = "breached", Fault = id };
            world = SettleObligation(world with { Events = [] }, old, broken);
            return (world with { Revision = world.Revision + 1 },
                new(order.Id, id, order.Action, on, "breached", old.Kind, order.Mandate));
        }
        if (old != null && (theirs != null ? !theirs.Accords.Contains(old) : old.OtherMandate != null))
            throw BadInstruction();
        var deadline = LimitDate(on, other == null ? 14 : ResponseDays(other.Office!));
        CabinetAccord next;
        if (old == null)
        {
            var topic = cmd.Key;
            if (topic is not ("aid" or "requestAid" or "investment" or "energy" or "package" or "defenceAid" or "summit" or
                "mediation" or "protest" or "ultimatum" or "oil" or "gas" or "electricity" or "corridor" or
                "tradeBloc" or "defenceBloc" or "protection" or "liftSanctions") || cmd.Amount is < 1 or > 10 || cmd.Days is not (1 or 6 or 12 or 36) ||
                plan.Accords.Any(x => x.Offered == on && x.Proposer == id) ||
                topic is "summit" or "mediation" && (cmd.Area == null || !_countryIndex.ContainsKey(cmd.Area) ||
                !CivilPartner(world, id, cmd.Area) || cmd.Area == peer || world.PlayerStates.Find(cmd.Area)?.HasExecutive == true ||
                topic == "mediation" && !world.Security!.AtWar(peer, cmd.Area, on)) ||
                topic is "energy" or "oil" or "gas" or "electricity" && EnergyDelivery(world, id, peer, topic) <= 0 ||
                topic == "protection" && (cmd.Days < 6 || cmd.Mode == "secret") ||
                !ValidTerms(world, player, peer, topic, cmd.Terms))
                throw BadInstruction();
            var ask = topic == "requestAid";
            var financial = FinancialAccord(topic) || topic == "requestAid";
            next = new(order.Id, ask ? "aid" : topic, ask ? peer : id, ask ? id : peer, id,
                financial ? cmd.Amount : 1, financial ? cmd.Days : 1, financial && cmd.Mode == "secret", on, deadline,
                Third: topic is "summit" or "mediation" ? cmd.Area : null, OtherMandate: theirs?.Mandate,
                OtherTerm: world.Countries[index].GovernmentTerm, Volume: topic is "energy" or "oil" or "gas" or "electricity" ?
                    EnergyDelivery(world, id, peer, topic) : 0, Terms: cmd.Terms, Region: cmd.Terms?.Region);
            if (topic == "protest") next = next with { Status = "ratifying", Due = LimitDate(on, 7) };
        }
        else next = cmd.Mode switch
        {
            "withdraw" => old with { Status = "cancelled" },
            "decline" => old with { Status = "declined" },
            "accept" => old with { Status = "ratifying", Due = LimitDate(on, 7) },
            "counter" when old.Round < 6 && cmd.Amount is >= 1 and <= 10 && FinancialAccord(old.Kind) &&
                (old.Scale != cmd.Amount || cmd.Terms != null && cmd.Terms != old.Terms) &&
                (cmd.Terms == null || cmd.Terms.Region == old.Terms?.Region && cmd.Terms.Across == old.Terms?.Across &&
                    ValidTerms(world, world.PlayerStates.Find(old.From) ?? player, old.To, old.Kind, cmd.Terms)) =>
                old with { Scale = cmd.Amount, Terms = cmd.Terms ?? old.Terms, Round = old.Round + 1, Proposer = id, Due = deadline, Offered = on },
            _ => throw BadInstruction()
        };
        if (next is { Kind: "ultimatum", Status: "declined" }) world = RelationChange(world, id, peer, -5);
        plan = RecordAccord(plan, old, next, id, on);
        if (theirs != null) world = StorePlan(world, other!, RecordAccord(theirs, old, next, peer, on));
        return (StorePlan(world, player, plan) with { Revision = world.Revision + 1, Events = [] },
            new(order.Id, id, order.Action, on, next.Status, next.Kind, order.Mandate, OpenAccord(next) ? next.Due : null));
    }

    // Only already metered deliveries qualify for the contracted supply premium.
    private double EnergyDelivery(WorldState world, string importer, string exporter, string kind = "energy")
    {
        if (kind != "energy")
        {
            var carrier = kind switch { "oil" => 0, "gas" => 1, "electricity" => 4, _ => -1 };
            return world.Power?.Countries.GetValueOrDefault(importer)?.Purchases
                .Where(x => x.Supplier == exporter && x.Carrier == carrier).Sum(x => Math.Max(0, x.Volume)) ?? 0;
        }
        var importing = OfficeRegions(world, _countryIndex[importer]).ToHashSet();
        var exporting = OfficeRegions(world, _countryIndex[exporter]).ToHashSet();
        var units = 0d;
        for (int i = 0; i < Math.Min(world.EnergyFlows.Length, _energyRoutes.Length); i++)
            if (exporting.Contains(_energyRoutes[i].From) && importing.Contains(_energyRoutes[i].To))
                units += Math.Max(0, world.EnergyFlows[i]);
        return units;
    }

    private static WorldState RelationChange(WorldState world, string a, string b, double points)
    {
        var security = world.Security!;
        var ties = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var key = BilateralDiplomacy.Key(a, b);
        return world with { Security = security with { DiplomaticRelations = ties.SetItem(key, ties.GetValueOrDefault(key).Shift(points)) } };
    }

    private WorldState InvitePartner(WorldState world, PlayerState player)
    {
        var id = player.Id;
        var on = world.Date;
        var plan = player.Office!.Continuity!;
        if (plan.LastContact is { } prior && on.DayNumber - prior.DayNumber < 180 ||
            plan.Accords.Count(OpenAccord) >= 6 || world.Security == null) return world;
        var partner = world.Countries.Where(c => c.Id != id && c.Budget?.GrantCapacity > 0 &&
            world.PlayerStates!.Find(c.Id)?.HasExecutive != true && c.Institutions is not { HasState: false } &&
            !plan.Accords.Any(x => OpenAccord(x) && (x.From == c.Id || x.To == c.Id)))
            .Select(c => (Country: c, Ties: AccessModel.Affinity(_scenario, world, id, c.Id)))
            .Where(x => x.Ties >= 25 && CivilPartner(world, id, x.Country.Id))
            .OrderByDescending(x => x.Ties).FirstOrDefault().Country;
        plan = plan with { LastContact = on };
        if (partner != null)
        {
            var crisis = NeedsRelief(world, id);
            var offer = new CabinetAccord(CabinetId(on, _countryIndex[id], 700), crisis ? "aid" : "investment",
                partner.Id, id, partner.Id, 1, crisis ? 1 : 6, false, on, LimitDate(on, ResponseDays(player.Office!)),
                OtherTerm: partner.GovernmentTerm);
            plan = RecordAccord(plan, null, offer, id, on);
        }
        return StorePlan(world, player, plan);
    }

    private bool NeedsRelief(WorldState world, string id)
    {
        var m = MeasureOffice(world, id);
        return m.Food < .9 || m.Power < .85 || m.Fronts > 0 || m.Cash <= 0 ||
            world.Disasters?.History.Any(h => h.Country == id && h.Date >= world.Date.AddMonths(-3)
                && (h.Damage > .015 || h.Homeless > 10000 || h.WaterLoss > .25)) == true;
    }

    private bool CabinetConsent(WorldState world, PlayerState player, Guid id, string action, string key, int scale, double cost)
    {
        var state = world.Countries[_countryIndex[player.Id]];
        var power = PlayerAuthority.Powers(world, player, state, _scenario).FirstOrDefault(x => x.Id == action);
        if (power is not { Obstacle: null } || state.Assembly?.Caretaker == true) return false;
        var vote = new OfficialMotion(id, player.Office!.Leader.Mandate, action, key, null, scale, false,
            world.Date, world.Date, "filed", power.Authority, action == "treaty" ? "foreign" : "finance", cost);
        return PlayerAuthority.Decide(player, state, vote).Approved;
    }

    private WorldState ReviewAccords(WorldState world, string id)
    {
        var on = world.Date;
        var player = world.PlayerStates!.Find(id)!;
        foreach (var a in player.Office!.Continuity!.Accords.Where(OpenAccord))
        {
            player = world.PlayerStates!.Find(id)!;
            var plan = player.Office!.Continuity!;
            var peer = a.From == id ? a.To : a.From;
            var other = world.PlayerStates.Find(peer) is { InOffice: true, HasExecutive: true } p ? p : null;
            var partnerPlan = other?.Office?.Continuity;
            var matched = other != null && partnerPlan != null && partnerPlan.Accords.Contains(a) &&
                CurrentPlan(other, world.Countries[_countryIndex[peer]], partnerPlan);
            if (a.Status == "active" && !player.Obligations.IsDefaultOrEmpty && player.Obligations.Contains(a)) continue;
            var valid = (other == null ? a.OtherMandate == null && a.OtherTerm == world.Countries[_countryIndex[peer]].GovernmentTerm : matched)
                && (a.Kind == "liftSanctions" ? !world.Security!.AtWar(id, peer, on) : CivilPartner(world, id, peer));
            var auto = a.Status == "pending" && a.To == id && a.Proposer == peer && a.Kind == "aid" &&
                !a.Secret && plan.ReceiveRelief && plan.Scheme.Ministries.Any(m => m.Area == "foreign" && m.Mode == "auto") &&
                NeedsRelief(world, id);
            if (valid && !auto && a.Due > on)
            {
                if (a.Kind == "investment" && a.Status == "pending") world = ScreenInvestment(world, player, other, a);
                continue;
            }
            var next = a;
            if (!valid) next = a with { Status = "cancelled" };
            else if (a.Status == "pending")
            {
                if (auto && a.Due > on) next = a with { Status = "ratifying", Due = LimitDate(on, 7) };
                else if (other != null || a.Proposer != id) next = a with { Status = "expired" };
                else
                {
                    var interest = AccessModel.Affinity(_scenario, world, id, peer) + .25 * (player.Office.Leader.Standing - 50) +
                        ReliabilityOf(player);
                    var willing = a.Kind switch
                    {
                        "aid" when a.To == id => interest >= 25 + 2 * a.Scale && NeedsRelief(world, id),
                        "aid" => interest > -40,
                        "ultimatum" => interest >= 55,
                        "mediation" or "summit" => interest >= 0 && AccessModel.Affinity(_scenario, world, id, a.Third!) >= 0,
                        "defenceAid" => interest >= 30,
                        "energy" or "oil" or "gas" or "electricity" => interest >= -10,
                        "liftSanctions" => interest >= -35,
                        "defenceBloc" or "protection" => interest >= 40 && world.Security!.Defense.Any(d => d.CountryId == peer && d.Readiness > 30),
                        _ => interest >= 10 + a.Scale
                    };
                    next = willing ? a with { Status = "ratifying", Due = LimitDate(on, 7) } :
                        FinancialAccord(a.Kind) && a.Scale > 1 && a.Round < 6 && interest >= 10 ? a with
                        {
                            Proposer = peer,
                            Scale = a.Scale / 2,
                            Round = a.Round + 1,
                            Offered = on,
                            Due = LimitDate(on, ResponseDays(player.Office!))
                        } :
                        a with { Status = "declined" };
                }
            }
            else
            {
                var money = FinancialAccord(a.Kind);
                bool Approves(PlayerState side) =>
                    CabinetConsent(world, side, a.Id, "treaty", side.Id == a.From ? a.To : a.From, a.Scale, 0) &&
                    (!money || side.Id != a.From && a.Kind is not ("investment" or "package" or "corridor") ||
                    CabinetConsent(world, side, a.Id, "budget", "Economy", a.Scale,
                        OutputOf(world.Countries[_countryIndex[side.Id]]) * a.Scale / 1000));
                if (a.Status == "ratifying" && (a.Kind == "protest" ? !Approves(id == a.From ? player : other!) :
                    !Approves(player) || other != null && !Approves(other)))
                    next = a with { Status = "rejected" };
                else if (a.Kind is "tradeBloc" or "defenceBloc" or "liftSanctions")
                {
                    (world, next) = RatifyCharter(world, a);
                    if (next.SignedOn != null)
                    {
                        world = SettleObligation(world, a, next);
                        continue;
                    }
                }
                else if (!money)
                {
                    next = a with { Status = "fulfilled" };
                    if (a.Third is { } third)
                    {
                        var security = world.Security!;
                        if (world.PlayerStates.Find(third)?.HasExecutive == true || !CivilPartner(world, a.From, third) ||
                            AccessModel.Affinity(_scenario, world, a.From, third) < 0)
                            next = a with { Status = "declined" };
                        else if (a.Kind == "mediation")
                        {
                            var war = security.Disputes.FirstOrDefault(x => x.WarSince != null && x.PeaceOn == null &&
                                (x.SideA == third && x.SideB == a.To || x.SideB == third && x.SideA == a.To));
                            if (war == null) next = a with { Status = "cancelled" };
                            else world = world with
                            {
                                Security = security with
                                {
                                    Disputes = security.Disputes.Replace(war,
                                war with { MediationOfferedOn = on, LastConsultation = on })
                                }
                            };
                        }
                        else world = RelationChange(RelationChange(world, a.From, third, 2), a.To, third, 2);
                    }
                }
                else
                {
                    (world, next) = DeliverAccord(world, a);
                    if (next.SignedOn != null)
                    {
                        world = SettleObligation(world, a, next);
                        continue;
                    }
                }
            }
            if (a.Kind == "ultimatum" && next.Status is "declined" or "expired")
                world = RelationChange(world, id, peer, -5);
            if (next.Status is "fulfilled" or "breached")
                world = RelationChange(world, id, peer, next.Status == "breached" ? -5 : a.Kind == "protest" ? -4 : 3);
            // Outstanding promises are public only on completion or breach.
            // A scandal can reveal a private agreement, never its correspondence.
            var exposed = a.Secret && !a.Disclosed && next.Status is "breached" or "fulfilled" or "active" &&
                Exposed(world, next);
            if (exposed) next = next with { Disclosed = true };
            if (exposed || next.Status is "fulfilled" or "breached" && (!a.Secret || a.Disclosed))
            {
                var notice = new WorldEvent($"accord/{a.Id:N}/{on.DayNumber}", "diplomatic_agreement", on, a.From, null,
                    exposed ? "Odhalení utajené dohody" : next.Status == "breached" ? "Nesplněný závazek" :
                    a.Kind == "protest" ? "Diplomatický protest" : "Splnění dohody",
                    $"{a.From} · {a.To}", null, PartnerCountryId: a.To);
                world = world with { Events = world.Events.Add(notice) };
            }
            void Record(PlayerState state, CabinetPlan current)
            {
                var changed = RecordAccord(current, a, next, state.Id, on);
                var leader = state.Office!.Leader;
                var reputation = (exposed ? -4 : 0) + (next.Status == "breached" && (next.Fault == state.Id || next.Fault == "both") ? -3 :
                    next.Status == "fulfilled" && a.Kind != "protest" ? 1 : 0);
                world = ReplaceState(world, state with
                {
                    Office = state.Office with
                    {
                        Continuity = changed,
                        Leader = leader with { Standing = Math.Clamp(leader.Standing + reputation, 0, 100) }
                    }
                });
            }
            Record(player, plan);
            if (matched) Record(other!, partnerPlan!);
        }
        return world;
    }

    private bool Exposed(WorldState world, CabinetAccord a)
    {
        double Risk(string party, string peer)
        {
            var power = world.Countries[_countryIndex[party]].Politics?.Power;
            var office = world.PlayerStates?.Find(party)?.Office;
            var services = world.Security?.Intelligence;
            var counter = world.Countries[_countryIndex[party]].Bureau?.Skills?.Counter ?? services?.FirstOrDefault(s => s.CountryId == party)?.Quality ?? 0;
            var intelligence = world.Countries[_countryIndex[peer]].Bureau?.Skills?.Foreign ?? services?.FirstOrDefault(s => s.CountryId == peer)?.Quality ?? 0;
            return .005 + (power?.Corruption ?? 0) * .0004 + (100 - (power?.MediaControl ?? 50)) * .00025 +
                (intelligence - counter) * .0003 - (office?.IntelligenceStaff ?? 0) * .0005 +
                (office?.Continuity?.Politics.Leak is { } leak && world.Date.DayNumber - leak.DayNumber < 180 ? .15 : 0);
        }
        var risk = Math.Max(Risk(a.From, a.To), Risk(a.To, a.From)) + (a.Status == "breached" ? .2 : 0);
        return RandomEventCalendar.Sample(_scenario.EventSeed, world.Date, "accord/disclosure", a.Id.ToString("N")) <
            Math.Clamp(risk, .001, .8);
    }

    private (WorldState World, CabinetAccord Accord) DeliverAccord(WorldState world, CabinetAccord a)
    {
        var on = world.Date;
        var from = _countryIndex[a.From];
        var to = _countryIndex[a.To];
        var payer = world.Countries[from];
        var beneficiary = world.Countries[to];
        var fx = world.Currencies[_countryCurrencies[from]].UnitsPerDollar;
        var fxTo = world.Currencies[_countryCurrencies[to]].UnitsPerDollar;
        var supply = a.Kind is "energy" or "oil" or "gas" or "electricity";
        var units = supply ? EnergyDelivery(world, a.From, a.To, a.Kind) : 0;
        var share = a.Kind switch
        {
            "investment" => 1,
            "package" => a.Terms?.Clause switch { "production" => .75, "relief" => .25, _ => .5 },
            "corridor" => .5,
            _ => 0
        };
        var next = LimitDate(on, 31);
        var target = share == 0 ? -1 : OfficeRegions(world, to).Where(i => world.Regions[i].Accounts != null &&
            (a.Region == null || world.Regions[i].Id == a.Region)).OrderBy(i => world.Regions[i].Employment).FirstOrDefault(-1);
        if (a.SignedOn == null) a = a with
        {
            SignedOn = on,
            Principal = Math.Min(OutputOf(payer) / fx, OutputOf(beneficiary) / fxTo) * a.Scale / 1000,
            Volume = a.Volume > 0 ? a.Volume : units,
            Region = target < 0 ? a.Region : world.Regions[target].Id
        };
        var usd = a.Principal * (!supply ? 1 : a.Volume > 0 ? Math.Min(1, units / a.Volume) : 0);
        var cost = usd * fx;
        var local = usd * fxTo;
        double Cash(CountryState c) => world.PlayerStates!.Find(c.Id)?.Office is { } office ?
            FreeCash(c, office) : c.Budget?.GrantCapacity ?? 0;
        if (a.Kind == "corridor" && !Crossing(world, a.From, a.To, a.Terms))
            return (world, a with { Status = "cancelled" });
        if (a.Kind == "aid" && !NeedsRelief(world, a.To) || a.Kind == "defenceAid" &&
            !world.Security!.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null && (d.SideA == a.To || d.SideB == a.To)))
            return (world, a with { Status = a.Delivered > 0 ? "fulfilled" : "cancelled" });
        var buyer = payer.Budget == null || payer.PublicAccounts?.Law.Status == "Shutdown" ||
            !double.IsFinite(usd) || a.Principal <= 0 || Cash(payer) < cost;
        var seller = beneficiary.Budget == null || share > 0 &&
            (target < 0 || Cash(beneficiary) < local * share || beneficiary.PublicAccounts?.Law.Status == "Shutdown") ||
            supply && (units <= 0 || units < a.Volume * (a.Terms?.Minimum ?? 0) / 100);
        if (buyer || seller)
        {
            var b = a.BuyerMisses + (buyer ? 1 : 0);
            var s = a.SellerMisses + (seller ? 1 : 0);
            a = a with
            {
                Status = Math.Max(b, s) >= 3 ? "breached" : "active",
                Missed = a.Missed + 1,
                Due = next,
                BuyerMisses = b,
                SellerMisses = s,
                Fault = buyer && seller ? "both" : buyer ? a.From : a.To
            };
            if (buyer || !supply || units <= 0 || beneficiary.Budget == null) return (world, a);
        }
        payer = payer.PayGrant(cost);
        beneficiary = TransferCash(beneficiary, local);
        if (share > 0)
        {
            var investment = 2 * local * share;
            beneficiary = BookInvestment(beneficiary, investment);
            if (a.Kind == "corridor")
            {
                var home = _regionIndex[a.Terms!.Across!];
                world = ImproveLink(world, home, investment * .5 * fx / fxTo);
                world = ImproveLink(world, target, investment * .5);
            }
            else world = CapitalGrant(world, target, investment);
        }
        world = world with { Countries = world.Countries.SetItem(from, payer).SetItem(to, beneficiary) };
        return (world, a with
        {
            Status = seller ? a.Status : a.Delivered + 1 >= a.Months ? "fulfilled" : "active",
            Supplied = a.Supplied + units,
            Due = next,
            Delivered = a.Delivered + (seller ? 0 : 1),
            PaidUsd = a.PaidUsd + usd
        });
    }
}
