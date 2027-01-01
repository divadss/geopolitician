using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static WorldState ReplaceState(WorldState world, PlayerState state)
    {
        var ledger = world.PlayerStates!;
        var old = ledger.Find(state.Id)!;
        return ReferenceEquals(old, state) ? world : world with { PlayerStates = ledger with { States = ledger.States.Replace(old, state) } };
    }

    private WorldState FirstRelations(WorldState world, PlayerState state)
    {
        var office = new SovereigntyRelations(world.Date, "claim", [], []);
        var parent = world.Countries[_countryIndex[state.Parent]];
        var security = world.Security!;
        var route = FoundingCatalog.Routes.First(r => r.Id == state.Route);
        var pacts = security.DefensePacts ?? [];
        var sponsor = state.Terms.Partner;
        if (sponsor != null && world.Countries.Any(c => c.Id == sponsor && c.Institutions?.HasState == true) &&
            world.Constitution!.Order!.Status(sponsor)?.Lost != true)
        {
            if (state.Route == "guarantee")
            {
                pacts = pacts.Add(new("guarantee-" + state.Id, state.Name + " · Security guarantee", world.Date,
                    false, [state.Id, sponsor], 65, [])
                {
                    Providers = [sponsor],
                    Recipients = [state.Id],
                    Regions = [state.Region]
                });
                office = office with
                {
                    Treaties = [new("guarantee", sponsor, world.Date, Subject: state.Region) { Pact = "guarantee-" + state.Id }]
                };
            }
            if (state.Route == "mediation")
                office = office with { Treaties = [new("observers", sponsor, world.Date, LimitDate(world.Date, 365))] };
        }
        if (state.Partition!.Transit is { } corridor)
            office = office with { Treaties = office.Treaties.Add(new("transit", corridor, world.Date)) };
        // A negotiated partition can include reciprocal rights. Without a
        // ratified clause, the two states may still sign a later convention.
        if (route.Consensual && !security.Disputes.Any(d => d.Opposes(parent.Id, state.Id)) &&
            TreatyBallots.Decide(parent, world.Date, "Mobility", 50 + .2 * state.Terms.Support,
                parent.Institutions?.Government?.Suspended == false, true).Approved)
            office = office with { Treaties = office.Treaties.Add(new("citizenship", parent.Id, world.Date)) };
        var army = security.Defense.FirstOrDefault(d => d.CountryId == parent.Id);
        var loyal = army?.ActivePersonnel ?? 0;
        var scenario = _scenario.Countries[_countryIndex[parent.Id]];
        var loss = state.Partition.Output / Math.Max(1, state.Partition.Output +
            (parent.Development?.Observation.NominalOutputUsd ?? 0) * world.Currencies[_countryCurrencies[_countryIndex[parent.Id]]].UnitsPerDollar);
        var resistance = loyal / Math.Max(1d, loyal + state.Partition.Army);
        var consent = DeploymentAuthorization.Opening(parent, scenario.Charter, world.Date, crisis: true);
        var reaches = StateFrontier.Read(_scenario, world, state.Id).With(parent.Id)?.Civil == true ||
            _scenario.Security?.FormationNetwork?.Ports?.Contains(state.Region) == true &&
            army?.Composition?.Services.Any(s => s.Plan.Branch == MilitaryBranch.Navy && s.Plan.Personnel > 0) == true;
        var supported = office.Treaties.Any(t => t.Kind == "guarantee");
        var risk = state.Terms.Risk switch { 0 => .01, 1 => .075, 2 => .20, 3 => .46, _ => .78 };
        risk = Math.Clamp(risk + .16 * (resistance - .5) + .25 * loss + (state.Terms.Relocate ? .06 : 0) -
            (supported ? .26 : 0) - .18 * (parent.Institutions!.Practice.Axes.CivilianControl / 100) -
            .10 * Math.Min(2, security.Disputes.Count(d => d.Involves(parent.Id) && d.WarSince != null && d.PeaceOn == null)), .01, .94);
        var draw = RandomEventCalendar.Sample(_scenario.EventSeed, world.Date, "response/" + state.Route, state.Region);
        var canFight = reaches && loyal > 0 && army!.Readiness > 10 && consent?.Permitted != false;
        var response = route.Consensual ? "agreement" :
            canFight && draw < risk ? "intervention" :
            draw < risk + .15 ? "blockade" :
            draw < risk + .42 ? "pressure" : "claim";
        var affinity = response switch
        {
            "agreement" => 36,
            "intervention" => -87,
            "blockade" => -64,
            "pressure" => -39,
            _ => -18
        };
        var relations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty)
            .SetItem(BilateralDiplomacy.Key(state.Id, parent.Id), new(affinity, affinity));
        if (sponsor != null && supported)
            relations = relations.SetItem(BilateralDiplomacy.Key(state.Id, sponsor), new(52, 52));
        office = office with { Response = response };
        var explanation = response switch
        {
            "agreement" => "Původní vláda uznala hranici a přijala pravidla vypořádání.",
            "intervention" => "Vláda získala souhlas k nasazení sil kvůli územnímu sporu.",
            "blockade" => "Úřady omezily přeshraniční obchod. Civilní potraviny a léky mají výjimku.",
            "pressure" => "Vláda žádá své partnery, aby s uznáním vyčkali na dohodu.",
            _ => "Vláda vznesla územní nárok a ponechala otevřené jednání."
        };
        var notice = new WorldEvent(state.Id + "/response", "independence_response", world.Date, parent.Id, state.Region,
            "Reakce na osamostatnění", explanation, state.PreviousEvent, PartnerCountryId: state.Id);
        world = RecordState(world, state, state with { Diplomacy = office }, notice) with
        {
            Security = security with { DefensePacts = pacts, DiplomaticRelations = relations }
        };
        if (response == "intervention")
            world = Declare(world, parent.Id, state.Id, notice.Id, consent, "Územní nárok");
        return For(world).ReviewRelations(world, world.PlayerStates!.Find(state.Id)!);
    }

    private static DateOnly LimitDate(DateOnly date, int days) =>
        date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    private static bool CrossingsChanged(SecurityState before, SecurityState after)
    {
        if (before.Administration != after.Administration && !(before.Administration ?? []).SequenceEqual(after.Administration ?? []))
            return true;
        if (before.Occupations != after.Occupations && !(before.Occupations ?? []).Select(o => o.RegionId)
            .SequenceEqual((after.Occupations ?? []).Select(o => o.RegionId))) return true;
        return before.ContestedControl != after.ContestedControl && !(before.ContestedControl ?? []).Select(o => o.RegionId)
            .SequenceEqual((after.ContestedControl ?? []).Select(o => o.RegionId));
    }

    // Changes in battles, popularity or a partner's willingness to stay in a war
    // do not change who is fighting whom. Only reopen the files of governments
    // affected by a declaration, peace, accession or departure.
    private static HashSet<string>? ChangedBelligerents(SecurityState before, SecurityState after)
    {
        if (before.Disputes == after.Disputes) return null;
        HashSet<string>? changed = null;
        static DisputeState? ForeignWar(ImmutableArray<DisputeState> disputes, int i) =>
            i < disputes.Length && disputes[i] is { WarSince: not null, PeaceOn: null, DomesticOpposition: null } war
                ? war : null;
        void Include(DisputeState? war)
        {
            if (war == null) return;
            (changed ??= new(StringComparer.Ordinal)).Add(war.SideA);
            changed.Add(war.SideB);
            foreach (var partner in war.Members()) changed.Add(partner.CountryId);
        }
        for (var i = 0; i < Math.Max(before.Disputes.Length, after.Disputes.Length); i++)
        {
            var a = ForeignWar(before.Disputes, i);
            var b = ForeignWar(after.Disputes, i);
            if (ReferenceEquals(a, b)) continue;
            if (a != null && b != null && a.SideA == b.SideA && a.SideB == b.SideB &&
                (a.Partners == b.Partners && a.Councils == b.Councils ||
                 a.Members().Select(p => (p.CountryId, p.Ally)).SequenceEqual(b.Members().Select(p => (p.CountryId, p.Ally)))))
                continue;
            Include(a);
            Include(b);
        }
        return changed;
    }

    // The defence ledger owns the legal scope and the participating countries.
    // Reconcile both copies of a signed guarantee on a pact change, including
    // old saves which only recorded the two parties and the original district.
    private WorldState ReviewGuarantees(WorldState world, PlayerState player)
    {
        if (player.Diplomacy is not { } office || world.Security?.DefensePacts is not { } pacts) return world;
        ImmutableArray<ForeignAgreement>.Builder? changes = null;
        foreach (var (i, entry) in office.Treaties.Index())
        {
            if (entry.Ended != null || entry.Kind is not ("guarantee" or "provider")) continue;
            var recipient = entry.Kind == "guarantee" ? player.Id : entry.Partner;
            var provider = entry.Kind == "provider" ? player.Id : entry.Partner;
            var region = entry.Subject ?? world.PlayerStates!.Find(recipient)?.Region;
            if (region == null) continue;
            var pact = entry.Pact != null ? pacts.FirstOrDefault(p => p.Id == entry.Pact) :
                pacts.FirstOrDefault(p => p.Since <= entry.On && p.Party(provider) && p.Party(recipient) &&
                    p.DissolvedOn == null && p.CoversRegion(region) && p.Recipients?.Contains(recipient) != false &&
                    p.Providers?.Contains(provider) != false);
            var ended = pact == null || pact.DissolvedOn <= world.Date || !pact.Party(recipient) ||
                !pact.Party(provider) || !pact.CoversRegion(region);
            var paused = !ended && !pact!.Owes(provider, recipient);
            if (!ended && paused == entry.Suspended && entry.Pact == pact!.Id && entry.Subject == region) continue;
            (changes ??= office.Treaties.ToBuilder())[i] = entry with
            {
                Ended = ended ? pact?.DissolvedOn ?? world.Date : null,
                Suspended = paused,
                Pact = pact?.Id ?? entry.Pact,
                Subject = region
            };
        }
        if (changes == null) return world;
        var updated = office with { Treaties = changes.ToImmutable() };
        var order = world.Constitution!.Order!;
        var status = order.Status(player.Id);
        if (status != null && office.Treaties.Any(t => t.Kind == "guarantee"))
        {
            var guarantor = updated.Treaties.LastOrDefault(t => t.Kind == "guarantee" && t.Ended == null && !t.Suspended)?.Partner;
            if (guarantor != status.Guarantor)
                world = world with
                {
                    Constitution = world.Constitution with
                    {
                        Order = order with { Governments = order.Governments.Replace(status, status with { Guarantor = guarantor }) }
                    }
                };
        }
        player = player with { Diplomacy = updated };
        return ReviewRelations(ReplaceState(world, player), player);
    }

    private WorldState ReviewPassage(WorldState world, PlayerState player)
    {
        var office = player.Diplomacy!;
        var borders = StateFrontier.Read(_scenario, world, player.Id).Borders.Where(b => b.Passage)
            .Select(b => b.Country).ToHashSet(StringComparer.Ordinal);
        SeaPassages.AddTransitPartners(world, player.Id, borders);
        ImmutableArray<ForeignPosition>.Builder? changes = null;
        foreach (var (i, p) in office.Positions.Index())
        {
            if (!p.Transit && !borders.Contains(p.Country)) continue;
            var open = borders.Contains(p.Country) && !world.PlayerStates!.Restrictions(player.Id, p.Country, world.Date).Embargo &&
                world.Security?.AtWar(player.Id, p.Country, world.Date) != true &&
                AccessModel.Affinity(_scenario, world, p.Country, player.Id) > -55;
            if (p.Transit != open) (changes ??= office.Positions.ToBuilder())[i] = p with { Transit = open };
        }
        return changes == null ? world : PublishContacts(world, player, office with { Positions = changes.ToImmutable() });
    }

    // A cabinet request is an invitation to act, not an already signed bill.
    // Withdraw obsolete invitations before they can be delegated on expiry.
    private static WorldState PublishContacts(WorldState world, PlayerState state, SovereigntyRelations relations)
    {
        var office = state.Office;
        if (office != null)
            foreach (var request in office.Agenda)
            {
                if (request.Stage != "request" || request.Target is not { } target) continue;
                string? reason;
                if (request.Action == "armistice")
                    reason = world.Security?.Disputes.Any(w => w.Id == target && w.Involves(state.Id) &&
                        w.WarSince != null && w.PeaceOn == null) == true ? null : "changed";
                else
                {
                    var kind = request.Action switch
                    {
                        "corridor" => "transit",
                        "mission" => "embassy",
                        "protection" => "guarantee",
                        "joint" => "federation",
                        "court" => "union",
                        _ => null
                    };
                    if (kind == null) continue;
                    var contact = relations.Positions.FirstOrDefault(p => p.Country == target);
                    reason = contact == null ? "changed" :
                        contact.Basis == "war" ? "war" :
                        relations.Active(kind, target, world.Date) ? "duplicate" :
                        (kind == "transit" ? contact.Transit : kind == "embassy" ? contact.Embassy : contact.Recognition)
                            ? null : "changed";
                }
                if (reason != null)
                    office = Minuted(office with { Agenda = office.Agenda.Remove(request) },
                        MotionRecord(world.Date, request, "cancelled", reason));
            }
        return ReplaceState(world, state with { Diplomacy = relations, Office = office });
    }

    private WorldState ReviewRelations(WorldState world, PlayerState state)
    {
        if (state.Status == "Cabinet")
        {
            // Read the existing diplomatic order without putting a long-standing
            // state through the secession recognition process.
            var relations = state.Diplomacy!;
            var title = world.Constitution?.Order?.Status(state.Id);
            var government = world.Countries[_countryIndex[state.Id]];
            var passages = StateFrontier.Read(_scenario, world, state.Id).Borders
                .Where(b => b.Passage).Select(b => b.Country).ToHashSet(StringComparer.Ordinal);
            SeaPassages.AddTransitPartners(world, state.Id, passages);
            var contacts = ImmutableArray.CreateBuilder<ForeignPosition>();
            foreach (var other in world.Countries)
            {
                var id = other.Id;
                var partner = world.Constitution?.Order?.Status(id);
                if (id == state.Id || other.Institutions?.HasState != true || partner?.Lost == true) continue;
                var conflict = world.Security!.AtWar(state.Id, id, world.Date);
                var recognized = CivilRelations.Recognizes(other, state.Id, title);
                var mutual = recognized && CivilRelations.Recognizes(government, id, partner);
                var score = AccessModel.Affinity(_scenario, world, id, state.Id);
                var measures = world.PlayerStates!.Restrictions(state.Id, id, world.Date);
                var open = !conflict && score > -55;
                var banking = open && mutual && !measures.Sanctions;
                contacts.Add(new(id, conflict ? "war" : measures.Sanctions ? "sanctions" : measures.Embargo ? "embargo" :
                    recognized ? "recognition" : "government", recognized,
                    open && passages.Contains(id) && !measures.Embargo, open && mutual, banking,
                    banking && score >= 0 && other.Budget is { } lender && lender.Cash > lender.StabilizationFund)
                { Sanctions = measures.Sanctions, Embargo = measures.Embargo });
            }
            return PublishContacts(world, state, relations with { Reviewed = world.Date, Positions = contacts.ToImmutable() });
        }
        var order = world.Constitution!.Order!;
        var status = order.Status(state.Id)!;
        if (status.Lost) return world;
        var office = state.Diplomacy!;
        var home = world.Countries[_countryIndex[state.Id]];
        var route = FoundingCatalog.Routes.First(r => r.Id == state.Route);
        var prior = status.Recognition.ToHashSet(StringComparer.Ordinal);
        var frontier = StateFrontier.Read(_scenario, world, state.Id);
        var neighbors = frontier.Borders.Where(b => b.Passage).Select(b => b.Country).ToHashSet(StringComparer.Ordinal);
        SeaPassages.AddTransitPartners(world, state.Id, neighbors);
        var wars = world.Security!.Disputes.Where(d => d.Involves(state.Id)).ToArray();
        var channel = "recognition/" + state.Region;
        var control = frontier.Districts.Any(r => r.Sovereign == state.Id && r.Open);
        var mandate = state.Route == "vote" ? .75 * state.Terms.Support + .25 * state.Terms.Turnout :
            route.Consensual ? 92 : route.Seizure ? 22 : 40;
        var accepted = ImmutableArray.CreateBuilder<string>(status.Recognition.Length);
        var positions = ImmutableArray.CreateBuilder<ForeignPosition>(world.Countries.Length - 1);
        var claimant = status.Claimant;
        var allies = claimant == null ? null : world.Security.DefensePacts?.Where(p => p.DissolvedOn == null && p.Members.Contains(state.Parent))
            .SelectMany(p => p.Members).ToHashSet(StringComparer.Ordinal);
        var age = Math.Max(0, world.Date.DayNumber - state.Effective.DayNumber);
        var performing = !office.Treaties.Any(t => t.Credit?.Overdue == true) && state.Late == 0 &&
            state.DebtHandover is not ({ Advances: > 1e-8 } or { Overdue: > 1e-8 });
        foreach (var other in world.Countries)
        {
            var id = other.Id;
            if (id == state.Id || other.Institutions?.HasState != true || order.Status(id)?.Lost == true) continue;
            var atWar = false;
            foreach (var war in wars)
                if (war.Opposes(state.Id, id, world.Date))
                {
                    atWar = true;
                    break;
                }
            var opinion = AccessModel.Affinity(_scenario, world, id, state.Id);
            var commerce = CivilRelations.Link(other, state.Id);
            var (sanctions, embargo) = world.PlayerStates!.Restrictions(state.Id, id, world.Date);
            var embassy = office.Active("embassy", id, world.Date);
            var guarantor = office.Active("guarantee", id, world.Date);
            var trade = (commerce?.DeliveryMonths ?? 0) > 0;
            var pressure = claimant != null && (allies?.Contains(id) == true ||
                AccessModel.Affinity(_scenario, world, id, state.Parent) > 40);
            var consent = mandate * .52 + .23 * home.GovernmentSupport + .10 * (home.Politics?.Power.Stability ?? 50) +
                (control ? 12 : -24) + (prior.Contains(id) ? 7 : 0) + (trade ? 6 : 0) + .22 * opinion +
                (embassy ? 9 : 0) + Math.Min(10, age / 160d) + (status.UnitedNations ? 8 : 0) -
                (pressure ? office.Response == "pressure" ? 20 : 10 : 0) - (sanctions ? 24 : 0);
            var threshold = 26 + 56 * RandomEventCalendar.Sample(_scenario.EventSeed, state.Effective, channel, id);
            var recognizes = !atWar && (id == state.Parent ? claimant == null : guarantor || consent >= threshold);
            if (recognizes) accepted.Add(id);
            var basis = atWar ? "war" : id == claimant ? "claim" :
                guarantor ? "guarantee" : pressure && !recognizes ? "pressure" : !control ? "control" :
                sanctions ? "sanctions" : embargo ? "embargo" : embassy ? "embassy" : recognizes && route.Consensual ? "agreement" :
                recognizes && trade ? "commerce" : recognizes && state.Route == "vote" ? "mandate" :
                recognizes ? "stability" : "legitimacy";
            var dialogue = !atWar && opinion > -55;
            var credit = dialogue && !sanctions && recognizes && performing && home.EconomyReport != null &&
                home.Budget is { PaymentArrears: <= 0 } && other.Budget is { } lender &&
                lender.Cash > lender.StabilizationFund && (opinion >= 0 || trade);
            var transit = dialogue && !embargo && neighbors.Contains(id);
            var mission = dialogue && recognizes;
            var settlement = dialogue && !sanctions && (trade || recognizes || transit);
            var old = positions.Count < office.Positions.Length ? office.Positions[positions.Count] : null;
            positions.Add(old != null && old.Country == id && old.Basis == basis && old.Recognition == recognizes &&
                old.Transit == transit && old.Embassy == mission && old.Settlement == settlement && old.Credit == credit &&
                old.Sanctions == sanctions && old.Embargo == embargo
                ? old : new(id, basis, recognizes, transit, mission, settlement, credit) { Sanctions = sanctions, Embargo = embargo });
        }
        var recognition = accepted.DrainToImmutable();
        var revised = status with
        {
            Recognition = recognition,
            Status = status.UnitedNations || recognition.Length * 3 >= 2 * positions.Count ? "Independent" :
                recognition.IsEmpty ? "Unrecognized" : "Partial recognition"
        };
        return PublishContacts(world, state, office with { Reviewed = world.Date, Positions = positions.DrainToImmutable() }) with
        {
            Constitution = world.Constitution with { Order = order with { Governments = order.Governments.Replace(status, revised) } }
        };
    }
}
