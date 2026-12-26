using System.Collections.Concurrent;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Geography is immutable. Rebuild the much smaller graph of occupied sectors
// each day so a broken link cannot join fronts on opposite sides of a strait.
internal sealed class RegionalOperations(Scenario scenario)
{
    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, string[]> neighbours = (scenario.Security?.FormationNetwork?.Links ?? [])
        .Where(l => !l.FleetOnly && !l.SeaCrossing)
        .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).GroupBy(l => l.Item1, l => l.Item2)
        .ToDictionary(g => g.Key, g => g.Order(StringComparer.Ordinal).ToArray());

    internal sealed record Section(string Battle, string Region, int Lane, double Km, int A, int B, int Hours);
    internal sealed record Axis(string Theatre, ImmutableArray<Section> Sections)
    {
        public double Km => Sections.Sum(s => s.Km);
        public bool Active => Sections.Any(s => s.Hours > 0);
        public double Density => Sections.Sum(s => s.A + s.B) / Math.Max(.01, Km);
    }

    internal IEnumerable<string[]> Components(IEnumerable<string> regions)
    {
        var todo = regions.ToHashSet(StringComparer.Ordinal);
        foreach (var root in todo.Order(StringComparer.Ordinal).ToArray())
        {
            if (!todo.Remove(root)) continue;
            var queue = new List<string> { root };
            for (int i = 0; i < queue.Count; i++)
                foreach (var next in neighbours.GetValueOrDefault(queue[i]) ?? [])
                    if (todo.Remove(next)) queue.Add(next);
            yield return queue.ToArray();
        }
    }

    internal IEnumerable<Axis> Map(IEnumerable<BattleState> battles, DateOnly date)
    {
        // Keep separate enemies and opposite directions of advance apart.
        foreach (var group in battles.GroupBy(b => (b.LocalParties, b.Administrator)))
        {
            var byRegion = group.ToLookup(b => b.RegionId);
            foreach (var component in Components(byRegion.Select(g => g.Key)))
            {
                var lanes = new List<Section>();
                foreach (var region in component)
                    foreach (var b in byRegion[region])
                    {
                        var current = b.Line?.On == date;
                        if (b.Line is not { Sectors.Length: > 0 } line)
                        {
                            lanes.Add(new(b.Id, region, 0, 0, 0, 0, 0));
                            continue;
                        }
                        foreach (var (i, s) in line.Sectors.Index())
                            lanes.Add(new(b.Id, region, i, line.WidthKm / line.Sectors.Length,
                                current ? s.EngagedA : 0, current ? s.EngagedB : 0, current ? s.Hours : 0));
                    }
                // Balanced partitions avoid creating an extra front for a single
                // residual kilometre. Never subdivide a tactical lane or its men.
                var width = lanes.Sum(s => s.Km);
                var count = CampaignModel.Axes(width, lanes.Count);
                var start = 0;
                var km = 0d;
                for (int i = 1; i <= count; i++)
                {
                    int end = start;
                    do km += lanes[end++].Km;
                    while (end < lanes.Count - (count - i) && (i == count || km < width * i / count));
                    yield return new(component[0], [.. lanes.GetRange(start, end - start)]);
                    start = end;
                }
            }
        }
    }

    private readonly Dictionary<string, RegionDefinition> geography =
        scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id);

    internal double AccessWeight(FormationFront front)
    {
        if (front.Effort < .6 || front.Limited || !geography.TryGetValue(front.RegionId, out var r)) return 1;
        return CampaignModel.TheatreScale(r.Population, r.AreaKm2, front.Condition?.Routes ?? 1,
            front.Condition?.Delivery ?? 1);
    }

    // The local staging area is shared by the coalition. National reserves
    // above this limit remain available behind the front.
    internal static int StagingCapacity(long population, double area, bool island, double access)
    {
        var infrastructure = 8000 + 108 * Math.Sqrt(Math.Max(0, population));
        var space = 4500 + 1250 * Math.Sqrt(Math.Max(0, area));
        return (int)(Math.Min(infrastructure, space) * (island ? .68 : 1) * Math.Clamp(access, .25, 1));
    }

    // A cap can affect many sectors in one theatre. Apply each reduction
    // in battle order, but publish the revised immutable arrays just once.
    private sealed class Staging(TheatreBudget budget)
    {
        private readonly Dictionary<string, int> positions = Index(budget.Sectors);
        private ImmutableArray<SectorBudget>.Builder? sectors;
        private ImmutableArray<RegionalCommand>.Builder? commands;
        private int released;

        private static Dictionary<string, int> Index(ImmutableArray<SectorBudget> sectors)
        {
            var result = new Dictionary<string, int>(sectors.Length);
            for (int i = 0; i < sectors.Length; i++) result.TryAdd(sectors[i].Battle, i);
            return result;
        }

        internal int Requested(string battle)
        {
            if (!positions.TryGetValue(battle, out var i)) return 0;
            return Math.Max(0, (sectors == null ? budget.Sectors[i] : sectors[i]).Personnel);
        }

        internal void Reduce(string battle, string region, int cap, long total)
        {
            var requested = Requested(battle);
            if (requested == 0) return;
            var i = positions[battle];
            var people = (int)(requested * (long)cap / total);
            var reduction = requested - people;
            released += reduction;
            sectors ??= budget.Sectors.ToBuilder();
            sectors[i] = sectors[i] with { Personnel = people };
            if (budget.Commands is not { } current) return;
            commands ??= current.ToBuilder();
            for (int j = 0; j < commands.Count; j++)
            {
                var c = commands[j];
                if (!c.Regions.Contains(region)) continue;
                commands[j] = c with
                {
                    Personnel = c.Personnel - reduction,
                    DailyTons = c.DailyTons * (c.Personnel - reduction) / Math.Max(1, c.Personnel)
                };
            }
        }

        internal ForceBudget Settle(ForceBudget force)
        {
            if (sectors == null) return force;
            var revised = budget with
            {
                Allocated = budget.Allocated - released,
                Sectors = sectors.DrainToImmutable(),
                Commands = commands?.DrainToImmutable() ?? budget.Commands
            };
            return force with
            {
                Strategic = force.Strategic + released,
                Theatres = force.Theatres.Replace(budget, revised)
            };
        }
    }

    internal void Coordinate(Dictionary<string, ForceBudget> budgets, DisputeState[] wars, MovementDay day)
    {
        foreach (var war in wars)
        {
            if (war.DomesticOpposition != null || WarEffort.Pressure(war) < .6) continue;
            var key = ForcePlanning.Key(war);
            var members = war.Members().ToLookup(p => p.Ally, p => p.CountryId);
            var plans = new Dictionary<string, Staging>();
            List<Staging> Side(string side)
            {
                var list = new List<Staging>();
                foreach (var id in members[side].Prepend(side))
                {
                    if (!budgets.TryGetValue(id, out var force) ||
                        force.Theatres.FirstOrDefault(b => b.War == key) is not { } theatre) continue;
                    if (!plans.TryGetValue(id, out var plan)) plans[id] = plan = new(theatre);
                    list.Add(plan);
                }
                return list;
            }
            var sides = new[] { Side(war.SideA), Side(war.SideB) };
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn != null || battle.Line?.LimitedTheatre == true ||
                    !geography.TryGetValue(battle.RegionId, out var r)) continue;
                var cap = StagingCapacity(r.Population, r.AreaKm2, Island(r.Id), day.SupplyCapacity(r.Id));
                foreach (var side in sides)
                {
                    long total = 0;
                    foreach (var plan in side) total += plan.Requested(battle.Id);
                    if (total <= cap) continue;
                    foreach (var plan in side) plan.Reduce(battle.Id, r.Id, cap, total);
                }
            }
            foreach (var (id, plan) in plans) budgets[id] = plan.Settle(budgets[id]);
        }
    }

    internal bool Island(string region) => !neighbours.ContainsKey(region);

    // National proposals run in parallel. Share geography only within this
    // proposal round and only for the same dispute and ordered set of fronts.
    // Troops, priority, objectives and supply remain national decisions.
    internal sealed class Layouts
    {
        private readonly ConcurrentDictionary<DisputeState, List<Layout>> known = new(ReferenceEqualityComparer.Instance);

        internal Layout For(RegionalOperations map, DisputeState[] wars, FormationFront[] areas, DateOnly date)
        {
            if (wars.Length != 1 || areas.Length == 1) return new(map, wars, areas, date);
            var variants = known.GetOrAdd(wars[0], static _ => []);
            lock (variants)
            {
                foreach (var layout in variants)
                    if (layout.Matches(areas, date)) return layout;
                var created = new Layout(map, wars, areas, date);
                variants.Add(created);
                return created;
            }
        }
    }

    internal sealed class Layout
    {
        internal sealed class Zone(string[] regions)
        {
            internal readonly ImmutableArray<string> Regions = [.. regions];
            internal readonly List<int> Fronts = [];
            internal int Axes;
            internal double Width;
        }

        private readonly DateOnly on;
        private readonly (string Battle, string Region)[] positions;
        internal readonly Zone[] Zones;
        internal readonly Dictionary<string, List<int>> ByBattle = [];
        internal readonly double Length;

        internal bool Matches(FormationFront[] areas, DateOnly date)
        {
            if (on != date || positions.Length != areas.Length) return false;
            for (int i = 0; i < areas.Length; i++)
                if (positions[i] != (areas[i].BattleId, areas[i].RegionId)) return false;
            return true;
        }

        internal Layout(RegionalOperations map, DisputeState[] wars, FormationFront[] areas, DateOnly date)
        {
            on = date;
            positions = new (string, string)[areas.Length];
            Zones = map.Components(areas.Select(f => f.RegionId)).Select(group => new Zone(group)).ToArray();
            var byRegion = new Dictionary<string, int>(areas.Length);
            for (int i = 0; i < Zones.Length; i++)
                foreach (var region in Zones[i].Regions) byRegion.Add(region, i);
            for (int i = 0; i < areas.Length; i++)
            {
                var f = areas[i];
                positions[i] = (f.BattleId, f.RegionId);
                var index = byRegion[f.RegionId];
                Zones[index].Fronts.Add(i);
                if (!ByBattle.TryGetValue(f.BattleId, out var zones)) ByBattle[f.BattleId] = zones = [];
                if (!zones.Contains(index)) zones.Add(index);
            }
            var battles = wars.SelectMany(w => w.Battles).Where(b => ByBattle.ContainsKey(b.Id));
            foreach (var axis in map.Map(battles, date.AddDays(-1)))
            {
                var km = axis.Km;
                Length += km;
                if (!byRegion.TryGetValue(axis.Theatre, out var index)) continue;
                Zones[index].Axes++;
                Zones[index].Width += km;
            }
        }
    }

    internal TheatreBudget Organize(TheatreBudget budget, FormationFront[] areas, DisputeState[] wars,
        string country, DateOnly date, double shortage, Layouts? layouts = null)
    {
        if (areas.Length == 0 || areas.All(f => f.Limited)) return budget;
        var active = wars.Where(w => ForcePlanning.Key(w) == budget.War).ToArray();
        var layout = layouts?.For(this, active, areas, date) ?? new Layout(this, active, areas, date);
        var dispersion = CampaignModel.Dispersion(layout.Length, budget.Allocated, shortage);
        var attacker = active.Any(w => w.Initiator == country || w.Members().Any(m => m.CountryId == country && m.Ally == w.Initiator));
        var personnel = new int[layout.Zones.Length];
        foreach (var sector in budget.Sectors)
            if (layout.ByBattle.TryGetValue(sector.Battle, out var zones))
                foreach (var index in zones) personnel[index] = checked(personnel[index] + sector.Personnel);
        var commands = ImmutableArray.CreateBuilder<RegionalCommand>(layout.Zones.Length);
        static double Priority(FormationFront f) => f.Commitment * (1 + f.Contact / (double)Math.Max(500, f.Condition?.Committed ?? 0));
        for (int i = 0; i < layout.Zones.Length; i++)
        {
            var zone = layout.Zones[i];
            var main = areas[zone.Fronts[0]];
            var best = Priority(main);
            for (int j = 1; j < zone.Fronts.Count; j++)
            {
                var candidate = areas[zone.Fronts[j]];
                var score = Priority(candidate);
                var order = score.CompareTo(best);
                if (candidate.Objective != main.Objective ? !candidate.Objective :
                    order < 0 || order == 0 && string.CompareOrdinal(candidate.BattleId, main.BattleId) >= 0) continue;
                main = candidate;
                best = score;
            }
            var owner = owners.GetValueOrDefault(main.RegionId);
            var goal = owner == country ? Island(main.RegionId) ? "Reinforce island" : "Protect territory" :
                !attacker && owner == main.Opponent ? "Counterattack" :
                owner == main.Opponent ? "Advance" : "Support ally";
            commands.Add(new(zone.Regions[0], main.BattleId, goal, zone.Regions, personnel[i],
                zone.Axes, zone.Width, dispersion,
                (budget.Order?.DailyTons ?? 0) * personnel[i] / Math.Max(1, budget.Allocated)));
        }
        return budget with { Commands = commands.MoveToImmutable() };
    }

    // Loan idle loading and haulage capacity for one day. Ships, aircraft,
    // terminals, transit permits and the recipient's budget remain separate.
    internal static void ShareTransport(Dictionary<string, ForceBudget> today, DisputeState[] wars,
        IReadOnlyDictionary<string, DefenseState> forces, MovementDay day, Func<string, int> funded)
    {
        foreach (var war in wars.Where(w => !WarStrategyCalendar.Paused(w) && w.Surrender == null))
            foreach (var side in new[] { war.SideA, war.SideB })
            {
                var members = war.Members().Where(m => m.Ally == side).Select(m => m.CountryId).Append(side)
                    .Concat(CampaignViability.Partners(war, side))
                    .Distinct().Where(id => today.ContainsKey(id) && forces[id].Governance?.CanContinue != false)
                    .Order(StringComparer.Ordinal).ToArray();
                if (members.Length < 2) continue;
                foreach (var id in members)
                {
                    var old = forces[id].Deployment;
                    if (old == null || today[id].SharedMovement != 0 || old.MovementUsed < old.MovementCapacity * .85 ||
                        !old.Theatres.Any(t => t.War == ForcePlanning.Key(war) && (t.Waiting > 0 || t.Assigned < t.Allocated))) continue;
                    var ask = Math.Min(today[id].MovementCapacity / 4, funded(id) - today[id].MovementCapacity);
                    foreach (var donor in members)
                    {
                        if (ask <= 0) break;
                        if (id == donor || today[donor].SharedMovement != 0 ||
                            forces[donor].Deployment is not { } prior || prior.MovementUsed > prior.MovementCapacity * .5 ||
                            prior.Theatres.Any(t => t.Waiting > 0) || day.Permission(id, donor, false, null) == null) continue;
                        var offer = Math.Min(ask, today[donor].MovementCapacity / 6);
                        if (offer <= 0) continue;
                        today[donor] = today[donor] with { MovementCapacity = today[donor].MovementCapacity - offer, SharedMovement = -offer };
                        today[id] = today[id] with { MovementCapacity = today[id].MovementCapacity + offer, SharedMovement = today[id].SharedMovement + offer };
                        ask -= offer;
                    }
                }
            }
    }

    // Reserve capacity for each command first. Unclaimed tonnage can then be
    // used by other fronts. The route and warehouse limits still bind.
    internal static void Ration(Dictionary<string, double> requests, double available, IEnumerable<RegionalCommand> commands)
    {
        var total = requests.Values.Sum();
        if (total <= available) return;
        var weights = new Dictionary<string, double>();
        foreach (var c in commands)
        {
            var needed = c.Regions.Sum(r => requests.GetValueOrDefault(r));
            if (needed <= 0) continue;
            foreach (var r in c.Regions.Where(requests.ContainsKey))
                weights[r] = weights.GetValueOrDefault(r) + c.DailyTons * requests[r] / needed;
        }
        var sum = weights.Values.Sum();
        if (sum <= 0) return;
        var reserved = requests.ToDictionary(p => p.Key, p => Math.Min(p.Value,
            available * .7 * weights.GetValueOrDefault(p.Key) / sum));
        var used = reserved.Values.Sum();
        var ratio = Math.Clamp((available - used) / (total - used), 0, 1);
        foreach (var (region, amount) in reserved)
            requests[region] = amount + (requests[region] - amount) * ratio;
    }
}
