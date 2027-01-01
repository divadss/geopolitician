using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    private readonly Dictionary<(string, string), RegionalAirDefense> _defences =
        (rules.AirDefenses ?? []).ToDictionary(x => (x.CountryId, x.RegionId));

    private static void Lose(Wing owner, FlightPool pool, int amount, DateOnly date, string incident)
    {
        if (amount <= 0) return;
        var loss = new AircraftLoss(date, pool.Region, pool.Group.Type, pool.Group.TechPower,
            pool.Model, pool.Purchased, amount)
        { IncidentId = incident };
        owner.Force = owner.Force with { AircraftLosses = (owner.Force.AircraftLosses ?? []).Add(loss) };
        owner.Losses += amount;
    }

    private static void Launch(Wing wing, FlightPool pool, int amount, string region, DateOnly date)
    {
        if (pool.Carrier is not { } slot || wing.Force.Composition?.CarrierAirGroups is not { } carriers) return;
        var group = carriers.First(c => c.Ship == slot);
        wing.Force = wing.Force with
        {
            Composition = wing.Force.Composition with
            { CarrierAirGroups = carriers.Replace(group, group with { Flight = new(amount, region, date) }) }
        };
        foreach (var other in wing.Aircraft.Where(p => p.Carrier == slot)) other.Free = 0;
    }

    private static StrikePlatform Role(FlightPool pool, AirCapabilities tech) =>
        pool.Deck ? StrikePlatform.Carrier : pool.Group.Type == EquipmentType.Bombers ? StrikePlatform.Bomber :
        tech.Multirole && pool.Group.TechPower >= 40 ? StrikePlatform.Multirole : StrikePlatform.Fighter;

    // Compare whole escort flights before booking tankers. A large
    // short-range pool can supply fewer escorts than a smaller local one.
    internal static int AssignEscorts(IEnumerable<FlightPool> aircraft, double distance, int requested, ref int tankerSlots)
    {
        FlightPool? best = null;
        int count = 0, fuel = 0;
        foreach (var candidate in aircraft)
        {
            if (candidate.Deck || candidate.Group.Type != EquipmentType.Fighters || candidate.Free <= 0 ||
                distance > candidate.WithTanker) continue;
            var needsFuel = distance > candidate.WithoutTanker;
            var available = Math.Min(requested, candidate.Free);
            if (needsFuel) available = Math.Min(available, tankerSlots);
            var cost = needsFuel ? available : 0;
            if (available <= 0 || available < count || available == count &&
                (cost > fuel || cost == fuel && candidate.Free <= best!.Free)) continue;
            (best, count, fuel) = (candidate, available, cost);
        }
        if (best == null) return 0;
        best.Free -= count;
        tankerSlots -= fuel;
        return count;
    }

    // Interceptors need to take off together. A large squadron at a
    // damaged runway can provide less cover than a smaller one nearby.
    internal static int SelectCover(List<FlightPool> fighters, Dictionary<string, int> runway,
        TargetRange target, int limit, out FlightPool? best)
    {
        best = null;
        if (limit <= 0) return 0;
        var available = 0;
        foreach (var fighter in fighters)
        {
            if (fighter.Free <= available) continue;
            var capacity = fighter.Deck ? 4 : runway[fighter.Region];
            var offer = Math.Min(limit, Math.Min(fighter.Free, capacity));
            if (offer <= 0 || offer < available || offer == available && fighter.Free <= best!.Free ||
                !target.Possible(fighter.Region, fighter.WithoutTanker) ||
                target.Distance(fighter.Region) > fighter.WithoutTanker) continue;
            best = fighter;
            available = offer;
        }
        return available;
    }

    internal static int Escort(Dictionary<string, int> screens, int count, Func<string, double> distance)
    {
        var assigned = 0;
        foreach (var site in screens.Keys.Where(r => screens[r] > 0 && distance(r) <= 350).OrderBy(distance).ToArray())
        {
            var take = Math.Min(count - assigned, screens[site]);
            screens[site] -= take;
            assigned += take;
            if (assigned == count) break;
        }
        return assigned;
    }

    private readonly record struct FlightOrder(string Id, uint Channel, bool Night, double Platform);

    private FlightOrder PlanFlight(Wing wing, string war, DateOnly date)
    {
        var id = FormattableString.Invariant($"mission-{war}-{wing.Id}-{date:yyyyMMdd}-{wing.Missions}");
        var channel = RandomEventCalendar.Hash(id);
        var night = RandomEventCalendar.Roll(scenario.EventSeed, date, channel, RandomEventCalendar.Hash("night"));
        var platform = RandomEventCalendar.Roll(scenario.EventSeed, date, channel, RandomEventCalendar.Hash("platform"));
        return new(id, channel, night < .12 + .45 * wing.Tech.Electronic, platform);
    }

    private StrategicIncidentRecord? Fly(Wing wing, Wing defender, DisputeState war, AirContact task, bool accurate, DateOnly date,
        TargetIndex targets, FlightOrder order, double effort, FieldFront? line)
    {
        var force = wing.Force;
        var tempo = wing.Account;
        var log = force.FlightLog ?? new AirOperationsLog(date, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        StrategicIncidentRecord? Cancel(AirOperationsLog reason)
        {
            wing.Force = wing.Force with { FlightLog = reason with { On = date } };
            return null;
        }
        var weather = line?.Weather ?? 1;
        var naval = Maritime(task.Target);
        var (key, channel, night, standard) = order;
        double Roll(string label) => RandomEventCalendar.Roll(scenario.EventSeed, date, channel, RandomEventCalendar.Hash(label));
        var level = (int)Math.Clamp(force.Readiness, 1, 100);
        var unmanned = wing.Force.Armaments?.Drones ?? int.MaxValue;
        var drone = unmanned > 0 && !naval && standard < .25 * wing.Tech.Armed;
        var expendable = unmanned > 0 && !naval && !drone && standard < .25 * wing.Tech.Armed + .22 * wing.Tech.Loitering;
        var funding = Math.Ceiling((force.ApprovedMonthlyBudget ?? 0) * .03);
        if (weather <= 0) return Cancel(log with { Weather = log.Weather + 1 });
        if (funding < 1) return Cancel(log with { Budget = log.Budget + 1 });
        var targetRange = targets.At(task);
        double Distance(string site) => targetRange.Distance(site);
        var landStrike = !naval && !drone && !expendable && task.Target is (StrikeTarget.Port or StrikeTarget.Airfield) &&
            wing.Surface > 0 && force.Conventional?[MissileKind.Cruise].Quantity > 0 && Roll("ship-support") < .22;
        var site = !naval && !landStrike ? null : task.Position is { } target && wing.Screens.Count >= 8
            ? (wing.ScreenGrid ??= new(_routes, wing.Screens.Keys)).Nearest(target,
                Math.Max(350, AirCapabilities.Range(StrikePlatform.AntiShip, (int)(100 * wing.Fleet.Ships.Weapons), false)), wing.Screens, Distance)
            : wing.Screens.Keys.Where(r => wing.Screens[r] > 0).MinBy(Distance);
        var coastal = site != null && wing.Fleet.Shore > 0 && _owners.GetValueOrDefault(site) == wing.Id && Distance(site) <= 350;
        var cruise = landStrike && site != null && Distance(site) <= 650 && StrikeOperations.CrewedCombatants(force, date) > 0;
        if (naval || cruise) level = (int)(100 * wing.Fleet.Ships.Weapons);
        var missile = cruise || naval && site != null && tempo.AntiShip >= 1 && wing.Surface > 0 &&
            Distance(site) <= AirCapabilities.Range(StrikePlatform.AntiShip, level, false) && Roll("missile") < (coastal ? .61 : .44);
        if (missile) level = MissileLogistics.Power(force, cruise ? MissileKind.Cruise : MissileKind.AntiShip, level);
        var platform = cruise ? StrikePlatform.Cruise : missile ? StrikePlatform.AntiShip : drone ? StrikePlatform.ArmedDrone : StrikePlatform.Loitering;
        var origin = site;
        var crewed = !(drone || expendable || missile);
        var readiness = crewed ? (1 - .5 * tempo.CrewFatigue) * (1 - .6 * tempo.Maintenance) *
            (1 - .45 * tempo.LossPressure) * weather : weather;
        FlightPool? pool = null;
        string? staging = null;
        var budget = Math.Min(tempo.Stores, funding - wing.Used - wing.Uncrewed);
        int maximum;
        if (missile)
        {
            // Dedicated anti-ship magazines are separate from both aircraft
            // rotations and the land-attack missiles in StrikeReserve.
            var available = cruise ? wing.Stock(date).Missiles : tempo.AntiShip;
            maximum = (int)Math.Min(available, Math.Min(funding, Math.Ceiling(wing.Surface * readiness)));
            if (cruise) maximum = Math.Min(maximum, Math.Min(wing.Screens[site!],
                MissileLogistics.Available(force, MissileKind.Cruise, site)));
        }
        else if (!crewed)
        {
            var radius = AirCapabilities.Range(platform, level, false);
            origin = task.Position == null && wing.Runway.Count >= 8
                ? (wing.Grid ??= new(_routes, wing.Runway.Keys)).Nearest(task.Region, radius, wing.Runway, Distance)
                : wing.Runway.Keys.Where(r => wing.Runway[r] > 0 && Distance(r) <= radius).MinBy(Distance);
            if (origin == null) return Cancel(log with { Base = log.Base + 1 });
            readiness *= (.65 + .2 * wing.Tech.Electronic + .15 * log.Adaptation) *
                (.6 + .4 * (force.Sustainment?.Capacity?.AirTraining ?? 1));
            var allowance = Math.Ceiling(8 * (drone ? wing.Tech.Armed : wing.Tech.Loitering) * readiness);
            maximum = (int)Math.Min(Math.Min(unmanned, budget), Math.Min(wing.Runway[origin], allowance - wing.Uncrewed));
        }
        else
        {
            budget = Math.Min(budget, wing.Stock(date).Sorties);
            if (budget < 1 || readiness <= 0) return Cancel(log with { Budget = log.Budget + 1 });
            pool = SelectAircraft(wing, targetRange);
            // Ferry a limited detachment to a permitted airport only when home
            // bases cannot reach. Planes, servicing and losses stay on the home ledger.
            if (pool == null && wing.Refuelling > 0 && war.WarSince <= date.AddDays(-7))
            {
                foreach (var stop in wing.Staging.Where(s => s.Value.Free > 0 && !war.Opposes(wing.Id, s.Value.Host))
                    .OrderBy(s => Distance(s.Key)))
                {
                    pool = StagedAircraft(wing, targets, targetRange, stop.Key);
                    if (pool == null) continue;
                    staging = stop.Key;
                    break;
                }
            }
            if (pool == null) return Cancel(log with { Base = log.Base + 1 });
            origin = pool.Region;
            level = pool.Group.TechPower;
            platform = Role(pool, wing.Tech);
            var usable = pool.Deck ? Math.Ceiling(pool.Free * wing.Deck.Tempo * readiness) : Math.Min(wing.Runway[origin],
                StrikeOperations.Capacity(force, origin, date, effort, pool.Free, readiness));
            var allocation = platform == StrikePlatform.Fighter ? .35 : .78;
            maximum = (int)Math.Min(budget, Math.Min(usable, Math.Ceiling(pool.Free * allocation)));
            maximum = Math.Min(maximum, AirCapabilities.StrikeAllowance(wing.Strength, effort, readiness) - wing.Committed);
        }
        var airspace = AirBalance.At(wing.Force, task);
        var local = AirBalance.At(defender.Force, task);
        if (crewed && wing.Force.Sustainment is { } resources)
        {
            if (resources.Pilots <= 0) return Cancel(log with { Pilots = log.Pilots + 1 });
            if (resources.FuelCoverage <= 0) return Cancel(log with { Fuel = log.Fuel + 1 });
            if (resources.AirCoverage <= 0) return Cancel(log with { Munitions = log.Munitions + 1 });
            maximum = (int)Math.Ceiling(maximum * resources.Pilots * resources.FuelCoverage * resources.AirCoverage);
        }
        if (!missile && origin != null && pool?.Deck != true && AirBalance.At(force, origin) is { } field)
            maximum = (int)Math.Floor(maximum * (1 - field.RunwayDamage) + Roll("runway"));
        if (missile && !cruise && origin != null && maximum > 0)
        {
            maximum = Math.Min(maximum, MissileLogistics.Available(force, MissileKind.AntiShip, origin));
            if (maximum == 0) return Cancel(log with { Munitions = log.Munitions + 1 });
        }
        if (staging != null) maximum = Math.Min(maximum, Math.Min(wing.Refuelling, wing.Staging[staging].Free));
        maximum = Math.Min(maximum, 24);
        if (origin == null || maximum < 1) return Cancel(log with { Base = log.Base + 1 });
        var refuel = crewed && staging == null && Distance(origin) > wing.Support.Radius(platform, level, false);
        if (refuel) maximum = Math.Min(maximum, wing.Refuelling);
        if (maximum < 1) return Cancel(log with { Refuelling = log.Refuelling + 1 });
        var count = refuel ? Math.Max(1, maximum / 2) : maximum;
        if (refuel || staging != null) wing.Refuelling -= count;
        if (staging != null)
        {
            var stop = wing.Staging[staging];
            wing.Staging[staging] = (stop.Host, stop.Free - count);
        }
        var warning = wing.Warning > 0;
        var electronic = wing.Jammers > 0;
        if (warning) wing.Warning--;
        if (electronic) wing.Jammers--;
        var guided = missile || expendable ? count : Math.Min(count, (int)(tempo.Precision ?? 0));
        if (cruise)
        {
            wing.Spend(date, count, sea: true, region: origin);
            wing.Screens[origin] -= count;
        }
        else if (missile) wing.Force = MissileLogistics.Spend(wing.Force, MissileKind.AntiShip, count, origin);
        else if (crewed || drone)
        {
            var available = MissileLogistics.Available(wing.Force, MissileKind.AirToGround, origin);
            var requestedGuided = guided;
            guided = Math.Min(guided, available);
            if (guided > 0) level = MissileLogistics.Power(wing.Force, MissileKind.AirToGround, level);
            wing.Force = MissileLogistics.Spend(wing.Force, MissileKind.AirToGround, requestedGuided, origin);
        }
        var stealth = crewed && level >= 80 && Roll("stealth") < (platform == StrikePlatform.Bomber && wing.Support.Strategic
            ? Math.Max(.12 * wing.Support.Equipment.Training, wing.Support.Stealth) : wing.Support.Stealth);
        var generation = crewed && platform != StrikePlatform.Bomber ?
            Math.Min(stealth ? 5 : 4, wing.Support.Generation(level)) : 0;
        if (!crewed && !missile) wing.Runway[origin] -= count;
        var escort = 0;
        if (pool != null)
        {
            pool.Free -= count;
            if (!pool.Deck) wing.Runway[origin] -= count;
            var requested = Math.Min((int)budget - count, Math.Min(wing.Runway.GetValueOrDefault(origin), (count + 2) / 3));
            if (requested > 0 && staging == null)
            {
                var before = wing.Refuelling;
                escort = AssignEscorts(wing.BasedAt(origin), Distance(origin), requested, ref wing.Refuelling);
                if (escort > 0) wing.Runway[origin] -= escort;
                refuel |= wing.Refuelling < before;
            }
        }
        var fighters = defender.Bases().Fighters;
        var response = SelectCover(fighters, defender.Runway, targetRange,
            fighters.Count == 0 ? 0 : (int)Math.Min(count, defender.Stock(date).Sorties), out var cover);
        response = (int)Math.Ceiling(response * (defender.Force.Sustainment?.Pilots ?? 1) *
            (1 - .5 * (local?.Interference ?? 0)) * (defender.Force.Sustainment?.FuelCoverage ?? 1) *
            (defender.Force.Sustainment?.AirCoverage ?? 1));
        var demand = response;
        response = Math.Min(response, MissileLogistics.Available(defender.Force, MissileKind.AirToAir, cover?.Region));
        defender.Force = MissileLogistics.Missed(defender.Force, MissileKind.AirToAir, demand - response);
        if (response > 0 && cover != null)
        {
            cover.Free -= response;
            Launch(defender, cover, response, task.Region, date);
            if (!cover.Deck) defender.Runway[cover.Region] -= response;
            defender.Used += response;
            defender.Spend(date, response);
        }
        var jam = defender.Tech.Electronic;
        var alerted = defender.Warning > 0;
        if (alerted) defender.Warning--;
        else if (defender.Force.AssemblyFor(wing.Id) is { Alert: > 0 } alert &&
            alert.Sites.Contains(task.Region) && Roll("early-warning") < alert.Alert) alerted = true;
        var defenceLine = line?.Side(war.Opposes(defender.Id, war.SideA) ? ConflictSide.B : ConflictSide.A);
        var ground = _defences.GetValueOrDefault((defender.Id, task.Region));
        if (!naval && ground == null && defenceLine is { AirDefenceSystems: > 0 })
            ground = new(defender.Id, task.Region, (int)(defenceLine.AirDefenceSystems * defenceLine.AirDefence),
                defenceLine.AirDefenceLevel);
        if (!naval && ground == null && defender.Runway.TryGetValue(task.Region, out var runway) && defender.Force.Readiness >= 30)
            ground = new(defender.Id, task.Region, Math.Min(12, runway / 4),
                (int)(defender.Support.Equipment.Sensors * 86));
        var defence = naval ? Escort(defender.Screens, count, Distance) : Math.Min(count, ground?.Systems ?? 0);
        var engagements = ImmutableArray.CreateBuilder<InterceptionEngagement>();
        var lost = 0;
        var fired = 0;
        var armedEscort = escort;
        void Engage(int attempts, int power, InterceptionSource source)
        {
            if (source == InterceptionSource.AirDefense && !naval)
                attempts = (int)Math.Floor(attempts * (1 - (local?.Suppressed ?? 0)) * (1 - .38 * (local?.Saturation ?? 0)) + Roll("suppression"));
            attempts = Math.Min(count - lost, attempts);
            if (attempts <= 0) return;
            var kind = source == InterceptionSource.Fighters ? MissileKind.AirToAir : MissileKind.AirDefense;
            var depot = source == InterceptionSource.Fighters ? cover?.Region : naval ? null : task.Region;
            var used = Math.Min(attempts, MissileLogistics.Available(defender.Force, kind, depot));
            power = MissileLogistics.Power(defender.Force, kind, power);
            defender.Force = MissileLogistics.Spend(defender.Force, kind, attempts, depot);
            attempts = used;
            if (attempts == 0) return;
            fired += attempts;
            // Aggregate risk over the entire mission. Regional systems cover
            // only part of the airspace and a failed attack can still return.
            var chance = Math.Clamp((crewed ? .008 : .22) * (1 + (power - level) / 130d) *
                (1 - .35 * wing.Tech.Electronic) * (electronic ? .8 : 1) * (alerted ? 1.16 : 1) *
                (stealth ? .46 : 1) / (1 + armedEscort * .25), 0, .8);
            var hits = (int)Math.Floor(attempts * chance + Roll(source.ToString() + engagements.Count));
            lost += hits;
            engagements.Add(new(task.Region, source, power, level, chance, attempts, hits)
            { Shipborne = naval && source != InterceptionSource.Fighters });
        }
        if (response > 0 && escort > 0 && wing.Force.Conventional != null)
        {
            var shots = Math.Min(response, escort);
            armedEscort = Math.Min(shots, MissileLogistics.Available(wing.Force, MissileKind.AirToAir, origin));
            wing.Force = MissileLogistics.Spend(wing.Force, MissileKind.AirToAir, shots, origin);
        }
        Engage(response, cover?.Group.TechPower ?? 0, InterceptionSource.Fighters);
        var shield = naval ? (int)(defender.Fleet.Ships.Sensors * 100) : ground?.Level ?? 0;
        var crews = defender.Force.Sustainment?.Capacity;
        var proficiency = naval ? crews?.FleetTraining : crews?.AirTraining;
        shield = (int)(shield * (.75 + .25 * (proficiency ?? 1)) *
            (1 - .15 * wing.Tech.Electronic * (electronic ? 1 : .3)));
        var dedicated = missile && naval ? Math.Min(defence, (int)Math.Ceiling(defender.Fleet.Defence / 4)) : 0;
        Engage(dedicated, AirSupport.MissileDefence(defender.Id, date.Year, shield, false),
            InterceptionSource.MissileDefense);
        var outer = shield >= 55 ? (defence - dedicated) / 2 : 0;
        Engage(outer, shield, InterceptionSource.AirDefense);
        Engage(defence - dedicated - outer, Math.Max(1, shield - 10), InterceptionSource.AirDefense);
        if (crewed)
        {
            Launch(wing, pool!, count, task.Region, date);
            Lose(wing, pool!, lost, date, key);
        }
        var interceptorsLost = (int)Math.Floor(Math.Min(response, armedEscort) * .008 + Roll("escort"));
        if (interceptorsLost > 0) Lose(defender, cover!, interceptorsLost, date, key);
        var quality = Math.Clamp(AirCapabilities.Freshness(task, date) * (1 + .15 * (airspace?.At(night) ?? 0) -
            .25 * (airspace?.Interference ?? 0)), 0, 1);
        var accuracy = quality * readiness * (.55 + .004 * level) *
            (.85 + .34 * guided / count) * (warning ? 1.09 : 1) * (1 + .025 * (generation - 3)) *
            (1 + .1 * wing.Support.Satellites) * (night ? .58 + .42 * wing.Tech.Electronic : 1) *
            (1 - jam * (crewed ? .22 : .5)) * (1 - .38 * (defender.Force.Conventional == null ? response + defence : fired) / (2d * count + armedEscort));
        var hits = accurate ? (int)Math.Floor((count - lost) * Math.Clamp(accuracy, 0, 1) + Roll("effects")) : 0;
        wing.Force = wing.Force with
        {
            FlightLog = log with
            {
                On = date,
                Night = log.Night + (night ? count : 0),
                Day = log.Day + (night ? 0 : count),
                Adaptation = Math.Min(1, log.Adaptation + (drone || expendable || electronic ? .002 : .0002) *
                (force.Sustainment?.Training ?? .5) * count)
            }
        };
        wing.Missions++;
        if (crewed)
        {
            wing.Committed += count;
            wing.Used += count + escort;
            wing.Spend(date, count + escort);
        }
        else if (!missile)
        {
            wing.Uncrewed += count;
            if (wing.Force.Armaments is { } works)
                wing.Force = wing.Force with { Armaments = works with { Drones = Math.Max(0, works.Drones - (drone ? lost : count)) } };
        }
        wing.Account = cruise ? tempo : missile ? tempo with { AntiShip = tempo.AntiShip - count } :
            tempo with
            {
                Stores = Math.Max(0, tempo.Stores - count - escort),
                Precision = Math.Max(0, (tempo.Precision ?? 0) - (crewed || drone ? guided : 0))
            };
        var outcome = new AirRaidOutcome(count, lost, (int)defender.Force.Readiness, engagements.ToImmutable());
        var incident = new StrategicIncident(key, date, war.Id, wing.Id, task.Region, StrategicIncidentKind.Bombardment);
        return new(incident, key, missile ? null : outcome, missile ? outcome : null)
        {
            ConventionalStrike = cruise ? MissileKind.Cruise : missile ? MissileKind.AntiShip : null,
            NavalLaunch = cruise,
            Mission = new(task, platform, staging ?? origin, escort, night, refuel, quality, hits)
            {
                Assessed = Roll("assessment") < quality + .18 * wing.Tech.Recon,
                InterceptorsLost = interceptorsLost,
                EarlyWarning = warning,
                ElectronicEscort = electronic,
                Guided = guided,
                Generation = generation,
                LowObservable = stealth
            }
        };
    }

    private static FlightPool? StagedAircraft(Wing wing, TargetIndex routes, TargetRange target, string stop) =>
        wing.Aircraft.Where(p => !p.Deck && p.Free > 0 && wing.Runway[p.Region] > 0 &&
            target.Distance(stop) <= wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, false) &&
            routes.Ferry(p.Region, stop) <= 4 * wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, true))
            .MaxBy(p => p.Free);

    // Review an opening campaign without dispatching a flight or consuming stores.
    // The usual delay before staging a detachment still applies once fighting starts.
    internal bool CanReach(DefenseState force, string opponent, string[] regions, SecurityState state, DateOnly date,
        IReadOnlyDictionary<string, string> controllers)
    {
        if (force.Composition == null) return false;
        var wing = Open(force, state, date);
        if (wing.Missions == int.MaxValue || wing.Stock(date).Sorties < 1) return false;
        Load(wing, date, controllers, state);
        if (wing.Aircraft.Count == 0) return false;
        var routes = new TargetIndex(_routes);
        foreach (var region in regions)
        {
            var target = new TargetRange(_routes, region, null);
            if (SelectAircraft(wing, target) != null) return true;
            if (wing.Refuelling > 0 && wing.Staging.Any(s => s.Value.Free > 0 && s.Value.Host != opponent &&
                StagedAircraft(wing, routes, target, s.Key) != null)) return true;
        }
        return false;
    }

    private static FlightPool? SelectAircraft(Wing wing, TargetRange target)
    {
        const int block = 64;
        Span<double> km = stackalloc double[block];
        Span<double> margin = stackalloc double[block];
        Span<double> score = stackalloc double[block];
        var best = double.NegativeInfinity;
        FlightPool? selected = null;
        var index = wing.Bases();
        foreach (var site in index.Sites)
        {
            if (!target.Possible(site.Region, wing.Refuelling > 0 ? site.Extended : site.Normal)) continue;
            for (int start = site.Start; start < site.End; start += block)
            {
                int n = Math.Min(block, site.End - start);
                for (int i = 0; i < n; i++)
                {
                    var p = index.Pools[start + i];
                    var ready = p.Free > 0 && (p.Deck || wing.Runway[p.Region] > 0);
                    var radius = !ready ? -1 : wing.Refuelling > 0 ? p.WithTanker : p.WithoutTanker;
                    ready = ready && target.Possible(p.Region, radius);
                    km[i] = ready ? target.Distance(p.Region) : 0;
                    margin[i] = ready ? radius : -1;
                    score[i] = (p.Deck ? 8 : 0) + Math.Min(p.Free, 25) + .1 * p.Group.TechPower;
                }
                NumericBatch.Subtract(margin[..n], km[..n]);
                NumericBatch.Divide(km[..n], 300);
                NumericBatch.Subtract(score[..n], km[..n]);
                for (int i = 0; i < n; i++)
                    if (margin[i] >= 0 && (score[i] > best || score[i] == best && index.Pools[start + i].Order < selected?.Order))
                        (best, selected) = (score[i], index.Pools[start + i]);
            }
        }
        return selected;
    }
}
