using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // The date belongs to the signed offer. Running a batch or logging out
    // must not postpone any stage or require a second confirmation.
    internal WorldState ReviewPlayerStates(WorldState world, WorldState? opening = null)
    {
        var countries = (opening ?? world).Countries.Length;
        var security = (opening ?? world).Security!;
        // A daily review replaces entries in place. Only orders submitted
        // between ticks can append to the ledger. Always read the current
        // entry, since another government may have just changed a treaty.
        var count = world.PlayerStates!.States.Length;
        WorldEngine? active = null;
        for (var i = 0; i < count; i++)
        {
            var state = world.PlayerStates!.States[i];
            if (state.Status == "Founded" && world.Date.Day == 2 && state.Diplomacy?.Reviewed < world.Date)
            {
                active ??= For(world);
                world = active.SettlePensionRights(world, state);
                world = active.SettleCompensation(world, world.PlayerStates!.States[i]);
                world = active.ReviewRelations(world, world.PlayerStates!.States[i]);
                world = active.ReviewCreditors(world, world.PlayerStates!.States[i]);
                world = active.ReviewMoney(world, world.PlayerStates!.States[i], out active);
                if (active != this) _successor = active;
            }
            if (state.Status != "Preparing") continue;
            if (world.Date >= state.Effective)
            {
                // Every proclamation needs the previous one's country indexes.
                // Keep the map we just built instead of replaying every earlier
                // partition from the opening scenario for the next applicant.
                (world, active) = (active ?? For(world)).Proclaim(world, state);
                if (active != this) _successor = active;
                continue;
            }
            if (world.Date > state.Confirmed && NuclearDiplomacy.NeedsWithdrawal(world.Security, state.Parent, state.Region, world.Date))
                (world, state) = (active ??= For(world)).WithdrawBeforeIndependence(world, state);
            if (state.Milestone != 0 ||
                2 * (world.Date.DayNumber - state.Confirmed.DayNumber) < state.Effective.DayNumber - state.Confirmed.DayNumber)
                continue;
            var route = FoundingCatalog.Routes.First(r => r.Id == state.Route);
            var issue = state.Terms.Relocate ? "Úřady připravily přesun sídla původní vlády." :
                state.Terms.Isolated ? "Dodavatelé žádají záruky pro přeshraniční zásobování." :
                state.Terms.Port is "landing" or "ocean" ? "Přístavní správa zahájila jednání o celním odbavení." :
                "Místní samospráva převzala soupis veřejného majetku.";
            var reaction = FoundingReactions.Garrison(world, state, route);
            var story = (state.Story ?? new()) with { Garrison = reaction };
            var crisis = new WorldEvent(state.Id + "/crisis", "state_negotiations", world.Date, state.Parent, state.Region,
                state.Name + " · Jednání o předání moci", $"{route.Crisis} {issue} {reaction.Text}", state.PreviousEvent);
            world = RecordState(world, state, state with { PreviousEvent = crisis.Id, Milestone = 1, Story = story }, crisis);
        }
        // A 180-day measure can lapse between the regular monthly reviews.
        // Refresh both parties on that date, before accepting another agreement.
        HashSet<string>? expired = null;
        foreach (var country in world.PlayerStates!.States)
            if (country.Diplomacy is { } office)
                foreach (var t in office.Treaties)
                    if (t.Kind is "sanctions" or "embargo" && t.Ended == null && t.Expires == world.Date)
                    {
                        (expired ??= new(StringComparer.Ordinal)).Add(country.Id);
                        expired.Add(t.Partner);
                    }
        var changed = countries != world.Countries.Length;
        var crossings = !changed && opening != null && CrossingsChanged(opening.Security!, world.Security!);
        var pactsChanged = opening == null || opening.Security?.DefensePacts != world.Security?.DefensePacts || world.Date.Day == 2;
        for (var i = 0; i < count; i++)
        {
            var player = world.PlayerStates!.States[i];
            if (player.Office == null) continue;
            active ??= For(world);
            if (player.Transition is { Reviews: < 3, Incident: null })
            {
                world = active.ReviewTransition(world, player);
                player = world.PlayerStates!.States[i];
            }
            if (pactsChanged && player.Status is "Founded" or "Cabinet")
            {
                world = active.ReviewGuarantees(world, player);
                player = world.PlayerStates!.States[i];
            }
            var measuresExpired = expired?.Contains(player.Id) == true && player.Diplomacy?.Reviewed < world.Date;
            if (player.Status == "Cabinet" && player.Diplomacy is { } relations &&
                (changed || crossings || measuresExpired || relations.Positions.IsEmpty || world.Date.Day == 2 && relations.Reviewed < world.Date))
            {
                world = active.ReviewRelations(world, player);
                player = world.PlayerStates!.States[i];
            }
            if (player.Status == "Founded" && player.Diplomacy != null && (changed || crossings || measuresExpired))
            {
                if (measuresExpired || changed && player.Effective < world.Date || changed &&
                    world.PlayerStates.States.Any(s => s.Id != player.Id && s.Status == "Founded" &&
                        !player.Diplomacy.Positions.Any(p => p.Country == s.Id)))
                    world = active.ReviewRelations(world, player);
                else if (crossings) world = active.ReviewPassage(world, player);
                player = world.PlayerStates!.States[i];
            }
            var office = player.Office!;
            var monthly = (!player.Retired || player.Seats is { Length: > 0 }) && world.Date.Day == 2 && office.LastReview < world.Date;
            if (!player.Retired) world = active.ReviewCareer(world, player);
            else if (player.HasExecutive && (monthly || ProgrammeCloseDue(office, world.Date) ||
                office.NextReview <= world.Date || office.NextCommitment <= world.Date))
            {
                var reviewed = active.ReviewProgramme(world, player, office);
                if (monthly) reviewed = reviewed with
                {
                    LastReview = world.Date,
                    Interests = PlayerAuthority.Groups(world, player, world.Countries[active._countryIndex[player.Id]],
                        office.Leader, office.Interests)
                };
                world = ReplaceState(world, player with { Office = reviewed });
            }
            if (monthly || office.AuditDue <= world.Date || office.EmergencyUntil <= world.Date ||
                !office.AdditionalRelief.IsDefaultOrEmpty && office.AdditionalRelief.Any(x => x.Until <= world.Date))
                world = active.CabinetMeeting(world, world.PlayerStates!.States[i], monthly);
            foreach (var motion in world.PlayerStates!.States[i].Office!.Agenda)
            {
                if (motion.Review > world.Date) continue;
                world = active.ResolveAgenda(world, player.Id);
                // A ruling can create a dispute or change a sanction.
                active = For(world);
                break;
            }
            if ((!player.Retired || player.HasExecutive) && world.PlayerStates!.States[i].Office?.Agreement != null)
                world = active.ReviewCoalition(world, world.PlayerStates.States[i]);
            if (monthly && world.PlayerStates!.States[i] is { HasExecutive: true, InOffice: true } incumbent)
            {
                world = active.ConveneCouncil(world, incumbent);
                world = active.ReviewProgrammePolitics(world, world.PlayerStates!.States[i]);
            }
            if (world.PlayerStates!.States[i] is { HasExecutive: true, InOffice: true, Office.Continuity: { } plan } current &&
                (monthly || plan.Civic.Matters.Any(x => x.Result == null && x.Due <= world.Date)))
                world = active.ReviewCivic(world, current, monthly);
            if (world.PlayerStates!.States[i].Office?.Continuity != null)
                world = active.ReviewInstructions(world, world.PlayerStates.States[i]);
        }
        if (world.PlayerStates!.States.Any(s => !s.Conferences.IsDefaultOrEmpty))
            world = (active ?? For(world)).ReviewConferences(world);
        if (world.PlayerStates!.States.Any(s => !s.Obligations.IsDefaultOrEmpty))
            world = (active ?? For(world)).ServiceObligations(world);
        // A vote near the end of the loop can start a war with a government
        // already reviewed today. Refresh both sides before publishing the day.
        if (ChangedBelligerents(security, world.Security!) is { } changedWars)
            foreach (var player in world.PlayerStates!.States)
                if (player.Status is "Founded" or "Cabinet" && player.Diplomacy != null && changedWars.Contains(player.Id))
                    world = (active ??= For(world)).ReviewRelations(world, player);
        return ReviewSeats(world.PlayerStates?.Proposals == null ? world : (active ?? For(world)).ExpireTalks(world));
    }

    private static WorldState RecordState(WorldState world, PlayerState before, PlayerState after, WorldEvent notice) =>
        world with
        {
            PlayerStates = world.PlayerStates! with { States = world.PlayerStates.States.Replace(before, after) },
            Events = world.Events.Add(notice)
        };

    private (WorldState World, PlayerState State) WithdrawBeforeIndependence(WorldState world, PlayerState state)
    {
        if (_securityMap?.Nuclear is not { } nuclear || world.Security == null) return (world, state);
        var notices = world.Events.ToBuilder();
        var security = nuclear.WithdrawRegion(world.Security, state.Parent, state.Region, world.Date,
            world.Constitution?.States ?? [], notices, out var transfer);
        if (transfer == null) return (world, state);
        var previous = state.Story?.Withdrawal;
        if (previous != null)
            transfer = transfer with
            {
                Dispatched = transfer.Dispatched + previous.Dispatched,
                Diverted = transfer.Diverted + previous.Diverted
            };
        var next = state with { Story = (state.Story ?? new()) with { Withdrawal = transfer } };
        return (world with
        {
            Security = security,
            Events = notices.ToImmutable(),
            PlayerStates = world.PlayerStates! with { States = world.PlayerStates.States.Replace(state, next) }
        }, next);
    }

    private (WorldState World, WorldEngine Engine) Proclaim(WorldState world, PlayerState state)
    {
        var date = world.Date;
        var id = state.Id + "/founding";
        (WorldState, WorldEngine) Cancel(string reason) => (RecordState(world, state,
            state with { Status = "Cancelled", Cancellation = reason, PreviousEvent = id },
            new(id, "state_cancelled", date, state.Parent, state.Region, state.Name + " · Rozdělení se neuskutečnilo",
                reason, state.PreviousEvent)), this);

        if (PlayerProtection.Territories(_scenario, world, includeReservations: false)?.Contains(state.Region) == true)
            return Cancel("Region mezitím převzal jiný hráčský stát.");

        var constitution = world.Constitution ?? new([], [], []);
        var order = constitution.Order ?? TerritorialOrder.Empty;
        if (!_countryIndex.TryGetValue(state.Parent, out var pi) || !_regionIndex.TryGetValue(state.Region, out var ri) ||
            _regionCountries[ri] != pi || _scenario.Countries[pi].Regions.Length < 2 || order.Status(state.Parent)?.Lost == true ||
            _countryIndex.ContainsKey(state.Id) || world.Security?.Administration?.FirstOrDefault(a => a.RegionId == state.Region)
                ?.Sovereign is { } sovereign && sovereign != state.Parent)
            return Cancel("Území už nelze právně oddělit od původní země.");
        var parent = world.Countries[pi];
        if (world.Security == null || _securityMap == null || parent.Institutions is not { HasState: true } ||
            parent.Development?.Observation is not { Population: > 1 } census || state.SignedRules == null)
            return Cancel("Chybí úřad nebo účetní uzávěrka potřebná k předání správy.");
        var people = _regions[ri].Population +
            DisplacementLedger.PresenceChanges(world.Security, world.Migration).GetValueOrDefault(state.Region);
        if (people <= 0 || people >= census.Population)
            return Cancel("Alespoň jedné správě by nezůstali žádní obyvatelé.");

        // Final reconciliation also covers an older save on the eve of
        // independence and deliveries arriving on the day of transfer.
        if (NuclearDiplomacy.NeedsWithdrawal(world.Security, state.Parent, state.Region, date))
            (world, state) = WithdrawBeforeIndependence(world, state);
        var route = FoundingCatalog.Routes.First(r => r.Id == state.Route);
        var movement = order.Movements.FirstOrDefault(m => m.Region == state.Region && m.Parent == state.Parent);
        var separation = Settlement(world, new(state.Id, state.Name, state.Flag.Symbol, state.Parent, [state.Region], date), movement);
        var terms = separation.Terms!;
        if (route.Consensual && terms.TransitPartner == null && NeighboursOf(state.Region).Contains(state.Parent))
            separation = separation with { Terms = terms with { TransitPartner = state.Parent } };
        else if (!route.Consensual && terms.TransitPartner == state.Parent)
            separation = separation with { Terms = terms with { TransitPartner = null } };
        var pensions = AssignPensions(world, pi, ri, people);
        separation = separation with { Terms = separation.Terms! with { ExternalMoney = true, PensionShares = pensions.Shares } };
        var status = new PoliticalStatus(state.Id, state.Name, separation.Flag, "Independent", date,
            route.Consensual ? null : parent.Id, route.Id == "guarantee" ? state.Terms.Partner : null,
            route.Consensual ? [parent.Id] : [], Predecessor: parent.Id);
        var mandates = route.Id == "vote"
            ? ImmutableArray.Create(new Mandate(state.Region, state.Terms.Support, state.Terms.Turnout, true))
            : [];
        var result = PartitionState(world, separation, mandates, movement, state.Terms.Volunteers, out var volunteers, pensions);
        var child = result.Countries[^1];
        var firstPayment = Math.Min(state.Terms.Compensation * .2,
            Math.Max(0, child.Budget?.Cash - child.Budget?.StabilizationFund ?? 0));
        var old = result.Countries[pi];
        if (firstPayment > 0)
        {
            child = TransferCash(child, -firstPayment);
            old = TransferCash(old, firstPayment);
        }
        child = EnactCharter(child, state, state.Form, date);
        var security = result.Security!;
        var forces = security.Defense.FirstOrDefault(d => d.CountryId == child.Id);
        if (forces != null)
        {
            var service = state.Charter.Service switch
            {
                "compulsory" => "Conscription",
                "mixed" => "Mixed",
                _ => "Volunteer"
            };
            security = security with { Defense = security.Defense.Replace(forces, forces with { ServiceSystem = service }) };
        }
        var seat = state.Terms.Relocate ? _scenario.Countries[pi].Regions.Where(r => r.Id != state.Region)
            .OrderByDescending(r => _scenario.CapitalRegions?.Contains(r.Id) == true)
            .ThenByDescending(r => r.Population).First().Id : null;
        var ledger = new PartitionReport(date, _scenario.Countries[pi].CurrencyId, (double)people / census.Population,
            people, world.Regions[ri].NominalOutput, child.Debt, child.Budget?.Cash ?? 0, child.Budget?.StabilizationFund ?? 0,
            child.InheritedReservesUsd ?? 0, child.Budget?.ForeignFundUsd ?? 0, child.Budget?.PaymentArrears ?? 0,
            child.Banking?.Balance.Deposits ?? 0, child.Banking?.Balance.Loans ?? 0, forces?.ActivePersonnel ?? 0,
            volunteers, security.Stations?.Sites.Count(s => s.Country == child.Id) ?? 0, world.Regions[ri].FoodStock,
            world.Regions[ri].EnergyStock, terms.GridCapacity, separation.Terms!.TransitPartner, seat,
            firstPayment, state.Terms.Compensation - firstPayment)
        {
            PensionRecipients = pensions.Rights?.Recipients ?? (parent.Budget?.Pensions != null ? 0L : null),
            Pensions = pensions.Rights
        };
        var trade = FoundingReactions.Trade(world, parent, state, ledger);
        var guard = state.Story?.Garrison == null && state.Milestone == 0 ? FoundingReactions.Garrison(world, state, route) : null;
        var settled = state with
        {
            Story = (state.Story ?? new()) with { Garrison = state.Story?.Garrison ?? guard, Trade = trade },
            Status = "Founded",
            Partition = ledger,
            DebtHandover = SuccessionFinance.Open(parent, child, _scenario.Countries[pi].Fiscal?.Treasury?.Issues, ledger.Share),
            LanguageDemand = child.Communities is { } groups ? 1 - groups.Native.Share(groups.Law.Official[0])
                : ServiceDemand(state.Region, movement),
            Milestone = 2,
            PreviousEvent = id,
            Monetary = new(ledger.Currency, state.Charter.Money switch
            {
                "own" => "organizing",
                "union" => "negotiating",
                _ => "external"
            }, date)
        };
        var mandate = state.Story?.Appointment is { } appointment ? appointment + " " : "";
        var notice = new WorldEvent(id, "state_founded", date, child.Id, state.Region, state.Name + " · Vyhlášení nezávislosti",
            $"{route.Proclamation} {mandate}{(guard == null ? "" : guard.Text + " ")}{trade.Text}", state.PreviousEvent, PartnerCountryId: parent.Id);
        var ballots = order.Ballots;
        if (ballots?.FirstOrDefault(b => b.Region == state.Region && b.Active) is { } ballot)
            ballots = ballots.Value.Replace(ballot, ballot with { Stage = "Enacted", Changed = date });
        result = RecordState(result, state, settled, notice) with
        {
            Security = security,
            Countries = result.Countries.SetItem(pi, old).SetItem(result.Countries.Length - 1, child),
            Constitution = constitution with
            {
                States = constitution.States.Add(separation),
                Order = order with
                {
                    Governments = order.Governments.Add(status),
                    Movements = [.. order.Movements.Where(m => m.Region != state.Region)],
                    Ballots = ballots
                }
            }
        };
        // The daily review keeps only the last map. Linking each intermediate
        // engine to the next would retain the whole batch until the tick ends.
        var successor = For(result, cache: false);
        var notices = result.Events.ToBuilder();
        var stations = successor._securityMap!.RecountStations(security, date);
        var guarded = successor._securityMap.ReviewStorageControl(stations, date, notices, result.Constitution.States);
        result = successor.FirstRelations(result with { Security = guarded, Events = notices.ToImmutable() }, settled);
        // The parent's response may also have opened a new dispute.
        successor = successor.For(result);
        return (successor.EstablishOffice(result, result.PlayerStates!.Find(settled.Id)!), successor);
    }

    private IEnumerable<string> NeighboursOf(string region)
    {
        foreach (var link in _scenario.Security?.FormationNetwork?.Links ?? [])
        {
            if (link.SeaCrossing || link.FleetOnly || link.BorderKm is not > 0) continue;
            var other = link.From == region ? link.To : link.To == region ? link.From : null;
            if (other != null && _regionIndex.TryGetValue(other, out var ri))
                yield return _scenario.Countries[_regionCountries[ri]].Id;
        }
    }

    private WorldState SettleCompensation(WorldState world, PlayerState state)
    {
        if (state.Partition is not { Outstanding: > 0 } ledger || ledger.Outstanding <= state.Paid ||
            world.Constitution?.Order?.Status(state.Id)?.Lost == true) return world;
        var index = _countryIndex[state.Id];
        var seller = _countryIndex[state.Parent];
        var child = world.Countries[index];
        var parent = world.Countries[seller];
        if (child.Budget is not { } budget || parent.Budget == null) return world;

        // Twenty-four equal instalments in the predecessor's currency. A
        // missed payment stays due, including after a monetary transition.
        var months = (world.Date.Year - ledger.On.Year) * 12 + world.Date.Month - ledger.On.Month;
        var due = ledger.Outstanding * Math.Clamp(months / 24d, 0, 1) - state.Paid;
        if (due <= 0) return world;
        var issuer = world.Currencies.First(c => c.Id == ledger.Currency).UnitsPerDollar;
        var rate = world.Currencies[_countryCurrencies[index]].UnitsPerDollar / issuer;
        var paid = Math.Min(due, Math.Max(0, budget.Cash - budget.StabilizationFund) / rate);
        var late = paid + .000001 < due ? state.Late + 1 : 0;
        var updated = state with { Paid = state.Paid + paid, Late = late };
        if (paid > 0)
            world = world with
            {
                Countries = world.Countries.SetItem(index, TransferCash(child, -paid * rate))
                    .SetItem(seller, TransferCash(parent, paid * world.Currencies[_countryCurrencies[seller]].UnitsPerDollar / issuer))
            };
        if (late == 1 || late == 0 && state.Late > 0 || state.Paid < ledger.Outstanding && updated.Paid >= ledger.Outstanding)
            world = world with
            {
                Events = world.Events.Add(new($"{state.Id}/compensation/{world.Date:yyyyMMdd}", "state_compensation",
                    world.Date, state.Id, state.Region, late > 0 ? "Prodlení s náhradou" : "Vypořádání závazků",
                    late > 0 ? "Volná hotovost nestačila na splátku." : "Splatné závazky byly uhrazeny.",
                    state.PreviousEvent, PartnerCountryId: parent.Id))
            };
        return ReplaceState(world, updated);
    }

    internal static double TransferBalance(BudgetAccounts budget, double amount)
    {
        var cash = budget.Cash + amount;
        // A final instalment can consume the whole free balance. Avoid a
        // rounding overdraft without masking an actual unfunded payment.
        if (amount < 0 && cash < budget.StabilizationFund &&
            -amount <= Math.BitIncrement(budget.GrantCapacity))
            return budget.StabilizationFund;
        return cash;
    }

    // Only transfers between closes require a bridge from the last published cash balance.
    private static CountryState TransferCash(CountryState country, double amount, bool duringSettlement = false) => country with
    {
        Budget = country.Budget! with { Cash = TransferBalance(country.Budget, amount) },
        PublicAccounts = duringSettlement || country.PublicAccounts is not { } publicAccounts ? country.PublicAccounts : publicAccounts with
        {
            BeforeTransfer = publicAccounts.BeforeTransfer ?? TreasuryOpening.Read(country)
        }
    };
}
