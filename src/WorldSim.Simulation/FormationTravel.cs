using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationTravel(Scenario scenario, FormationRoutes routes)
{
    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly ILookup<(string, string), CivilTerminal> _sites = (scenario.CivilTransport?.Terminals ?? [])
        .ToLookup(item => (item.RegionId, item.Mode));

    private CivilTerminal? Terminal(string region, string mode) => mode is "Air" or "Sea"
        ? _sites[(region, mode == "Air" ? "airport" : "port")].MaxBy(item => item.MonthlyCapacity.Passengers) : null;

    public ArmyFormation Advance(string country, ArmyFormation group, FormationMovement movement, bool forward,
        HashSet<string> stations, TransitAccess transit, MovementDay day, DateOnly date, double allowance, double unitCost,
        ImmutableArray<WorldEvent>.Builder events, out MovementCosts spent, CorridorIndex? corridors = null)
    {
        spent = new();
        var destination = movement.DestinationRegionId;
        var path = movement.Route ?? [group.RegionId];
        var index = Math.Max(0, movement.LegIndex);
        if (index >= path.Length || path[index] != group.RegionId) index = Math.Max(0, path.IndexOf(group.RegionId));
        var progress = movement.LegProgress;
        var started = movement.StartedOn ?? date.AddDays(-1);
        var mode = movement.Mode;
        var log = movement;
        var distance = movement.DistanceKm;
        var fatigue = group.Fatigue;
        var location = group.RegionId;
        var permitted = forward || routes.Accessible(group.Branch, destination, stations);
        var staged = FormationDeployments.Staged(group);
        bool Open(string from, string to, string method) =>
            (!staged || owners.GetValueOrDefault(to) == country &&
                day.Controllers.GetValueOrDefault(to, country) == country && !day.Severed(country).Contains(to)) && !day.Blocked(to) && day.Open(Terminal(from, method)) && day.Open(Terminal(to, method));
        var accessible = permitted && path.Length > index + 1 && path[^1] == destination;
        bool certified = accessible && !staged && group.Branch == MilitaryBranch.Land &&
            corridors?.Covers(routes, group, path, index, stations, day) == true;
        for (var i = index + 1; !certified && accessible && i < path.Length; i++)
            accessible = (i == path.Length - 1 || routes.Accessible(group.Branch, path[i], transit.Allowed)) &&
                transit.Passable(routes, group, staged, path[i - 1], path[i], Open);
        // Retry a saturated corridor from the last confirmed region. A detour
        // is optional and must not discard partial progress or transit rights.
        if (accessible && forward && day.Marches != null && group.Branch == MilitaryBranch.Land &&
            movement is { Waiting: "Corridor at capacity", WaitingDays: >= 3 } &&
            movement.WaitingDays % 3 == 0 && progress == 0 && index + 2 < path.Length)
        {
            var blocked = path[index + 1];
            var detour = transit.Detour(routes, group, destination, true, blocked, Open);
            if (detour is { Days: > 0 } && detour.Days <= Math.Max(1, movement.ArrivesOn.DayNumber - date.DayNumber)
                    + Math.Min(14, movement.WaitingDays * 2))
            {
                certified = false;
                path = [.. path.Take(index), .. detour.Regions];
                log = log with { Reroutes = log.Reroutes + 1, LegArrivalDays = null };
                Report("army_rerouted", "Journey rerouted", "A permitted bypass avoids a saturated corridor.");
            }
        }
        if (!accessible)
        {
            FormationRoute? alternative = null;
            if (permitted && day.Marches != null && group.Branch == MilitaryBranch.Land &&
                owners.ContainsKey(group.RegionId) && owners.ContainsKey(destination))
            {
                if (transit.Possible(routes, group, destination, forward))
                    alternative = transit.Detour(routes, group, destination, forward, null, Open);
                else SettlementTimer.Lookup("unreachable.detour");
            }
            else if (permitted) alternative = routes.Find(group, destination, stations, transit.Allowed, forward, date, Open);
            if (alternative is not { Days: > 0 })
            {
                var reason = permitted ? "No open route with transit permission" : "Destination access suspended";
                if (movement.Waiting != reason) Report("army_waiting", "Journey suspended", reason);
                return group with
                {
                    Fatigue = Math.Max(0, fatigue - 8),
                    Movement = movement with
                    {
                        Waiting = reason,
                        WaitingDays = movement.WaitingDays + 1,
                        LegIndex = index,
                        LegProgress = 0,
                        StartedOn = started
                    }
                };
            }
            if (path.Length <= index + 1 || path[index + 1] != alternative.Regions[1]) progress = 0;
            path = [.. path.Take(index), .. alternative.Regions];
            log = log with { Reroutes = log.Reroutes + 1, LegArrivalDays = null };
            Report("army_rerouted", "Journey rerouted", "The itinerary changed at the last confirmed location.");
        }
        var permits = certified ? ImmutableArray<TransitPermit>.Empty : transit.Used(path, first: index + 1, skipLast: 1);
        if (group.SuppressedUntil >= date)
            return group with { Movement = log with { Waiting = "Regrouping", WaitingDays = movement.WaitingDays + 1 } };
        if (group.RestUntil > date || fatigue >= 80)
            return group with
            {
                Fatigue = Math.Max(0, fatigue - 20),
                RestUntil = fatigue >= 80 ? Later(2) : group.RestUntil,
                Movement = log with
                {
                    Route = path,
                    LegIndex = index,
                    LegProgress = progress,
                    Transit = permits,
                    Waiting = "Rest",
                    WaitingDays = movement.WaitingDays + 1
                }
            };

        var queued = false;
        var remaining = 1d;
        var cost = new MovementCosts();
        while (remaining > 1e-9 && index < path.Length - 1)
        {
            var next = path[index + 1];
            var leg = routes.Leg(group, location, next, date)!.Value;
            if (day.Marches != null && transit.Allowed(location) && transit.Allowed(next))
                leg = day.Marches.PreferRiver(group, location, next, leg);
            var fromSite = Terminal(location, leg.Mode);
            var toSite = Terminal(next, leg.Mode);
            var rate = leg.Mode switch { "Air" => 3, "Sea" => 1.4, "River" => .45, "Rail" => .7, "Road" => 1, _ => .25 };
            var baseCost = group.Personnel * unitCost;
            var funding = baseCost == 0 ? 1 : Math.Min(1, allowance / (baseCost * (rate + .5)));
            var pace = day.Pace(group, next, routes.Latitude(next), fromSite ?? toSite, funding);
            if (scenario.GlobalCalibration && mode is not null && mode != leg.Mode && progress == 0)
                remaining = Math.Max(0, remaining - .25);
            mode = leg.Mode;
            var days = leg.Days / pace;
            var step = Math.Min(1 - progress, remaining / days);
            if (day.Marches != null && group.Branch == MilitaryBranch.Land && group.Personnel > 0)
            {
                step = (mode == "River" ? day.Marches.Embark(group, location, next, step * group.Personnel)
                    : day.Marches.Passage(next, step * group.Personnel)) / group.Personnel;
                if (step <= 1e-9)
                {
                    queued = remaining > 1e-9;
                    break;
                }
            }
            var elapsed = days * step;
            var shared = fromSite is not null || toSite is not null;
            var expense = new MovementCosts(rate * leg.Km * step / 100, elapsed * .25, elapsed * .15,
                shared ? .1 * step : 0, transit.Paid(next) ? .15 * step : 0);
            cost = cost.Add(expense.Scale(baseCost));
            day.Reserve(fromSite, group.Personnel * step, log.OrderId);
            day.Reserve(toSite, group.Personnel * step, log.OrderId);
            if (scenario.GlobalCalibration)
                fatigue = Math.Min(100, fatigue + elapsed * (mode == "Foot" ? 11 : mode == "Road" ? 7 : 4));
            remaining -= elapsed;
            distance += step * leg.Km;
            progress += step;
            if (progress < 1 - 1e-9) break;
            location = next;
            index++;
            progress = 0;
        }
        spent = cost.Total > allowance ? cost.Scale(allowance / cost.Total) : cost;
        group = group with { RegionId = location, HomeRegionId = group.Home, Fatigue = fatigue, RestUntil = null };
        if (index == path.Length - 1)
            return ArmyFormationOperations.Complete(country, group, log, true, date, events) with
            { RestUntil = scenario.GlobalCalibration ? Later(2) : null };
        return group with
        {
            Movement = log with
            {
                Route = path,
                LegIndex = index,
                LegProgress = progress,
                DistanceKm = distance,
                Mode = mode,
                Waiting = queued ? "Corridor at capacity" : null,
                WaitingDays = queued ? movement.WaitingDays + 1 : 0,
                Transit = permits,
                StartedOn = started,
                Costs = (log.Costs ?? new()).Add(spent)
            }
        };

        DateOnly Later(int days) => date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
        void Report(string type, string title, string reason) => events.Add(new(
            FormattableString.Invariant($"{movement.OrderId}-{type}-{date:yyyy-MM-dd}"), type, date, country,
            location, title, reason, movement.OrderId));
    }
}
