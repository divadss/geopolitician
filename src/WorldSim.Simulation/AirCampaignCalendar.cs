using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The tactical layer uses the same inventories as strategic raids. It runs
// after those raids, before today's casualty ledger is settled.
internal sealed partial class AirCampaignCalendar(Scenario scenario, SecurityDefinition rules,
    Func<DateOnly, CalibrationParameters>? tuning = null)
{
    // A temporary pier belongs to the expedition even on a hostile shore.
    internal static bool ValidBase(AirContact contact, string controller) =>
        contact.Target is not (StrikeTarget.Port or StrikeTarget.Airfield) || controller == contact.Enemy;

    // Keep the existing limited-theatre protection even before a front
    // has a measured width. It applies to targets outside the battle too.
    private readonly HashSet<string> _limited = scenario.Countries.Where(Microstates.Includes)
        .SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
    private readonly FormationRoutes _routes = new(scenario, rules.FormationNetwork!);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly ILookup<string, CivilTerminal> _airports = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode == "airport").ToLookup(t => t.RegionId);

    private sealed class Wing(DefenseState force, AirCampaignState account, AirCapabilities tech,
        IntelligenceService? intelligence, int strength)
    {
        internal DefenseState Force = force;
        internal required IReadOnlyList<EquipmentInventoryEntry> OpeningInventory;
        internal string Id => Force.CountryId;
        internal AirCampaignState Account = account;
        internal readonly AirCapabilities Tech = tech;
        internal readonly IntelligenceService? Intelligence = intelligence;
        internal readonly Dictionary<string, ArmyFormation> Groups = ArmyFormations.For(force.Composition!).ToDictionary(g => g.Id);
        internal readonly List<FlightPool> Aircraft = [];
        private ILookup<string, FlightPool>? bySite;
        private AirBases? bases;
        internal AirBases Bases() => bases ??= new(this);
        // The roster is fixed after opening. Slots retain their mutable readiness.
        internal ILookup<string, FlightPool> Sites => bySite ??= Aircraft.ToLookup(p => p.Region);
        internal IEnumerable<FlightPool> BasedAt(string region) => Sites[region];
        internal FormationRoutes.SiteGrid? Grid, ScreenGrid;
        internal double Surface;
        internal ContactSelection? Selection;
        internal readonly ILookup<string, AirContact> Reports = (force.AirCampaign?.Contacts ?? [])
            .Where(c => c.Source == force.CountryId).ToLookup(c => c.Enemy);

        internal readonly Dictionary<string, int> Runway = [];
        internal readonly Dictionary<string, (string Host, int Free)> Staging = [];
        internal int Strength = strength;
        internal AirSupport Support;
        internal NavalCapabilities Fleet;
        internal CarrierCapability Deck;
        // Aircraft and ship launches update this shared balance. Carrier launches
        // change deck slots, not the service plan or the daily stock ceiling.
        private StrikeReserve? stock;
        internal StrikeReserve Stock(DateOnly date) => stock ??= StrikeOperations.Stock(Force, date);
        internal void Spend(DateOnly date, int sorties, bool sea = false, string? region = null)
        {
            Force = StrikeOperations.Spend(Force, date, sorties, sea, Stock(date), region);
            stock = Force.Strikes;
        }

        internal int Refuelling;
        internal int Jammers;
        internal int Warning;
        internal int Used;
        internal int Committed;
        internal int Losses;
        internal int Missions;
        internal int Uncrewed;
        internal readonly Dictionary<string, int> Screens = [];
        internal bool AssetsLoaded;
    }

    // Range envelopes bound a whole base even after tanker depletion.
    // Free aircraft, damaged decks and runway capacity remain live checks.
    private sealed class AirBases
    {
        internal readonly FlightPool[] Pools;
        internal readonly List<FlightPool> Fighters = [];
        internal readonly List<(string Region, int Start, int End, double Normal, double Extended)> Sites = [];

        internal AirBases(Wing wing)
        {
            Pools = new FlightPool[wing.Aircraft.Count];
            for (int i = 0; i < Pools.Length; i++)
            {
                var pool = wing.Aircraft[i];
                pool.Order = i;
                if (pool.Group.Type != EquipmentType.Fighters) continue;
                Fighters.Add(pool);
            }
            int next = 0;
            foreach (var site in wing.Sites)
            {
                int start = next;
                double normal = 0, extended = 0;
                foreach (var pool in site)
                {
                    Pools[next++] = pool;
                    var role = Role(pool, wing.Tech);
                    pool.WithoutTanker = wing.Support.Radius(role, pool.Group.TechPower, false);
                    pool.WithTanker = wing.Support.Radius(role, pool.Group.TechPower, true);
                    normal = Math.Max(normal, pool.WithoutTanker);
                    extended = Math.Max(extended, pool.WithTanker);
                }
                Sites.Add((site.Key, start, next, normal, extended));
            }
        }
    }

    internal sealed class FlightPool(string region, EquipmentTechGroup group, string? model,
        bool purchased, bool deck, int available)
    {
        internal readonly string Region = region;
        internal readonly EquipmentTechGroup Group = group;
        internal readonly string? Model = model;
        internal readonly bool Purchased = purchased;
        internal readonly bool Deck = deck;
        internal int Free = available;
        internal int? Carrier;
        internal int Order;
        // Set when the base index is built, before selection or interception.
        internal double WithTanker, WithoutTanker;
    }

    private Wing Open(DefenseState force, SecurityState state, DateOnly date)
    {
        var old = force.AirCampaign;
        var days = old == null ? 0 : Math.Max(0, date.DayNumber - old.On.DayNumber);
        var supply = force.Stores?.Availability ?? 1;
        var funding = force.ApprovedMonthlyBudget > 0 ? Math.Clamp((force.LastMonthlySpending ??
            force.ApprovedMonthlyBudget.Value) / force.ApprovedMonthlyBudget.Value, 0, 1) : 0;
        var support = supply * funding * (force.Sustainment is { } sustain ? sustain.AirCoverage * sustain.FuelCoverage * (.65 + .35 * (sustain.Capacity?.AirTraining ?? 1)) : 1);
        var planes = force.Composition!.Services.Sum(s => s.Plan.Aircraft ?? 0);
        var estimate = rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId);
        var era = date.AddYears(tuning?.Invoke(date).AirTechnologyYearOffset ?? 0);
        var profile = EquipmentTechnology.Opening(force.CountryId, estimate?.TechBaseline ?? (int)force.Readiness);
        var tech = AirCapabilities.For(force, era, profile.Air / 100d);
        // The wing loads its assets before it can take aircraft losses. Keep
        // the standing inventory separate from delivered wings at each base.
        var national = EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
        IReadOnlyList<EquipmentInventoryEntry> inventory = force.EquipmentPurchases is { IsEmpty: false }
            ? [.. national, .. EquipmentRoster.PurchasesAt(force, date)] : national;
        var air = AirSupport.From(force, era, profile.Air, inventory, estimate?.Airframes != null);
        var fleet = NavalCapabilities.FromInventory(rules, force, date, inventory);
        var ships = OverseasCalendar.Fleet(force, date);
        var magazines = OverseasCalendar.Fleet(force, date, operational: false) * (1 + fleet.Ships.Weapons) + Math.Sqrt(fleet.Shore);
        var stores = Math.Max(1 + 16 * (tech.Armed + tech.Loitering), planes * 1.8);
        var industry = .3 + .7 * (force.Stores?.Conversion ?? .25);
        var account = new AirCampaignState(date, Math.Max(0, (old?.CrewFatigue ?? 0) - days * .09),
            Math.Max(0, (old?.Maintenance ?? 0) - days * .08 * support),
            Math.Max(0, (old?.LossPressure ?? 0) - days * .025),
            Math.Min(stores, (old?.Stores ?? stores) + days * stores * support * industry * .045),
            force.Conventional?[MissileKind.AntiShip].Quantity ?? Math.Min(magazines, (old?.AntiShip ?? magazines) + days * magazines * support * industry * .018),
            [.. (old?.Contacts ?? []).Where(c => AirCapabilities.Freshness(c, date) > .05)]);
        var wing = new Wing(force, account, tech, IntelligenceCalendar.Service(state, force.CountryId),
            Math.Max(1, planes))
        {
            OpeningInventory = national,
            Surface = ships,
            Support = air,
            Fleet = fleet,
            Deck = CarrierCapability.For(rules, force.CountryId, profile.Deck),
            Refuelling = air.Refuelling,
            Warning = air.Warning,
            Jammers = air.Jammers
        };
        foreach (var permit in state.Stations?.Agreements ?? [])
        {
            if (permit.Guest != wing.Id || !MayStage(state, permit, date) || !_airports.Contains(permit.Region)) continue;
            var ground = state.Stations!.Sites.Where(s => s.Country == wing.Id && s.Region == permit.Region &&
                s.Host == permit.Host && s.Condition > 0).Sum(s => s.Permanent + s.Temporary);
            if (ground <= 0) continue;
            var host = state.Defense.FirstOrDefault(f => f.CountryId == permit.Host);
            if (host == null || host.Governance?.CanAuthorize == false) continue;
            var slots = Math.Min(36, Math.Min(permit.Capacity, ground) / 60) * support * StrikeOperations.Availability(host, permit.Region, date);
            wing.Staging[permit.Region] = (permit.Host, (int)slots);
        }
        var guided = stores * air.Precision;
        wing.Account = account with
        {
            Precision = force.Conventional?[MissileKind.AirToGround].Quantity ?? Math.Min(guided, (old?.Precision ?? guided) +
            days * guided * support * industry * .022)
        };
        // Split the national escort allowance once across all theatres. Rounding
        // cumulative shares keeps the sum bounded even for small detachments.
        var navy = wing.Groups.Values.Where(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0).ToArray();
        var total = navy.Sum(g => g.Personnel);
        // Keep a finite part of the escort allowance with active decks, even if a
        // small home formation received the carrier through regional apportionment.
        var screens = (int)Math.Min(ships * 2, Math.Sqrt(fleet.Defence) + ships * .4);
        var reserve = (int)Math.Floor(screens * .5 * fleet.Escorts);
        foreach (var carrier in force.Composition.CarrierAirGroups ?? [])
        {
            if (reserve == 0) break;
            if (!wing.Groups.TryGetValue(carrier.FormationId, out var ship) || !StrikeOperations.ReadySailors(ship, date)) continue;
            var assigned = Math.Min(2, reserve);
            reserve -= assigned;
            screens -= assigned;
            wing.Screens[ship.RegionId] = wing.Screens.GetValueOrDefault(ship.RegionId) + assigned;
        }
        int allocated = 0, personnel = 0;
        foreach (var group in navy.OrderByDescending(g => g.Personnel).ThenBy(g => g.Id, StringComparer.Ordinal))
        {
            personnel += group.Personnel;
            var share = (int)Math.Round(screens * (double)personnel / total);
            if (StrikeOperations.ReadySailors(group, date))
                wing.Screens[group.RegionId] = wing.Screens.GetValueOrDefault(group.RegionId) + share - allocated;
            allocated = share;
        }
        if (support <= 0 || force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false)
            wing.Missions = int.MaxValue;
        return wing;
    }

    private void Load(Wing wing, DateOnly date, IReadOnlyDictionary<string, string> controllers, SecurityState security)
    {
        if (wing.AssetsLoaded) return;
        wing.AssetsLoaded = true;
        var force = wing.Force;
        var roster = force.Composition!;
        var national = wing.OpeningInventory;
        var aircraft = EquipmentRoster.ByRegion(national,
            roster, EquipmentCategory.Aircraft);
        var groups = wing.Groups.Values.Where(g => StrikeOperations.ReadyAircrew(g, date) &&
                _routes.CanUseAirfield(wing.Id, g.RegionId, date, controllers, security.BufferRegions, security))
            .GroupBy(g => g.RegionId).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var area in groups)
        {
            var id = area.Key;
            var crews = area.Sum(g => g.Personnel);
            var usable = StrikeOperations.Availability(force, id, date);
            var terminal = _airports[id].Sum(t => (double)t.MonthlyCapacity.Passengers);
            wing.Runway[id] = (int)(Math.Min(120, Math.Min(crews / 2d, 6 + Math.Sqrt(terminal) / 18 + Math.Sqrt(crews) / 3)) * usable);
            IEnumerable<EquipmentInventoryEntry> inventory = aircraft(id);
            if (force.EquipmentPurchases is { IsEmpty: false })
                inventory = inventory.Concat(EquipmentRoster.PurchasesAt(force, date, id));
            foreach (var item in inventory)
            {
                if (item.Category != EquipmentCategory.Aircraft) continue;
                var models = EquipmentRoster.AircraftGroups(item);
                for (var i = 0; i < models.Count; i++)
                {
                    var group = models[i];
                    if (group.Type is not (EquipmentType.Fighters or EquipmentType.Bombers)) continue;
                    var capability = ServiceTechnology.For(force, item.Category, group.TechPower, date, item.Purchased);
                    var count = (int)Math.Ceiling(EquipmentRoster.Serviceable(group) * capability.Availability);
                    if (count > 0) wing.Aircraft.Add(new(id, group, item.Model, item.Purchased, false, count));
                }
            }
        }
        // Deck aircraft are reserved by EquipmentRoster.ByRegion. Retain the
        // real fighter type for losses instead of inventing a second fleet.
        if (roster.CarrierAirGroups is not { Length: > 0 } carriers) return;
        var deck = national.Where(e => e.Category == EquipmentCategory.Aircraft)
            .SelectMany(e => EquipmentRoster.AircraftGroups(e).Where(g => g.Type == EquipmentType.Fighters)
                .Select(g => new FlightPool("", g, e.Model, false, true, EquipmentRoster.Serviceable(g)))).ToArray();
        foreach (var carrier in carriers)
        {
            var launch = wing.Groups.TryGetValue(carrier.FormationId, out var ship) && carrier.Flight == null &&
                StrikeOperations.OnDuty(ship, date) &&
                (ship.Mission != null || !_owners.ContainsKey(ship.RegionId));
            var assigned = carrier.Fighters;
            var free = launch ? (int)Math.Ceiling(assigned * wing.Fleet.Decks.Availability *
                (.6 + .4 * (wing.Deck.NuclearShare + (1 - wing.Deck.NuclearShare) * wing.Fleet.Endurance))) : 0;
            foreach (var pool in deck)
            {
                var reserved = Math.Min(assigned, pool.Free);
                pool.Free -= reserved;
                assigned -= reserved;
                var count = Math.Min(free, reserved);
                if (count == 0) continue;
                wing.Aircraft.Add(new(ship!.RegionId, pool.Group, pool.Model, false, true, count) { Carrier = carrier.Ship });
                free -= count;
            }
        }
    }

    internal static bool MayStage(SecurityState state, StationAgreement permit, DateOnly date) =>
        permit.Usable(MilitaryBranch.Air, date, state, ArmyFormations.Controllers(state));

    // A calendar may process concurrent replays. Only one caller can own
    // this set of empty selections and every result is a detached snapshot.
    private Stack<ContactSelection>? _selections;

    internal SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var wars = state.Disputes.Where(w => w.WarSince < date && w.PeaceOn == null && w.DomesticOpposition == null &&
            !WarStrategyCalendar.Paused(w) && !CeasefireNegotiations.General(w, state.CeasefireOffers, date) &&
            (w.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil == null) ||
            w.Campaign is { Engaged.Length: > 0 } ||
            // An air-only opening does not require a fictitious ground battle.
            w.Battles.Length == 0 && w.Surrender == null && w.WarSince <= date.AddDays(-7) &&
                w.Chronicle is { } history && !ConflictEvolution.Approved(history) ||
            w.Campaign is { Theatre: not null, MaritimeDays: >= 4 } && WarEffort.Level(w) >= .6 &&
            w.Battles.All(b => b.ClosedOn != null) && w.Chronicle is { QuietDays: < 30 } h && !ConflictEvolution.Approved(h))).OrderByDescending(WarEffort.Pressure).ThenBy(w => w.Id, StringComparer.Ordinal).ToArray();
        if (wars.Length == 0)
        {
            _selections = null;
            _channels = null;
            return state;
        }
        var unused = Interlocked.Exchange(ref _selections, null) ?? new Stack<ContactSelection>();
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var wings = new Dictionary<string, Wing>();
        var controllers = ArmyFormations.Controllers(state);
        bool Valid(AirContact contact) => ValidBase(contact,
            controllers.GetValueOrDefault(contact.Region, _owners.GetValueOrDefault(contact.Region, "")));
        var reports = ImmutableArray.CreateBuilder<StrategicIncidentRecord>();
        var history = state.StrategicHistory ?? [];
        var legacy = StrategicIncidentCalendar.NewestFirst(history).TakeWhile(r => r.Incident.On == date)
            .Where(r => r.Incident.Kind == StrategicIncidentKind.Bombardment)
            .Select(r => r.Incident.CountryId).ToHashSet();
        var blocked = (state.BufferRegions ?? []).ToHashSet();
        blocked.UnionWith(_limited);
        var assessed = StrategicIncidentCalendar.NewestFirst(history)
            .TakeWhile(r => date.DayNumber - r.Incident.On.DayNumber <= 5)
            .Where(r => r.Mission is { Assessed: true, Hits: > 0 })
            .Select(r => Identity(r.Mission!.Contact)).ToHashSet();
        var targets = new TargetIndex(_routes);
        var tasks = new PriorityQueue<AirContact, (double Score, int Order)>();
        var candidates = new List<(AirContact, (double, int))>();
        var claimed = new HashSet<(string, StrikeTarget, string)>();
        Dictionary<(string, string), double>? trustByPair = null;
        var exchanges = new Dictionary<string, ILookup<string, AirContact>>();
        WarOpposition? opposition = null;
        WarOpposition Conflicts() => opposition ??= new(state, date);
        var previous = _channels;
        Dictionary<(string War, string Enemy, StrikeTarget Target, string Key), uint[]>? channels = null;
        foreach (var war in wars)
        {
            var actors = war.Members().Where(p => p.On <= date && (p.JointDeclaration ||
                war.Campaign?.Engaged.Contains(p.CountryId) == true ||
                war.Battles.Any(b => b.ClosedOn == null && b.Coalition?.Any(m => m.CountryId == p.CountryId && m.LeftOn == null) == true)))
                .Select(p => p.CountryId).Prepend(war.SideA).Append(war.SideB).Distinct()
                .Where(id => forces.GetValueOrDefault(id)?.Composition != null).Order(StringComparer.Ordinal).ToArray();
            foreach (var id in actors)
                if (!wings.ContainsKey(id)) wings[id] = Open(forces[id], state, date);
            var reality = new Dictionary<(string War, string Enemy, StrikeTarget Target, string Key), AirContact>();
            // All observers on one side share a single ordered signal list.
            // Build it in actor order and let parallel scans borrow it read-only.
            var views = actors.GroupBy(war.SideOf).Select(side =>
            {
                var first = side.First();
                var enemies = actors.Where(other => war.Opposes(first, other)).ToHashSet();
                var capacity = actors.Length >= 16 && previous != null ?
                    (int)((long)previous.Count * enemies.Count / actors.Length) : 0;
                return (Side: side, Enemies: enemies, Signals: new List<Signal>(capacity));
            }).ToArray();
            var incoming = new List<Signal>();
            var areas = new BattleAreas(war);
            var warChannel = RandomEventCalendar.Hash(war.Id);
            foreach (var actor in actors)
            {
                incoming.Clear();
                var inventory = state.NuclearAffairs?.Countries.GetValueOrDefault(actor)?.Doctrine?.Inventory;
                foreach (var c in Observe(war, forces[actor], date, wings[actor], areas, inventory))
                {
                    if (!_owners.TryGetValue(c.Region, out var owner) || !Valid(c) || blocked.Contains(c.Region) ||
                        !Maritime(c.Target) && !war.Involves(controllers.GetValueOrDefault(c.Region, owner))) continue;
                    var identity = Identity(c);
                    if (!reality.TryAdd(identity, c)) continue;
                    uint[]? row = null;
                    if (actors.Length >= 16)
                    {
                        channels ??= new(previous?.Count ?? 0);
                        channels[identity] = row = previous?.GetValueOrDefault(identity) ?? new uint[_observers.Count];
                    }
                    incoming.Add(SignalFor(c, identity.Key, row, wings[actor], date, areas.FrontRegion(c)));
                }
                if (incoming.Count == 0) continue;
                foreach (var view in views)
                    if (view.Enemies.Contains(actor)) view.Signals.AddRange(CollectionsMarshal.AsSpan(incoming));
            }
            var hostiles = new Dictionary<string, HashSet<string>>(actors.Length);
            using var observed = new Reconnaissance(actors.Length);
            foreach (var (side, enemies, signals) in views)
            {
                observed.Prepare(side, signals);
                foreach (var id in side) hostiles[id] = enemies;
            }
            void Scan(string id) => Detect(war, wings[id], date, observed[id]);
            var workers = SecuritySimulation.PlanningWorkers(actors.Length, reality.Count, Environment.ProcessorCount);
            if (workers == 1)
            {
                foreach (var id in actors) Scan(id);
            }
            else
            {
                Parallel.For(0, actors.Length, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    i => Scan(actors[i]));
            }
            var pressure = WarEffort.Pressure(war);
            var principals = war.Members().Where(p => p.JointDeclaration).Select(p => p.CountryId).ToHashSet();
            Dictionary<string, double[]>? local = actors.Length > 2 && reality.Count > ContactSelection.Limit &&
                areas.Regions.Count > 0 ? new(actors.Length) : null;
            foreach (var id in actors)
            {
                var wing = wings[id];
                if (wing.Selection == null)
                {
                    wing.Selection = unused.TryPop(out var empty) ? empty :
                        new ContactSelection(Math.Min(ContactSelection.Limit, wing.Account.Contacts.Length));
                    foreach (var c in wing.Account.Contacts)
                        if (Valid(c)) wing.Selection.Offer(c, date);
                }
                var selection = wing.Selection;
                selection.Offer(observed[id]);
                // A partner can pass on its own recent reports about the shared enemy.
                // Keep the original timestamp, prohibit relays and check the target again.
                foreach (var partner in CampaignViability.Partners(war, id))
                {
                    if (!forces.TryGetValue(partner, out var source) || source.AirCampaign == null ||
                        Conflicts().Since(id, partner) != null) continue;
                    var enemy = war.SideA == id ? war.SideB : war.SideA;
                    if (!exchanges.TryGetValue(partner, out var index))
                        exchanges[partner] = index = wings.TryGetValue(partner, out var friend) ? friend.Reports :
                            source.AirCampaign.Contacts.Where(c => c.Source == partner).ToLookup(c => c.Enemy);
                    foreach (var c in index[enemy])
                        if (c.Seen < date && AirCapabilities.Freshness(c, date) >= .16 && Valid(c))
                            selection.Offer(c, date, .68, war.Id);
                }
                var factors = local == null ? null : local[id] = new double[actors.Length];
                var otherWars = actors.Length > 2 && state.Disputes.Length > 1 && Conflicts().InMultipleWars(id);
                for (var i = 0; i < actors.Length; i++)
                {
                    var ally = actors[i];
                    // Co-belligerents in one campaign can be at war elsewhere.
                    if (ally == id || hostiles[id].Contains(ally) || otherWars && Conflicts().Since(id, ally) != null) continue;
                    if (trustByPair == null)
                    {
                        trustByPair = [];
                        foreach (var pact in state.DefensePacts ?? [])
                        {
                            if (pact.Since > date || pact.DissolvedOn != null) continue;
                            var value = Math.Clamp(.65 + .003 * pact.Credibility, .65, .95);
                            foreach (var a in pact.Members)
                                foreach (var b in pact.Members)
                                    if (a != b) trustByPair.TryAdd((a, b), value);
                        }
                    }
                    var trust = trustByPair.GetValueOrDefault((id, ally), .68);
                    var factor = Math.Min(1, trust + .08 * wing.Support.Satellites);
                    selection.Offer(observed[ally], factor);
                    // Same-side observers share exactly the same enemy set.
                    if (factors != null && ReferenceEquals(hostiles[id], hostiles[ally])) factors[i] = factor;
                }
            }
            if (local != null) FrontReports(war, areas, date, actors, observed, wings, local);
            foreach (var id in actors)
            {
                var wing = wings[id];
                var selection = wing.Selection!;
                var known = selection.Snapshot();
                if (wing.Account.Contacts != known) wing.Account = wing.Account with { Contacts = known };
                if (legacy.Contains(id) || wing.Missions == int.MaxValue ||
                    id == war.Initiator && war.Chronicle?.Operation?.Posture is "Withdraw" or "Defence" or "Embargo" or "Support") continue;
                var principal = id == war.SideA || id == war.SideB || principals.Contains(id);
                var sustained = principal && pressure >= .6 && wing.Force.Stores?.Availability is not < .6;
                var missionLimit = principal ? Math.Clamp(1 + wing.Strength / (sustained ? 120 : 170), 1, sustained ? 9 : 6) : 1;
                if (wing.Missions >= missionLimit || Draw(date, war.Id, "tempo/" + id) >
                    (.26 + .56 * pressure + .002 * wing.Force.Readiness + (id == war.Initiator && war.Chronicle?.Operation?.Posture == "Air" ? .12 : 0)) * (1 - .7 * wing.Account.LossPressure) * (principal ? 1 : .35)) continue;
                candidates.Clear();
                var mandate = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true);
                var goal = mandate?.Primary;
                var reaction = CampaignPolicy.Reaction(mandate);
                var defensive = reaction != null;
                if (defensive) missionLimit = Math.Max(1, missionLimit / 2);
                var observer = RandomEventCalendar.Append(RandomEventCalendar.Hash(id), "/");
                foreach (var c in known)
                {
                    if (c.War != war.Id || !hostiles[id].Contains(c.Enemy) || blocked.Contains(c.Region) || areas.UnderCeasefire(c) ||
                        (mandate?.Consent is { Permitted: false } || reaction is "defend" or "recover" or "talks" ||
                        mandate != null && CampaignPolicy.Outside(mandate, c.Region)) &&
                        (controllers.GetValueOrDefault(c.Region) ?? _owners.GetValueOrDefault(c.Region)) != id) continue;
                    if (!GeneralStaff.StrikeAllowed(wing.Force.Council, date,
                        (controllers.GetValueOrDefault(c.Region) ?? _owners.GetValueOrDefault(c.Region)) == id, c.Target)) continue;
                    var freshness = AirCapabilities.Freshness(c, date);
                    if (!(freshness >= .16)) continue;
                    var score = Priority(c, war, goal) + .4 * freshness +
                        RandomEventCalendar.Roll(scenario.EventSeed, date, warChannel, TargetKey(observer, c));
                    candidates.Add((c, (-score, candidates.Count)));
                }
                // Heapify once. Ties keep the original contact order, including
                // when several high-priority flights turn out to be infeasible.
                tasks.Clear();
                tasks.EnqueueRange(candidates);
                var fixedTargets = 0;
                // Failed range or capacity checks do not consume a sortie.
                // All candidate targets for this slot share its random channel.
                FlightOrder? order = null;
                while (wing.Missions < missionLimit && tasks.TryDequeue(out var task, out _))
                {
                    var identity = Identity(task);
                    var key = (task.Enemy, task.Target, identity.Key);
                    if (claimed.Contains(key)) continue;
                    var installation = task.Target is StrikeTarget.Port or StrikeTarget.Airfield;
                    if ((installation || task.Target == StrikeTarget.Pier) && !reality.ContainsKey(identity)) continue;
                    if (installation && (!Valid(task) || fixedTargets >= Math.Max(1, missionLimit / 3) ||
                        assessed.Contains(identity))) continue;
                    Load(wing, date, controllers, state);
                    var defender = wings[task.Enemy];
                    Load(defender, date, controllers, state);
                    var accurate = !task.FalseReport && reality.TryGetValue(identity, out var now) && now.Region == task.Region &&
                        now.Position == task.Position;
                    order ??= PlanFlight(wing, war.Id, date);
                    var report = Fly(wing, defender, war, task, accurate, date, targets, order.Value, pressure, areas.Line(task));
                    if (report == null) continue;
                    order = null;
                    reports.Add(report);
                    if (installation) fixedTargets++;
                    claimed.Add(key);
                    if (report.Mission!.Assessed)
                    {
                        selection.Remove(task);
                        wing.Account = wing.Account with { Contacts = wing.Account.Contacts.Remove(task) };
                    }
                    events.Add(new(report.EventId, report.MissileFlight != null ? "naval_missile" : "air_raid", date,
                        id, task.Region, report.Mission.Hits > 0 ? "Military strike" : "Raid repelled or missed",
                        war.Name, null, PartnerCountryId: task.Enemy));
                }
            }
        }
        _channels = channels;
        if (wings.Count == 0) return state;
        unused.Clear();
        foreach (var wing in wings.Values)
        {
            if (wing.Selection is { } selection)
            {
                selection.Reset();
                unused.Push(selection);
            }
            var load = Math.Min(1, wing.Used / (.18 * wing.Strength));
            var account = wing.Account;
            var fatigue = Math.Min(1, account.CrewFatigue + .22 * load);
            var maintenance = Math.Min(1, account.Maintenance + .14 * load);
            var losses = Math.Min(1, account.LossPressure + 3d * wing.Losses / Math.Max(10, wing.Used));
            forces[wing.Id] = wing.Force with
            {
                AirCampaign = account with
                { CrewFatigue = fatigue, Maintenance = maintenance, LossPressure = losses }
            };
        }
        Interlocked.Exchange(ref _selections, unused);
        return state with
        {
            Defense = [.. state.Defense.Select(f => forces[f.CountryId])],
            StrategicHistory = reports.Count == 0 ? state.StrategicHistory : (state.StrategicHistory ?? []).AddRange(reports)
        };
    }
}
