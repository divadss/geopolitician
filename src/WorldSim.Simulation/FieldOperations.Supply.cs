using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal sealed record LandSupply(int Routes, double Km, double Capacity, bool Access, bool CutOff,
        double Congestion = 0, double Coverage = 1, double Fatigue = 0, int Delay = 0, string[]? Route = null);

    internal sealed record Column(string Battle, string Country, double Demand, List<string[]> Paths, string? Destination = null, int Priority = 0);

    internal readonly record struct LiftSupport(double BySea, double ByAir, double SeaDelivery, double AirDelivery);

    // The sea leg ends at the receiving port. The remaining road has its own
    // access and travel time. A refuelling stop splits the endurance requirement.
    internal double? SupplyPassage(OverseasLift route, string coast, SecurityState? security = null, string? actor = null)
    {
        if (!terminals.TryGetValue(route.Terminal, out var from) || from.Mode != "port") return null;
        if (route.ReceivingTerminal is { } terminal)
        {
            if (!terminals.TryGetValue(terminal, out var to) || to.Mode != "port") return null;
            coast = to.RegionId;
        }
        if (!regions.ContainsKey(from.RegionId) || !regions.ContainsKey(coast)) return null;
        if (route.Refuelling is not { } stop) return SeaPassages.Sailing(scenario, routes, security, actor, from.RegionId, coast);
        if (!regions.ContainsKey(stop.Region)) return null;
        return Math.Max(SeaPassages.Sailing(scenario, routes, security, actor, from.RegionId, stop.Region), SeaPassages.Sailing(scenario, routes, security, actor, stop.Region, coast));
    }

    // Use the people actually issued to this front. A single arriving squad
    // cannot supply another division, and different columns may use different ports.
    private LiftSupport LiftDelivery(DefenseState force, MovementDay day, ReadOnlySpan<LocalUnit> assigned, int people)
    {
        var bridge = day.Bridges.GetValueOrDefault(force.CountryId);
        int bySea = 0, byAir = 0, flying = 0;
        double delivered = 0;
        NavalCapabilities? fleet = null;
        foreach (ref readonly var slot in assigned)
        {
            if (slot.Unit.Mission is not { Lift: { Arrived: true } lift } mission) continue;
            var route = bridge == null ? lift : bridge.SupplyRoute(slot.Unit);
            if (lift.Mode == "airport")
            {
                byAir += slot.People;
                if (route != null) flying += slot.People;
            }
            else if (lift.Mode == "port")
            {
                bySea += slot.People;
                if (route == null || SupplyPassage(route, mission.RegionId, day.Security, force.CountryId) is not { } km || !double.IsFinite(km)) continue;
                var reach = ConflictRecoveryCalendar.Reach(km, fleet ??= day.Fleet(force), force.Sustainment?.FuelCoverage ?? 1);
                delivered += slot.People * (route.Landing?.Delivery ?? 1) * (.45 + .55 * reach);
            }
        }
        return new(bySea / (double)people, byAir / (double)people, delivered / people, flying / (double)people);
    }

    // All columns use the same start-of-day capacity. Split between independent
    // routes, then offer unsent loads to paths that still have spare capacity.
    internal static Dictionary<(string Battle, string Country), double> Deliver(
        IEnumerable<Column> columns, Func<string, double> capacity, Action<Column, string[], double>? ship = null)
    {
        var requests = columns.OrderBy(c => c.Battle, StringComparer.Ordinal)
            .ThenBy(c => c.Country, StringComparer.Ordinal).ToArray();
        var remaining = requests.SelectMany(c => c.Paths).SelectMany(p => p)
            .Distinct(StringComparer.Ordinal).ToDictionary(id => id, capacity, StringComparer.Ordinal);
        var sent = requests.ToDictionary(c => (c.Battle, c.Country), _ => 0d);
        // Each non-final round fills at least one bottleneck. A blocked path
        // does not retain capacity on other sections of its route.
        for (int round = 0; round <= remaining.Count; round++)
        {
            var shares = new List<(Column Column, string[] Path, double Load)>();
            var total = new Dictionary<string, double>();
            foreach (var column in requests)
            {
                var outstanding = column.Demand - sent[(column.Battle, column.Country)];
                if (outstanding < 1e-6) continue;
                var available = column.Paths.Where(p => p.Length != 0 && p.All(id => remaining[id] > 1e-6)).ToArray();
                foreach (var path in available)
                {
                    var load = outstanding / available.Length;
                    shares.Add((column, path, load));
                    foreach (var id in path) total[id] = total.GetValueOrDefault(id) + load;
                }
            }
            if (shares.Count == 0) break;
            var fractions = total.ToDictionary(p => p.Key, p => Unit(remaining[p.Key] / p.Value));
            foreach (var (column, path, load) in shares)
            {
                var delivered = load * path.Min(id => fractions[id]);
                sent[(column.Battle, column.Country)] += delivered;
                if (delivered > 0) ship?.Invoke(column, path, delivered);
                foreach (var id in path) remaining[id] -= delivered;
            }
        }
        return sent;
    }

    internal static double Throughput(RegionalTransport? transport, double surface, double available)
    {
        // Daily supplies for this many personnel, not daily troop movements.
        var road = transport == null ? .35 : TransportMonth.Road(transport);
        var rail = transport == null ? .25 : TransportMonth.Rail(transport);
        return (18000 + 65000 * road + 95000 * rail) * Unit(surface) * Unit(available);
    }

    internal static double Intensity(BattleState battle, bool opposed) => !opposed ? .12 : battle.MandatedIntensity switch
    {
        BattleIntensity.High => 1,
        BattleIntensity.Low => .34,
        BattleIntensity.Quiet => 0,
        _ => .65
    };

    // Food, routine maintenance and medical care continue during lulls.
    // Ammunition and fuel volumes follow the mandate and the last known
    // fraction in contact, without reducing the headcount of the formation.
    internal static double LoadFactor(double intensity, FieldForce? prior)
    {
        var engaged = prior is { Committed: > 0 } ? Unit(prior.Engaged / (double)prior.Committed) : 1;
        return .25 + .75 * intensity * (.4 + .6 * engaged);
    }

    internal void PlanSupply(IEnumerable<(DisputeState War, BattleState Battle)> active,
        ILookup<string, BattleParticipation> allocated, IReadOnlyDictionary<string, DefenseState> forces,
        MovementDay day, IReadOnlyList<RegionState>? observations)
    {
        var columns = new List<Column>();
        foreach (var (war, battle) in active)
        {
            if (war.DomesticOpposition != null) continue;
            var members = allocated[battle.Id].ToImmutableArray();
            var opposed = members.Any(p => p.Side == ConflictSide.A) && members.Any(p => p.Side == ConflictSide.B);
            if (!opposed && !CanEnter(war, battle, members, forces)) continue;
            var campaign = opposed && !Limited(war, battle) && WarEffort.Pressure(war) >= .6;
            var intensity = WarEffort.Tempo(battle, opposed, campaign,
                battle.Administrator == (battle.LocalParties?.SideA ?? war.SideA), out _, out var preparing);
            foreach (var member in members)
            {
                var id = member.CountryId;
                if (member.ActorName != null || !forces.TryGetValue(id, out var force)) continue;
                var paths = new List<string[]>();
                var (coverage, fatigue) = Readiness(force, battle, day);
                var supply = LandAccess(id, battle.RegionId, day, paths) with { Coverage = coverage, Fatigue = fatigue };
                day.Supplies.Add((battle.Id, id), supply with { Route = paths.FirstOrDefault() });
                var count = member.DeployedPersonnel ?? Math.Max(1, (int)(25000 * member.AllocatedShare));
                if (force.Assembly != null) ReserveOpening(force, war, battle, member.Side, count, day, paths);
                if (paths.Count == 0) continue;
                var previous = battle.Line?.Side(member.Side);
                var load = LoadFactor(intensity, previous);
                if (preparing && previous is { Ammunition: < 1 } or { Fuel: < 1 }) load = Math.Max(load, .75);
                var demand = count * load * coverage * (force.Stores?.Availability ?? 1) * supply.Capacity;
                var rear = force.Deployment?.Theatres.FirstOrDefault(t => t.War == ForcePlanning.Key(war))?.Rear ?? 0;
                var vulnerable = paths.Min(p => p.Count(r => day.Controllers.GetValueOrDefault(r) == id &&
                    owners.GetValueOrDefault(r) != id));
                if (vulnerable > 0)
                {
                    var protectedShare = Unit(rear / (double)(vulnerable * 350));
                    demand *= 1 - .25 * (1 - protectedShare) * Unit(vulnerable / 3d);
                }
                if (demand > 0) columns.Add(new(battle.Id, id, demand, paths, battle.RegionId,
                    force.Operations?.Orders.FirstOrDefault(o => o.Battle == battle.Id)?.Priority ?? 0));
            }
        }
        if (day.OpeningStores != null)
            foreach (var stock in day.OpeningStores.Values) stock.Divide();
        Dispatch(day, columns, observations);
    }

    internal void Dispatch(MovementDay day, List<Column> columns, IReadOnlyList<RegionState>? observations)
    {
        if (columns.Count == 0 && day.Logistics == null) return;
        var date = day.Date;
        var onward = ImmutableArray.CreateBuilder<FieldShipment>();
        var arrived = new Dictionary<(string, string), double>();
        var primary = new Dictionary<(string, string), (double Load, int Delay, string[] Path)>();
        var depots = new Dictionary<string, double>();
        var capacity = new Dictionary<string, double>();
        var geography = ScenarioIndex.For(scenario);
        double Daily(string r)
        {
            if (!capacity.TryGetValue(r, out var value))
                capacity[r] = value = Throughput(geography.Observation(observations, r)?.Transport,
                    scenario.History?.Terrain.GetValueOrDefault(r)?.SurfaceCapacity ?? 1, day.SupplyCapacity(r));
            return value;
        }
        foreach (var depot in day.Logistics?.Depots ?? [])
        {
            var volume = Daily(depot.Region);
            var stock = Math.Min(4 * volume, depot.Stock + .65 * volume * (date.DayNumber - depot.On.DayNumber));
            if (stock < 4 * volume) depots[depot.Region] = stock;
        }
        foreach (var pending in day.Logistics?.Shipments ?? [])
        {
            var key = (pending.Battle, pending.Country);
            if (!day.Supplies.ContainsKey(key)) continue;
            var transit = day.Rear.TryGetValue(pending.Country, out var rear) ? rear.Transit :
                new TransitAccess(day, pending.Country, day.Stations(owners, pending.Country), owners,
                    day.Controllers, day.Contested, false);
            if (pending.Path.Any(r => day.Blocked(r) || day.Contested.Contains(r) ||
                day.Severed(pending.Country).Contains(r) || !transit.Allowed(r))) continue;
            if (pending.Due > date) onward.Add(pending);
            else arrived[key] = arrived.GetValueOrDefault(key) + pending.Load;
        }
        // Relocate a fraction of idle rear stocks to depleted forward depots. Both
        // ends use the same national road/rail budget as new shipments.
        var transfers = new Dictionary<string, double>();
        if (date.DayNumber % 7 == 0)
        {
            foreach (var column in columns.OrderByDescending(c => c.Priority).ThenBy(c => c.Battle, StringComparer.Ordinal))
                foreach (var target in column.Paths.Where(path => path.Length > 0).Select(path => path[0]).Distinct())
                {
                    bool Own(string region) => owners.GetValueOrDefault(region) == column.Country &&
                        day.Controllers.GetValueOrDefault(region, column.Country) == column.Country &&
                        !day.Contested.Contains(region) && !day.Blocked(region) && !day.Severed(column.Country).Contains(region);
                    if (!depots.TryGetValue(target, out var stock) || !Own(target) || stock >= Daily(target)) continue;
                    var source = land[target].Where(Own).Where(r => day.Depots(column.Country).Contains(r) || r == hubs[column.Country])
                        .OrderByDescending(r => Daily(r) + (day.Marches?.Barge(r, target, double.MaxValue, false) ?? 0) / .04)
                        .ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
                    if (source == null) continue;
                    var opening = depots.GetValueOrDefault(source, 4 * Daily(source));
                    double Room(string r) => Math.Max(0, .35 * Daily(r) - transfers.GetValueOrDefault(r) - (day.Marches?.Occupied(r) ?? 0));
                    var need = Math.Min(Math.Max(0, opening - Daily(source)), Daily(target) - stock);
                    // One equivalent personnel-day uses 40 kg of mixed supplies.
                    var water = (day.Marches?.Barge(source, target, need * .04, true) ?? 0) / .04;
                    var surface = Math.Min(Math.Min(Room(source), Room(target)), Math.Max(0, need - water));
                    var load = water + surface;
                    if (load <= 0) continue;
                    depots[source] = opening - load;
                    depots[target] += load;
                    transfers[source] = transfers.GetValueOrDefault(source) + surface;
                    transfers[target] = transfers.GetValueOrDefault(target) + surface;
                }
        }
        int Cost(string[] path)
        {
            Span<double> penalties = path.Length <= 256 ? stackalloc double[path.Length] : new double[path.Length];
            for (int i = 0; i < path.Length; i++) penalties[i] = day.SupplyCapacity(path[i]);
            NumericBatch.Shortfall(penalties, 12);
            double sum = 0;
            foreach (var value in penalties) sum += value;
            return Math.Min(750, path.Length * 4 + (int)sum);
        }
        var sent = RouteColumns(columns,
            r => Math.Min(Math.Max(0, Daily(r) - transfers.GetValueOrDefault(r) - (day.Marches?.Occupied(r) ?? 0)), depots.GetValueOrDefault(r, double.MaxValue)),
            Cost,
            (column, path, load) =>
            {
                var key = (column.Battle, column.Country);
                var depot = path[0];
                depots[depot] = Math.Max(0, depots.GetValueOrDefault(depot, 4 * Daily(depot)) - load);
                var distance = day.Supplies[key].Km;
                if (column.Destination is { } destination && path != column.Paths[0])
                {
                    distance = 0;
                    for (int i = 0; i < path.Length; i++)
                    {
                        var next = i + 1 == path.Length ? destination : path[i + 1];
                        var surface = scenario.History?.Terrain.GetValueOrDefault(path[i])?.SurfaceCapacity ?? 1;
                        distance += routes.Distance(path[i], next) / Math.Max(.05, surface * day.SupplyCapacity(path[i]));
                    }
                }
                var delay = Math.Clamp((int)(distance / 400), 0, 10);
                if (load > primary.GetValueOrDefault(key).Load) primary[key] = (load, delay, path);
                if (delay == 0) arrived[key] = arrived.GetValueOrDefault(key) + load;
                else onward.Add(new(column.Battle, column.Country, date.AddDays(Math.Min(delay,
                    DateOnly.MaxValue.DayNumber - date.DayNumber)), load, path));
            });
        foreach (var c in columns)
        {
            var key = (c.Battle, c.Country);
            var prior = day.Supplies[key];
            var ratio = Unit(sent[key] / c.Demand);
            day.Supplies[key] = prior with
            {
                Delay = primary.GetValueOrDefault(key).Delay,
                Route = primary.GetValueOrDefault(key).Path,
                Congestion = ratio < 1 - 1e-9 ? 1 - ratio : 0,
                Capacity = prior.Capacity * Unit(arrived.GetValueOrDefault(key) / c.Demand)
            };
        }
        day.Logistics = depots.Count == 0 && onward.Count == 0 ? null :
            new([.. depots.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => new FieldDepot(d.Key, d.Value, date))],
                onward.ToImmutable());
    }

    // Only hostile interruptions count as encirclement. Compare the same
    // network with and without those interruptions so isolated islands and
    // loss of a transit permit cannot by themselves create a pocket.
    internal static HashSet<string> Separated(string rear, Func<string, IEnumerable<string>> links,
        Func<string, bool> passable, HashSet<string> severed)
    {
        HashSet<string> Reach(bool restore)
        {
            var visited = new HashSet<string>();
            var queue = new Queue<string>();
            queue.Enqueue(rear);
            visited.Add(rear);
            while (queue.TryDequeue(out var r))
                foreach (var next in links(r))
                {
                    if (visited.Contains(next) || !(severed.Contains(next) ? restore : passable(next))) continue;
                    visited.Add(next);
                    queue.Enqueue(next);
                }
            return visited;
        }
        if (severed.Count == 0) return [];
        var result = Reach(true);
        result.ExceptWith(Reach(false));
        return result;
    }

    internal LandSupply LandAccess(string id, string region, MovementDay day, List<string[]> paths)
    {
        if (day.Corridors.TryGetValue((id, region), out var prior))
        {
            SettlementTimer.Lookup("supply.hit");
            paths.AddRange(prior.Paths);
            return prior.Supply;
        }
        var supply = FindSupply(id, region, day, paths);
        day.Corridors[(id, region)] = (supply, paths.ToArray());
        SettlementTimer.Lookup("supply.build");
        return supply;
    }

    private SupplyNetwork? supplyNetwork;

    private LandSupply FindSupply(string id, string region, MovementDay day, List<string[]> paths)
    {
        if (day.Blocked(region)) return new(0, 0, 0, false, false);
        var hub = hubs[id];
        var severed = day.Severed(id);
        if (!day.Rear.TryGetValue(id, out var map))
        {
            var stations = day.Stations(owners, id);
            var transit = new TransitAccess(day, id, stations, owners, day.Controllers, day.Contested, false);
            var rear = severed.Contains(hub) || !stations.Contains(hub)
                ? stations.Where(r => owners[r] == id && !severed.Contains(r)).MaxBy(r => regions[r].Population)
                : hub;
            var cutOff = rear == null ? [] : Separated(rear, r => land[r], r =>
                regions.ContainsKey(r) && !day.Contested.Contains(r) && !day.Blocked(r) && transit.Allowed(r), severed);
            day.Rear[id] = map = (stations, transit, day.Depots(id).ToHashSet(StringComparer.Ordinal), cutOff);
        }
        var (access, permits, bases, separated) = map;
        var inland = access.Contains(region) && owners[region] == id;
        bool Depot(string r) => access.Contains(r) && (owners[r] != id
            ? day.Controllers.GetValueOrDefault(r, owners[r]) == owners[r] && (ports.Contains(r) || bases.Contains(r))
            : !separated.Contains(r) &&
            (r == hub || ports.Contains(r) || bases.Contains(r) ||
                regions[r].MonthlyOutputMillions >= regions[hub].MonthlyOutputMillions * .35));
        if (inland && Depot(region) && !severed.Contains(region) && !day.Contested.Contains(region))
        {
            paths.Add([region]);
            return new(1, 0, 1, true, false);
        }
        double Speed(string next)
        {
            if (severed.Contains(next) || day.Contested.Contains(next) || !permits.Allowed(next)) return 0;
            var surface = scenario.History?.Terrain.GetValueOrDefault(next)?.SurfaceCapacity ?? 1;
            return Math.Max(.05, surface * day.SupplyCapacity(next));
        }
        supplyNetwork ??= new(regions.Keys, from => land[from].Where(regions.ContainsKey)
            .Select(next => (next, routes.Distance(from, next))));
        var (count, shortest) = supplyNetwork.Corridors(region, Depot, Speed, paths);
        var cut = count == 0 && (separated.Contains(region) ||
            !inland && land[region].Any(r => separated.Contains(r) && !day.Blocked(r) && !day.Contested.Contains(r)));
        var capacity = count == 0 ? (inland ? .08 : 0) : (count == 1 ? .85 : 1) / (1 + shortest / 2600);
        return new(count, shortest, capacity, access.Contains(region), cut);
    }
}
