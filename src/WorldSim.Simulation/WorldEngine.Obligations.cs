using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool FinancialAccord(string topic) => topic is "investment" or "aid" or "package" or "defenceAid" or
        "energy" or "oil" or "gas" or "electricity" or "corridor" or "protection";

    private static double ReliabilityOf(PlayerState player) =>
        player.Reliability.IsDefaultOrEmpty ? 0 : Math.Clamp(player.Reliability.Sum(x => x.Change), -25, 15);

    private bool Crossing(WorldState world, string from, string to, PactOptions? terms) =>
        terms is { Region: { } there, Across: { } here } && _regionIndex.TryGetValue(here, out var home) &&
        _regionIndex.TryGetValue(there, out var partner) && world.Regions[home].Transport != null &&
        world.Regions[partner].Transport != null && StateFrontier.Read(_scenario, world, from, true).Crossings?
            .Any(c => c.From == here && c.To == there && c.Country == to && c.Obstacle == null) == true;

    private static WorldState ImproveLink(WorldState world, int i, double spending)
    {
        var region = world.Regions[i];
        var network = region.Transport!;
        var gain = Math.Clamp(25 * spending / Math.Max(.001, region.NominalOutput), 0, 3);
        return world with
        {
            Regions = world.Regions.SetItem(i, region with
            {
                Transport = network with
                {
                    MotorwayQuality = Math.Min(100, network.MotorwayQuality + gain),
                    RailQuality = Math.Min(100, network.RailQuality + gain)
                }
            })
        };
    }

    private bool ValidTerms(WorldState world, PlayerState player, string peer, string topic, PactOptions? terms)
    {
        if (terms is { Minimum: < 0 or > 100 } or { Penalty: < 0 or > 25 } || terms?.Member?.Length > 128 ||
            terms?.Region?.Length > 128 || terms?.Across?.Length > 128 || terms?.Clause?.Length > 30) return false;
        if (topic == "corridor") return Crossing(world, player.Id, peer, terms);
        if (terms?.Region != null || terms?.Across != null) return false;
        if (topic is "tradeBloc" or "defenceBloc")
            return terms?.Member is { } member && _countryIndex.ContainsKey(member) && member != player.Id && member != peer &&
                world.PlayerStates?.Find(member)?.HasExecutive != true && CivilPartner(world, member, peer) &&
                CivilPartner(world, member, player.Id) && (topic == "tradeBloc" ? terms.Clause is "goods" or "mobility" :
                player.Charter.Alignment != "neutral" && terms.Clause is "closed" or "open");
        if (terms?.Member != null) return false;
        if (topic == "protection") return player.Charter.Alignment != "neutral" && world.Security!.Defense.Any(d =>
            d.CountryId == peer && d.Readiness > 30 && d.ActivePersonnel > 0);
        if (topic == "liftSanctions") return terms?.Clause is "peace" or "relations" &&
            player.Diplomacy?.Active("sanctions", peer, world.Date) == true;
        if (topic == "package") return terms?.Clause is null or "equal" or "production" or "relief";
        return terms?.Clause == null;
    }

    private (WorldState World, CabinetAccord Accord) RatifyCharter(WorldState world, CabinetAccord a)
    {
        var on = world.Date;
        var sponsor = world.PlayerStates!.Find(a.From)!;
        if (!ValidTerms(world, sponsor, a.To, a.Kind, a.Terms)) return (world, a with { Status = "rejected" });
        var terms = a.Terms!;
        if (a.Kind == "liftSanctions")
        {
            if (terms.Clause == "relations" && AccessModel.Affinity(_scenario, world, a.From, a.To) < 0)
                return (world, a with { SignedOn = on, Status = "active", Due = LimitDate(on, 31) });
            return (LiftMeasures(world, sponsor, a.To), a with { Status = "fulfilled", SignedOn = on });
        }
        var military = a.Kind == "defenceBloc";
        var third = world.Countries[_countryIndex[terms.Member!]];
        var ties = Math.Min(AccessModel.Affinity(_scenario, world, a.From, third.Id),
            AccessModel.Affinity(_scenario, world, a.To, third.Id));
        if (third.Institutions is { HasState: false } || !TreatyBallots.Decide(third, on, military ? "Defense" : "Trade",
            ties + 20, ties >= (military ? 30 : 0), true).Approved ||
            military && world.PlayerStates.Find(a.To)?.Charter.Alignment == "neutral")
            return (world, a with { Status = "declined" });
        ImmutableArray<string> members = [a.From, a.To, third.Id];
        var key = "compact-" + a.Id.ToString("N");
        var name = string.Join(" · ", members);
        if (military)
        {
            var security = world.Security!;
            var pacts = security.DefensePacts ?? [];
            if (pacts.Any(p => p.DissolvedOn == null && members.All(p.Members.Contains)))
                return (world, a with { Status = "rejected" });
            world = world with
            {
                Security = security with
                {
                    DefensePacts =
                pacts.Add(new(key, name, on, terms.Clause == "open", members, 60, []))
                }
            };
        }
        else
        {
            var blocs = world.Blocs ?? [];
            if (blocs.Any(b => b.Dissolved == null && members.All(b.Members.Contains)))
                return (world, a with { Status = "rejected" });
            world = world with
            {
                Blocs = blocs.Add(new EconomicBloc(key, members, [], 65, 0, null)
                { Treaty = new(name, members, on, .2, .10, terms.Clause == "mobility", []) })
            };
        }
        return (world, a with { SignedOn = on, MemberAccepted = true, Status = "fulfilled" });
    }

    private WorldState LiftMeasures(WorldState world, PlayerState sponsor, string peer)
    {
        if (sponsor.Diplomacy is not { } foreign) return world;
        if (world.Security is { } security)
            world = world with { Security = TradeAccess.Lift(security, sponsor.Id, peer, world.Date) };
        sponsor = sponsor with
        {
            Diplomacy = foreign with
            {
                Treaties = [.. foreign.Treaties.Select(t =>
            t.Kind == "sanctions" && t.Partner == peer && t.InForce(world.Date) ? t with { Ended = world.Date } : t)]
            }
        };
        return ReviewRelations(ReplaceState(world, sponsor), sponsor);
    }

    private WorldState ServiceObligations(WorldState world)
    {
        var on = world.Date;
        var settled = new HashSet<Guid>();
        foreach (var state in world.PlayerStates!.States)
        {
            if (state.Obligations.IsDefaultOrEmpty) continue;
            foreach (var a in state.Obligations)
            {
                if (a.Due > on || !settled.Add(a.Id)) continue;
                CabinetAccord next;
                if (world.Security!.AtWar(a.From, a.To, on) || world.PlayerStates!.Find(a.From)?.Status == "Dissolved" ||
                    world.PlayerStates.Find(a.To)?.Status == "Dissolved")
                    next = a with { Status = "cancelled" };
                else if (a.Kind == "liftSanctions")
                {
                    if (AccessModel.Affinity(_scenario, world, a.From, a.To) >= 0)
                    {
                        world = LiftMeasures(world, world.PlayerStates.Find(a.From)!, a.To);
                        next = a with { Status = "fulfilled" };
                    }
                    else next = a with { Due = LimitDate(on, 31), Status = on.DayNumber - a.SignedOn!.Value.DayNumber >= 730 ? "expired" : "active" };
                }
                else if (!CivilPartner(world, a.From, a.To))
                    next = a with { Status = "cancelled" };
                else (world, next) = DeliverAccord(world, a);
                world = SettleObligation(world, a, next);
            }
        }
        return world;
    }

    private WorldState SettleObligation(WorldState world, CabinetAccord old, CabinetAccord next)
    {
        var on = world.Date;
        var active = next.Status == "active";
        var breach = next.Status == "breached";
        var revealed = next.Secret && !next.Disclosed && Exposed(world, next);
        if (revealed) next = next with { Disclosed = true };
        if (breach && next.Fault is { } liable && liable != "both" && next.Terms is { Penalty: > 0 } terms)
        {
            var debtor = _countryIndex[liable];
            var creditor = _countryIndex[liable == next.From ? next.To : next.From];
            var owing = world.Countries[debtor];
            var receiving = world.Countries[creditor];
            var fx = world.Currencies[_countryCurrencies[debtor]].UnitsPerDollar;
            var free = world.PlayerStates!.Find(liable)?.Office is { } office ? FreeCash(owing, office) : owing.Budget?.GrantCapacity ?? 0;
            var penalty = next.Principal * terms.Penalty / 100;
            if (terms.Arbitration)
            {
                var disputed = Math.Min(next.BuyerMisses, next.SellerMisses);
                penalty *= Math.Clamp(1 - disputed / 3d, .25, 1);
            }
            var paid = Math.Min(penalty, Math.Max(0, free / fx));
            if (paid > 0 && receiving.Budget != null)
            {
                owing = owing.PayGrant(paid * fx);
                receiving = TransferCash(receiving, paid * world.Currencies[_countryCurrencies[creditor]].UnitsPerDollar);
                world = world with { Countries = world.Countries.SetItem(debtor, owing).SetItem(creditor, receiving) };
                next = next with { PenaltyPaid = paid };
            }
        }
        if (next.Kind == "protection" && next.SignedOn != null)
        {
            var security = world.Security!;
            var list = security.DefensePacts ?? [];
            var key = "protection-" + next.Id.ToString("N");
            var pact = list.FirstOrDefault(x => x.Id == key);
            if (pact == null && active && next.Delivered > 0)
                list = list.Add(new DefensePact(key, next.From + " · " + next.To, on, false, [next.From, next.To], 65, [])
                { Providers = [next.To], Recipients = [next.From] });
            else if (!active && pact != null) list = list.Replace(pact, pact with { DissolvedOn = on });
            world = world with { Security = security with { DefensePacts = list } };
        }
        if (!active || revealed)
        {
            if (breach || next.Status == "fulfilled") world = RelationChange(world, next.From, next.To,
                breach ? next.Terms?.Arbitration == true ? -2 : -5 : 3);
            if (!next.Secret || next.Disclosed)
                world = world with
                {
                    Events = world.Events.Add(new($"accord/{next.Id:N}/{on.DayNumber}", "diplomatic_agreement", on,
                    next.From, null, revealed ? "Odhalení utajené dohody" : breach ? "Nesplněný závazek" :
                    next.Status == "fulfilled" ? "Splnění dohody" : "Ukončení dohody", $"{next.From} · {next.To}", null, PartnerCountryId: next.To))
                };
        }
        foreach (var id in new[] { next.From, next.To })
        {
            if (world.PlayerStates!.Find(id) is not { } state) continue;
            var ledger = state.Obligations.IsDefault ? ImmutableArray<CabinetAccord>.Empty : state.Obligations;
            ledger = ledger.RemoveAll(x => x.Id == next.Id);
            var revised = state with { Obligations = active ? ledger.Add(next) : ledger.IsEmpty ? default : ledger };
            var fault = next.Fault == "both" || next.Fault == id;
            var delta = breach && fault ? -4 : next.Status == "fulfilled" ? 1 : 0;
            if (delta != 0)
            {
                var history = state.Reliability.IsDefault ? ImmutableArray<DiplomaticRecord>.Empty : state.Reliability;
                if (history.Length >= 36) history = history.RemoveAt(0);
                revised = revised with { Reliability = history.Add(new(on, id == next.From ? next.To : next.From, next.Kind, next.Status, delta)) };
            }
            if (state.InOffice && state.HasExecutive && state.Office is { } cabinet)
            {
                var plan = InstructionsFor(world, state, world.Countries[_countryIndex[id]]);
                var existing = plan.Accords.FirstOrDefault(x => x.Id == old.Id);
                if (existing != null || state.Obligations.IsDefaultOrEmpty || state.Obligations.Contains(old))
                {
                    plan = RecordAccord(plan, existing, next, id, on);
                    if (breach && next.Terms?.Arbitration == true)
                        plan = Logged(plan, new(on, next.Kind, "arbitration", next.Status, "cash", next.PenaltyPaid, Subject: next.Fault));
                    revised = revised with
                    {
                        Office = cabinet with
                        {
                            Continuity = plan,
                            Leader = cabinet.Leader with { Standing = Math.Clamp(cabinet.Leader.Standing + delta - (revealed ? 4 : 0), 0, 100) }
                        }
                    };
                }
            }
            world = ReplaceState(world, revised);
        }
        return world;
    }
}
