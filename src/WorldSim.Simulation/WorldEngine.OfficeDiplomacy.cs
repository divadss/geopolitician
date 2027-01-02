using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private bool CanGuarantee(WorldState world, PlayerState player, string partner, string region)
    {
        if (player.Charter.Alignment == "neutral" || player.Diplomacy?.Treaties.Any(t => t.Kind == "guarantee" &&
            t.Ended == null && t.Partner == partner && (t.Subject ?? player.Region) == region) == true) return false;
        var frontier = StateFrontier.Read(_scenario, world, player.Id);
        return frontier.With(partner)?.Legal == true &&
            frontier.Districts.Any(r => r.Region == region && r.Sovereign == player.Id && r.Open) &&
            world.Security?.DefensePacts?.Any(p => p.Owes(partner, player.Id) &&
                p.Since <= world.Date && p.CoversRegion(region)) != true;
    }

    private double TreatyCreditLimit(WorldState world, PlayerState borrower, int index, int foreign)
    {
        var country = world.Countries[index];
        var peer = world.Countries[foreign];
        if (peer.Budget == null || country.Budget == null || country.PublicAccounts == null || country.EconomyReport == null ||
            borrower.DebtHandover is { Advances: > 1e-8 } or { Overdue: > 1e-8 } ||
            borrower.Diplomacy!.Treaties.Any(t => t.Credit?.Overdue == true)) return 0;
        var available = world.PlayerStates?.Find(peer.Id)?.Office is { } cabinet
            ? FreeCash(peer, cabinet) : Math.Max(0, peer.Budget.Cash - peer.Budget.StabilizationFund);
        var room = Math.Min(AvailableCredit(country, borrower.Office!), Math.Max(0,
            (country.PublicAccounts.Law.DebtLimit ?? double.MaxValue) - country.Debt));
        return Math.Min(.012 * available / world.Currencies[_countryCurrencies[foreign]].UnitsPerDollar,
            Math.Min(room, .01 * OutputOf(country)) / world.Currencies[_countryCurrencies[index]].UnitsPerDollar);
    }

    private WorldState NegotiateStatus(WorldState world, PlayerState signer, OfficialMotion motion, Division division)
    {
        var draft = Text(world, motion.Talks?.Offer);
        var accepted = motion.Talks?.Response == "accept";
        var action = motion.Option!;
        // A creditor's counterproposal never reverses the direction of a loan.
        var player = draft != null && draft.Clause == action ? world.PlayerStates!.Find(draft.Applicant)! : signer;
        var partner = draft == null ? motion.Target! : draft.Other(player.Id);
        var index = _countryIndex[player.Id];
        var foreign = _countryIndex[partner];
        var country = world.Countries[index];
        var peer = world.Countries[foreign];
        var date = world.Date;
        var office = player.Diplomacy!;
        var position = office.Positions.FirstOrDefault(p => p.Country == partner);
        WorldState Deny(string reason)
        {
            if (draft != null && accepted) world = CloseTalks(world, draft, "cancelled", reason);
            return Minute(world, world.PlayerStates!.Find(signer.Id)!, motion, "failed", reason, division);
        }
        if (country.Mandate?.ExternalDiplomacy == true || peer.Mandate?.ExternalDiplomacy == true)
            return Deny("Místní správa nemůže samostatně uzavírat mezinárodní smlouvy.");
        var security = world.Security!;
        var constitution = world.Constitution ?? new ConstitutionalState([], [], []);
        if (position == null && player.Status == "Cabinet" && OneSided(action))
            position = new(partner, "government", false, false, false, false, false);
        if (position == null) return Deny("recognition");
        var atWar = security.AtWar(player.Id, partner, date);
        var unilateral = OneSided(action);
        var counterpart = world.PlayerStates!.Find(partner);
        var joint = !unilateral && (counterpart is { Status: "Founded", Retired: false } || counterpart?.HasExecutive == true);
        if (!unilateral && (atWar || !joint && peer.Institutions?.Government?.Suspended == true)) return Deny("war");
        var ties = AccessModel.Affinity(_scenario, world, player.Id, partner);
        var sponsor = player.Terms.Partner == partner || player.FederalPartner == partner;
        var interest = 46 + .25 * ties + (position.Recognition ? 9 : 0) + (position.Transit ? 8 : 0) +
            (sponsor ? 14 : 0) + .2 * (player.Office!.Leader.Standing - 50);
        var border = StateFrontier.Read(_scenario, world, player.Id).With(partner);
        var hasBorders = border?.Legal == true;
        var area = action == "guarantee" ? motion.Region ?? player.Region : null;
        var ceiling = action == "loan" ? TreatyCreditLimit(world, player, index, foreign) : 0;
        var fraction = motion.Talks?.Share ?? 100;
        var amountUsd = draft?.Clause == "loan" && action == "loan" ?
            (accepted ? draft.AmountUsd : draft.AmountUsd * fraction / draft.Share) : ceiling * fraction / 100;
        if (action == "loan" && (amountUsd < .000001 || amountUsd > ceiling + 1e-10)) return Deny("funds");
        var measures = world.PlayerStates.Restrictions(player.Id, partner, date);
        var willing = action switch
        {
            "citizenship" => partner == player.Parent && position.Recognition && interest >= 50 &&
                !measures.Sanctions && !measures.Embargo,
            "embassy" => position.Embassy,
            "banking" => position.Settlement && !measures.Sanctions,
            "loan" => position.Credit && !measures.Sanctions && office.Active("banking", partner, date),
            "transit" => (border?.Passage == true || position.Transit) && ties > -55 && !measures.Embargo,
            "settlement" => partner == player.Parent && ties > -55 && player.Late == 0 &&
                (interest >= 40 || date.DayNumber - player.Effective.DayNumber >= 180),
            "guarantee" => position.Recognition && hasBorders && player.Charter.Alignment != "neutral" &&
                security.Defense.Any(d => d.CountryId == partner && d.ActivePersonnel > 1000 && d.Readiness > 35) &&
                interest >= 65,
            "federation" => position.Recognition && hasBorders && interest >= 65 &&
                constitution.Federations.All(f => !f.Members.Contains(partner) && !f.Members.Contains(player.Id)),
            "union" => position.Recognition && interest >= 60 && CompatibleCrowns(country, peer),
            _ => unilateral
        };
        var renewal = action is "banking" or "transit" or "embassy" && motion.Talks is { Years: > 0 } ?
            office.Treaties.FirstOrDefault(t => t.Kind == action && t.Partner == partner && t.InForce(date) &&
                t.Expires <= LimitDate(date, 310)) : null;
        if (action == "guarantee" ? !CanGuarantee(world, player, partner, area!) : renewal == null && office.Active(action, partner, date))
            return Deny("duplicate");
        if (joint)
        {
            var possible = action switch
            {
                "transit" => (border?.Passage == true || position.Transit) && !measures.Embargo,
                "embassy" => true,
                "banking" => !measures.Sanctions,
                "loan" => !measures.Sanctions && office.Active("banking", partner, date) && country.Budget?.PaymentArrears <= 0,
                "guarantee" => counterpart!.Charter.Alignment != "neutral" &&
                    security.Defense.Any(d => d.CountryId == partner && d.ActivePersonnel > 1000 && d.Readiness > 35),
                "federation" => hasBorders && constitution.Federations.All(f =>
                    !f.Members.Contains(partner) && !f.Members.Contains(player.Id)),
                "union" => CompatibleCrowns(country, peer),
                _ => false
            };
            if (!possible) return Deny("changed");
            if (!accepted) return OfferTalks(world, signer, world.PlayerStates.Find(motion.Target!)!, motion, division, amountUsd);
            world = RemoveText(world, draft!);
        }
        else if (!unilateral)
        {
            var mandate = action switch { "guarantee" => "Defense", "citizenship" => "Mobility", _ => "Trade" };
            var ballot = TreatyBallots.Decide(peer, date, mandate, interest, willing,
                action is "loan" or "federation" or "guarantee" or "union" or "settlement" or "citizenship");
            if (!ballot.Approved) return Deny("partner");
        }

        var usd = 0d;
        StateCredit? claim = null;
        string? pactId = null;
        var until = motion.Talks is { Years: > 0 } terms ?
            date.Year <= 9999 - terms.Years ? date.AddYears(terms.Years) : DateOnly.MaxValue : (DateOnly?)null;
        if (renewal?.Expires is { } expiry && motion.Talks is { Years: > 0 } period)
            until = expiry.Year <= 9999 - period.Years ? expiry.AddYears(period.Years) : DateOnly.MaxValue;
        var order = constitution.Order;
        var status = order?.Status(player.Id);
        var proposal = "state-agreement-" + (draft?.Id ?? motion.Id).ToString("N");
        switch (action)
        {
            case "lift":
                if (!office.Active("sanctions", partner, date) && !office.Active("embargo", partner, date)
                    && !TradeAccess.CanLift(security, player.Id, partner, date))
                    return Deny("changed");
                security = TradeAccess.Lift(security, player.Id, partner, date);
                office = office with
                {
                    Treaties = [.. office.Treaties.Select(t => t.Partner == partner && t.InForce(date) &&
                        t.Kind is "sanctions" or "embargo" ? t with { Ended = date } : t)]
                };
                break;
            case "embargo":
            case "sanctions":
                until = LimitDate(date, 180);
                break;
            case "loan":
                var issuerRate = world.Currencies[_countryCurrencies[foreign]].UnitsPerDollar;
                var borrowerRate = world.Currencies[_countryCurrencies[index]].UnitsPerDollar;
                usd = amountUsd;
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
                    p.Members.Length == 2 && p.Recipients is { Length: 1 } && p.Since <= date &&
                    p.ExcludedRegions?.Contains(area!) != true);
                pactId = pact?.Id ?? proposal;
                security = security with
                {
                    DefensePacts = pact == null ? pacts.Add(new(proposal, player.Name + " · Security guarantee",
                        date, false, [player.Id, partner], 65, [])
                    { Providers = [partner], Recipients = [player.Id], Regions = [area!] })
                    : pacts.Replace(pact, pact with { Regions = pact.Regions!.Value.Add(area!) })
                };
                if (status != null)
                    order = order! with { Governments = order.Governments.Replace(status, status with { Guarantor = partner }) };
                break;
            case "federation":
                var federation = new Federation("F-" + player.Id, player.Name + " · " + _scenario.Countries[foreign].Name,
                    player.Flag.Symbol, [player.Id, partner], date, partner, 64, .5 * (country.IncomeTaxRate + peer.IncomeTaxRate));
                constitution = constitution with { Federations = constitution.Federations.Add(federation) };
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
                if (status == null) return Deny("changed");
                order = order! with { Governments = order.Governments.Replace(status, status with { Claimant = null }) };
                office = office with { Response = "agreement" };
                break;
        }
        if (action != "lift")
            office = office with
            {
                Treaties = renewal != null ? office.Treaties.Replace(renewal, renewal with { Expires = until }) :
                    office.Treaties.Add(new(action, partner, date, until, AmountUsd: usd, Subject: area) { Credit = claim, Pact = pactId })
            };
        var relations = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var key = BilateralDiplomacy.Key(player.Id, partner);
        var shift = renewal != null ? 0 : action == "settlement" ? 42 : action is "sanctions" or "embargo" ? -18 : 6;
        security = security with { DiplomaticRelations = relations.SetItem(key, relations.GetValueOrDefault(key).Shift(shift)) };
        var notice = new WorldEvent(proposal, "diplomatic_agreement", date, player.Id, area,
            action is "embargo" or "sanctions" ? "Omezení spolupráce" : "Změna vzájemných vztahů",
            TreatyDescription(action), player.PreviousEvent, PartnerCountryId: partner);
        world = world with
        {
            Constitution = order == constitution.Order ? constitution : constitution with { Order = order },
            Security = security,
            Events = world.Events.Add(notice)
        };
        player = player with { Diplomacy = office, PreviousEvent = notice.Id };
        world = ReviewRelations(ReplaceState(world, player), player);
        if (unilateral && counterpart is { Status: "Founded" or "Cabinet", Diplomacy: not null })
            world = ReviewRelations(world, counterpart);
        if (joint)
        {
            // A loan has just one servicing account. The creditor and the
            // guarantor see their own side of the agreement in the register.
            var mirror = action switch { "loan" => "lending", "guarantee" => "provider", _ => action };
            var other = counterpart!.Diplomacy!;
            var entry = new ForeignAgreement(mirror, player.Id, date, until, AmountUsd: usd, Subject: area) { Pact = pactId };
            counterpart = counterpart with
            {
                Diplomacy = other with
                {
                    Treaties = renewal != null && other.Treaties.FirstOrDefault(t => t.Kind == mirror &&
                        t.Partner == player.Id && t.InForce(date)) is { } prior ?
                        other.Treaties.Replace(prior, prior with { Expires = until }) : other.Treaties.Add(entry)
                },
                FederalPartner = action == "federation" ? player.Id : counterpart.FederalPartner,
                PreviousEvent = notice.Id
            };
            world = ReviewRelations(ReplaceState(world, counterpart), counterpart);
            var author = world.PlayerStates!.Find(draft!.Sender.Country)!;
            world = ReplaceState(world, author with
            {
                Office = Minuted(author.Office!, new(date, motion.Action, "implemented", action, draft.Sender.Authority,
                    "foreign", signer.Id)
                { MotionId = draft.Id })
            });
        }
        return Minute(world, world.PlayerStates!.Find(signer.Id)!, motion, "implemented", action, division);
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
}
