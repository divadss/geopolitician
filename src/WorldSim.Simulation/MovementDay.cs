using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// All formations see the same start-of-day traffic. Reservations are combined before civil settlement.
internal sealed class MovementDay(Scenario scenario, SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
    DateOnly date, CivilTransportState? civil, IReadOnlyDictionary<string, double>? losses)
{
    internal SecurityState Security => state;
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
    internal Dictionary<(string Battle, string Country), List<FieldLot>> Freight { get; } = [];
    // Strategic submarine reserves are debited locally in each comparison.
    // Only the opening capabilities for the exact force snapshot are shared.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<DefenseState, NavalCapabilities> fleet =
        new(ReferenceEqualityComparer.Instance);
    internal NavalCapabilities Fleet(DefenseState force) =>
        fleet.GetOrAdd(force, f => NavalCapabilities.Read(scenario.Security!, f, date));

    internal IReadOnlyDictionary<string, EquipmentInventoryEntry[]>? Inventory { get; set; }
    internal ILookup<string, FormationFront>? Fronts { get; set; }
    internal IEnumerable<ArmyFormation> OpeningRoster(string country) =>
        roster[country].FirstOrDefault()?.Composition?.Formations ?? [];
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
    private HashSet<string>? _paused;
    internal bool Paused(OverseasCampaign campaign)
    {
        if (_paused == null)
        {
            _paused = [];
            foreach (var war in state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null))
            {
                var paused = WarStrategyCalendar.Paused(war) || war.Surrender != null;
                if (paused && war.Campaign != null)
                {
                    _paused.Add(war.Campaign.Id);
                    foreach (var o in war.Campaign.Commands ?? [])
                        if (o.Dispatch != null) _paused.Add(o.Dispatch);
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
            ? causes.Where(c => c.Target == theatre.War || theatre.Sectors.Any(s => s.Battle == c.Target))
                .OrderBy(c => c.Target, StringComparer.Ordinal).ThenBy(c => c.Reason, StringComparer.Ordinal)
            : [];

    internal MarchBoard? Marches { get; private set; }

    private Dictionary<string, double>? surfaces;
    private readonly Dictionary<string, double> supply = new();
    private readonly Dictionary<string, double> handling = new();
    private Dictionary<string, PortHazard>? hazards;
    private ILookup<string, DisputeState>? byBattle;
    private readonly Dictionary<(string, string, string), bool> reinforcement = new();
    private readonly ILookup<string, DefenseState> roster = state.Defense.ToLookup(f => f.CountryId);
    private IReadOnlyDictionary<string, string>? regionOwners;
    private HashSet<(string, string)>? edges;
    internal bool Domestic(string country, string region) =>
        (regionOwners ??= ArmyFormations.RegionOwners(scenario)).GetValueOrDefault(region) == country &&
        Controllers.GetValueOrDefault(region, country) == country;
    internal bool Connects(string id, string a, string b)
    {
        if (!Domestic(id, a) || !Domestic(id, b) || Severed(id).Contains(a) || Severed(id).Contains(b) ||
            Contested.Contains(a) || Contested.Contains(b)) return false;
        edges ??= (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing && !l.FleetOnly)
            .Select(l => (l.From, l.To)).ToHashSet();
        return edges.Contains((a, b)) || edges.Contains((b, a));
    }
    internal double Surface(string region) => surfaces?.GetValueOrDefault(region, .8) ?? .8;

    internal void BeginMarches(IReadOnlyList<RegionState>? observations, MarchBoard.Forecast? forecast = null)
    {
        surfaces = observations?.ToDictionary(r => r.Id, r => r.Transport is not { } t ? .8 :
            .45 + .30 * TransportMonth.Road(t) + .25 * TransportMonth.Rail(t));
        Marches = new(this, scenario, observations);
        if (forecast != null)
        {
            forecast.Restore(state, Marches);
            return;
        }
        foreach (var force in state.Defense)
            foreach (var g in force.Composition?.Formations ?? [])
                if (g.Movement is { } move) Marches.Book(g, move);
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

    public bool Blocked(string region) => SupplyCapacity(region) <= 0 || (state.BufferRegions ?? []).Contains(region);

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
            s.Status == "Active" && s.Permanent >= 500 && s.Condition >= .6).ToLookup(s => s.Country, s => s.Region);
        return _depots[country];
    }

    private readonly Dictionary<string, long> _traffic = Traffic(state);
    private ILookup<string, string>? _controlled;
    public IReadOnlyDictionary<string, string> Controllers { get; } = ArmyFormations.Controllers(state);
    public HashSet<string> Contested { get; } = (state.ContestedControl ?? [])
        .Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, long> Traffic(SecurityState state)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var force in state.Defense)
            foreach (var group in force.Composition?.Formations ?? [])
                if (group.Movement is not null)
                    counts[group.RegionId] = checked(counts.GetValueOrDefault(group.RegionId) + group.Personnel);
        return counts;
    }

    public HashSet<string> Stations(IReadOnlyDictionary<string, string> owners, string country)
    {
        // Preserve the region order of the original per-country scan.
        _controlled ??= owners.ToLookup(item => Controllers.GetValueOrDefault(item.Key, item.Value),
            item => item.Key, StringComparer.Ordinal);
        var allowed = ArmyFormations.Stationable(scenario, owners, Controllers, country, date, _controlled[country]);
        if (state.BufferRegions is { Length: > 0 } buffers) allowed.ExceptWith(buffers);
        return allowed;
    }
    public Dictionary<string, (double Share, string Cause)> Reservations { get; } = new();

    private Dictionary<string, DisputeState>? _disputes;
    private DisputeState[]? _coalitions;
    private HashSet<string>? _closed;

    public bool Open(CivilTerminal? site)
    {
        if (site is null) return true;
        _closed ??= (scenario.Security?.TransportRestrictions ?? [])
            .Where(rule => rule.LostShare >= 1 && rule.From <= date && date < rule.Until &&
                state.Transport?.Actions.Any(action => action.Active && action.Id == rule.Id) == true)
            .Select(rule => rule.TerminalId).ToHashSet(StringComparer.Ordinal);
        return !_closed.Contains(site.Id);
    }

    private Dictionary<string, TerminalActivity>? activityByTerminal;

    public double Pace(ArmyFormation group, string next, double latitude, CivilTerminal? terminal, double funding)
    {
        if (!scenario.GlobalCalibration) return 1;
        var winter = Math.Max(0, Math.Cos((date.DayOfYear - 15) * 2 * Math.PI / 365.25) * Math.Sign(latitude));
        // Reproducible regional weather, independent of iteration order and process hash randomization.
        var seed = (uint)date.DayNumber;
        foreach (var ch in next) seed = unchecked(seed * 16777619 ^ ch);
        var weather = 1 - .24 * winter * Math.Min(1, Math.Abs(latitude) / 60) - (seed % 11 == 0 ? .22 : 0);
        var others = Math.Max(0, _traffic.GetValueOrDefault(group.RegionId) - group.Personnel);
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
        var network = 1 - Math.Max(Disruption(group.RegionId)?.Transit ?? 0, Disruption(next)?.Transit ?? 0);
        return Math.Clamp(network * (1 - .42 * BridgeDamage(next)) * weather * congestion * (.55 + .45 * funding) * (1 - group.Fatigue / 200), .15, 1);
    }

    // Passenger-less freight ports still have berth time. A small landing
    // has neither the ramps nor the marshalling yards of a commercial port.
    private double TerminalCapacity(CivilTerminal site)
    {
        var daily = site.MonthlyCapacity.Passengers / DateTime.DaysInMonth(date.Year, date.Month);
        if (site.Mode != "port") return daily;
        if (site.SmallLanding) return daily > 0 ? Math.Min(daily, 1000) : 1000;
        return daily > 0 ? daily : 40_000;
    }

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
        var capacity = TerminalCapacity(site);
        if (capacity <= 0) return;
        availability.Remove(site.Id);
        var old = Reservations.GetValueOrDefault(site.Id);
        Reservations[site.Id] = (Math.Min(.25, old.Share + travelers / capacity), old.Cause ?? cause);
    }

    // Stable for today's opening controls and terminal restrictions. A
    // reservation can still exhaust one terminal between consecutive calls.
    internal readonly Dictionary<(string Region, string Host), CivilTerminal[]> ReceivingSites = [];
    internal readonly Dictionary<(string Region, string Host), bool> RearAccess = [];
    private readonly Dictionary<(string, string, string), bool> receivingBases = [];
    internal bool ReceivingBase(string guest, string host, string region)
    {
        var key = (guest, host, region);
        if (!receivingBases.TryGetValue(key, out var granted))
            receivingBases[key] = granted = StationAccess(guest, host, region) || Depots(guest).Contains(region);
        return granted;
    }

    internal bool StationAccess(string guest, string host, string region) =>
        Access(guest, host)?.Hub == region ||
        state.Stations?.Agreements.Any(a => a.Guest == guest && a.Host == host && a.Region == region &&
            a.Allows(MilitaryBranch.Land, date)) == true;

    internal bool SupplyHost(string guest, string host, string region, string battle) =>
        guest == host || CanReinforce(guest, host, battle) ||
        StationAccess(guest, host, region) && Permission(guest, host, false, null) != null;

    public bool CanReinforce(string guest, string host, string battle)
    {
        var key = (guest, host, battle);
        if (reinforcement.TryGetValue(key, out var value)) return value;
        byBattle ??= state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null)
            .SelectMany(w => w.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null)
                .Select(b => (b.Id, War: w))).ToLookup(x => x.Id, x => x.War);
        return reinforcement[key] = byBattle[battle].Any(w => w.Involves(host) && w.Involves(guest) && !w.Opposes(host, guest)) &&
            Permission(guest, host, false, null, battle) != null;
    }

    internal static bool JointCorridor(DisputeState war, string guest, string host, DateOnly date)
    {
        if (guest == host || !war.Involves(guest) || !war.Involves(host) || war.Opposes(guest, host)) return false;
        var members = war.Members();
        return members.Any(p => p.CountryId == host && p.Ally == guest && p.On <= date && p.JointDeclaration) ||
            members.Any(p => p.CountryId == guest && p.On <= date && p.JointDeclaration &&
            (p.Ally == host || members.Any(h => h.CountryId == host && h.Ally == p.Ally && h.JointDeclaration && h.On <= date)));
    }

    // A route may cross several regions of the same host. Share the decision
    // within today's plan, retaining the battle scope even for a refusal.
    private readonly Dictionary<(string Guest, string Host, string? Battle), TransitPermit?> _outbound = new();

    public TransitPermit? Permission(string guest, string host, bool returning, TransitPermit? previous, string? battle = null)
    {
        if (returning || previous != null) return Decide(guest, host, returning, previous, battle);
        var key = (guest, host, battle);
        if (!_outbound.TryGetValue(key, out var permit))
            _outbound[key] = permit = Decide(guest, host, false, null, battle);
        return permit;
    }

    private TransitPermit? Decide(string guest, string host, bool returning, TransitPermit? previous, string? battle)
    {
        if (host == guest || countries.GetValueOrDefault(host)?.Institutions?.HasState == false) return null;
        _disputes ??= state.Disputes.Where(item => item.DomesticOpposition is null && item.PeaceOn is null)
            .OrderByDescending(item => item.WarSince is not null).DistinctBy(item => BilateralDiplomacy.Key(item.SideA, item.SideB))
            .ToDictionary(item => BilateralDiplomacy.Key(item.SideA, item.SideB), StringComparer.Ordinal);
        var dispute = _disputes.GetValueOrDefault(BilateralDiplomacy.Key(guest, host));
        _coalitions ??= [.. state.Disputes.Where(d => d.PeaceOn == null && (d.Partners != null || d.Councils is { Length: > 0 }))];
        if (dispute?.WarSince is not null || _coalitions.Any(w => w.Opposes(guest, host))) return null;
        var rules = scenario.Security!;
        if ((rules.Sanctions ?? []).Any(rule => rule.Issuer == host && rule.Target == guest &&
            state.Sanctions?.Any(item => item.Id == rule.Id && item.ImplementedOn <= date && item.EndedOn is null) == true)) return null;
        var relationship = rules.OpeningRelationships?.GetValueOrDefault(guest, []).FirstOrDefault(item => item.PartnerId == host);
        var consent = BilateralDiplomacy.Score(guest, host, relationship, dispute, state.DiplomaticRelations).FromSecond;
        if (consent < -15) return null;
        var standing = state.DefensePacts?.Any(p => p.DissolvedOn == null && p.Since <= date &&
            p.Members.Contains(host) && p.Members.Contains(guest)) ??
            scenario.History?.Assurances.Any(t => DefensePact.Covers(t) && t.Since <= date &&
                t.Providers.Contains(host) && t.Recipients.Contains(guest)) == true;
        if (standing) return new(host, "Standing");
        if (consent >= 0 && Access(guest, host) != null && Access(host, guest) != null)
            return new(host, "Joint operation");
        // Joint operations confer access to the participating rear only for the
        // named battle. Never turn that consent into a general transit treaty.
        if (battle != null && !returning && consent >= 0 && _coalitions.Any(w =>
            w.WarSince != null && w.DomesticOpposition == null && !WarStrategyCalendar.Paused(w) &&
            w.Battles.Any(b => b.Id == battle && b.ClosedOn == null && b.CeasefireUntil == null) &&
            JointCorridor(w, guest, host, date))) return new(host, "Joint operation");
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

    private TransitPermit? Permit(string region)
    {
        if (day.Blocked(region) || stations.Contains(region) || contested.Contains(region) || !owners.TryGetValue(region, out var host) ||
            controllers.GetValueOrDefault(region, host) != host) return null;
        _decisions ??= new(StringComparer.Ordinal);
        if (!_decisions.TryGetValue(host, out var permit))
            _decisions[host] = permit = day.Permission(country, host, returning, previous?.FirstOrDefault(item => item.CountryId == host));
        return permit;
    }

    public bool Allowed(string region) => !day.Blocked(region) && (stations.Contains(region) || Permit(region) is not null);
    public ImmutableArray<TransitPermit> Used(IEnumerable<string> route) =>
        [.. route.Select(Permit).OfType<TransitPermit>().DistinctBy(item => item.CountryId)];
    public bool Paid(string region) => Permit(region)?.Basis == "Paid";
}
