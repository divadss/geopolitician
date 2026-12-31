using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// All formations see the same start-of-day traffic. Reservations are combined before civil settlement.
internal sealed class MovementDay(Scenario scenario, SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
    DateOnly date, CivilTransportState? civil, IReadOnlyDictionary<string, double>? losses)
{
    internal SecurityState Security => state;
    internal Dictionary<string, DefenseState>? AntiTankIssues { get; set; }
    internal IReadOnlyDictionary<string, double>? EvacuationDemand { get; init; }
    internal Scenario Scenario => scenario;
    internal EquipmentEstimate? Equipment(string country) => scenario.Security?.EquipmentEstimates?.GetValueOrDefault(country);

    // A formation may still be on the battlefield on the first morning
    // after a victory. Ground deployments additionally require a front line.
    internal sealed class Closures
    {
        internal readonly HashSet<string> Closed = [];
        internal readonly HashSet<(string Battle, string Country)> Won = [], WonOnLine = [];
        internal readonly HashSet<(string Country, string Region)> Fallen = [];

        internal Closures(ImmutableArray<DisputeState> disputes, DateOnly today)
        {
            foreach (var war in disputes)
            {
                if (war.PeaceOn != null) continue;
                foreach (var b in war.Battles)
                {
                    if (b.ClosedOn?.DayNumber != today.DayNumber - 1) continue;
                    Closed.Add(b.Id);
                    var winner = b.Score == 100 ? b.LocalParties?.SideA ?? war.SideA :
                        b.Score == -100 ? b.LocalParties?.SideB ?? war.SideB : null;
                    if (winner == null) continue;
                    Won.Add((b.Id, winner));
                    if (b.Line != null) WonOnLine.Add((b.Id, winner));
                    // Logistics runs before military control is confirmed this evening.
                    if (war.DomesticOpposition == null && winner != b.Administrator &&
                        (b.Line == null || b.Line is { LimitedTheatre: false, Sectors.Length: > 0 } &&
                            (b.Score > 0 ? b.Line.ControlA : b.Line.ControlB) >= .999))
                        Fallen.Add((b.Administrator, b.RegionId));
                }
            }
        }
    }

    private readonly Dictionary<(ImmutableArray<DisputeState>, DateOnly), Closures> closures = [];
    internal Closures Yesterday(SecurityState security, DateOnly today)
    {
        var key = (security.Disputes, today);
        if (!closures.TryGetValue(key, out var result)) closures[key] = result = new(security.Disputes, today);
        return result;
    }

    private HashSet<(string Country, string Region)>? occupiedDepots;
    internal bool DepotCutOff(string owner, string region)
    {
        if (Yesterday(state, date).Fallen.Contains((owner, region))) return true;
        if (state.Occupations is not { IsEmpty: false } zones) return false;
        occupiedDepots ??= [.. zones.Where(o => o.Sovereign != o.Controller).Select(o => (o.Sovereign, o.RegionId))];
        return occupiedDepots.Contains((owner, region));
    }

    internal bool DefendingDepot(string owner, string region, bool requireWarning = false)
    {
        foreach (var war in state.Disputes)
        {
            if (war.PeaceOn != null || war.WarSince == null || war.DomesticOpposition != null) continue;
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn != null || battle.RegionId != region || battle.Administrator != owner ||
                    battle.Suspended || battle.CeasefireUntil >= date || battle.Line?.LimitedTheatre == true) continue;
                if (!requireWarning) return true;
                if (battle.Line is not { Sectors.Length: > 0 } line || line.On.DayNumber < date.DayNumber - 1) continue;
                var pressure = (battle.LocalParties?.SideA ?? war.SideA) == owner ? line.ControlB : line.ControlA;
                if (DepotSecurity.Warned(battle, owner == (battle.LocalParties?.SideA ?? war.SideA), pressure, line.On)) return true;
            }
        }
        return false;
    }

    internal bool EvacuatingDepot(string owner, string region)
    {
        foreach (var report in state.DepotReports ?? [])
            if (report.Stage is null or "Evacuation" && report.Owner == owner && report.RegionId == region && report.Evacuated.Tons > 0 &&
                report.On.DayNumber == date.DayNumber - 1) return DefendingDepot(owner, region, requireWarning: true);
        return false;
    }

    private sealed record NavalIndex(StationRegister Register, DateOnly On, Dictionary<string, Station[]> Sites);
    private NavalIndex? navalIndex;
    internal Station[] NavalSites(StationRegister? register, string country, DateOnly on)
    {
        if (register == null) return [];
        var index = Volatile.Read(ref navalIndex);
        if (index == null || !ReferenceEquals(register, index.Register) || index.On != on)
        {
            index = new(register, on, NavalAccess(register, Controllers, on, state));
            Volatile.Write(ref navalIndex, index);
        }
        return index.Sites.GetValueOrDefault(country) ?? [];
    }

    // A treaty with a former host gives no access under the new administration.
    // Check eligibility once for the register, then use it for all fronts and raids.
    internal static Dictionary<string, Station[]> NavalAccess(StationRegister register,
        IReadOnlyDictionary<string, string> controllers, DateOnly on, SecurityState? security = null)
    {
        var permits = new HashSet<(string Guest, string Host, string Region)>();
        foreach (var agreement in register.Agreements)
            if (agreement.Allows(MilitaryBranch.Navy, on) && agreement.HasAuthority(security, on))
                permits.Add((agreement.Guest, agreement.Host, agreement.Region));
        WarOpposition? opposition = null;
        bool Friendly(Station site) => site.Host == site.Country ||
            permits.Contains((site.Country, site.Host, site.Region)) && (security == null ||
                (opposition ??= new WarOpposition(security, on)).Since(site.Country, site.Host) == null);
        return register.Sites.Where(s => s.Branch == MilitaryBranch.Navy && s.Condition > 0 &&
                s.Status is "Active" or "Temporary" && s.Permanent + s.Temporary > 0 &&
                controllers.GetValueOrDefault(s.Region, s.Host) == s.Host &&
                security?.BufferRegions?.Contains(s.Region) != true &&
                security?.ContestedControl?.Any(r => r.RegionId == s.Region) != true && Friendly(s))
            .GroupBy(s => s.Country).ToDictionary(g => g.Key, g => g.ToArray());
    }

    internal JointLogistics Joint { get; } = new();
    private Dictionary<(string Guest, string Host), CampaignReview>? _agreements;
    internal CampaignReview? Access(string guest, string host)
    {
        _agreements ??= state.Disputes.Where(w => w.Initiator != null && w.WarSince != null)
            .SelectMany(w => CampaignViability.Partners(w, w.Initiator!).Select(host =>
            {
                var op = w.Chronicle!.Operation!;
                var hub = op.Command?.Members.FirstOrDefault(m => m.Country == host)?.Hub;
                return (Guest: w.Initiator!, Host: host, Op: op with { Partner = host, Hub = hub ?? (op.Partner == host ? op.Hub : null) });
            })).DistinctBy(x => (x.Guest, x.Host)).ToDictionary(x => (x.Guest, x.Host), x => x.Op);
        return _agreements.GetValueOrDefault((guest, host));
    }
    internal Dictionary<string, BridgeTransport> Bridges { get; } = [];
    internal readonly Dictionary<(string Country, string Region), (FieldOperations.LandSupply Supply, string[][] Paths)> Corridors = [];
    internal readonly Dictionary<string, (HashSet<string> Access, TransitAccess Transit, HashSet<string> Bases, HashSet<string> Separated)> Rear = [];
    internal readonly Dictionary<(string Country, string Battle, string Region), (DefenseState Force, ArmyFormation[] Units)> Present = [];
    internal Dictionary<(string Battle, string Country), FieldOperations.LandSupply> Supplies { get; } = new();
    internal Dictionary<string, FieldOperations.OpeningSupply>? OpeningStores { get; set; }
    internal Dictionary<(string Battle, string Country), FieldOperations.FreightPlan> Freight { get; } = [];
    internal readonly Dictionary<string, (DefenseState Force, DateOnly On, FieldOperations.Reinforcements Data)> Reinforcements = [];
    // Strategic submarine reserves are debited locally in each comparison.
    // Only the opening capabilities for the exact force snapshot are shared.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<DefenseState, NavalCapabilities> fleet =
        new(ReferenceEqualityComparer.Instance);
    internal NavalCapabilities Fleet(DefenseState force) =>
        fleet.GetOrAdd(force, f => NavalCapabilities.Read(scenario.Security!, f, date));

    internal IReadOnlyDictionary<string, EquipmentInventoryEntry[]>? Inventory { get; set; }
    internal ILookup<string, (string CountryId, ConflictSide Flank, int AidRequested)>? Fronts { get; set; }

    // Index the final allocation before the parallel planning pass. A
    // revised theatre can reuse the index only if its sectors are unchanged.
    private readonly Dictionary<ImmutableArray<SectorBudget>, Dictionary<string, SectorBudget>> sectors = [];
    internal void IndexSectors(IEnumerable<ForceBudget> plans)
    {
        foreach (var plan in plans)
            foreach (var theatre in plan.Theatres)
            {
                var list = theatre.Sectors;
                if (list.Length < 16 || sectors.ContainsKey(list)) continue;
                var index = sectors[list] = new(list.Length);
                foreach (var sector in list) index.TryAdd(sector.Battle, sector);
            }
    }

    internal SectorBudget? Sector(TheatreBudget theatre, string battle)
    {
        var list = theatre.Sectors;
        if (list.Length >= 16 && sectors.TryGetValue(list, out var index)) return index.GetValueOrDefault(battle);
        foreach (var sector in list)
            if (sector.Battle == battle) return sector;
        return null;
    }

    internal TheatreBudget? Theatre(ForceBudget? plan, string battle)
    {
        foreach (var theatre in plan?.Theatres ?? [])
            if (Sector(theatre, battle) != null) return theatre;
        return null;
    }
    private readonly Dictionary<string, FieldOperations.NationalEquipment> equipment = [];
    internal FieldOperations.NationalEquipment Equipment(string country, DefenseState force,
        IReadOnlyList<EquipmentInventoryEntry> inventory, DateOnly on)
    {
        if (!equipment.TryGetValue(country, out var entry) || !entry.Matches(force, inventory, on))
            equipment[country] = entry = new(force, inventory, on, roster[country].FirstOrDefault()?.Composition?.Formations ?? []);
        return entry;
    }
    private HashSet<(string Parent, string Dispatch)>? branches;
    internal bool InCampaign(string war, string key)
    {
        if (war == key) return true;
        branches ??= state.Disputes.Where(w => w.Campaign?.Commands != null)
            .SelectMany(w => w.Campaign!.Commands!.Value.Where(o => o.Dispatch != null)
                .Select(o => (w.Campaign.Id, o.Dispatch!))).ToHashSet();
        return branches.Contains((war, key));
    }

    internal DateOnly Date => date;
    internal bool GeneralCeasefire(DisputeState war) => CeasefireNegotiations.General(war, state.CeasefireOffers, date);
    private HashSet<string>? _paused;
    private HashSet<(string Actor, string Key)>? _withdrawn;

    internal bool CanDispatch(OverseasCampaign campaign, string actor) =>
        !Paused(campaign) && _withdrawn?.Contains((actor, campaign.Id)) != true &&
        (campaign.LandingBattle == null || _withdrawn?.Contains((actor, campaign.LandingBattle)) != true);

    internal bool Paused(OverseasCampaign campaign)
    {
        if (_paused == null)
        {
            _paused = [];
            ILookup<string, DisputeState>? operating = null;
            bool Halted(DisputeState war) => WarStrategyCalendar.Paused(war) || war.Surrender != null || GeneralCeasefire(war);
            void Hold(OverseasCampaign expedition, string id)
            {
                _withdrawn ??= [];
                _withdrawn.Add((id, expedition.Id));
                foreach (var order in expedition.Commands ?? [])
                    if (order.Dispatch != null) _withdrawn.Add((id, order.Dispatch));
            }
            foreach (var war in state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null))
            {
                var paused = Halted(war);
                if (!paused && war.Chronicle?.Strategy is { } strategy)
                    foreach (var member in strategy.Members)
                    {
                        if (member.Left != null || member.Consent is not { Permitted: false }) continue;
                        _withdrawn ??= [];
                        if (war.Campaign is { } expedition) Hold(expedition, member.Country);
                        foreach (var front in war.Battles)
                            if (front.ClosedOn == null && front.Administrator != member.Country)
                                _withdrawn.Add((member.Country, front.Id));
                    }
                if (paused && war.Campaign is { } campaignAtRest)
                {
                    // A shared fleet can serve several independent wars. An
                    // agreement in one cannot ground every other signatory.
                    operating ??= state.Disputes.Where(w => w.Campaign != null && w.WarSince != null &&
                        w.PeaceOn == null && !Halted(w)).ToLookup(w => w.Campaign!.Id);
                    var ongoing = operating[campaignAtRest.Id];
                    if (!ongoing.Any())
                    {
                        _paused.Add(campaignAtRest.Id);
                        foreach (var o in campaignAtRest.Commands ?? [])
                            if (o.Dispatch != null) _paused.Add(o.Dispatch);
                    }
                    else
                    {
                        foreach (var country in campaignAtRest.Initiators.Concat(campaignAtRest.Allies).Append(campaignAtRest.Defender))
                            if (war.Involves(country) && !ongoing.Any(w => w.Involves(country))) Hold(campaignAtRest, country);
                    }
                }
                foreach (var battle in war.Battles)
                    if (battle.ClosedOn == null && (paused || battle.CeasefireUntil != null)) _paused.Add(battle.Id);
            }
        }
        return _paused.Contains(campaign.Id) || campaign.LandingBattle != null && _paused.Contains(campaign.LandingBattle);
    }

    private readonly Dictionary<(string Region, bool Cargo), int> _unloaded = new();

    private readonly Dictionary<(string Country, string Campaign), string> _beaches = new();
    private readonly Dictionary<(string Country, string Region), double?> _receivers = new();
    private readonly Dictionary<string, double> _landedTons = new();

    internal void RegisterLanding(string country, string campaign, string region, double? supplyTons)
    {
        if (supplyTons != null) _beaches[(country, campaign)] = region;
        _receivers[(country, region)] = supplyTons;
    }

    internal string? Beach(string country, string campaign) => _beaches.GetValueOrDefault((country, campaign));

    // Personnel, vehicles and consumables have separate handling rates. All
    // columns and coalition partners draw on the same shoreline each day.
    internal double UnloadSupplies(string country, string region, double requested)
    {
        if (Blocked(region) || !_receivers.TryGetValue((country, region), out var limit)) return 0;
        if (limit == null) return requested; // The regular harbour has reopened.
        var used = _landedTons.GetValueOrDefault(region);
        var tons = Math.Min(requested, Math.Max(0, limit.Value * SupplyCapacity(region) - used));
        _landedTons[region] = used + tons;
        return tons;
    }

    internal int UnloadingRoom(string region, bool cargo, int limit) => Blocked(region) ? 0 :
        Math.Max(0, (int)(limit * SupplyCapacity(region)) - _unloaded.GetValueOrDefault((region, cargo)));

    internal int Unload(string region, bool cargo, int requested, int limit)
    {
        var key = (region, cargo);
        var used = _unloaded.GetValueOrDefault(key);
        var volume = Math.Min(Math.Max(0, requested), UnloadingRoom(region, cargo, limit));
        _unloaded[key] = used + volume;
        return volume;
    }
    private readonly Dictionary<string, HashSet<DeploymentBlock>> dispatchBlocks = new();

    internal void BlockDispatch(string country, string target, string reason)
    {
        if (!dispatchBlocks.TryGetValue(country, out var causes)) dispatchBlocks[country] = causes = [];
        causes.Add(new(target, reason));
    }

    internal IEnumerable<DeploymentBlock> Blocks(string country, TheatreBudget theatre) =>
        dispatchBlocks.TryGetValue(country, out var causes)
            ? causes.Where(c => c.Target == theatre.War || Sector(theatre, c.Target) != null)
                .OrderBy(c => c.Target, StringComparer.Ordinal).ThenBy(c => c.Reason, StringComparer.Ordinal)
            : [];

    internal MarchBoard? Marches { get; private set; }
    // Corridors can outlive a movement day. Keep only a token in each
    // corridor so it never retains an old board or the world behind it.
    internal object RoadSnapshot { get; private set; } = new();
    private readonly Dictionary<string, (string Air, string Sea)> bridges = [];
    internal (string Air, string Sea) BridgeKeys(string battle)
    {
        if (!bridges.TryGetValue(battle, out var keys))
            bridges[battle] = keys = ("air/" + battle, "sea/" + battle);
        return keys;
    }

    private readonly Dictionary<string, double> supply = new();
    private readonly Dictionary<string, double> handling = new();
    private Dictionary<string, PortHazard>? hazards;
    private ILookup<string, DisputeState>? byBattle;
    private Dictionary<string, string>? battleScopes;
    private readonly ILookup<string, DefenseState> roster = state.Defense.ToLookup(f => f.CountryId);
    private IReadOnlyDictionary<string, string>? regionOwners;
    private FormationRoutes.Graph? connections;
    internal bool Domestic(string country, string region) =>
        (regionOwners ??= ArmyFormations.RegionOwners(scenario)).GetValueOrDefault(region) == country &&
        Controllers.GetValueOrDefault(region, country) == country;
    internal bool Connects(string id, string a, string b)
    {
        if (!Domestic(id, a) || !Domestic(id, b) || Severed(id).Contains(a) || Severed(id).Contains(b) ||
            Contested.Contains(a) || Contested.Contains(b)) return false;
        if (scenario.Security?.FormationNetwork is not { } network) return false;
        // The shared graph indexes both directions, including parallel links.
        // Only geography is static. Recheck control and isolation above.
        connections ??= FormationRoutes.Graph.For(scenario, network);
        foreach (var link in connections[a])
            if (link.To == b && !link.SeaCrossing && !link.FleetOnly) return true;
        return false;
    }
    internal double Surface(string region) => Marches?.Transport(region) is { } t
        ? .45 + .30 * TransportMonth.Road(t) + .25 * TransportMonth.Rail(t) : .8;

    internal void BeginMarches(IReadOnlyList<RegionState>? observations, MarchBoard.Forecast? forecast = null)
    {
        RoadSnapshot = new();
        Marches = new(this, scenario, observations);
        if (forecast != null)
        {
            forecast.Restore(state, Marches);
            return;
        }
        foreach (var force in state.Defense)
            foreach (var g in force.Composition?.Formations ?? [])
                if (g.Movement is { } move) Marches.Book(g, move);
                else if (g.Mission?.Lift is { } lift) Marches.QueueTransfer(g, lift);
    }
    internal FieldLogistics? Logistics { get; set; } = state.FieldLogistics;
    public CountryState? Country(string id) => countries.GetValueOrDefault(id);
    private Dictionary<string, MilitaryDisruption>? damage;
    private MilitaryDisruption? Disruption(string region)
    {
        damage ??= state.Defense.SelectMany(f => (f.Disruptions ?? []).Select(x => StrikeOperations.Damage(f, x.Region, date)))
            .GroupBy(d => d.Region).ToDictionary(g => g.Key, g => new MilitaryDisruption(g.Key, date,
                g.Max(x => x.Port), g.Max(x => x.Transit)));
        return damage.GetValueOrDefault(region);
    }

    private Dictionary<string, double>? _bridgeDamage;
    private double BridgeDamage(string region)
    {
        _bridgeDamage ??= state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null)
            .SelectMany(w => w.Battles).Where(b => b.ClosedOn == null && b.Line?.Works != null)
            .GroupBy(b => b.RegionId).ToDictionary(g => g.Key, g => g.Max(b => b.Line!.Works!.BridgeDamage));
        return _bridgeDamage.GetValueOrDefault(region);
    }

    public double SupplyCapacity(string region) => supply.TryGetValue(region, out var cached) ? cached :
        supply[region] = (1 - .38 * BridgeDamage(region)) * Math.Clamp(1 - (losses?.GetValueOrDefault(region) ?? 0), 0, 1) *
        (1 - (Disruption(region)?.Transit ?? 0));
    internal bool HeldPort(string country, string region) =>
        (state.Occupations ?? []).Any(o => o.RegionId == region && o.Controller == country &&
            o.CessionOn == null && o.WithdrawalOn == null && !o.Disrupted && date.DayNumber - o.Since.DayNumber >= 7) &&
        scenario.CivilTransport?.Terminals.Any(t => t.RegionId == region && t.Mode == "port" &&
            !t.SmallLanding && !t.Caspian && Open(t)) == true;

    internal double RiverAccess(string region) => Contested.Contains(region) || Blocked(region) ? 0 :
        SupplyCapacity(region) * (1 - (Disruption(region)?.Port ?? 0));

    // Only the locations in these four sources can have zero throughput.
    // Complete lazy indexes on the simulation thread before sharing a snapshot.
    internal IReadOnlySet<string> ClosedForPlanning()
    {
        _ = Disruption(string.Empty);
        _ = BridgeDamage(string.Empty);
        var closed = (state.BufferRegions ?? []).ToHashSet(StringComparer.Ordinal);
        foreach (var id in damage!.Keys)
            if (Blocked(id)) closed.Add(id);
        foreach (var id in _bridgeDamage!.Keys)
            if (Blocked(id)) closed.Add(id);
        if (losses != null)
            foreach (var id in losses.Keys)
                if (Blocked(id)) closed.Add(id);
        return closed;
    }

    public bool Blocked(string region) => SupplyCapacity(region) <= 0 ||
        state.BufferRegions is { Length: > 0 } buffers && buffers.Contains(region);

    private Dictionary<string, HashSet<string>>? _severed;
    public HashSet<string> Severed(string country)
    {
        _severed ??= new(StringComparer.Ordinal);
        if (_severed.TryGetValue(country, out var cached)) return cached;
        var closed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in state.Occupations ?? [])
        {
            if (o.CessionOn != null) continue;
            if (o.Sovereign == country && o.Controller != country ||
                o.Controller == country && o.Disrupted) closed.Add(o.RegionId);
        }
        foreach (var war in state.Disputes)
        {
            if (war.PeaceOn != null || war.WarSince == null || war.DomesticOpposition != null) continue;
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn != null || battle.Administrator != country ||
                    battle.Line is not { } line || line.On < date.AddDays(-1)) continue;
                var enemy = country == (battle.LocalParties?.SideA ?? war.SideA) ? line.ControlB : line.ControlA;
                if (enemy >= .8) closed.Add(battle.RegionId);
            }
        }
        return _severed[country] = closed;
    }

    private ILookup<string, string>? _depots;
    public IEnumerable<string> Depots(string country)
    {
        _depots ??= (state.Stations?.Sites ?? []).Where(s => s.Branch == MilitaryBranch.Land &&
            s.Status == "Active" && s.Permanent >= 500 && s.Condition >= .6 &&
            Controllers.GetValueOrDefault(s.Region, s.Host) == s.Host && !Contested.Contains(s.Region) && !Blocked(s.Region) &&
            (s.Country == s.Host || StationAccess(s.Country, s.Host, s.Region))).ToLookup(s => s.Country, s => s.Region);
        return _depots[country];
    }

    private readonly Dictionary<(string, string, MilitaryBranch), long>? _traffic =
        scenario.GlobalCalibration ? Traffic(state) : null;
    private ILookup<string, string>? _controlled;
    public IReadOnlyDictionary<string, string> Controllers { get; } = ArmyFormations.Controllers(state);
    public HashSet<string> Contested { get; } = (state.ContestedControl ?? [])
        .Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);

    // Columns on different approaches out of the same region do not all use
    // the same road. Opposing directions on one leg share its right of way.
    // MarchBoard and the terminal accounts still cap shared facilities.
    private static (string, string, MilitaryBranch) Corridor(string from, string to, MilitaryBranch branch)
    {
        if (branch == MilitaryBranch.Joint) branch = MilitaryBranch.Land;
        return string.CompareOrdinal(from, to) <= 0 ? (from, to, branch) : (to, from, branch);
    }

    private static string NextStop(ArmyFormation group, FormationMovement movement)
    {
        var index = movement.LegIndex;
        return movement.Route is { } path && index >= 0 && index < path.Length - 1 && path[index] == group.RegionId
            ? path[index + 1] : movement.DestinationRegionId;
    }

    private static Dictionary<(string, string, MilitaryBranch), long> Traffic(SecurityState state)
    {
        var counts = new Dictionary<(string, string, MilitaryBranch), long>();
        foreach (var force in state.Defense)
            foreach (var group in force.Composition?.Formations ?? [])
            {
                if (group.Movement is not { } movement || group.Personnel <= 0) continue;
                var key = Corridor(group.RegionId, NextStop(group, movement), group.Branch);
                counts[key] = checked(counts.GetValueOrDefault(key) + group.Personnel);
            }
        return counts;
    }

    public HashSet<string> Stations(IReadOnlyDictionary<string, string> owners, string country)
    {
        // Preserve the region order of the original per-country scan.
        _controlled ??= owners.ToLookup(item => Controllers.GetValueOrDefault(item.Key, item.Value),
            item => item.Key, StringComparer.Ordinal);
        var allowed = ArmyFormations.Stationable(scenario, owners, Controllers, country, date, _controlled[country], state);
        if (state.BufferRegions is { Length: > 0 } buffers) allowed.ExceptWith(buffers);
        return allowed;
    }
    public Dictionary<string, (double Share, string Cause)> Reservations { get; } = new();

    private Dictionary<string, DisputeState>? _disputes;
    private DisputeState[]? _coalitions;
    private HashSet<string>? _closed;

    private readonly Lazy<HashSet<string>> inaccessible = new(() =>
    {
        var closed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in state.Disputes)
            if (war.PeaceOn == null && war.WarSince != null)
                foreach (var battle in war.Battles)
                    if (battle.ClosedOn == null && battle.Line is { Sites.IsDefaultOrEmpty: false } line)
                    {
                        var administrator = battle.Administrator == (battle.LocalParties?.SideA ?? war.SideA) ? 1 : -1;
                        foreach (var node in line.Sites)
                            if (node.Kind is "port" or "airport" && node.Holder(line.Sectors) != administrator)
                                closed.Add(node.Id);
                    }
        return closed;
    });

    public bool Open(CivilTerminal? site)
    {
        if (site is null) return true;
        _closed ??= (scenario.Security?.TransportRestrictions ?? [])
            .Where(rule => rule.LostShare >= 1 && rule.From <= date && date < rule.Until &&
                state.Transport?.Actions.Any(action => action.Active && action.Id == rule.Id) == true)
            .Select(rule => rule.TerminalId).ToHashSet(StringComparer.Ordinal);
        return !_closed.Contains(site.Id) && !inaccessible.Value.Contains(site.Id);
    }

    private Dictionary<string, TerminalActivity>? activityByTerminal;

    internal static double WithFatigue(double pace, double fatigue) =>
        Math.Clamp(pace * (1 - fatigue / 200), .15, 1);

    private const double StormPenalty = .22;
    private const int StormInterval = 11;
    private readonly double _winter = Winter(date.DayOfYear);

    private static double Winter(double dayOfYear) => Math.Cos((dayOfYear - 15) * 2 * Math.PI / 365.25);

    private static double Season(double winter, double latitude) =>
        1 - .24 * Math.Max(0, winter * Math.Sign(latitude)) * Math.Min(1, Math.Abs(latitude) / 60);

    // Keep today's observed congestion and road condition, but let a long
    // march cross seasons. Use the same storm frequency in both directions.
    internal double ForecastPace(double pace, double latitude, double offset, double duration)
    {
        var mid = offset + duration / 2;
        if (mid < 3 || latitude == 0) return pace;
        const double storms = StormPenalty / StormInterval;
        double Expected(double delta) => Season(Winter(date.DayOfYear + delta), latitude) - storms;
        var expected = Expected(mid);
        if (duration >= 24)
        {
            var step = duration / 3;
            expected = (Expected(mid - step) + expected + Expected(mid + step)) / 3;
        }
        return pace * expected / (Season(_winter, latitude) - storms);
    }

    public (double Today, double Seasonal) Pace(ArmyFormation group, string next, double latitude, CivilTerminal? terminal, double funding,
        string? departure = null, double? fatigue = null)
    {
        if (!scenario.GlobalCalibration) return (1, 1);
        // Reproducible regional weather, independent of iteration order and process hash randomization.
        var seed = (uint)date.DayNumber;
        foreach (var ch in next) seed = unchecked(seed * 16777619 ^ ch);
        var season = Season(_winter, latitude);
        var weather = season - (seed % StormInterval == 0 ? StormPenalty : 0);
        // A column that has turned onto a new leg or rerouted since the
        // morning census must not subtract itself from that leg's traffic.
        var from = departure ?? group.RegionId;
        var corridorLoad = _traffic!.GetValueOrDefault(Corridor(from, next, group.Branch));
        var included = from == group.RegionId && group.Movement is { } movement && NextStop(group, movement) == next;
        var others = Math.Max(0, corridorLoad - (included ? group.Personnel : 0));
        var congestion = 1 / (1 + others / 50_000d + Math.Sqrt(group.Personnel / 100_000d));
        if (terminal is not null)
        {
            if (civil != null) activityByTerminal ??= civil.Terminals.ToDictionary(t => t.TerminalId);
            var activity = activityByTerminal?.GetValueOrDefault(terminal.Id);
            static double Load(double used, double available) => available > 0 ? used / available : 0;
            var load = activity is null ? 0 : Math.Max(Load(activity.Handled.Passengers, activity.Available.Passengers),
                Math.Max(Load(activity.Handled.Food, activity.Available.Food), Load(activity.Handled.Energy, activity.Available.Energy)));
            congestion *= (1 - .35 * Math.Clamp(load, 0, 1)) * (1 - (losses?.GetValueOrDefault(terminal.RegionId) ?? 0));
        }
        var network = 1 - Math.Max(Disruption(from)?.Transit ?? 0, Disruption(next)?.Transit ?? 0);
        var roads = network * (1 - .42 * BridgeDamage(next));
        double Speed(double conditions) => roads * conditions * congestion * (.55 + .45 * funding);
        // Use the incidence of storms for planning. Today's weather affects
        // actual progress once, without predicting any future weather draw.
        return (WithFatigue(Speed(weather), fatigue ?? group.Fatigue), Speed(season - StormPenalty / StormInterval));
    }

    // Passenger-less freight ports still have berth time. A small landing
    // has neither the ramps nor the marshalling yards of a commercial port.
    private const double FreightPortHandling = 40_000;

    private double TerminalCapacity(CivilTerminal site)
    {
        var daily = site.MonthlyCapacity.Passengers / DateTime.DaysInMonth(date.Year, date.Month);
        if (site.Mode != "port") return daily;
        if (site.SmallLanding) return daily > 0 ? Math.Min(daily, 1000) : 1000;
        return daily > 0 ? daily : FreightPortHandling;
    }

    // Ships carry their crews. Express their berth time in the same units as
    // passenger reservations, using the existing freight-port estimate even
    // when the port also has a small passenger service. Damage and competing
    // bookings reduce the same shared capacity for ships and embarked troops.
    internal double BerthDemand(CivilTerminal? site, int crew) =>
        scenario.GlobalCalibration && site is { Mode: "port", SmallLanding: false }
            ? crew * Math.Min(1, TerminalCapacity(site) / FreightPortHandling)
            : crew;

    // Carry bookings for unfinished embarkations across midnights. Release
    // them on diversion/recall. Keep capacity for other urgent operations.
    private Dictionary<string, Dictionary<string, long>>? bookings;
    private Dictionary<string, Dictionary<string, long>> Bookings()
    {
        var result = new Dictionary<string, Dictionary<string, long>>();
        void Hold(string terminal, string job, int remaining)
        {
            if (remaining <= 0) return;
            if (!result.TryGetValue(terminal, out var queue)) result.Add(terminal, queue = []);
            queue[job] = queue.GetValueOrDefault(job) + remaining;
        }
        foreach (var f in state.Defense)
            foreach (var g in f.Composition?.Formations ?? [])
                if (g.Mission is { Lift: { Returning: false } lift } m && !CampaignViability.Stuck(lift, date))
                {
                    Hold(lift.Terminal, m.BattleId, g.Personnel + (lift.Freight == null ? lift.Cargo : 0) - lift.Loaded);
                    if (lift.Freight is { } cargo && lift.Loaded >= g.Personnel)
                        Hold(cargo.Terminal, m.BattleId, lift.Cargo - cargo.Loaded);
                }
        return result;
    }

    private readonly Dictionary<string, int> availability = new(StringComparer.Ordinal);
    public int Available(CivilTerminal site)
    {
        if (!availability.TryGetValue(site.Id, out var value)) availability[site.Id] = value = Free(site, null);
        return value;
    }

    // A formation's leg records fractional progress. At a small terminal its
    // entire daily military allowance can be less than one passenger. Let
    // loading span several days, while manifests still require whole seats.
    internal double MarchSeats(CivilTerminal site, bool fleet = false)
    {
        var seats = Available(site);
        if (fleet && site is { Mode: "port", SmallLanding: false })
        {
            // Berth time is divisible even when the remaining passenger
            // allowance is below one whole seat.
            var free = Share(site) * Handling(site);
            return seats + (free - Math.Floor(free));
        }
        if (seats > 0) return seats;
        var daily = Handling(site);
        return .25 * SupplyCapacity(site.RegionId) * daily < 1 ? Share(site) * daily : 0;
    }

    private int Free(CivilTerminal site, string? job)
    {
        var free = Remaining(site);
        return AfterBookings(site, job, free);
    }

    private int AfterBookings(CivilTerminal site, string? job, int free)
    {
        if (free < 2 || !(bookings ??= Bookings()).TryGetValue(site.Id, out var queue)) return free;
        var total = queue.Values.Sum();
        var other = total - (job == null ? 0 : queue.GetValueOrDefault(job));
        return free - (int)Math.Min(other, free * .55 * other / Math.Max(1, total));
    }

    private double Share(CivilTerminal site) => !Open(site) || Blocked(site.RegionId) ? 0 :
        Math.Max(0, .25 * SupplyCapacity(site.RegionId) - Reservations.GetValueOrDefault(site.Id).Share);

    private int Remaining(CivilTerminal site) => (int)Math.Floor(Share(site) * Handling(site));

    // One snapshot for ranking. Recheck Free at loading after any competing bookings.
    internal void RankTerminals(CivilTerminal[] sites, Dictionary<string, int> available)
    {
        // A terminal can appear in several coalition plans. Only recompute
        // capacities for sites whose share or loading queue has changed.
        const int batch = 128;
        Span<int> indices = stackalloc int[batch];
        Span<double> supply = stackalloc double[batch];
        Span<double> reserved = stackalloc double[batch];
        Span<double> limits = stackalloc double[batch];
        int i = 0;
        while (i < sites.Length)
        {
            int n = 0;
            for (; i < sites.Length && n < batch; i++)
            {
                var site = sites[i];
                if (availability.TryGetValue(site.Id, out var known))
                {
                    available[site.Id] = known;
                    continue;
                }
                indices[n] = i;
                supply[n] = Open(site) && !Blocked(site.RegionId) ? SupplyCapacity(site.RegionId) : 0;
                reserved[n] = Reservations.GetValueOrDefault(site.Id).Share;
                limits[n++] = Handling(site);
            }
            NumericBatch.LiftCapacity(supply[..n], reserved[..n], limits[..n]);
            for (int j = 0; j < n; j++)
            {
                var site = sites[indices[j]];
                available[site.Id] = availability[site.Id] = AfterBookings(site, null, (int)supply[j]);
            }
        }
    }

    private double Handling(CivilTerminal site)
    {
        if (handling.TryGetValue(site.Id, out var cached)) return cached;
        var capacity = TerminalCapacity(site);
        if (site.Mode == "port")
        {
            capacity *= 1 - (Disruption(site.RegionId)?.Port ?? 0);
            hazards ??= state.Defense.SelectMany(f => f.Approaches?.Ports ?? []).DistinctBy(p => p.Terminal)
                .ToDictionary(p => p.Terminal);
            if (hazards.TryGetValue(site.Id, out var hazard))
                capacity *= (1 - .5 * hazard.Mines) * (1 - .35 * hazard.Interdiction);
        }
        handling[site.Id] = capacity;
        return capacity;
    }

    public int Load(CivilTerminal site, int requested, string cause)
    {
        var loaded = Math.Min(Math.Max(0, requested), Free(site, cause));
        if (bookings?.GetValueOrDefault(site.Id) is { } queue && queue.TryGetValue(cause, out var held))
            queue[cause] = Math.Max(0, held - loaded);
        if (loaded > 0) availability.Remove(site.Id);
        Reserve(site, loaded, cause);
        return loaded;
    }

    public void Reserve(CivilTerminal? site, double travelers, string cause)
    {
        if (site is null || travelers <= 0) return;
        // Only calibrated scenarios share freight-only berths with civilian
        // traffic. A standalone cargo flow has no passenger reservation pool.
        if (!scenario.GlobalCalibration && site.MonthlyCapacity.Passengers <= 0) return;
        // Charge the same effective handling capacity used to admit the
        // passengers. Otherwise splitting a load can bypass port damage.
        var capacity = Handling(site);
        if (capacity <= 0) return;
        availability.Remove(site.Id);
        var old = Reservations.GetValueOrDefault(site.Id);
        Reservations[site.Id] = (Math.Min(.25, old.Share + travelers / capacity), old.Cause ?? cause);
    }

    // Stable for today's opening controls and terminal restrictions. A
    // reservation can still exhaust one terminal between consecutive calls.
    internal readonly Dictionary<string, (string Host, CivilTerminal[] Sites)> ReceivingSites = [];
    internal readonly Dictionary<(string Region, string Host), bool> RearAccess = [];

    private HashSet<(string, string, string)>? stations;
    internal bool StationAccess(string guest, string host, string region)
    {
        if (Access(guest, host)?.Hub == region)
            return Controllers.GetValueOrDefault(region, host) == host &&
                ArmyFormations.HostAvailable(state, guest, host, region, date);
        if (state.Stations == null) return false;
        stations ??= state.Stations.Agreements.Where(a => a.Usable(MilitaryBranch.Land, date, state, Controllers))
            .Select(a => (a.Guest, a.Host, a.Region)).ToHashSet();
        return stations.Contains((guest, host, region));
    }

    // An open battle selects its war for both reinforcement and joint
    // transit. Only share a decision when the battle unambiguously selects
    // that same war. Closed battles and general transit stay separate.
    private string BattleScope(string battle)
    {
        if (battleScopes == null)
        {
            byBattle = state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null)
                .SelectMany(w => w.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null)
                    .Select(b => (b.Id, War: w))).ToLookup(x => x.Id, x => x.War);
            battleScopes = [];
            var first = new Dictionary<DisputeState, string>(ReferenceEqualityComparer.Instance);
            foreach (var group in byBattle)
            {
                if (group.Count() != 1) continue;
                var war = group.First();
                if (!first.TryAdd(war, group.Key)) battleScopes[group.Key] = first[war];
            }
        }
        return battleScopes.GetValueOrDefault(battle, battle);
    }

    public bool CanReinforce(string guest, string host, string battle) => Outbound(guest, battle).Reinforce(host);

    // A joint declaration binds its signatories to the principal and to
    // each other. Old council votes, departures and future signatures confer
    // no transit rights. Keep these groups local to this dated movement board.
    private Dictionary<DisputeState, HashSet<string>[]>? declarations;

    internal bool JointCorridor(DisputeState war, string guest, string host)
    {
        if (guest == host || war.Partners is not { Length: > 0 } partners ||
            !war.Involves(guest) || !war.Involves(host) || war.Opposes(guest, host)) return false;
        declarations ??= new(ReferenceEqualityComparer.Instance);
        if (!declarations.TryGetValue(war, out var groups))
            declarations[war] = groups = partners
                .Where(p => p.JointDeclaration && p.LeftOn == null && p.On <= date)
                .GroupBy(p => p.Ally).Select(g => g.Select(p => p.CountryId).Append(g.Key).ToHashSet()).ToArray();
        foreach (var group in groups)
            if (group.Contains(guest) && group.Contains(host)) return true;
        return false;
    }

    private bool JointPassage(string battle, string guest, string host)
    {
        // A journey with previous permits skips the usual outbound lookup.
        if (byBattle == null) BattleScope(battle);
        foreach (var war in byBattle![battle])
            if (war.DomesticOpposition == null && !WarStrategyCalendar.Paused(war) &&
                JointCorridor(war, guest, host)) return true;
        return false;
    }

    private ILookup<string, DefensePact>? pacts;
    private HashSet<(string Issuer, string Target)>? sanctions;

    private bool Standing(string guest, string host)
    {
        if (state.DefensePacts is not { } current)
        {
            foreach (var treaty in scenario.History?.Assurances ?? [])
                if (DefensePact.Covers(treaty) && treaty.Since <= date &&
                    treaty.Providers.Contains(host) && treaty.Recipients.Contains(guest)) return true;
            return false;
        }
        pacts ??= current.Where(p => p.DissolvedOn == null && p.Since <= date)
            .SelectMany(p => p.Members.Select(id => (id, p))).ToLookup(x => x.id, x => x.p);
        foreach (var pact in pacts[host])
            if (pact.Members.Contains(guest)) return true;
        return false;
    }

    // Resolve the scope once per route, not per edge or terminal. The
    // board covers one guest and one battle scope on this movement day.
    internal sealed class Passage(MovementDay day, string guest, string? battle)
    {
        private readonly Dictionary<string, TransitPermit?> permits = [];
        private Dictionary<string, bool>? reinforcement;
        private Dictionary<string, (string Host, CivilTerminal[] Sites, bool Base)>? arrivals;

        internal TransitPermit? Permit(string host)
        {
            if (!permits.TryGetValue(host, out var permit))
                permits[host] = permit = day.Decide(guest, host, false, null, battle);
            return permit;
        }

        internal bool Allowed(string host) => host == guest || Permit(host) != null;

        internal bool Reinforce(string host)
        {
            if (battle == null) return false;
            reinforcement ??= [];
            if (reinforcement.TryGetValue(host, out var value)) return value;
            foreach (var war in day.byBattle![battle])
                if (war.Involves(host) && war.Involves(guest) && !war.Opposes(host, guest))
                    return reinforcement[host] = Permit(host) != null;
            return reinforcement[host] = false;
        }

        internal (string Host, CivilTerminal[] Sites, bool Base) Arrival(string region, OverseasCalendar calendar)
        {
            arrivals ??= [];
            if (arrivals.TryGetValue(region, out var known)) return known;
            var (host, sites) = calendar.Receiving(region, day);
            if (sites.Length == 0) return arrivals[region] = (host, [], false);
            var station = day.StationAccess(guest, host, region);
            if (host != guest && !Reinforce(host) && !(station && day.Permission(guest, host, false, null) != null))
                return arrivals[region] = (host, [], false);
            return arrivals[region] = (host, sites, station || day.Depots(guest).Contains(region));
        }
    }

    private readonly Dictionary<(string Guest, string? Battle), Passage> outbound = [];

    internal Passage Outbound(string guest, string? battle)
    {
        var scope = battle == null ? null : BattleScope(battle);
        var key = (guest, scope);
        if (!outbound.TryGetValue(key, out var passage)) outbound[key] = passage = new(this, guest, scope);
        return passage;
    }

    public TransitPermit? Permission(string guest, string host, bool returning, TransitPermit? previous, string? battle = null)
    {
        if (returning || previous != null) return Decide(guest, host, returning, previous, battle);
        return Outbound(guest, battle).Permit(host);
    }

    private TransitPermit? Decide(string guest, string host, bool returning, TransitPermit? previous, string? battle)
    {
        if (host == guest || countries.GetValueOrDefault(host)?.Institutions?.HasState == false) return null;
        _disputes ??= state.Disputes.Where(item => item.DomesticOpposition is null && item.PeaceOn is null)
            .OrderByDescending(item => item.WarSince is not null).DistinctBy(item => BilateralDiplomacy.Key(item.SideA, item.SideB))
            .ToDictionary(item => BilateralDiplomacy.Key(item.SideA, item.SideB), StringComparer.Ordinal);
        var pair = BilateralDiplomacy.Key(guest, host);
        var dispute = _disputes.GetValueOrDefault(pair);
        if (dispute?.WarSince <= date) return null;
        _coalitions ??= [.. state.Disputes.Where(d => d.PeaceOn == null && (d.Partners != null || d.Councils is { Length: > 0 }))];
        foreach (var war in _coalitions)
            if (war.Opposes(guest, host, date)) return null;
        var rules = scenario.Security!;
        sanctions ??= (rules.Sanctions ?? []).Where(rule => state.Sanctions?.Any(item =>
            item.Id == rule.Id && item.ImplementedOn <= date && item.EndedOn is null) == true)
            .Select(rule => (rule.Issuer, rule.Target)).ToHashSet();
        if (sanctions.Contains((host, guest))) return null;
        var relationship = dispute == null ? BilateralDiplomacy.Opening(rules, guest, host) : null;
        var consent = BilateralDiplomacy.Score(guest, host, relationship, dispute, state.DiplomaticRelations, pair).FromSecond;
        if (consent < -15) return null;
        if (Standing(guest, host)) return new(host, "Standing");
        if (consent >= 0 && Access(guest, host) != null && Access(host, guest) != null)
            return new(host, "Joint operation");
        // Joint operations confer access to the participating rear only for the
        // named battle. Never turn that consent into a general transit treaty.
        if (battle != null && !returning && consent >= 0 && JointPassage(battle, guest, host))
            return new(host, "Joint operation");
        if (previous is not null)
        {
            if (previous.Until <= date || previous.Basis == "Standing") return null;
            return previous.Basis switch
            {
                "Temporary" or "Single journey" when consent >= 30 => previous,
                "Paid" when consent >= 30 && countries[guest].BudgetBalance >= 0 => previous,
                "Humanitarian return" when returning && consent >= 10 => previous,
                _ => null
            };
        }
        DateOnly Expiry(int days) => date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
        if (consent >= 60) return new(host, "Temporary", Expiry(30));
        if (consent >= 45) return new(host, "Single journey");
        if (consent >= 30 && countries[guest].BudgetBalance >= 0) return new(host, "Paid", Expiry(14));
        return returning && consent >= 10 ? new(host, "Humanitarian return", Expiry(10)) : null;
    }
}

