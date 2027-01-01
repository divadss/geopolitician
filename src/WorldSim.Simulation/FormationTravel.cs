using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FormationTravel(Scenario scenario, FormationRoutes routes)
{
    private static readonly MovementCosts NoCost = new();
    private const string NoRoute = "No open route with transit permission";
    private const string NoAccess = "Destination access suspended";

    private static double Effort(string mode) => mode switch { "Foot" => 11, "Road" => 7, _ => 4 };

    // Work is expressed in days at full speed. Rest is due only if another
    // day of movement is needed, never at the far end of the last leg.
    internal static double MarchDays(double work, double pace, double fatigue, string mode) =>
        MarchDays(work, pace, ref fatigue, mode);

    private static double MarchDays(double work, double pace, ref double fatigue, string mode)
    {
        if (work <= 0) return 0;
        var effort = Effort(mode);
        var days = 0d;
        while (days < 30)
        {
            if (fatigue >= 80)
            {
                days += 2;
                fatigue -= 40;
            }
            var speed = MovementDay.WithFatigue(pace, fatigue);
            if (work <= speed + 1e-9)
            {
                var last = work / speed;
                fatigue += last * effort;
                return days + last;
            }
            work -= speed;
            fatigue += effort;
            days++;
        }
        // Bound the cost of very long marches. After a month the column
        // cycles between 40 and 80 fatigue, recovering 40 per two-day stop.
        var moving = work / MovementDay.WithFatigue(pace, 60);
        var load = fatigue + Math.Max(0, Math.Ceiling(moving - 1e-9) - 1) * effort;
        var stops = load < 80 ? 0 : 1 + Math.Floor((load - 80) / 40);
        fatigue += moving * effort - 40 * stops;
        return days + moving + 2 * stops;
    }

    internal static bool HasPassage(FormationMovement movement) =>
        movement.Waiting is not (NoRoute or NoAccess);

    private readonly IReadOnlyDictionary<string, string> owners = ArmyFormations.RegionOwners(scenario);
    private readonly ILookup<(string, string), CivilTerminal> _sites = (scenario.CivilTransport?.Terminals ?? [])
        .ToLookup(item => (item.RegionId, item.Mode));

    // Missing passenger data represents an unmodelled facility. Explicitly
    // closed sites still block access. A small working port can take over
    // when the main one is closed or has exhausted today's capacity.
    private double Seats(CivilTerminal? site, MovementDay day, bool fleet = false) =>
        site == null || !scenario.GlobalCalibration || site.Mode != "port" && site.MonthlyCapacity.Passengers <= 0
            ? int.MaxValue : day.MarchSeats(site, fleet);

    private CivilTerminal? Terminal(string region, string mode, MovementDay day, bool boarding = false)
    {
        if (mode is not ("Air" or "Sea")) return null;
        CivilTerminal? best = null;
        var bestRank = -1;
        foreach (var site in _sites[(region, mode == "Air" ? "airport" : "port")])
        {
            var rank = !day.Open(site) ? 0 : boarding && Seats(site, day) == 0 ? 1 : 2;
            if (rank > bestRank || rank == bestRank && site.MonthlyCapacity.Passengers > best!.MonthlyCapacity.Passengers)
                (best, bestRank) = (site, rank);
        }
        return best;
    }

    internal bool OpenStation(string region, string method, MovementDay day) =>
        !day.Blocked(region) && day.Open(Terminal(region, method, day));

    internal bool OpenLeg(string from, string to, string method, MovementDay day) =>
        OpenStation(to, method, day) && day.Open(Terminal(from, method, day));

    public ArmyFormation Advance(string country, ArmyFormation group, FormationMovement movement, bool forward,
        HashSet<string> stations, TransitAccess transit, MovementDay day, DateOnly date, double allowance, double unitCost,
        ImmutableArray<WorldEvent>.Builder events, out MovementCosts spent, CorridorIndex? corridors = null)
    {
        spent = NoCost;
        var destination = movement.DestinationRegionId;
        var path = movement.Route is { Length: > 0 } saved ? saved : [group.RegionId];
        var index = movement.LegIndex;
        if (index < 0 || index >= path.Length || path[index] != group.RegionId)
        {
            index = path.IndexOf(group.RegionId);
            // Progress belongs to the old edge, not to an arbitrary leg
            // following the corrected position.
            movement = movement with { LegIndex = index, LegProgress = 0, LegArrivalDays = null };
        }
        // A superseded itinerary can start somewhere the formation has never
        // reached. Replan from the roster position, never from that first leg.
        if (index < 0)
        {
            index = 0;
            path = [group.RegionId];
            movement = movement with { Route = path, LegIndex = 0, LegProgress = 0, LegArrivalDays = null };
        }
        if (index == path.Length - 1 && group.RegionId == destination)
            return ArmyFormationOperations.Complete(country, group, movement, true, date, events);
        var progress = movement.LegProgress;
        var started = movement.StartedOn ?? (date == DateOnly.MinValue ? date : date.AddDays(-1));
        var mode = movement.Mode;
        var log = movement;
        var distance = movement.DistanceKm;
        var fatigue = group.Fatigue;
        var location = group.RegionId;
        var permitted = forward || routes.Accessible(group.Branch, destination, stations);
        var staged = FormationDeployments.Staged(group);
        bool Open(string from, string to, string method) =>
            (!staged || to == destination && owners.TryGetValue(to, out var host) && host != country && day.StationAccess(country, host, to) ||
                owners.GetValueOrDefault(to) == country &&
                day.Controllers.GetValueOrDefault(to, country) == country && !day.Severed(country).Contains(to)) &&
                OpenLeg(from, to, method, day);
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
                Divert(detour);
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
                var reason = permitted ? NoRoute : NoAccess;
                var denied = HasPassage(movement) ? 1 : movement.WaitingDays + 1;
                // The itinerary has failed its daily review, including the
                // search for a detour. Release an automatic commitment after
                // a full reinforcement window. A return must still be routed
                // from the last confirmed location. Player transfers wait.
                if (denied >= DeploymentLogistics.ReinforcementHorizon && movement.Purpose == MarchPurpose.Deployment &&
                    group.Mission is { Lift: null })
                {
                    var rest = Later(2);
                    return ArmyFormationOperations.Complete(country, group, movement, false, date, events,
                        "No permitted route to the front remained available for a week.") with
                    {
                        Fatigue = Math.Max(0, fatigue - 8),
                        RestUntil = group.RestUntil > rest ? group.RestUntil : rest
                    };
                }
                if (movement.Waiting != reason) Report("army_waiting", "Journey suspended", reason);
                return group with
                {
                    Fatigue = Math.Max(0, fatigue - 8),
                    Movement = movement with
                    {
                        Waiting = reason,
                        WaitingDays = denied,
                        LegIndex = index,
                        ArrivesOn = Later(Math.Max(1, movement.ArrivesOn.DayNumber - date.DayNumber + 1)),
                        StartedOn = started
                    }
                };
            }
            Divert(alternative);
            Report("army_rerouted", "Journey rerouted", "The itinerary changed at the last confirmed location.");
        }
        var permits = certified ? ImmutableArray<TransitPermit>.Empty : transit.Used(path, first: index + 1, skipLast: 1);
        // A column under fire can receive a new itinerary without moving.
        // Keep the new legs and permissions so tomorrow starts on the route
        // announced today, without repeating the same diversion.
        var baseCost = group.Personnel * unitCost;
        var observed = (Work: 0d, Pace: 0d, CapacityDays: 0d);
        var regrouping = group.SuppressedUntil >= date;
        if (regrouping || group.RestUntil > date || fatigue >= 80)
        {
            var rest = group.RestUntil;
            if (!regrouping && fatigue >= 80 && !(rest >= Later(2))) rest = Later(2);
            var hold = Math.Max(group.SuppressedUntil?.DayNumber ?? 0, (rest?.DayNumber ?? 0) - 1);
            var recovered = regrouping ? fatigue : Math.Max(0, fatigue - 20);
            var daysOff = Math.Max(0, hold - date.DayNumber);
            var recoveryDays = Math.Max(0, hold - Math.Max(date.DayNumber, group.SuppressedUntil?.DayNumber ?? 0));
            var paused = Estimate(daysOff, Math.Max(0, recovered - 20 * recoveryDays));
            return group with
            {
                Fatigue = recovered,
                RestUntil = rest,
                Movement = log with
                {
                    Route = path,
                    ArrivesOn = paused.Arrival,
                    LegArrivalDays = paused.Schedule,
                    LegIndex = index,
                    LegProgress = progress,
                    Transit = permits,
                    StartedOn = started,
                    Waiting = regrouping ? "Regrouping" : "Rest",
                    WaitingDays = movement.WaitingDays + 1
                }
            };
        }

        var queued = false;
        var remaining = 1d;
        double transport = 0, allowances = 0, lodging = 0, civil = 0, fees = 0;
        while (remaining > 1e-9 && index < path.Length - 1)
        {
            var next = path[index + 1];
            var leg = CurrentLeg(next);
            var fromSite = Terminal(location, leg.Mode, day, true);
            var toSite = Terminal(next, leg.Mode, day, true);
            var rate = Rate(leg.Mode);
            if (scenario.GlobalCalibration && mode is not null && mode != leg.Mode && progress == 0)
                remaining = Math.Max(0, remaining - .25);
            mode = leg.Mode;
            var pace = Speed(location, next, fromSite ?? toSite, fatigue, rate);
            var days = leg.Days / pace.Today;
            observed = (leg.Days, pace.Seasonal, 0);
            var step = Math.Min(1 - progress, remaining / days);
            var fleet = group.Branch == MilitaryBranch.Navy;
            var originLoad = fleet ? day.BerthDemand(fromSite, group.Personnel) : group.Personnel;
            var destinationLoad = fleet ? day.BerthDemand(toSite, group.Personnel) : group.Personnel;
            if (group.Personnel > 0)
            {
                var requested = step;
                if (fromSite != null) step = Math.Min(step, Seats(fromSite, day, fleet) / originLoad);
                if (toSite != null) step = Math.Min(step, Seats(toSite, day, fleet) / destinationLoad);
                if (day.Marches != null && group.Branch == MilitaryBranch.Land)
                    step = (mode == "River" ? day.Marches.Embark(group, location, next, step * group.Personnel)
                        : day.Marches.Passage(next, step * group.Personnel)) / group.Personnel;
                if (step <= 1e-9)
                {
                    queued = remaining > 1e-9;
                    break;
                }
                if (step < requested) observed.CapacityDays = remaining / step;
            }
            var elapsed = days * step;
            // Charge in leg order. Round each component at the same point as
            // the individual fare, then issue one statement for today's march.
            transport += rate * leg.Km * step / 100 * baseCost;
            allowances += elapsed * .25 * baseCost;
            lodging += elapsed * .15 * baseCost;
            if (fromSite != null || toSite != null) civil += .1 * step * baseCost;
            if (transit.Paid(next)) fees += .15 * step * baseCost;
            day.Reserve(fromSite, originLoad * step, log.OrderId);
            day.Reserve(toSite, destinationLoad * step, log.OrderId);
            if (scenario.GlobalCalibration)
                fatigue = Math.Min(100, fatigue + elapsed * Effort(mode));
            remaining -= elapsed;
            distance += step * leg.Km;
            progress += step;
            if (progress < 1 - 1e-9) break;
            location = next;
            index++;
            progress = 0;
            observed = default;
        }
        spent = new(transport, allowances, lodging, civil, fees);
        if (spent.Total > allowance) spent = spent.Scale(allowance / spent.Total);
        if (index == path.Length - 1)
            return ArmyFormationOperations.Complete(country, group, log, true, date, events) with
            {
                HomeRegionId = log.Purpose == MarchPurpose.Transfer ? destination : group.Home,
                Fatigue = fatigue,
                RestUntil = scenario.GlobalCalibration ? Later(2) : null
            };
        if (location != group.RegionId) group = group with { RegionId = location, HomeRegionId = group.Home };
        var estimate = Estimate(fatigue >= 80 ? 2 : 0);
        return group with
        {
            HomeRegionId = group.Home,
            Fatigue = fatigue,
            RestUntil = null,
            Movement = log with
            {
                Route = path,
                ArrivesOn = estimate.Arrival,
                LegArrivalDays = estimate.Schedule,
                LegIndex = index,
                LegProgress = progress,
                DistanceKm = distance,
                Mode = mode,
                Waiting = queued ? "Corridor at capacity" : null,
                WaitingDays = queued ? movement.WaitingDays + 1 : 0,
                Transit = permits,
                StartedOn = started,
                Costs = log.Costs?.Add(spent) ?? spent
            }
        };

        static double Rate(string mode) => mode switch
        {
            "Air" => 3,
            "Sea" => 1.4,
            "River" => .45,
            "Rail" => .7,
            "Road" => 1,
            _ => .25
        };

        JourneyLeg CurrentLeg(string next)
        {
            var leg = routes.Leg(group, location, next, date)!.Value;
            return day.Marches != null && transit.Allowed(location) && transit.Allowed(next)
                ? day.Marches.PreferRiver(group, location, next, leg) : leg;
        }

        (double Today, double Seasonal) Speed(string from, string next, CivilTerminal? site, double tiredness, double rate)
        {
            var funding = baseCost == 0 ? 1 : Math.Min(1, allowance / (baseCost * (rate + .5)));
            return day.Pace(group, next, routes.Latitude(next), site, funding, from, tiredness);
        }

        void Divert(FormationRoute route)
        {
            if (path.Length <= index + 1 || path[index + 1] != route.Regions[1]) progress = 0;
            path = [.. path.Take(index), .. route.Regions];
            log = log with { Reroutes = log.Reroutes + 1 };
        }

        double Forecast(double work, double pace, string next, string legMode, double offset, ref double strain)
        {
            // Locate the leg in the calendar using mid-cycle fatigue and
            // twenty points of recovery per rest day. MarchDays then uses
            // the actual carried fatigue for the arrival and the next leg.
            if (pace > .10 && work > 0)
            {
                var duration = work / MovementDay.WithFatigue(pace, 60) * (1 + Effort(legMode) / 20);
                pace = day.ForecastPace(pace, routes.Latitude(next), offset, duration);
            }
            return MarchDays(work, pace, ref strain, legMode);
        }

        // The staff can observe today's pace on the current leg. Later
        // legs use today's network, with no knowledge of future closures.
        // The traffic forecast needs the same offsets as the dispatch plan.
        // Reuse the schedule until an arrival actually changes day.
        (DateOnly Arrival, ImmutableArray<int> Schedule) Estimate(int hold, double? resumeFatigue = null)
        {
            var plan = movement.LegArrivalDays.GetValueOrDefault();
            var offset = !plan.IsDefault && index < plan.Length ? plan[index] : index;
            int[]? changed = null;
            var days = (double)hold;
            var strain = resumeFatigue ?? Math.Max(0, fatigue - 20 * hold);
            var previous = mode;
            var delay = 1;
            for (int i = index + 1; i < path.Length; i++)
            {
                var done = i == index + 1 ? progress : 0;
                if (i == index + 1 && observed.Work > 0)
                {
                    var work = observed.Work * (1 - done);
                    var moving = scenario.GlobalCalibration
                        ? Forecast(work, observed.Pace, path[i], previous!, days, ref strain) : work;
                    // Time waiting for a seat does not exhaust the column.
                    days += Math.Max(moving, observed.CapacityDays * (1 - done));
                }
                else
                {
                    var from = path[i - 1];
                    var next = path[i];
                    var leg = i == index + 1 && scenario.GlobalCalibration ? CurrentLeg(next) : routes.Leg(group, from, next, date)!.Value;
                    if (scenario.GlobalCalibration && previous != null && previous != leg.Mode && done == 0) days += .25;
                    var work = leg.Days * (1 - done);
                    if (scenario.GlobalCalibration)
                    {
                        // Forecast each link at its own current load. A change of region
                        // does not reset the column's fatigue or cancel a forced rest.
                        var site = Terminal(from, leg.Mode, day, true) ?? Terminal(next, leg.Mode, day, true);
                        var speed = Speed(from, next, site, strain, Rate(leg.Mode));
                        days += Forecast(work, speed.Seasonal, next, leg.Mode, days, ref strain);
                    }
                    else days += work;
                    previous = leg.Mode;
                }
                delay = (int)Math.Clamp(Math.Ceiling(days - 1e-9), 1, DateOnly.MaxValue.DayNumber);
                var arrival = offset + delay;
                if (changed == null && (plan.IsDefault || plan.Length != path.Length || plan[i] != arrival))
                {
                    changed = new int[path.Length];
                    for (int j = 0; j < i; j++) changed[j] = !plan.IsDefault && j < plan.Length ? plan[j] : j;
                }
                if (changed != null) changed[i] = arrival;
            }
            return (Later(delay), changed == null ? plan : ImmutableCollectionsMarshal.AsImmutableArray(changed));
        }

        DateOnly Later(int days) => date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
        void Report(string type, string title, string reason) => events.Add(new(
            FormattableString.Invariant($"{movement.OrderId}-{type}-{date:yyyy-MM-dd}"), type, date, country,
            location, title, reason, movement.OrderId));
    }
}
