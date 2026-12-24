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

    private StrategicIncidentRecord? Fly(Wing wing, Wing defender, DisputeState war, AirContact task, bool accurate, DateOnly date)
    {
        var force = wing.Force;
        var tempo = wing.Account;
        var effort = WarEffort.Pressure(war);
        var line = war.Battles.FirstOrDefault(b => b.RegionId == task.Region && b.ClosedOn == null)?.Line;
        var weather = line?.Weather ?? 1;
        var naval = Maritime(task.Target);
        var key = FormattableString.Invariant($"mission-{war.Id}-{wing.Id}-{date:yyyyMMdd}-{wing.Missions}");
        var channel = RandomEventCalendar.Hash(key);
        double Roll(string label) => RandomEventCalendar.Roll(scenario.EventSeed, date, channel, RandomEventCalendar.Hash(label));
        var night = Roll("night") < .12 + .45 * wing.Tech.Electronic;
        var level = (int)Math.Clamp(force.Readiness, 1, 100);
        var standard = Roll("platform");
        var drone = !naval && standard < .25 * wing.Tech.Armed;
        var expendable = !naval && !drone && standard < .25 * wing.Tech.Armed + .22 * wing.Tech.Loitering;
        var funding = Math.Ceiling((force.ApprovedMonthlyBudget ?? 0) * .03);
        if (weather <= 0 || funding < 1) return null;
        Dictionary<string, double> range;
        if (task.Position is { } location)
        {
            if (!wing.MovingRanges.TryGetValue(location, out range!)) wing.MovingRanges[location] = range = [];
        }
        else if (!wing.Ranges.TryGetValue(task.Region, out range!))
        {
            wing.Ranges.Add(task.Region, range = []);
            var sites = wing.Bases ??= wing.Aircraft.Select(p => p.Region).Distinct().ToArray();
            if (sites.Length >= 4)
            {
                Span<double> km = sites.Length <= 256 ? stackalloc double[sites.Length] : new double[sites.Length];
                _routes.DistancesTo(task.Region, sites, km);
                for (int i = 0; i < sites.Length; i++) range[sites[i]] = km[i];
            }
        }
        double Distance(string site)
        {
            if (!range.TryGetValue(site, out var km)) range[site] = km = DistanceTo(site, task);
            return km;
        }
        var site = !naval ? null : task.Position is { } target && wing.Screens.Count >= 8
            ? (wing.ScreenGrid ??= new(_routes, wing.Screens.Keys)).Nearest(target,
                Math.Max(350, AirCapabilities.Range(StrikePlatform.AntiShip, (int)(100 * wing.Fleet.Ships.Weapons), false)), wing.Screens, Distance)
            : wing.Screens.Keys.Where(r => wing.Screens[r] > 0).MinBy(Distance);
        var coastal = site != null && wing.Fleet.Shore > 0 && _owners.GetValueOrDefault(site) == wing.Id && Distance(site) <= 350;
        if (naval) level = (int)(100 * wing.Fleet.Ships.Weapons);
        var missile = site != null && tempo.AntiShip >= 1 && OverseasCalendar.Fleet(force) > 0 &&
            Distance(site) <= AirCapabilities.Range(StrikePlatform.AntiShip, level, false) && Roll("missile") < (coastal ? .61 : .44);
        var platform = missile ? StrikePlatform.AntiShip : drone ? StrikePlatform.ArmedDrone : StrikePlatform.Loitering;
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
            maximum = (int)Math.Min(tempo.AntiShip, Math.Min(funding, Math.Ceiling(OverseasCalendar.Fleet(force) * readiness)));
        }
        else if (!crewed)
        {
            var radius = AirCapabilities.Range(platform, level, false);
            origin = task.Position == null && wing.Runway.Count >= 8
                ? (wing.Grid ??= new(_routes, wing.Runway.Keys)).Nearest(task.Region, radius, wing.Runway, Distance)
                : wing.Runway.Keys.Where(r => wing.Runway[r] > 0 && Distance(r) <= radius).MinBy(Distance);
            if (origin == null) return null;
            var allowance = Math.Ceiling(8 * (drone ? wing.Tech.Armed : wing.Tech.Loitering) * readiness);
            maximum = (int)Math.Min(budget, Math.Min(wing.Runway[origin], allowance - wing.Uncrewed));
        }
        else
        {
            budget = Math.Min(budget, StrikeOperations.Stock(force, date).Sorties);
            if (budget < 1 || readiness <= 0) return null;
            pool = SelectAircraft(wing, Distance);
            // Ferry a limited detachment to a permitted airport only when home
            // bases cannot reach. Planes, servicing and losses stay on the home ledger.
            if (pool == null && wing.Refuelling > 0 && war.WarSince <= date.AddDays(-7))
            {
                foreach (var stop in wing.Staging.Where(s => s.Value.Free > 0 && !war.Opposes(wing.Id, s.Value.Host))
                    .OrderBy(s => Distance(s.Key)))
                {
                    pool = wing.Aircraft.Where(p => !p.Deck && p.Free > 0 && wing.Runway[p.Region] > 0 &&
                        Distance(stop.Key) <= wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, false) &&
                        _routes.Distance(p.Region, stop.Key) <= 4 * wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, true))
                        .MaxBy(p => p.Free);
                    if (pool == null) continue;
                    staging = stop.Key;
                    break;
                }
            }
            if (pool == null) return null;
            origin = pool.Region;
            level = pool.Group.TechPower;
            platform = Role(pool, wing.Tech);
            var usable = pool.Deck ? Math.Ceiling(pool.Free * wing.Deck.Tempo * readiness) : Math.Min(wing.Runway[origin],
                StrikeOperations.Capacity(force, origin, date, effort, pool.Free, readiness));
            var allocation = platform == StrikePlatform.Fighter ? .35 : .78;
            maximum = (int)Math.Min(budget, Math.Min(usable, Math.Ceiling(pool.Free * allocation)));
            maximum = Math.Min(maximum, AirCapabilities.StrikeAllowance(wing.Strength, effort, readiness) - wing.Committed);
        }
        var airspace = AirBalance.At(wing.Force, task.Region);
        var local = AirBalance.At(defender.Force, task.Region);
        if (crewed && wing.Force.Sustainment is { } resources)
            maximum = (int)Math.Ceiling(maximum * resources.Pilots * resources.FuelCoverage * resources.AirCoverage);
        if (staging != null) maximum = Math.Min(maximum, Math.Min(wing.Refuelling, wing.Staging[staging].Free));
        maximum = Math.Min(maximum, 24);
        if (origin == null || maximum < 1) return null;
        var refuel = crewed && staging == null && Distance(origin) > wing.Support.Radius(platform, level, false);
        if (refuel) maximum = Math.Min(maximum, wing.Refuelling);
        if (maximum < 1) return null;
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
            var fighters = wing.BasedAt(origin).Where(p => !p.Deck && p.Group.Type == EquipmentType.Fighters &&
                p.Free > 0 && Distance(origin) <= wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, wing.Refuelling > 0))
                .MaxBy(p => p.Free);
            if (fighters != null && !refuel && staging == null)
            {
                escort = Math.Min((int)budget - count, Math.Min(wing.Runway[origin], Math.Min(fighters.Free, (count + 2) / 3)));
                fighters.Free -= escort;
                wing.Runway[origin] -= escort;
            }
        }
        var cover = defender.Aircraft.Where(p => p.Group.Type == EquipmentType.Fighters && p.Free > 0 &&
            (p.Deck || defender.Runway[p.Region] > 0) && Distance(p.Region) <= AirCapabilities.Range(Role(p, defender.Tech), p.Group.TechPower, false))
            .MaxBy(p => p.Free);
        var response = cover == null ? 0 : (int)Math.Min(StrikeOperations.Stock(defender.Force, date).Sorties,
            Math.Min(count, Math.Min(cover.Free, cover.Deck ? 4 : defender.Runway[cover.Region])));
        response = (int)Math.Ceiling(response * (defender.Force.Sustainment?.Pilots ?? 1) *
            (1 - .5 * (local?.Interference ?? 0)) * (defender.Force.Sustainment?.FuelCoverage ?? 1));
        if (response > 0 && cover != null)
        {
            cover.Free -= response;
            Launch(defender, cover, response, task.Region, date);
            if (!cover.Deck) defender.Runway[cover.Region] -= response;
            defender.Used += response;
            defender.Force = StrikeOperations.Spend(defender.Force, date, response, false);
        }
        var jam = defender.Tech.Electronic;
        var alerted = defender.Warning > 0;
        if (alerted) defender.Warning--;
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
        void Engage(int attempts, int power, InterceptionSource source)
        {
            if (source == InterceptionSource.AirDefense && !naval)
                attempts = (int)Math.Floor(attempts * (1 - (local?.Suppressed ?? 0)) + Roll("suppression"));
            attempts = Math.Min(count - lost, attempts);
            if (attempts <= 0) return;
            // Aggregate risk over the entire mission. Regional systems cover
            // only part of the airspace and a failed attack can still return.
            var chance = Math.Clamp((crewed ? .008 : .22) * (1 + (power - level) / 130d) *
                (1 - .35 * wing.Tech.Electronic) * (electronic ? .8 : 1) * (alerted ? 1.16 : 1) *
                (stealth ? .46 : 1) / (1 + escort * .25), 0, .8);
            var hits = (int)Math.Floor(attempts * chance + Roll(source.ToString() + engagements.Count));
            lost += hits;
            engagements.Add(new(task.Region, source, power, level, chance, attempts, hits));
        }
        Engage(response, cover?.Group.TechPower ?? 0, InterceptionSource.Fighters);
        var shield = naval ? (int)(defender.Fleet.Ships.Sensors * 100) : ground?.Level ?? 0;
        var crews = defender.Force.Sustainment?.Capacity;
        var proficiency = naval ? crews?.FleetTraining : crews?.AirTraining;
        shield = (int)(shield * (.75 + .25 * (proficiency ?? 1)) *
            (1 - .15 * wing.Tech.Electronic * (electronic ? 1 : .3)));
        var dedicated = missile ? Math.Min(defence, (int)Math.Ceiling(defender.Fleet.Defence / 4)) : 0;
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
        var interceptorsLost = (int)Math.Floor(Math.Min(response, escort) * .008 + Roll("escort"));
        if (interceptorsLost > 0) Lose(defender, cover!, interceptorsLost, date, key);
        var quality = Math.Clamp(AirCapabilities.Freshness(task, date) * (1 + .15 * (airspace?.Control ?? 0) -
            .25 * (airspace?.Interference ?? 0)), 0, 1);
        var accuracy = quality * readiness * (.55 + .004 * level) *
            (.85 + .34 * guided / count) * (warning ? 1.09 : 1) * (1 + .025 * (generation - 3)) *
            (1 + .1 * wing.Support.Satellites) * (night ? .58 + .42 * wing.Tech.Electronic : 1) *
            (1 - jam * (crewed ? .22 : .5)) * (1 - .38 * (response + defence) / (2d * count + escort));
        var hits = accurate ? (int)Math.Floor((count - lost) * Math.Clamp(accuracy, 0, 1) + Roll("effects")) : 0;
        wing.Missions++;
        if (crewed)
        {
            wing.Committed += count;
            wing.Used += count + escort;
            wing.Force = StrikeOperations.Spend(wing.Force, date, count + escort, false);
        }
        else if (!missile) wing.Uncrewed += count;
        wing.Account = missile ? tempo with { AntiShip = tempo.AntiShip - count } :
            tempo with
            {
                Stores = Math.Max(0, tempo.Stores - count - escort),
                Precision = Math.Max(0, (tempo.Precision ?? 0) - (crewed || drone ? guided : 0))
            };
        var outcome = new AirRaidOutcome(count, lost, (int)defender.Force.Readiness, engagements.ToImmutable());
        var incident = new StrategicIncident(key, date, war.Id, wing.Id, task.Region, StrategicIncidentKind.Bombardment);
        return new(incident, key, missile ? null : outcome, missile ? outcome : null)
        {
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

    private static FlightPool? SelectAircraft(Wing wing, Func<string, double> distance)
    {
        const int block = 64;
        Span<double> km = stackalloc double[block];
        Span<double> margin = stackalloc double[block];
        Span<double> score = stackalloc double[block];
        var best = double.NegativeInfinity;
        FlightPool? selected = null;
        for (int start = 0; start < wing.Aircraft.Count; start += block)
        {
            int n = Math.Min(block, wing.Aircraft.Count - start);
            for (int i = 0; i < n; i++)
            {
                var p = wing.Aircraft[start + i];
                var ready = p.Free > 0 && (p.Deck || wing.Runway[p.Region] > 0);
                km[i] = ready ? distance(p.Region) : 0;
                margin[i] = ready ? wing.Support.Radius(Role(p, wing.Tech), p.Group.TechPower, wing.Refuelling > 0) : -1;
                score[i] = (p.Deck ? 8 : 0) + Math.Min(p.Free, 25) + .1 * p.Group.TechPower;
            }
            NumericBatch.Subtract(margin[..n], km[..n]);
            NumericBatch.Divide(km[..n], 300);
            NumericBatch.Subtract(score[..n], km[..n]);
            for (int i = 0; i < n; i++)
                if (margin[i] >= 0 && score[i] > best)
                    (best, selected) = (score[i], wing.Aircraft[start + i]);
        }
        return selected;
    }
}