internal sealed class TransitAccess(MovementDay day, string country, HashSet<string> stations,
    IReadOnlyDictionary<string, string> owners, IReadOnlyDictionary<string, string> controllers,
    HashSet<string> contested, bool returning, ImmutableArray<TransitPermit>? previous = null)
{
    // A decision depends on this journey's previous permits. Cache misses as well as grants.
    private Dictionary<string, TransitPermit?>? _decisions;
    private GroundReachability? reachability;
    private bool searched;
    // Lifetime is one country roster on one day, with fixed permissions.
    // These decisions do not include congestion or remaining lift capacity.
    private Dictionary<(MilitaryBranch, GroundMobility?, bool, string, string), bool>? links;
    internal bool Passable(FormationRoutes routes, ArmyFormation unit, bool staged, string from, string to,
        Func<string, string, string, bool> open)
    {
        links ??= [];
        var key = (unit.Branch, unit.Mobility, staged, from, to);
        if (!links.TryGetValue(key, out var ok))
            links[key] = ok = routes.Leg(unit, from, to, day.Date) is { } stage && open(from, to, stage.Mode);
        return ok;
    }

    private Dictionary<(string Goal, bool Forward, bool Staged, string? Avoid), MarchRouter>? detours;
    internal FormationRoute? Detour(FormationRoutes routes, ArmyFormation unit, string destination, bool forward,
        string? avoid, Func<string, string, string, bool> open)
    {
        detours ??= [];
        var key = (destination, forward, FormationDeployments.Staged(unit), avoid);
        if (!detours.TryGetValue(key, out var router))
            detours[key] = router = new(routes, owners, day, destination, Allowed, forward,
                (a, b, mode) => b != avoid && open(a, b, mode));
        return router.Detour(unit);
    }


    internal bool Possible(FormationRoutes routes, ArmyFormation unit, string destination, bool forward)
    {
        // A one-off journey with inherited permits does not merit a flood fill.
        // Component membership can only exclude a route. The time-aware search
        // still checks the exact mode, terminal, staging and booking constraints.
        if (!searched)
        {
            searched = true;
            return true;
        }
        reachability ??= new(routes, owners, day, Allowed);
        return reachability.Connects(unit, destination, forward) != false;
    }

    private TransitPermit? ForeignPermit(string region)
    {
        if (contested.Contains(region) || !owners.TryGetValue(region, out var host) ||
            controllers.GetValueOrDefault(region, host) != host) return null;
        _decisions ??= new(StringComparer.Ordinal);
        if (!_decisions.TryGetValue(host, out var permit))
        {
            TransitPermit? prior = null;
            foreach (var item in previous ?? [])
                if (item.CountryId == host)
                {
                    prior = item;
                    break;
                }
            // An expired document cannot grant passage. Apply again under
            // today's terms, just as a new column at the same border would.
            if (prior?.Until <= day.Date) prior = null;
            _decisions[host] = permit = day.Permission(country, host, returning, prior);
        }
        return permit;
    }

    private TransitPermit? Permit(string region) =>
        day.Blocked(region) || stations.Contains(region) ? null : ForeignPermit(region);

    public bool Allowed(string region) => !day.Blocked(region) && (stations.Contains(region) || ForeignPermit(region) is not null);
    public ImmutableArray<TransitPermit> Used(ImmutableArray<string> route, int first = 0, int skipLast = 0)
    {
        // Most marches are domestic. Allocate only after the first foreign
        // crossing and retain the first permit for each country in route order.
        ImmutableArray<TransitPermit>.Builder? permits = null;
        HashSet<string>? seen = null;
        for (int i = first; i < route.Length - skipLast; i++)
        {
            if (Permit(route[i]) is not { } permit) continue;
            if (!(seen ??= new(StringComparer.Ordinal)).Add(permit.CountryId)) continue;
            (permits ??= ImmutableArray.CreateBuilder<TransitPermit>(1)).Add(permit);
        }
        return permits?.DrainToImmutable() ?? [];
    }
    public bool Paid(string region) => Permit(region)?.Basis == "Paid";
}
