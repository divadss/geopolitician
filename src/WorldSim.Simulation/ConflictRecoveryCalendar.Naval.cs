using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // Home approaches are national aggregates. A week of attacks affects the next trade settlement.
    private readonly Dictionary<string, CivilTerminal[]> _portsByCountry = Ports(scenario);

    // Only fixed home ports contribute to these minima. Foreign access is checked weekly.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Actor, string Region), double> homeDistances = new();

    private double HomeDistance(SecurityState state, string actor, string region, CivilTerminal[] ports)
    {
        // The permanent cache assumes every national port is still available.
        if (state.NavalGates is { Count: > 0 } || !ReferenceEquals(ports, _portsByCountry[actor]))
        {
            var nearest = double.PositiveInfinity;
            foreach (var port in ports)
                nearest = Math.Min(nearest, SeaPassages.Sailing(scenario, _patrolRoutes!, state, actor, port.RegionId, region));
            return nearest;
        }
        return homeDistances.GetOrAdd((actor, region), static (key, self) =>
        {
            var km = double.PositiveInfinity;
            foreach (var port in self._portsByCountry[key.Actor])
                km = Math.Min(km, self._patrolRoutes!.SailingDistance(port.RegionId, key.Region));
            return km;
        }, this);
    }

    internal static IReadOnlyDictionary<string, CivilTerminal[]> ControlledPorts(
        IReadOnlyDictionary<string, CivilTerminal[]> ports, IReadOnlyDictionary<string, string> controllers)
    {
        if (controllers.Count == 0) return ports;
        Dictionary<string, CivilTerminal[]>? changed = null;
        foreach (var (country, terminals) in ports)
            foreach (var terminal in terminals)
            {
                if (controllers.GetValueOrDefault(terminal.RegionId, country) == country) continue;
                changed ??= new(ports, StringComparer.Ordinal);
                changed[country] = terminals.Where(t => controllers.GetValueOrDefault(t.RegionId, country) == country).ToArray();
                break;
            }
        return changed ?? ports;
    }

    private static Dictionary<string, CivilTerminal[]> Ports(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && !t.Caspian &&
            owners.ContainsKey(t.RegionId)).GroupBy(t => owners[t.RegionId]).ToDictionary(g => g.Key, g => g.ToArray());
    }

    private readonly FormationRoutes? _patrolRoutes = definition.FormationNetwork is { } map ? new(scenario, map) : null;

    internal static double Reach(double km, NavalCapabilities fleet, double fuel)
    {
        var range = 1300 + 3000 * fleet.Endurance + 720 * Math.Sqrt(fleet.Replenishment);
        return Math.Clamp(range / Math.Max(1, km), .08, 1) * (.2 + .8 * fuel);
    }

    private readonly record struct PatrolPressure(double Mines, double Threat, double Control, double Escort);

    internal static MaritimePressure Approaches(DateOnly date, MaritimePressure? prior, double laying,
        double sweep, double attack)
    {
        var mines = Math.Clamp((prior?.Mines ?? 0) * .96 + laying - .007 * sweep, 0, .8);
        var loss = Math.Clamp((prior?.Interdiction ?? 0) * .68 + attack, 0, .55);
        return new(date, mines < .001 && laying == 0 ? 0 : mines, loss < .001 && attack == 0 ? 0 : loss);
    }

    // Aggregate wear is a fraction of the patrol force awaiting relief.
    // Forward support can perform routine work, major refits need a home yard.
    internal static double FleetCycle(double wear, double work, double parts, bool abroad, double endurance)
    {
        var rest = Math.Clamp(1 - work, .12, 1);
        var repair = .18 * rest * parts * (abroad ? .32 + .3 * endurance : 1);
        return Math.Clamp(wear + .09 * work * (1 - .5 * endurance) - repair, 0, 1);
    }

    private SecurityState Patrols(SecurityState state, DateOnly date, List<CrewClaim> claims,
        ImmutableArray<WorldEvent>.Builder events, MaritimeMonth? shipping)
    {
        var forces = state.Defense.ToBuilder();
        var index = state.Defense.Index().ToDictionary(x => x.Item.CountryId, x => x.Index);
        var fleets = new Dictionary<string, NavalCapabilities>();
        NavalCapabilities Fleet(string id)
        {
            if (!fleets.TryGetValue(id, out var fleet))
                fleets[id] = fleet = NavalCapabilities.Read(definition, state.Defense[index[id]], date);
            return fleet;
        }
        var wars = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null && w.Surrender == null &&
            w.DomesticOpposition == null && index.ContainsKey(w.SideA) && index.ContainsKey(w.SideB) &&
            w.SideA != w.SideB && !WarStrategyCalendar.Paused(w) && !CeasefireNegotiations.General(w, state.CeasefireOffers, date) &&
            !(w.Battles.Any(b => b.ClosedOn == null) && w.Battles.Where(b => b.ClosedOn == null)
                .All(b => b.CeasefireUntil >= date))).ToArray();
        if (_patrolRoutes == null) return state;
        var controllers = ArmyFormations.Controllers(state);
        var home = ControlledPorts(_portsByCountry, controllers);
        var access = state.Stations is { } register
            ? MovementDay.NavalAccess(register, controllers, date, state) : null;
        var sides = wars.Select(w => (War: w, Fleets: WarProduction.Participants(w)
            .Where(id => index.ContainsKey(id) && home.TryGetValue(id, out var ports) &&
                (ports.Length > 0 || access?.ContainsKey(id) == true)).ToArray())).ToArray();
        var assignments = sides.SelectMany(w => w.Fleets).ToLookup(id => id);
        var work = new Dictionary<string, (double Load, bool Abroad)>();
        var pressure = new Dictionary<string, PatrolPressure>();
        foreach (var (war, members) in sides)
        {
            foreach (var actor in members)
            {
                if (actor == war.Initiator && war.Chronicle?.Operation?.Posture is "Withdraw" or "Defence" or "Embargo" or "Support") continue;
                var enemies = members.Where(id => home[id].Length > 0 && war.Opposes(actor, id)).ToArray();
                if (enemies.Length == 0) continue;
                // One patrol assignment per belligerent and war per week.
                var pick = RandomEventCalendar.Sample(scenario.EventSeed, date, war.Id, "patrol/" + actor);
                var principal = enemies.FirstOrDefault(e => e == war.SideA || e == war.SideB);
                // Coastal forces cannot spend their screen on a remote treaty member
                // while fighting the adjacent principal in their home waters.
                var local = principal != null && home[principal].Any(b =>
                    HomeDistance(state, actor, b.RegionId, home[actor]) < 1600);
                Raid(actor, local ? principal! : enemies[(int)(pick * enemies.Length)]);
            }
            void Raid(string actor, string target)
            {
                var force = forces[index[actor]];
                if (DeploymentAuthorization.DefenceOnly(war, actor) || force.Governance?.CanContinue == false || force.Composition == null ||
                    !ArmyFormations.For(force.Composition).Any(g => g.Branch == MilitaryBranch.Navy &&
                        g.Personnel > 0 && g.Movement == null)) return;
                var own = Fleet(actor);
                var enemy = Fleet(target);
                var enemyForce = forces[index[target]];
                var bases = access?.GetValueOrDefault(actor);
                double Distance(CivilTerminal t)
                {
                    var km = HomeDistance(state, actor, t.RegionId, home[actor]);
                    foreach (var site in bases ?? [])
                        if (site.Host != actor) km = Math.Min(km, SeaPassages.Sailing(scenario, _patrolRoutes, state, actor, site.Region, t.RegionId));
                    return km;
                }
                // Concentrate naval pressure on the contested coastal approach
                // only when the council has assigned that objective.
                var objective = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, actor, active: true)?.Primary;
                var gate = objective?.Goal == "Control passage"
                    ? SeaPassages.Channels.Values.FirstOrDefault(c => c.Banks.Contains(objective.Region!)) : null;
                var port = home[target].MinBy(t => Distance(t) + (t.SmallLanding ? 2500 : 0) -
                    75 * Math.Log(1 + t.MonthlyCapacity.Food + t.MonthlyCapacity.Energy) -
                    (gate?.Banks.Contains(t.RegionId) == true ? 1200 : 0))!;
                var km = Distance(port);
                if (!double.IsFinite(km)) return;
                var nearby = km < 1600;
                var limited = nearby && war.Chronicle?.Strategy?.Scale == "Limited war" &&
                    war.Battles.Any(b => b.ClosedOn == null && !b.Suspended) ? .12 : 0;
                var forward = km + 1 < HomeDistance(state, actor, port.RegionId, home[actor]);
                var cycle = work.GetValueOrDefault(actor);
                var rotation = Math.Clamp((force.FleetWear - .48) * 1.65, 0, .8);
                var reach = Reach(km, own, force.Sustainment?.FuelCoverage ?? 1) * (1 - rotation);
                work[actor] = (Math.Min(1, cycle.Load + (1 - rotation) * (.5 + .5 * Math.Min(1, km / 3000)) *
                    Math.Clamp(WarEffort.Pressure(war), limited, 1) / assignments[actor].Count()), cycle.Abroad || forward);
                var intensity = Math.Clamp(WarEffort.Pressure(war), limited, 1) * reach / assignments[actor].Count();
                if (intensity <= 0) return;
                var screen = enemy.Screening(own);
                var escort = enemy.ConvoyEscort * (.35 + .65 * enemyForce.Readiness / 100) / Math.Max(1, assignments[target].Count());
                var subs = Math.Sqrt(own.Underwater(nearby)) * intensity;
                var mines = nearby ? .012 * Math.Sqrt(own.Shore) * intensity : 0;
                var balance = (own.Control(nearby) * reach - enemy.Control(true)) /
                    Math.Max(1, own.Control(nearby) * reach + enemy.Control(true));
                var convoy = (.021 * subs * (1 - screen) + .035 * intensity * Math.Max(0, balance)) * (1 - .48 * escort);
                var prior = pressure.GetValueOrDefault(port.Id);
                pressure[port.Id] = new(prior.Mines + mines, prior.Threat + convoy,
                    Math.Clamp(prior.Control - balance * intensity, -1, 1), Math.Max(prior.Escort, escort));
                double Roll(string key) => RandomEventCalendar.Sample(scenario.EventSeed, date,
                    war.ActiveWarId ?? war.Id, actor + "/" + key);
                if (subs > 0 && Roll("search") < .054 * subs * screen * (1 - .5 * own.Quiet))
                    Hit(actor, EquipmentCategory.Submarines, "anti-submarine", .68);
                // The exposed vessel and the mined approach must have the same owner.
                var hazard = enemyForce.Approaches?.Ports?.FirstOrDefault(p => p.Terminal == port.Id)?.Mines ?? 0;
                if (Roll("contact") < .056 * subs * (1 - screen) + .09 * hazard * intensity)
                    Hit(target, EquipmentCategory.SurfaceShips, "sea patrol", .43);

                void Hit(string victim, EquipmentCategory category, string cause, double severity)
                {
                    var sink = Roll("sink/" + cause) < severity;
                    var slot = index[victim];
                    forces[slot] = DamageEquipment(forces[slot], date, category, sink ? 1 : 0, sink ? 0 : 1,
                        out var sunk, out var disabled, major: Roll("major/" + cause) < .20);
                    if (sunk + disabled == 0) return;
                    var undersea = category == EquipmentCategory.Submarines;
                    var people = NavalCasualties(undersea ? 48 : 95, sunk, disabled, undersea ? .12 : .6, .13);
                    claims.Add(new(war.Id, victim, MilitaryBranch.Navy, people.Count, people.FatalShare,
                        Sunk: sunk, Damaged: disabled, Cause: cause));
                    events.Add(new($"{date:yyyyMMdd}/patrol/{war.Id}/{actor}/{victim}", "naval_patrol", date,
                        victim, null, undersea ? "Submarine intercepted" : "Warship hit on patrol",
                        sink ? "Vessel lost" : "Vessel withdrawn for repairs", null,
                        PartnerCountryId: victim == actor ? target : actor));
                }
            }
        }
        foreach (var (i, force) in state.Defense.Index())
        {
            var cycle = work.GetValueOrDefault(force.CountryId);
            if (cycle.Load > 0 || force.FleetWear > 0)
                forces[i] = forces[i] with
                {
                    FleetWear = FleetCycle(force.FleetWear, cycle.Load,
                    force.Sustainment?.PartsCoverage ?? 1, cycle.Abroad, Fleet(force.CountryId).Endurance)
                };
            if (!_portsByCountry.TryGetValue(force.CountryId, out var ports) ||
                force.Approaches == null && !ports.Any(t => pressure.ContainsKey(t.Id))) continue;
            var risks = ImmutableArray.CreateBuilder<PortHazard>();
            var sweep = Fleet(force.CountryId).Sweep / Math.Max(1, home[force.CountryId].Count(p => pressure.ContainsKey(p.Id) ||
                force.Approaches?.Ports?.Any(t => t.Terminal == p.Id && t.Mines > 0) == true));
            long lost = 0;
            foreach (var t in ports)
            {
                var prior = force.Approaches?.Ports?.FirstOrDefault(p => p.Terminal == t.Id);
                var p = pressure.GetValueOrDefault(t.Id);
                if (prior == null && p == default) continue;
                // Old minefields persist after occupation. The former owner
                // cannot send sweepers into a port it no longer controls.
                var held = controllers.GetValueOrDefault(t.RegionId, force.CountryId) == force.CountryId;
                var next = Approaches(date, prior == null ? null : new(date, prior.Mines, prior.Interdiction), p.Mines, held ? sweep : 0, p.Threat);
                var traffic = shipping?.Ports.FirstOrDefault(q => q.TerminalId == t.Id)?.Handled ?? 0;
                // Carrying capacity in tonnes inferred from observed traffic. No traffic, no convoy losses.
                var capacity = Math.Max(prior?.MerchantTons ?? 0, traffic * 10000);
                var unreplaced = Math.Max(0L, (prior?.Lost ?? 0) - (long)Math.Ceiling(capacity * .0008));
                var sunk = (long)Math.Min(Math.Max(0, capacity - unreplaced),
                    traffic * 10000 * .23 * (.018 * next.Interdiction + .008 * next.Mines) * (1 - .55 * p.Escort));
                lost += sunk;
                if (next.Mines + next.Interdiction > .001 || unreplaced + sunk > 0 || p.Control != 0)
                    risks.Add(new(t.Id, t.RegionId, next.Mines, next.Interdiction, p.Control, p.Escort, capacity, unreplaced + sunk));
            }
            var book = forces[i].Sustainment;
            forces[i] = forces[i] with
            {
                Approaches = risks.Count == 0 ? null : new(date, risks.Max(p => p.Mines), risks.Max(p => p.Interdiction))
                { Ports = risks.ToImmutable() },
                Sustainment = book == null ? null : book with { MerchantTonsLost = book.MerchantTonsLost + lost }
            };
        }
        return forces.SequenceEqual(state.Defense) ? state : state with { Defense = forces.ToImmutable() };
    }
}
