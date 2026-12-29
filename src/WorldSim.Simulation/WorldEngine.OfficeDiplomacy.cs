using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private bool CanGuarantee(WorldState world, PlayerState player, string partner, string region)
    {
        if (player.Charter.Alignment == "neutral") return false;
        var frontier = StateFrontier.Read(_scenario, world, player.Id);
        return frontier.With(partner)?.Legal == true &&
            frontier.Districts.Any(r => r.Region == region && r.Sovereign == player.Id && r.Open) &&
            world.Security?.DefensePacts?.Any(p => p.Owes(partner, player.Id) &&
                p.Since <= world.Date && (p.Regions == null || p.Regions.Value.Contains(region))) != true;
    }

    private WorldState NegotiateStatus(WorldState world, PlayerState player, OfficialMotion motion, Division division)
    {
        var index = _countryIndex[player.Id];
        var partner = motion.Target!;
        var foreign = _countryIndex[partner];
        var country = world.Countries[index];
        var peer = world.Countries[foreign];
        var date = world.Date;
        var office = player.Diplomacy!;
        var action = motion.Option!;
        var position = office.Positions.FirstOrDefault(p => p.Country == partner);
        WorldState Deny(string reason) => Minute(world, player, motion, "failed", reason, division);
        var security = world.Security!;
        if (position == null) return Deny("recognition");
        var atWar = security.Disputes.Any(d => d.Opposes(player.Id, partner));
        var unilateral = action is "lift" or "embargo" or "sanctions";
        if (!unilateral && (atWar || peer.Institutions?.Government?.Suspended == true)) return Deny("war");
        var ties = AccessModel.Affinity(_scenario, world, player.Id, partner);
        var sponsor = player.Terms.Partner == partner || player.FederalPartner == partner;
        var interest = 46 + .25 * ties + (position.Recognition ? 9 : 0) + (position.Transit ? 8 : 0) +
            (sponsor ? 14 : 0) + .2 * (player.Office!.Leader.Standing - 50);
        var border = StateFrontier.Read(_scenario, world, player.Id).With(partner);
        var hasBorders = border?.Legal == true;
        var area = action == "guarantee" ? motion.Region ?? player.Region : null;
        var willing = action switch
        {
            "citizenship" => partner == player.Parent && position.Recognition && interest >= 50 &&
                !office.Active("sanctions", partner, date) && !office.Active("embargo", partner, date),
            "embassy" => position.Embassy,
            "banking" => position.Settlement,
            "loan" => position.Credit && office.Active("banking", partner, date),
            "transit" => border?.Passage == true && ties > -55 && !office.Active("sanctions", partner, date),
            "settlement" => partner == player.Parent && ties > -55 && player.Late == 0 &&
                (interest >= 40 || date.DayNumber - player.Effective.DayNumber >= 180),
            "guarantee" => position.Recognition && hasBorders && player.Charter.Alignment != "neutral" &&
                security.Defense.Any(d => d.CountryId == partner && d.ActivePersonnel > 1000 && d.Readiness > 35) &&
                interest >= 65,
            "federation" => position.Recognition && hasBorders && interest >= 65 &&
                world.Constitution!.Federations.All(f => !f.Members.Contains(partner) && !f.Members.Contains(player.Id)),
            "union" => position.Recognition && interest >= 60 && CompatibleCrowns(country, peer),
            _ => unilateral
        };
        if (action == "guarantee" ? !CanGuarantee(world, player, partner, area!) : office.Active(action, partner, date))
            return Deny("duplicate");
        if (!unilateral)
        {
            // An account's government cannot silently accept obligations
            // for another player. Existing obligations remain in force.
            if (world.PlayerStates!.Protected(partner)) return Deny("otherGovernment");
            var mandate = action switch { "guarantee" => "Defense", "citizenship" => "Mobility", _ => "Trade" };
            var ballot = TreatyBallots.Decide(peer, date, mandate, interest, willing,
                action is "loan" or "federation" or "guarantee" or "union" or "settlement" or "citizenship");
            if (!ballot.Approved) return Deny("partner");
        }

        var usd = 0d;
        StateCredit? claim = null;
        var until = (DateOnly?)null;
        var order = world.Constitution!.Order!;
        var status = order.Status(player.Id)!;
        var proposal = "state-agreement-" + motion.Id.ToString("N");
        switch (action)
        {
            case "lift":
                if (!office.Treaties.Any(t => t.Partner == partner && t.Ended == null && t.Kind is "sanctions" or "embargo"))
                    return Deny("changed");
                office = office with
                {
                    Treaties = [.. office.Treaties.Select(t => t.Partner == partner && t.Ended == null &&
                        t.Kind is "sanctions" or "embargo" ? t with { Ended = date } : t)]
                };
                break;
            case "embargo":
            case "sanctions":
                until = LimitDate(date, 180);
                break;
            case "loan":
                if (peer.Budget == null || country.Budget == null || country.PublicAccounts == null ||
                    country.EconomyReport == null || office.Treaties.Any(t => t.Credit?.Overdue == true))
                    return Deny("funds");
                var issuerRate = world.Currencies[_countryCurrencies[foreign]].UnitsPerDollar;
                var borrowerRate = world.Currencies[_countryCurrencies[index]].UnitsPerDollar;
                var available = Math.Max(0, peer.Budget.Cash - peer.Budget.StabilizationFund);
                var room = Math.Min(AvailableCredit(country, player.Office), Math.Max(0,
                    (country.PublicAccounts.Law.DebtLimit ?? double.MaxValue) - country.Debt));
                usd = Math.Min(.012 * available / issuerRate, Math.Min(room, .01 * OutputOf(country)) / borrowerRate);
                if (usd < .000001) return Deny("funds");
                peer = TransferCash(peer, -usd * issuerRate);
                var amount = usd * borrowerRate;
                country = DrawTreatyLoan(country, amount);
                claim = new(amount, amount);
                until = date.Year == 9999 ? DateOnly.MaxValue : new DateOnly(date.Year + 1, date.Month, 1);
                world = world with { Countries = world.Countries.SetItem(index, country).SetItem(foreign, peer) };
                break;
            case "guarantee":
                var pacts = security.DefensePacts ?? [];
                var pact = pacts.FirstOrDefault(p => p.Owes(partner, player.Id) && p.Regions != null &&
                    p.Members.Length == 2 && p.Recipients is { Length: 1 } && p.Since <= date);
                security = security with
                {
                    DefensePacts = pact == null ? pacts.Add(new(proposal, player.Name + " · Security guarantee",
                        date, false, [player.Id, partner], 65, [])
                    { Providers = [partner], Recipients = [player.Id], Regions = [area!] })
                    : pacts.Replace(pact, pact with { Regions = pact.Regions!.Value.Add(area!) })
                };
                order = order with { Governments = order.Governments.Replace(status, status with { Guarantor = partner }) };
                break;
            case "federation":
                var federation = new Federation("F-" + player.Id, player.Name + " · " + _scenario.Countries[foreign].Name,
                    player.Flag.Symbol, [player.Id, partner], date, partner, 64, .5 * (country.IncomeTaxRate + peer.IncomeTaxRate));
                world = world with { Constitution = world.Constitution with { Federations = world.Constitution.Federations.Add(federation) } };
                player = player with { FederalPartner = partner };
                break;
            case "union":
                var court = country.Institutions!.Government!;
                var crown = court.Charter!.Crown! with { SharedHouse = proposal };
                var otherCourt = peer.Institutions!.Government!;
                country = country with
                {
                    Institutions = country.Institutions with { Government = court with { Charter = court.Charter with { Crown = crown } } }
                };
                peer = peer with
                {
                    Institutions = peer.Institutions with
                    {
                        Government = otherCourt with
                        {
                            Crown = court.Crown,
                            Charter = otherCourt.Charter! with { Crown = crown }
                        }
                    }
                };
                world = world with { Countries = world.Countries.SetItem(index, country).SetItem(foreign, peer) };
                break;
            case "settlement":
                order = order with { Governments = order.Governments.Replace(status, status with { Claimant = null }) };
                office = office with { Response = "agreement" };
                break;
        }
        if (action != "lift")
            office = office with
            {
                Treaties = office.Treaties.Add(new(action, partner, date, until, AmountUsd: usd, Subject: area) { Credit = claim })
            };
        var relations = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var key = BilateralDiplomacy.Key(player.Id, partner);
        var shift = action == "settlement" ? 42 : action is "sanctions" or "embargo" ? -18 : 6;
        security = security with { DiplomaticRelations = relations.SetItem(key, relations.GetValueOrDefault(key).Shift(shift)) };
        var notice = new WorldEvent(proposal, "diplomatic_agreement", date, player.Id, area,
            action is "embargo" or "sanctions" ? "Omezení spolupráce" : "Změna vzájemných vztahů",
            TreatyDescription(action), player.PreviousEvent, PartnerCountryId: partner);
        world = world with
        {
            Constitution = world.Constitution with { Order = order },
            Security = security,
            Events = world.Events.Add(notice)
        };
        player = player with { Diplomacy = office, PreviousEvent = notice.Id };
        world = ReviewRelations(ReplaceState(world, player), player);
        return Minute(world, world.PlayerStates!.Find(player.Id)!, motion, "implemented", action, division);
    }

    private static bool CompatibleCrowns(CountryState a, CountryState b) =>
        a.Institutions?.Government?.Charter?.Crown is { SharedHouse: null, Rotating: false } first &&
        b.Institutions?.Government?.Charter?.Crown is { SharedHouse: null, Rotating: false } second &&
        first.Rule == second.Rule && !b.Institutions.Government.Charter.SovereignExecutive;

    private static string TreatyDescription(string kind) => kind switch
    {
        "citizenship" => "Obě vlády umožnily původním obyvatelům ponechat si dosavadní občanství a sjednaly vzájemné právo pobytu a práce.",
        "embassy" => "Vlády navázaly diplomatické styky.",
        "banking" => "Banky obnovily platební styk.",
        "transit" => "Vstoupila v platnost dohoda o tranzitu.",
        "loan" => "Věřitel poskytl sjednaný úvěr.",
        "guarantee" => "V platnost vstoupila obranná záruka.",
        "union" => "Monarchie uzavřely personální unii.",
        "federation" => "Členské vlády schválily společné federální orgány.",
        "settlement" => "Původní vláda uznala hranice.",
        "lift" => "Vláda zrušila obchodní omezení.",
        "sanctions" => "Vláda omezila finanční spolupráci.",
        _ => "Vláda zastavila průmyslový obchod. Základní civilní dodávky pokračují."
    };

    private WorldState SeekPeace(WorldState world, PlayerState state, OfficialMotion motion, Division division)
    {
        var conference = motion.Option == "conference";
        var command = new WorldCommand(motion.Id, conference ? "conference-propose" : "ceasefire-propose", null,
            Ceasefire: new(state.Id, motion.Target!, world.Revision, conference ? null : 30));
        try
        {
            var peace = NegotiateCeasefire(world, command);
            world = world with { Security = peace.Security, Events = world.Events.AddRange(peace.Events) };
            return Minute(world, state, motion, "implemented", "talks", division);
        }
        catch (InvalidOperationException)
        {
            // Fronts may close or another proposal may arrive before ratification.
            return Minute(world, state, motion, "failed", "talks", division);
        }
    }
}
