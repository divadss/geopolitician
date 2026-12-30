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
        if (peer == null || !_countryIndex.TryGetValue(peer, out var index) || !CivilPartner(world, id, peer) ||
            world.Countries[index].Institutions is { HasState: false } || world.Countries[_countryIndex[id]].Assembly?.Caretaker == true)
            throw BadInstruction();
        var other = world.PlayerStates!.Find(peer) is { InOffice: true, HasExecutive: true } p ? p : null;
        var theirs = other == null ? null : InstructionsFor(world, other, world.Countries[index]);
        if (old != null && (theirs != null ? !theirs.Accords.Contains(old) : old.OtherMandate != null))
            throw BadInstruction();
        var deadline = LimitDate(on, other == null ? 14 : ResponseDays(other.Office!));
        CabinetAccord next;
        if (old == null)
        {
            var topic = cmd.Key;
            if (topic is not ("aid" or "requestAid" or "investment" or "energy" or "package" or "defenceAid" or "summit" or
                "mediation" or "protest" or "ultimatum") || cmd.Amount is < 1 or > 10 || cmd.Days is not (1 or 6 or 12 or 36) ||
                plan.Accords.Any(x => x.Offered == on && x.Proposer == id) ||
                topic is "summit" or "mediation" && (cmd.Area == null || !_countryIndex.ContainsKey(cmd.Area) ||
                !CivilPartner(world, id, cmd.Area) || cmd.Area == peer || world.PlayerStates.Find(cmd.Area)?.HasExecutive == true ||
                topic == "mediation" && !world.Security!.AtWar(peer, cmd.Area, on)) ||
                topic == "energy" && EnergyDelivery(world, id, peer) <= 0)
                throw BadInstruction();
            var ask = topic == "requestAid";
            var financial = topic is "aid" or "requestAid" or "investment" or "energy" or "package" or "defenceAid";
            next = new(order.Id, ask ? "aid" : topic, ask ? peer : id, ask ? id : peer, id,
                financial ? cmd.Amount : 1, financial ? cmd.Days : 1, financial && cmd.Mode == "secret", on, deadline,
                Third: topic is "summit" or "mediation" ? cmd.Area : null, OtherMandate: theirs?.Mandate,
                OtherTerm: world.Countries[index].GovernmentTerm);
            if (topic == "protest") next = next with { Status = "ratifying", Due = LimitDate(on, 7) };
        }
        else next = cmd.Mode switch
        {
            "withdraw" => old with { Status = old.Status == "active" ? "breached" : "cancelled" },
            "decline" => old with { Status = "declined" },
            "accept" => old with { Status = "ratifying", Due = LimitDate(on, 7) },
            "counter" when old.Round < 6 && cmd.Amount is >= 1 and <= 10 && old.Scale != cmd.Amount &&
                old.Kind is not ("summit" or "mediation" or "ultimatum") =>
                old with { Scale = cmd.Amount, Round = old.Round + 1, Proposer = id, Due = deadline, Offered = on },
            _ => throw BadInstruction()
        };
        if (next.Status == "breached")
        {
            world = RelationChange(world, id, peer, -5);
            var leader = player.Office!.Leader;
            player = player with { Office = player.Office with { Leader = leader with { Standing = Math.Max(0, leader.Standing - 3) } } };
        }
        else if (next is { Kind: "ultimatum", Status: "declined" }) world = RelationChange(world, id, peer, -5);
        plan = RecordAccord(plan, old, next, id, on);
        if (theirs != null) world = StorePlan(world, other!, RecordAccord(theirs, old, next, peer, on));
        return (StorePlan(world, player, plan) with { Revision = world.Revision + 1, Events = [] },
            new(order.Id, id, order.Action, on, next.Status, next.Kind, order.Mandate, OpenAccord(next) ? next.Due : null));
    }

    // Only already metered deliveries qualify for the contracted supply premium.
    private double EnergyDelivery(WorldState world, string importer, string exporter)
    {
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
                partner.Id, id, partner.Id, 1, crisis ? 1 : 6, false, on, LimitDate(on, plan.Scheme.Responses),
                OtherTerm: partner.GovernmentTerm);
            plan = RecordAccord(plan, null, offer, id, on);
        }
        return StorePlan(world, player, plan);
    }

    private bool NeedsRelief(WorldState world, string id)
    {
        var m = MeasureOffice(world, id);
        return m.Food < .9 || m.Power < .85 || m.Fronts > 0 || m.Cash <= 0;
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
            var valid = (other == null ? a.OtherMandate == null && a.OtherTerm == world.Countries[_countryIndex[peer]].GovernmentTerm : matched)
                && CivilPartner(world, id, peer);
            var auto = a.Status == "pending" && a.To == id && a.Proposer == peer && a.Kind == "aid" &&
                !a.Secret && plan.ReceiveRelief && plan.Scheme.Ministries.Any(m => m.Area == "foreign" && m.Mode == "auto") &&
                NeedsRelief(world, id);
            if (valid && !auto && a.Due > on) continue;
            var next = a;
            if (!valid) next = a with { Status = "cancelled" };
            else if (a.Status == "pending")
            {
                if (auto && a.Due > on) next = a with { Status = "ratifying", Due = LimitDate(on, 7) };
                else if (other != null || a.Proposer != id) next = a with { Status = "expired" };
                else
                {
                    var interest = AccessModel.Affinity(_scenario, world, id, peer) + .25 * (player.Office.Leader.Standing - 50);
                    var willing = a.Kind switch
                    {
                        "aid" when a.To == id => interest >= 25 + 2 * a.Scale && NeedsRelief(world, id),
                        "aid" => interest > -40,
                        "ultimatum" => interest >= 55,
                        "mediation" or "summit" => interest >= 0 && AccessModel.Affinity(_scenario, world, id, a.Third!) >= 0,
                        "defenceAid" => interest >= 30,
                        "energy" => interest >= -10,
                        _ => interest >= 10 + a.Scale
                    };
                    next = willing ? a with { Status = "ratifying", Due = LimitDate(on, 7) } :
                        a.Scale > 1 && a.Round < 6 && interest >= 10 ? a with
                        {
                            Proposer = peer,
                            Scale = a.Scale / 2,
                            Round = a.Round + 1,
                            Offered = on,
                            Due = LimitDate(on, plan.Scheme.Responses)
                        } :
                        a with { Status = "declined" };
                }
            }
            else
            {
                var money = a.Kind is "aid" or "energy" or "investment" or "package" or "defenceAid";
                bool Approves(PlayerState side) =>
                    CabinetConsent(world, side, a.Id, "treaty", side.Id == a.From ? a.To : a.From, a.Scale, 0) &&
                    (!money || side.Id != a.From && a.Kind is not ("investment" or "package") ||
                    CabinetConsent(world, side, a.Id, "budget", "Economy", a.Scale,
                        OutputOf(world.Countries[_countryIndex[side.Id]]) * a.Scale / 1000));
                if (a.Status == "ratifying" && (a.Kind == "protest" ? !Approves(id == a.From ? player : other!) :
                    !Approves(player) || other != null && !Approves(other)))
                    next = a with { Status = "rejected" };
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
                else (world, next) = DeliverAccord(world, a);
            }
            if (a.Kind == "ultimatum" && next.Status is "declined" or "expired")
                world = RelationChange(world, id, peer, -5);
            if (next.Status is "fulfilled" or "breached")
                world = RelationChange(world, id, peer, next.Status == "breached" ? -5 : a.Kind == "protest" ? -4 : 3);
            // Outstanding promises are public only on completion or breach.
            // A scandal can reveal a private agreement, never its correspondence.
            var exposed = a.Secret && (next.Status == "breached" ||
                next.Status == "fulfilled" && world.Countries[_countryIndex[a.From]].Politics?.Power.Corruption >= 65);
            if (next.Status is "fulfilled" or "breached" && (!a.Secret || exposed))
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
                var reputation = (exposed ? -4 : 0) + (next.Status == "breached" && a.From == state.Id ? -3 :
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

    private (WorldState World, CabinetAccord Accord) DeliverAccord(WorldState world, CabinetAccord a)
    {
        var on = world.Date;
        var from = _countryIndex[a.From];
        var to = _countryIndex[a.To];
        var payer = world.Countries[from];
        var beneficiary = world.Countries[to];
        var fx = world.Currencies[_countryCurrencies[from]].UnitsPerDollar;
        var fxTo = world.Currencies[_countryCurrencies[to]].UnitsPerDollar;
        var usd = Math.Min(OutputOf(payer) / fx, OutputOf(beneficiary) / fxTo) * a.Scale / 1000;
        var cost = usd * fx;
        var local = usd * fxTo;
        var share = a.Kind == "investment" ? 1 : a.Kind == "package" ? .5 : 0;
        var next = LimitDate(on, 31);
        var target = OfficeRegions(world, to).Where(i => world.Regions[i].Accounts != null)
            .OrderBy(i => world.Regions[i].Employment).FirstOrDefault(-1);
        double Cash(CountryState c) => world.PlayerStates!.Find(c.Id)?.Office is { } office ?
            FreeCash(c, office) : c.Budget?.GrantCapacity ?? 0;
        if (a.Kind == "aid" && !NeedsRelief(world, a.To) || a.Kind == "defenceAid" &&
            !world.Security!.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null && (d.SideA == a.To || d.SideB == a.To)))
            return (world, a with { Status = a.Delivered > 0 ? "fulfilled" : "cancelled" });
        if (beneficiary.Budget == null || payer.Budget == null || payer.PublicAccounts?.Law.Status == "Shutdown" ||
            !double.IsFinite(usd) || usd <= 0 || Cash(payer) < cost ||
            share > 0 && (target < 0 || Cash(beneficiary) < local * share || beneficiary.PublicAccounts?.Law.Status == "Shutdown") ||
            a.Kind == "energy" && EnergyDelivery(world, a.From, a.To) <= 0)
            return (world, a with { Status = a.Missed >= 2 ? "breached" : "active", Missed = a.Missed + 1, Due = next });
        payer = payer.PayGrant(cost);
        beneficiary = TransferCash(beneficiary, local);
        if (share > 0)
        {
            var investment = 2 * local * share;
            beneficiary = BookInvestment(beneficiary, investment);
            world = CapitalGrant(world, target, investment);
        }
        world = world with { Countries = world.Countries.SetItem(from, payer).SetItem(to, beneficiary) };
        return (world, a with
        {
            Status = a.Delivered + 1 >= a.Months ? "fulfilled" : "active",
            Due = next,
            Delivered = a.Delivered + 1,
            PaidUsd = a.PaidUsd + usd
        });
    }
}
