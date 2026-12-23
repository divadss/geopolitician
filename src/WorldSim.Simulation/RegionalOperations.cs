using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Geography is immutable. Rebuild the much smaller graph of occupied sectors
// each day so a broken link cannot join fronts on opposite sides of a strait.
internal sealed class RegionalOperations(Scenario scenario)
{
    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly ILookup<string, string> neighbours = (scenario.Security?.FormationNetwork?.Links ?? [])
        .Where(l => !l.FleetOnly && !l.SeaCrossing)
        .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).ToLookup(l => l.Item1, l => l.Item2);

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
                foreach (var next in neighbours[queue[i]].Order(StringComparer.Ordinal))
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

    internal void Coordinate(Dictionary<string, ForceBudget> budgets, DisputeState[] wars, MovementDay day)
    {
        foreach (var war in wars)
        {
            if (war.DomesticOpposition != null || WarEffort.Pressure(war) < .6) continue;
            var key = ForcePlanning.Key(war);
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn != null || battle.Line?.LimitedTheatre == true ||
                    !geography.TryGetValue(battle.RegionId, out var r)) continue;
                var cap = StagingCapacity(r.Population, r.AreaKm2, Island(r.Id), day.SupplyCapacity(r.Id));
                foreach (var side in new[] { war.SideA, war.SideB })
                {
                    var requested = war.Members().Where(p => p.Ally == side).Select(p => p.CountryId).Prepend(side)
                        .Where(budgets.ContainsKey).Select(id => (Id: id, Budget: budgets[id].Theatres.FirstOrDefault(b => b.War == key)))
                        .Select(p => (p.Id, p.Budget, Sector: p.Budget?.Sectors.FirstOrDefault(s => s.Battle == battle.Id)))
                        .Where(p => p.Sector is { Personnel: > 0 }).ToArray();
                    var total = requested.Sum(p => (long)p.Sector!.Personnel);
                    if (total <= cap) continue;
                    foreach (var (id, budget, sector) in requested)
                    {
                        var force = budgets[id];
                        var people = (int)(sector!.Personnel * (long)cap / total);
                        var reduction = sector.Personnel - people;
                        var revised = budget! with
                        {
                            Allocated = budget.Allocated - reduction,
                            Sectors = budget.Sectors.Replace(sector, sector with { Personnel = people }),
                            Commands = budget.Commands?.Select(c => !c.Regions.Contains(r.Id) ? c : c with
                            {
                                Personnel = c.Personnel - reduction,
                                DailyTons = c.DailyTons * (c.Personnel - reduction) / Math.Max(1, c.Personnel)
                            }).ToImmutableArray()
                        };
                        budgets[id] = force with
                        {
                            Strategic = force.Strategic + reduction,
                            Theatres = force.Theatres.Replace(budget, revised)
                        };
                    }
                }
            }
        }
    }

    internal bool Island(string region) => !neighbours.Contains(region);

    internal TheatreBudget Organize(TheatreBudget budget, FormationFront[] areas, DisputeState[] wars,
        string country, DateOnly date, double shortage)
    {
        if (areas.Length == 0 || areas.All(f => f.Limited)) return budget;
        var battles = wars.Where(w => ForcePlanning.Key(w) == budget.War).SelectMany(w => w.Battles)
            .Where(b => areas.Any(f => f.BattleId == b.Id)).ToArray();
        var axes = Map(battles, date.AddDays(-1)).ToArray();
        var length = axes.Sum(a => a.Km);
        var dispersion = CampaignModel.Dispersion(length, budget.Allocated, shortage);
        var commands = ImmutableArray.CreateBuilder<RegionalCommand>();
        foreach (var component in Components(areas.Select(f => f.RegionId)))
        {
            var local = areas.Where(f => component.Contains(f.RegionId)).ToArray();
            var main = local.OrderByDescending(f => f.Objective).ThenByDescending(f => f.Commitment *
                (1 + f.Contact / (double)Math.Max(500, f.Condition?.Committed ?? 0)))
                .ThenBy(f => f.BattleId, StringComparer.Ordinal).First();
            var ids = local.Select(f => f.BattleId).ToHashSet();
            var people = budget.Sectors.Where(s => ids.Contains(s.Battle)).Sum(s => s.Personnel);
            var localAxes = axes.Where(a => component.Contains(a.Theatre)).ToArray();
            var home = owners.GetValueOrDefault(main.RegionId) == country;
            var attacker = wars.Any(w => ForcePlanning.Key(w) == budget.War &&
                (w.Initiator == country || w.Members().Any(m => m.CountryId == country && m.Ally == w.Initiator)));
            var goal = home ? Island(main.RegionId) ? "Reinforce island" : "Protect territory" :
                !attacker && owners.GetValueOrDefault(main.RegionId) == main.Opponent ? "Counterattack" :
                owners.GetValueOrDefault(main.RegionId) == main.Opponent ? "Advance" : "Support ally";
            commands.Add(new(component[0], main.BattleId, goal, [.. component], people,
                localAxes.Length, localAxes.Sum(a => a.Km), dispersion,
                (budget.Order?.DailyTons ?? 0) * people / Math.Max(1, budget.Allocated)));
        }
        return budget with { Commands = commands.ToImmutable() };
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
