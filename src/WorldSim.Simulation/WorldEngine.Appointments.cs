using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static StateCharter CurrentCharter(CountryState country, CountryDefinition definition, string form)
    {
        var institutions = country.Institutions!;
        var government = institutions.Government!;
        var rules = (government.Charter ?? definition.Charter)!;
        var elections = government.Elections;
        var upper = country.Politics?.Senate?.Count > 0 || elections?.Ballot.Upper > 0 || rules.Representation?.Upper > 0;
        var axes = institutions.Laws.Axes;
        return new(
            Structure: rules.Structure switch
            {
                StateStructure.Federal => "federal",
                StateStructure.Confederation => "confederation",
                _ => "unitary"
            },
            Chambers: form is "personal" or "absolute" or "junta" ? 0 : upper ? 2 : 1,
            Years: elections is { TermYears: > 0 } ? elections.TermYears : 4,
            Terms: government.UnlimitedTerms ? 0 : elections?.TermLimit ?? rules.Representation?.IndirectLimit ?? 0,
            Assent: rules.Procedure.Assent switch
            {
                AssentRule.Return or AssentRule.Majority => "return",
                AssentRule.ThreeFifths or AssentRule.TwoThirds or AssentRule.Absolute => "qualified",
                AssentRule.Judicial => "court",
                _ => "formal"
            },
            Succession: rules.Crown?.Rule switch
            {
                SuccessionLaw.MaleLine => "maleLine",
                SuccessionLaw.MalePreference => "malePreference",
                SuccessionLaw.FamilyCouncil => "family",
                SuccessionLaw.Elective when rules.Crown.Rotating => "rotation",
                SuccessionLaw.Elective => "elective",
                _ => "equal"
            },
            Autonomy: rules.Structure != StateStructure.Unitary ? "regional" : "municipal",
            Ballots: rules.Civic?.MandatoryCharter == true ? "binding" : "consultative",
            Economy: axes.MarketCoordination switch
            {
                < 20 => "planned",
                < 40 => "state",
                > 75 => "market",
                _ when axes.Redistribution > 65 => "social",
                _ => "mixed"
            },
            Religion: (country.Faith != null ? country.Faith.Law.Established != null : axes.Secularity < 40)
                ? "established" : "secular", Denomination: country.Faith?.Law.Established,
            Alignment: rules.Neutrality != NeutralityRule.None ? "neutral" : "open");
    }

    public WorldState Appoint(WorldState world, SeatReceipt purchase)
    {
        if (For(world) is { } current && current != this) return current.Appoint(world, purchase);
        var order = purchase.Order;
        var ledger = world.PlayerStates ?? new([]);
        var player = ledger.Find(order.Country);
        var index = _countryIndex[order.Country];
        var country = world.Countries[index];
        var seat = new GovernmentSeat(purchase.Seat, order.Role, order.Term, order.Form, order.Party, world.Date);
        var model = GovernmentMarket.Model(world, country, _scenario.Countries[index]);
        if (!GovernmentMarket.Valid(seat, country, model) ||
            player is { Retired: false, InOffice: false } || player?.Seats?.Any(s => s.Role == order.Role) == true ||
            order.Role == GovernmentMarket.Executive && player?.HasExecutive == true)
            throw new InvalidOperationException("Funkce není volná nebo už skončilo funkční období.");
        NationalTransition.Route? entry = null;
        if (order.NewForm != null || order.Transition != null)
        {
            if (order.Role != GovernmentMarket.Executive ||
                !NationalTransition.Offers(world, country, model!, 0)
                    .Any(r => r.Id == order.Transition && r.Forms.Any(f => f.Id == order.NewForm)))
                throw new InvalidOperationException("Zvolená změna vlády není k dispozici.");
            entry = NationalTransition.Routes.First(r => r.Id == order.Transition);
        }
        if (player == null)
        {
            // The cabinet owns no separate territory, military or treasury.
            var definition = _scenario.Countries[index];
            player = new(country.Id, "", definition.Regions[0].Id, definition.Name, new("", "", "", ""),
                "cabinet", seat.Form, CurrentCharter(country, definition, seat.Form),
                world.Date, world.Date, new(0, 0, null, 0, 0, 0, 0, false, false, "none"))
            {
                Status = "Cabinet",
                Retired = true,
                Diplomacy = new(world.Date, "agreement", [], [])
            };
            ledger = ledger with { States = ledger.States.Add(player) };
        }
        var office = player.Office;
        if (player.Retired && player.Seats is not { Length: > 0 })
        {
            if (player.Status == "Cabinet")
                player = player with
                {
                    Charter = CurrentCharter(country, _scenario.Countries[index], seat.Form),
                    SignedRules = country.Institutions!.Government!.Charter ?? _scenario.Countries[index].Charter
                };
            var leader = new OfficeHolder((office?.Leader.Mandate ?? 0) + 1, 1,
                world.Date.AddYears(-Math.Min(45, world.Date.Year - 1)), world.Date, "office", seat.Form,
                country.GovernmentTerm, 90, country.GovernmentSupport, 50, 20);
            office = new(leader, new(), [], office?.Agenda ?? [], office?.Minutes ?? [], office?.Terms ?? [], [])
            {
                Party = country.Institutions!.Government!.GoverningParty ?? (country.Assembly?.Cabinet is [var first, ..] ? first : null),
                Checkpoint = MeasureOffice(world, player.Id),
                LastReview = world.Date,
                AuditDue = office?.AuditDue,
                LastAudit = office?.LastAudit,
                AdditionalRelief = office?.AdditionalRelief ?? default,
                Emergency = office?.Emergency,
                EmergencyUntil = office?.EmergencyUntil,
                MonthlyEmergency = office?.MonthlyEmergency ?? 0
            };
        }
        player = player with { Office = office, Seats = (player.Seats ?? []).Add(seat) };
        if (seat.Role == GovernmentMarket.Executive)
        {
            var checkpoint = MeasureOffice(world, player.Id);
            office = office! with
            {
                Checkpoint = checkpoint,
                LastReview = world.Date,
                NextReview = LimitDate(world.Date, 90),
                Interests = PlayerAuthority.Groups(world, player, country, office.Leader, []),
                Goals = office.Goals.IsEmpty ? Programme(checkpoint, office.Leader, 90) : office.Goals,
                Terms = entry == null ? office.Terms.Add(new(office.Leader.Generation, seat.Form,
                    office.Party, "cabinet", checkpoint)) : office.Terms
            };
            player = player with { Office = office };
        }
        world = ReplaceState(world with { PlayerStates = ledger, Revision = world.Revision + 1, Events = [] }, player);
        if (entry != null)
        {
            var transition = new OfficialMotion(order.Id, office!.Leader.Mandate, "reform", order.NewForm,
                "law", 0, false, world.Date, world.Date, "enacted", "executive", "cabinet", 0)
            { Seat = seat.Id };
            world = Reform(world, player, transition, new(true, entry.Id), entry);
            player = world.PlayerStates!.Find(player.Id)!;
        }
        if (seat.Role == GovernmentMarket.Executive)
        {
            var inherited = ledger.States.Where(s => !s.Obligations.IsDefaultOrEmpty).SelectMany(s => s.Obligations)
                .Where(a => a.From == player.Id || a.To == player.Id).DistinctBy(a => a.Id).ToImmutableArray();
            if (!inherited.IsEmpty)
            {
                player = player with { Obligations = inherited };
                var plan = InstructionsFor(world, player, world.Countries[index]);
                player = player with { Office = player.Office! with { Continuity = plan with { Accords = inherited } } };
                world = ReplaceState(world, player);
            }
        }
        world = AssignAuthority(world, player);
        return player.Status == "Cabinet" ? ReviewRelations(world, player) : world;
    }

    public static WorldState Retire(WorldState world, string country, Guid? seat)
    {
        if (world.PlayerStates?.Find(country) is not { Office: not null } player ||
            (seat == null ? player.Retired : player.Seats?.Any(s => s.Id == seat) != true))
            throw new InvalidOperationException("Tato kariéra už není aktivní.");
        var updated = seat == null ? player with { Retired = true } :
            player with { Seats = player.Seats!.Value.RemoveAll(s => s.Id == seat) };
        updated = CloseVacancies(updated, world.Date);
        return AssignAuthority(ReplaceState(world with { Revision = world.Revision + 1, Events = [] }, updated), updated);
    }

    // Apply the same mandate on appointment, during ordinary play and on departure.
    // A replacement may inherit enacted laws, but never a predecessor's authority.
    private static WorldState AssignAuthority(WorldState world, PlayerState player)
    {
        var position = player.Office!;
        var country = world.Countries.First(c => c.Id == player.Id);
        var mandate = (!player.Retired || player.HasExecutive) && position.Leader.Status is "office" or "leave"
            ? position.Policy.Defence : null;
        bool Held(string role) => player.Seats?.Any(s => s.Role == role) == true;
        var defence = Held("Defence");
        var instruction = mandate == null && defence ? position.Policy.Defence : null;
        var priority = mandate != null || player.Seats?.Any(s =>
            Portfolio.For(s.Role) is { Priority: true } p && p.Chapters.Contains(position.Policy.Priority)) == true
            ? Enum.Parse<BudgetChapter>(position.Policy.Priority) : (BudgetChapter?)null;
        // Taking a seat does not dismantle a country's existing service. An
        // explicit zero allocation (or a funding suspension) is different.
        var directed = player.Status != "Cabinet" || position.IntelligenceDirected || position.IntelligenceStaff > 0;
        var staff = (mandate != null || defence) && directed ? position.IntelligenceStaff : (int?)null;
        var domestic = country.Directives;
        if (domestic != null)
        {
            if (domestic.Term != country.GovernmentTerm) domestic = null;
            else
            {
                if (mandate == null)
                {
                    domestic = domestic with
                    {
                        Emergency = null,
                        Censorship = null,
                        Conversion = null,
                        Messaging = null,
                        Settlement = null,
                        Channels = null,
                        UnrestStrategy = null,
                        UnrestOnce = null,
                        Curfew = null
                    };
                    if (!Held("Economy")) domestic = domestic with { Strategy = null };
                    if (!Held("Interior")) domestic = domestic with { Entry = null, Exit = null, Residence = null };
                    if (!Held("Social affairs")) domestic = domestic with { Rationing = null };
                }
                if ((domestic.Conversion != null || domestic.Messaging != null) &&
                    world.Security?.Disputes.Any(w => w.Involves(country.Id) && w.WarSince <= world.Date && w.PeaceOn == null) != true)
                    domestic = domestic with { Conversion = null, Messaging = null };
                if (domestic == new DomesticOrders(country.GovernmentTerm)) domestic = null;
            }
        }
        if (country.DeploymentMandate != mandate || country.CabinetPriority != priority ||
            country.IntelligencePosts != staff || country.DefenceInstruction != instruction || country.Directives != domestic)
            world = world with
            {
                Countries = world.Countries.Replace(country, country with
                {
                    DeploymentMandate = mandate,
                    CabinetPriority = priority,
                    IntelligencePosts = staff,
                    DefenceInstruction = instruction,
                    Directives = domestic
                })
            };
        if (world.Security is { } security &&
            security.Defense.FirstOrDefault(d => d.CountryId == player.Id) is { Orders: { } orders } force)
        {
            DefenceOrders? remaining = orders;
            if (orders.Term != country.GovernmentTerm)
                remaining = null;
            else if (mandate == null && !defence)
                remaining = Held(GovernmentMarket.President) && orders.ReservePercent is { } call
                    ? new DefenceOrders(country.GovernmentTerm, call) : null;
            else
            {
                if (mandate == null && orders.Alert != null) remaining = remaining with { Alert = null };
                // A local ceasefire pauses an axis. A closed battle or a peace
                // settlement ends it, even if fighting later resumes nearby.
                if (orders.Front is { } front && !security.Disputes.Any(w =>
                    w.WarSince != null && w.PeaceOn == null && w.Involves(country.Id) &&
                    w.Battles.Any(b => b.Id == front && b.ClosedOn == null)))
                    remaining = remaining with { Front = null };
                if (remaining != orders && remaining == new DefenceOrders(country.GovernmentTerm)) remaining = null;
            }
            if (remaining != orders)
                world = world with { Security = security with { Defense = security.Defense.Replace(force, force with { Orders = remaining }) } };
        }
        return world;
    }

    private static PlayerState CloseVacancies(PlayerState player, DateOnly on)
    {
        var office = player.Office!;
        var empty = player.Seats is not { Length: > 0 };
        var closed = player.Retired && empty;
        // A signed law survives a change of government. Unfinished personal
        // instructions cannot be inherited by a new occupant of the seat.
        bool Dropped(OfficialMotion m) => m.Stage != "enacted" &&
            (m.Seat is { } id ? player.Seats?.Any(s => s.Id == id) != true : player.Retired && !player.HasExecutive);
        foreach (var item in office.Agenda)
            if (Dropped(item) && item.Stage != "request")
                office = Minuted(office, MotionRecord(on, item, "cancelled", "mandate"));
        var agenda = office.Agenda.RemoveAll(Dropped);
        var leader = closed && office.Leader.Status is "office" or "leave" ? office.Leader with
        { Status = "retired", Mandate = office.Leader.Mandate + 1 } : office.Leader;
        return player with { Seats = empty ? null : player.Seats, Office = office with { Leader = leader, Agenda = agenda } };
    }

    // Also reconcile an old save in which the defeated ruler is already in exile.
    public WorldState ReviewSeats(WorldState world)
    {
        if (world.PlayerStates == null) return world;
        foreach (var original in world.PlayerStates.States)
        {
            if (original.Office is not { } office) continue;
            var player = original;
            var leader = office.Leader;
            if (leader.Form == "personal" && (!player.Retired || player.HasExecutive))
            {
                var defeated = (world.Security?.Disputes ?? []).Any(d =>
                    d.Surrender is { SignedOn: { } signed, Kind: "Unconditional surrender", TerritoryLost: >= .999 } capitulation &&
                    capitulation.Country == player.Id && signed >= (player.Retired ? leader.Since : player.Effective) && signed <= world.Date);
                if (defeated || leader is { Status: "exile", Cause: "coup" })
                    player = player with
                    {
                        Retired = true,
                        Seats = null,
                        Office = defeated ? office with { Leader = leader with { Cause = "surrender" } } : office
                    };
            }
            if (player.Seats is { Length: > 0 } seats)
            {
                var country = world.Countries.First(c => c.Id == player.Id);
                var active = For(world);
                var model = GovernmentMarket.Model(world, country, active._scenario.Countries[active._countryIndex[player.Id]]);
                var retained = seats.RemoveAll(s => !player.InOffice || !GovernmentMarket.Valid(s, country, model));
                if (seats != retained) player = player with { Seats = retained };
            }
            if (!ReferenceEquals(player, original))
            {
                player = CloseVacancies(player, world.Date);
                world = ReplaceState(world, player);
            }
            world = AssignAuthority(world, player);
        }
        return world;
    }
}
