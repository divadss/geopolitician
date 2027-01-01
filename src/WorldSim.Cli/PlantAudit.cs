using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Start all branches at the same completed energy close. Faults are injected once
// in the audit only. Subsequent operations, peace, repairs and returns are endogenous.
internal static class PlantAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Security?.FormationNetwork == null)
            throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var start = engine.Create();
        while (start.Date < scenario.Start.AddMonths(1)) start = engine.Advance(start, true);
        var owners = ArmyFormations.RegionOwners(scenario);
        var candidates = start.Power!.Countries.Values.SelectMany(c => c.Nuclear!.Stations)
            .Select(s => s.Region).ToHashSet();
        var border = scenario.Security.FormationNetwork.Links.First(l => !l.SeaCrossing &&
            candidates.Contains(l.From) && owners[l.From] != owners[l.To]);
        var region = border.From;
        var owner = owners[region];
        var other = owners[border.To];
        Console.WriteLine("seed,branch,month,war,sites,offline,occupied,damaged,accidents,destroyed,releases,regions,foreign,land,water,excluded,away,cleanup,retired,output,imports,exports,unserved,inspections,bans");
        foreach (var branch in new[] { "control", "occupation", "combined", "release" })
        {
            var world = start;
            if (branch != "control")
            {
                world = engine.Declare(world, other, owner, null);
                var state = world.Security!;
                var war = WorldEngine.Pair(scenario, state, other, owner)!;
                if (war?.WarSince == null) throw new InvalidDataException("Expected war");
                var battle = new BattleState(war.Id + "-opening", region, owner, world.Date, 0, 0, 0, 0, [0],
                    MandatedIntensity: BattleIntensity.High);
                state = state with { Disputes = state.Disputes.Replace(war, war with { Battles = [battle] }) };
                if (branch == "occupation")
                    state = state with
                    {
                        Occupations = (state.Occupations ?? []).Add(new(region, owner, other,
                        war.Id, war.ActiveWarId ?? war.Id, battle.Id, world.Date))
                    };
                else if (branch == "release")
                {
                    // An already confirmed severe accident at the opening boundary.
                    // Keep the previous month's dispatch intact, with new shelter
                    // and contamination obligations from today onward.
                    var opening = world.Power!.Countries[owner];
                    var sector = opening.Nuclear!;
                    var site = sector.Stations.First(s => s.Region == region);
                    var accident = PlantSafetyCalendar.Review(site, world.Date.AddMonths(-1),
                        new(true, true, false, true, null, false), sector.Staffing, sector.Expertise,
                        .8, 0, false, scenario.Countries.First(c => c.Id == owner).Regions.First(r => r.Id == region).Population,
                        1, 0, .5, 0);
                    var updated = site with
                    {
                        Safety = accident.Safety,
                        RecoveryMonths = accident.RecoveryMonths,
                        Evacuated = accident.Evacuated
                    };
                    var grid = new Dictionary<string, PowerAccount>(world.Power.Countries)
                    {
                        [owner] = opening with
                        {
                            Nuclear = sector with
                            {
                                Stations = [.. sector.Stations.Select(s =>
                            ReferenceEquals(s, site) ? updated : s)]
                            }
                        }
                    };
                    world = world with { Power = world.Power with { Countries = grid } };
                    state = engine.SettlePlantSafety(state, world.Power, world.Date, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
                    if (!state.NuclearAffairs!.Emergencies.Any(e => e.Plant?.Land > 0 && e.CountryId != owner))
                        throw new InvalidDataException("Expected a cross-border exposure");
                }
                else
                    state = state with
                    {
                        NuclearAffairs = NuclearAftermath.Register(state.NuclearAffairs!,
                        region, owner, "audit-initial-emergency", world.Date, .55)
                    };
                world = world with { Security = state };
            }
            for (var m = 1; m <= months; m++)
            {
                var end = start.Date.AddMonths(m);
                while (world.Date < end) world = engine.Advance(world, true);
                var grid = world.Power!.Countries;
                var state = world.Security!;
                var affairs = state.NuclearAffairs!;
                var plants = grid.Values.SelectMany(a => a.Nuclear!.Stations).ToArray();
                var sites = plants.Where(s => s.Safety != null).Select(s => s.Safety!).ToArray();
                var incidents = sites.SelectMany(s => s.History).Where(h => h.On == end).ToArray();
                var areas = affairs.Emergencies.Where(e => e.Plant != null).ToArray();
                var displaced = (state.Displacement ?? []).Where(d => areas.Any(e => e.RegionId == d.OriginRegionId)).Sum(d => (long)d.Away);
                var account = grid[owner];
                foreach (var a in grid.Values)
                {
                    var p = a.Plants[3];
                    var n = a.Nuclear!;
                    if (Math.Abs(n.Stations.Sum(s => s.Output) - p.Output) > 1e-7 ||
                        Math.Abs(n.Stations.Sum(s => s.Capacity) - p.Capacity) > 1e-7 ||
                        Math.Abs(n.Fuel.Used - p.Output) > 1e-7 || !double.IsFinite(p.Output) || p.Output < 0 ||
                        n.Stations.Any(s => s.Output > s.Capacity + 1e-7 ||
                            (s.Safety?.Shutdown == true || s.RecoveryMonths > 0) && s.Output > 0))
                        throw new InvalidDataException($"Plant balance {branch} {end}");
                }
                if (areas.DistinctBy(e => e.RegionId).Count() != areas.Length ||
                    areas.Any(e => e.Aftermath!.Contamination < e.Plant!.Land || e.Plant.Land is < 0 or > 1))
                    throw new InvalidDataException("Regional exposure imbalance");
                var war = WorldEngine.Pair(scenario, state, other, owner);
                Console.WriteLine(string.Join(",", new object[] { seed, branch, m, war?.WarSince != null && war.PeaceOn == null ? 1 : 0,
                    plants.Length, sites.Count(s => s.Shutdown), sites.Count(s => s.Controller != null),
                    sites.Count(s => s.WarDamage > 0), incidents.Count(h => h.Kind is "destroyed" or "accident"),
                    sites.Count(s => s.Condition == "destroyed"), incidents.Count(h => h.Release > 0),
                    areas.Length, areas.Count(e => e.CountryId != owner), areas.Sum(e => e.Plant!.Land),
                    areas.Sum(e => e.Plant!.Water), areas.Sum(e => e.Plant!.Exclusion), displaced,
                    account.Nuclear!.EmergencyUsd, account.Nuclear.DecommissionUsd, account.Plants[3].Output,
                    account.Imports, account.Exports, account.Unserved, sites.Count(s => s.Inspected == end),
                    affairs.SafetyRestrictions?.Length ?? 0 }.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))));
            }
            if (!engine.CanRestore(world)) throw new InvalidDataException("Cannot restore " + branch);
            Console.Error.WriteLine($"{seed} {branch}: {months} months, restore OK");
        }
        return 0;
    }
}
