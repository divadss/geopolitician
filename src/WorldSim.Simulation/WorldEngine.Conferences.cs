using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool Ongoing(JointConference item) => item.Status is "pending" or "active" or "ratifying";
    private static ImmutableArray<JointConference> Meetings(PlayerState member) =>
        member.Conferences.IsDefault ? [] : member.Conferences;

    private static WorldState PublishConference(WorldState world, JointConference meeting)
    {
        foreach (var id in meeting.Members)
        {
            if (world.PlayerStates!.Find(id) is not { } member) continue;
            var list = Meetings(member).RemoveAll(c => c.Id == meeting.Id);
            if (list.Length >= 36 && list.FirstOrDefault(c => !Ongoing(c)) is { } oldest) list = list.Remove(oldest);
            world = ReplaceState(world, member with { Conferences = list.Add(meeting) });
        }
        return world;
    }

    private (WorldState World, StateReceipt Receipt) ConferenceOrder(WorldState world, PlayerState player, PlayerOrder order, CabinetPlan plan)
    {
        var cmd = order.Cabinet!;
        var on = world.Date;
        var id = player.Id;
        if (world.Countries[_countryIndex[id]].Assembly?.Caretaker == true || on.Year >= 9999) throw BadInstruction();
        JointConference item;
        if (cmd.Kind == "ballot")
        {
            var proposal = Meetings(player).FirstOrDefault(c => c.Id == cmd.Item && c.Status == "pending" &&
                c.Due > on && !c.Votes.Contains(id)) ?? throw BadInstruction();
            if (cmd.Mode is not ("yes" or "no"))
                throw BadInstruction();
            item = cmd.Mode == "no" ? proposal with { Status = "declined" } :
                proposal with { Votes = proposal.Votes.Add(id) };
        }
        else
        {
            var members = (cmd.Message ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Prepend(id).Distinct(StringComparer.Ordinal).ToImmutableArray();
            if (members.Length is < 2 or > 20 || members.Any(x => !_countryIndex.ContainsKey(x) ||
                world.PlayerStates!.Find(x) is not { InOffice: true, HasExecutive: true } side ||
                Meetings(side).Count(Ongoing) >= 12 || Meetings(side).Any(c => c.Id == order.Id))) throw BadInstruction();
            if (members.Any(x => world.Countries[_countryIndex[x]].Assembly?.Caretaker == true)) throw BadInstruction();
            var window = members.Max(x => ResponseDays(world.PlayerStates!.Find(x)!.Office!));
            item = new(order.Id, cmd.Key ?? "", id, members, cmd.Partner, cmd.Amount, cmd.Threshold,
                cmd.Days, on, LimitDate(on, window), [id], Parent: cmd.Item, Condition: cmd.Mode, Region: cmd.Area, Treaty: cmd.Group);
            if (!ValidConference(world, item)) throw BadInstruction();
        }
        if (item.Votes.Length == item.Members.Length) item = item with { Status = "ratifying", Due = LimitDate(on, 7) };
        world = PublishConference(world, item);
        return (world with { Revision = world.Revision + 1, Events = [] },
            new(order.Id, id, order.Action, on, item.Status, item.Kind, order.Mandate));
    }

    private static bool FundedConference(string kind) => kind is "aid" or "defenceAid" or "works" or "research" or "contributions" or "rebuild";
    private static JointConference? OriginalMeeting(WorldState world, JointConference item) =>
        Meetings(world.PlayerStates!.Find(item.Sponsor)!).FirstOrDefault(m => m.Id == item.Parent && m.Status == "active");

    private bool ValidConference(WorldState world, JointConference item)
    {
        if (item.Amount is < 0 or > 20 || item.Months is < 0 or > 12 || item.Rate is < 0 or > 2500 ||
            item.Condition is not (null or "withdrawal" or "peace") || item.Treaty?.Length > 160 ||
            item.Members.Any(x => !_countryIndex.ContainsKey(x) || world.PlayerStates!.Find(x) is not
            { InOffice: true, HasExecutive: true, Diplomacy: not null } || world.Countries[_countryIndex[x]].Institutions?.HasState != true))
            return false;
        var target = item.Target;
        var members = item.Members;
        var security = world.Security!;
        bool signatory = target != null && members.Contains(target);
        if (item.Condition == "withdrawal" && (!signatory || item.Kind != "lift") ||
            item.Condition == "peace" && (!signatory || !FundedConference(item.Kind))) return false;
        if (item.Parent != null && (OriginalMeeting(world, item) is not { } prev ||
            !members.ToHashSet().SetEquals(prev.Members) || prev.Sponsor != item.Sponsor || prev.Target != target ||
            prev.Kind != item.Kind || !(FundedConference(prev.Kind) || prev.Kind == "loan") ||
            prev.Kind == "loan" && prev.Amount != item.Amount)) return false;
        if (item.Kind is "alliance" or "contributions")
        {
            var pact = security.DefensePacts?.FirstOrDefault(p => p.DissolvedOn == null && p.Id == item.Treaty);
            if (pact == null || !members.ToHashSet().SetEquals(pact.Members)) return false;
        }
        if (FundedConference(item.Kind) || item.Kind == "loan")
        {
            if (!signatory || item.Amount == 0 || item.Months == 0 ||
                members.Any(x => world.Countries[_countryIndex[x]].Budget == null ||
                    x != target && (world.PlayerStates!.Find(x)!.Diplomacy!.Active("sanctions", target!, world.Date) ||
                    world.PlayerStates!.Find(target!)!.Diplomacy!.Active("sanctions", x, world.Date)))) return false;
            if (item.Kind == "loan")
                return members.Length == 2 && target != item.Sponsor && world.Countries[_countryIndex[target!]].EconomyReport != null &&
                    world.PlayerStates!.Find(target!)!.Diplomacy!.Treaties.Any(t => t.Kind == "loan" && t.Partner == item.Sponsor &&
                        t.Credit?.Outstanding > 0) == (item.Parent != null);
            if (item.Kind is "works" or "research") return OfficeRegions(world, _countryIndex[target!]).Any(i =>
                world.Regions[i].Accounts != null && (item.Region == null || world.Regions[i].Id == item.Region));
            return item.Kind != "rebuild" || item.Condition == "peace";
        }
        return item.Kind switch
        {
            "resolution" => target == null || _countryIndex.ContainsKey(target),
            "alliance" => true,
            "sanctions" => !signatory && target != null && _countryIndex.ContainsKey(target) && item.Months > 0,
            "lift" => signatory,
            "peace" => security.Disputes.Any(w => w.Id == item.Treaty && w.Involves(item.Sponsor, world.Date) &&
                TruceAvailable(world, w) && world.Countries.Where(c => w.Involves(c.Id, world.Date)).Select(c => c.Id)
                    .ToHashSet().SetEquals(members)),
            _ => false
        };
    }

    private bool CannotContribute(WorldState world, JointConference meeting, string from)
    {
        if (from == meeting.Target) return false;
        var payer = world.Countries[_countryIndex[from]];
        return world.PlayerStates!.Find(from)?.Office is not { } office || payer.Budget == null ||
            payer.PublicAccounts?.Law.Status == "Shutdown" || FreeCash(payer, office) < OutputOf(payer) * meeting.Amount / 1000;
    }

    private WorldState ReviewConferences(WorldState world)
    {
        var on = world.Date;
        foreach (var sponsor in world.PlayerStates!.States)
        {
            foreach (var candidate in Meetings(sponsor))
            {
                if (candidate.Sponsor != sponsor.Id || !Ongoing(candidate) || candidate.Due > on) continue;
                var item = Meetings(world.PlayerStates!.Find(sponsor.Id)!).First(x => x.Id == candidate.Id);
                if (!Ongoing(item)) continue;
                if (item.Status == "pending") item = item with { Status = "expired" };
                else if (item.Status == "ratifying")
                {
                    bool Approves(string id)
                    {
                        var side = world.PlayerStates!.Find(id)!;
                        var peer = item.Members.First(x => x != id);
                        if (!CabinetConsent(world, side, item.Id, item.Kind == "peace" ? "peace" : "treaty",
                            item.Kind == "peace" ? item.Treaty! : peer, item.Amount, 0)) return false;
                        return id == item.Target || !(FundedConference(item.Kind) || item.Kind == "loan") ||
                            CabinetConsent(world, side, item.Id, "budget", "Economy", item.Amount,
                                OutputOf(world.Countries[_countryIndex[id]]) * item.Amount / 1000);
                    }
                    if (!ValidConference(world, item) || !item.Members.All(Approves)) item = item with { Status = "rejected" };
                    else if ((FundedConference(item.Kind) || item.Kind == "loan" && item.Parent == null) &&
                        item.Members.Any(x => CannotContribute(world, item, x)))
                        item = item with { Status = "unfunded" };
                    else item = item with { Status = "active" };
                }
                if (item.Status == "active")
                {
                    var before = world;
                    var parent = item.Stage == 0 ? OriginalMeeting(world, item) : null;
                    (world, item) = PerformConference(world, item);
                    if (parent != null && item.Stage > 0)
                        world = PublishConference(world, parent with { Status = "amended" });
                    else if (parent != null && item.Status == "active")
                    {
                        world = before;
                        item = item with { Status = "rejected" };
                    }
                }
                world = PublishConference(world, item);
                if (item.Status is not ("fulfilled" or "breached") ||
                    !FundedConference(item.Kind) && item.Kind is not ("loan" or "peace")) continue;
                foreach (var id in item.Members)
                {
                    // Only the party responsible for performance earns or loses trust.
                    if (item.Kind == "loan" ? id != item.Target : id == item.Target) continue;
                    if (item.Status == "breached" && item.Kind != "loan" && !CannotContribute(world, item, id)) continue;
                    var side = world.PlayerStates!.Find(id)!;
                    var history = side.Reliability.IsDefault ? ImmutableArray<DiplomaticRecord>.Empty : side.Reliability;
                    if (history.Length >= 36) history = history.RemoveAt(0);
                    var score = item.Status == "fulfilled" ? 1 : -2;
                    world = ReplaceState(world, side with
                    {
                        Reliability = history.Add(new(on,
                            item.Kind == "loan" ? item.Sponsor : item.Target ?? item.Members.First(x => x != id),
                            item.Kind, item.Status, score))
                    });
                }
            }
        }
        return world;
    }

    private (WorldState, JointConference) PerformConference(WorldState world, JointConference item)
    {
        var on = world.Date;
        var security = world.Security!;
        var target = item.Target!;
        var done = item with { Status = "fulfilled", Stage = item.Stage + 1 };
        var next = item with { Due = LimitDate(on, 30) };
        var missed = next with { Misses = item.Misses + 1, Status = item.Misses >= 2 ? "breached" : "active" };
        if (item.Members.Any(x => !_countryIndex.ContainsKey(x) || world.PlayerStates!.Find(x)?.Diplomacy == null))
            return (world, item with { Status = "cancelled" });
        if (item.Condition == "withdrawal" && security.Occupations?.Any(o => o.Controller == target &&
            item.Members.Contains(o.Sovereign) && o.WithdrawalOn == null && o.CessionOn == null) == true ||
            item.Condition == "peace" && security.Disputes.Any(w => w.Involves(target, on)))
            return (world, on.DayNumber - item.On.DayNumber > 1825 ? item with { Status = "expired" } : next);
        if (item.Kind == "peace")
        {
            var war = security.Disputes.First(w => w.Id == item.Treaty);
            try
            {
                var proposal = CabinetId(on, _countryIndex[item.Sponsor], 1800 + security.Disputes.IndexOf(war));
                var first = NegotiateCeasefire(world, new(proposal, "ceasefire-propose", null,
                    Ceasefire: new(war.SideA, war.Id, world.Revision, 30)));
                var both = NegotiateCeasefire(first, new(item.Id, "ceasefire-accept", null,
                    Ceasefire: new(war.SideB, war.Id, first.Revision, OfferId: proposal)));
                return (world with { Security = both.Security, Events = world.Events.AddRange(first.Events).AddRange(both.Events) }, done);
            }
            catch (InvalidOperationException) { return (world, item with { Status = "cancelled" }); }
        }
        if (item.Kind == "alliance")
        {
            var pacts = security.DefensePacts!.Value;
            var pact = pacts.First(p => p.Id == item.Treaty);
            return (world with
            {
                Security = security with
                {
                    DefensePacts = pacts.Replace(pact, pact with
                    { Credibility = Math.Min(100, pact.Credibility + 2) })
                }
            }, done);
        }
        if (item.Kind is "lift" or "sanctions")
        {
            foreach (var id in item.Members.Where(x => x != target))
            {
                var owner = world.PlayerStates!.Find(id)!;
                var office = owner.Diplomacy!;
                if (item.Kind == "lift") world = LiftMeasures(world, owner, target);
                else if (!office.Active("sanctions", target, on))
                {
                    owner = owner with
                    {
                        Diplomacy = office with
                        {
                            Treaties = office.Treaties.Add(
                        new("sanctions", target, on, LimitDate(on, item.Months * 30)))
                        }
                    };
                    world = ReviewRelations(ReplaceState(world, owner), owner);
                }
            }
            return (world, done);
        }
        if (item.Kind == "resolution") return (world, done);
        var to = _countryIndex[target];
        var beneficiary = world.Countries[to];
        if (beneficiary.Budget == null || beneficiary.Institutions?.HasState != true)
            return (world, item with { Status = "cancelled" });
        var exchange = world.Currencies[_countryCurrencies[to]].UnitsPerDollar;
        if (item.Kind == "loan")
        {
            var borrower = world.PlayerStates!.Find(target)!;
            var office = borrower.Diplomacy!;
            var agreement = item.Stage > 0 ? item.Id : item.Parent;
            var loan = agreement == null ? null : office.Treaties.LastOrDefault(t => t.Kind == "loan" &&
                t.Partner == item.Sponsor && t.Pact == agreement.Value.ToString("N"));
            if (item.Stage > 0)
            {
                if (loan?.Credit is not { } credit) return (world, item with { Status = "cancelled" });
                return (world, next with
                {
                    Status = credit.Overdue || credit.Relief > 0 ? "breached" :
                    credit.Outstanding <= 0 ? "fulfilled" : "active",
                    Principal = credit.Outstanding,
                    Paid = credit.Interest + credit.Repaid
                });
            }
            if (on.Year >= 9999) return (world, item with { Status = "cancelled" });
            var date = new DateOnly(on.Year, on.Month, 1).AddMonths(item.Months);
            var schedule = beneficiary.Maturities;
            var lender = _countryIndex[item.Sponsor];
            var payer = world.Countries[lender];
            var cost = OutputOf(payer) * item.Amount / 1000;
            var usd = cost / world.Currencies[_countryCurrencies[lender]].UnitsPerDollar;
            var principal = usd * exchange;
            if (item.Parent != null)
            {
                if (loan?.Credit is not { Outstanding: > 0 } claim || schedule == null || loan.Expires == null)
                    return (world, item with { Status = "rejected" });
                var slot = Math.Clamp((loan.Expires.Value.Year - on.Year) * 12 + loan.Expires.Value.Month - on.Month - 1, 0, 11);
                var slots = schedule.ShortTerm;
                var amount = Math.Min(slots[slot], claim.Outstanding);
                if (amount < claim.Outstanding * .999) return (world, item with { Status = "rejected" });
                slots = slots.SetItem(slot, slots[slot] - amount);
                beneficiary = beneficiary with
                {
                    Maturities = schedule with
                    { ShortTerm = slots.SetItem(item.Months - 1, slots[item.Months - 1] + amount) }
                };
                office = office with
                {
                    Treaties = office.Treaties.Replace(loan, loan with
                    { Expires = date, CouponBps = item.Rate, Pact = item.Id.ToString("N") })
                };
                principal = claim.Outstanding;
            }
            else
            {
                if (security.Disputes.Any(w => w.Opposes(item.Sponsor, target)))
                    return (world, item with { Status = "cancelled" });
                if (CannotContribute(world, item, item.Sponsor) || beneficiary.EconomyReport == null)
                    return (world, item with { Status = "unfunded" });
                beneficiary = DrawTreatyLoan(beneficiary, principal, item.Months);
                world = world with { Countries = world.Countries.SetItem(lender, TransferCash(payer, -cost)) };
                office = office with
                {
                    Treaties = office.Treaties.Add(new("loan", item.Sponsor, on, date, AmountUsd: usd)
                    { Credit = new(principal, principal), CouponBps = item.Rate, Pact = item.Id.ToString("N") })
                };
            }
            world = ReplaceState(world, borrower with { Diplomacy = office });
            return (world with { Countries = world.Countries.SetItem(to, beneficiary) }, next with { Principal = principal, Stage = 1 });
        }
        var original = world;
        var total = 0d;
        foreach (var from in item.Members.Where(x => x != target))
        {
            var i = _countryIndex[from];
            var payer = world.Countries[i];
            var amount = OutputOf(payer) * item.Amount / 1000;
            if (security.Disputes.Any(w => w.Opposes(from, target)) ||
                world.PlayerStates!.Find(from)!.Diplomacy!.Active("sanctions", target, on) ||
                world.PlayerStates.Find(target)!.Diplomacy!.Active("sanctions", from, on))
                return (original, item with { Status = "cancelled" });
            if (CannotContribute(world, item, from)) return (original, missed);
            world = world with { Countries = world.Countries.SetItem(i, payer.PayGrant(amount)) };
            total += amount / world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
        }
        var local = total * exchange;
        beneficiary = TransferCash(beneficiary, local);
        if (item.Kind is "works" or "research" or "rebuild")
        {
            var region = OfficeRegions(world, to).FirstOrDefault(i => world.Regions[i].Accounts != null &&
                (item.Region == null || world.Regions[i].Id == item.Region), -1);
            if (region == -1) return (original, item with { Status = "cancelled" });
            beneficiary = BookInvestment(beneficiary, local);
            world = CapitalGrant(world, region, local);
            if (item.Kind == "research")
            {
                var place = world.Regions[region];
                var effect = Math.Min(.004, .25 * local / OutputOf(beneficiary));
                world = world with
                {
                    Regions = world.Regions.SetItem(region, place with
                    { Technology = place.Technology * (1 + effect) })
                };
                foreach (var member in item.Members)
                {
                    var i = _countryIndex[member];
                    var state = i == to ? beneficiary : world.Countries[i];
                    var life = state.PublicAffairs ?? new();
                    var benefit = i == to ? 80 * effect : .015 * item.Amount;
                    state = state with { PublicAffairs = life with { Research = Math.Min(20, life.Research + benefit) } };
                    if (i == to) beneficiary = state;
                    else world = world with { Countries = world.Countries.SetItem(i, state) };
                }
            }
        }
        if (item.Kind is "defenceAid" or "contributions" && security.Defense.FirstOrDefault(d => d.CountryId == target) is { } unit)
        {
            var boost = Math.Min(1, local / Math.Max(.000001, unit.ApprovedMonthlyBudget ?? OutputOf(beneficiary)));
            world = world with
            {
                Security = security with
                {
                    Defense = security.Defense.Replace(unit,
                unit with { Readiness = Math.Min(100, unit.Readiness + boost) })
                }
            };
        }
        return (world with { Countries = world.Countries.SetItem(to, beneficiary) }, next with
        {
            Stage = item.Stage + 1,
            Paid = item.Paid + total,
            Status = item.Stage + 1 >= item.Months ? "fulfilled" : "active"
        });
    }
}
