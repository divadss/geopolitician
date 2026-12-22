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
        double Roll(string label) => Draw(date, key, label);
        var night = Roll("night") < .12 + .45 * wing.Tech.Electronic;
        var level = (int)Math.Clamp(force.Readiness, 1, 100);
        var standard = Roll("platform");
        var drone = !naval && standard < .25 * wing.Tech.Armed;
        var expendable = !naval && !drone && standard < .25 * wing.Tech.Armed + .22 * wing.Tech.Loitering;
        var funding = Math.Ceiling((force.ApprovedMonthlyBudget ?? 0) * .03);
        if (weather <= 0 || funding < 1) return null;
        var range = new Dictionary<string, double>();
        double Distance(string site)
        {
            if (!range.TryGetValue(site, out var km)) range[site] = km = DistanceTo(site, task);
            return km;
        }
        var site = naval ? wing.Screens.Keys.MinBy(Distance) : null;
        var missile = site != null && tempo.AntiShip >= 1 && OverseasCalendar.Fleet(force) > 0 &&
            Distance(site) <= AirCapabilities.Range(StrikePlatform.AntiShip, level, false) && Roll("missile") < .44;
        var platform = missile ? StrikePlatform.AntiShip : drone ? StrikePlatform.ArmedDrone : StrikePlatform.Loitering;
        var origin = site;
        var crewed = !(drone || expendable || missile);
        var readiness = crewed ? (1 - .5 * tempo.CrewFatigue) * (1 - .6 * tempo.Maintenance) *
            (1 - .45 * tempo.LossPressure) * weather : weather;
        FlightPool? pool = null;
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
            origin = wing.Runway.Keys.Where(r => wing.Runway[r] > 0 && Distance(r) <= radius).MinBy(Distance);
            if (origin == null) return null;
            var allowance = Math.Ceiling(8 * (drone ? wing.Tech.Armed : wing.Tech.Loitering) * readiness);
            maximum = (int)Math.Min(budget, Math.Min(wing.Runway[origin], allowance - wing.Uncrewed));
        }
        else
        {
            budget = Math.Min(budget, StrikeOperations.Stock(force, date).Sorties);
            if (budget < 1 || readiness <= 0) return null;
            pool = wing.Aircraft.Where(p => p.Free > 0 && (p.Deck || wing.Runway[p.Region] > 0) &&
                Distance(p.Region) <= AirCapabilities.Range(Role(p, wing.Tech), p.Group.TechPower, wing.Tech.Tankers))
                .MaxBy(p => (p.Deck ? 8 : 0) + Math.Min(p.Free, 25) + .1 * p.Group.TechPower - Distance(p.Region) / 300);
            if (pool == null) return null;
            origin = pool.Region;
            level = pool.Group.TechPower;
            platform = Role(pool, wing.Tech);
            var usable = pool.Deck ? Math.Ceiling(pool.Free * .45 * readiness) : Math.Min(wing.Runway[origin],
                StrikeOperations.Capacity(force, origin, date, effort, pool.Free, readiness));
            var allocation = platform == StrikePlatform.Fighter ? .35 : .78;
            maximum = (int)Math.Min(budget, Math.Min(usable, Math.Ceiling(pool.Free * allocation)));
            maximum = Math.Min(maximum, AirCapabilities.StrikeAllowance(wing.Strength, effort, readiness) - wing.Committed);
        }
        maximum = Math.Min(maximum, 24);
        if (origin == null || maximum < 1) return null;
        var refuel = Distance(origin) > AirCapabilities.Range(platform, level, false);
        var count = refuel ? Math.Max(1, maximum / 2) : maximum;
        if (!crewed && !missile) wing.Runway[origin] -= count;
        var escort = 0;
        if (pool != null)
        {
            pool.Free -= count;
            if (!pool.Deck) wing.Runway[origin] -= count;
            var fighters = wing.Aircraft.Where(p => !p.Deck && p.Group.Type == EquipmentType.Fighters &&
                p.Region == origin && p.Free > 0 && Distance(origin) <= AirCapabilities.Range(Role(p, wing.Tech), p.Group.TechPower, wing.Tech.Tankers))
                .MaxBy(p => p.Free);
            if (fighters != null)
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
        if (response > 0 && cover != null)
        {
            cover.Free -= response;
            Launch(defender, cover, response, task.Region, date);
            if (!cover.Deck) defender.Runway[cover.Region] -= response;
            defender.Used += response;
            defender.Force = StrikeOperations.Spend(defender.Force, date, response, false);
        }
        var jam = defender.Tech.Electronic;
        var ground = _defences.GetValueOrDefault((defender.Id, task.Region));
        var defence = naval ? Escort(defender.Screens, count, Distance) : Math.Min(count, ground?.Systems ?? 0);
        var engagements = ImmutableArray.CreateBuilder<InterceptionEngagement>();
        var lost = 0;
        void Engage(int attempts, int power, InterceptionSource source)
        {
            attempts = Math.Min(count - lost, attempts);
            if (attempts <= 0) return;
            // Aggregate risk over the entire mission. Regional systems cover
            // only part of the airspace and a failed attack can still return.
            var chance = Math.Clamp((crewed ? .008 : .22) * (1 + (power - level) / 130d) *
                (1 - .35 * wing.Tech.Electronic) / (1 + escort * .25), 0, .8);
            var hits = (int)Math.Floor(attempts * chance + Roll(source.ToString()));
            lost += hits;
            engagements.Add(new(task.Region, source, power, level, chance, attempts, hits));
        }
        Engage(response, cover?.Group.TechPower ?? 0, InterceptionSource.Fighters);
        Engage(defence, naval ? (int)defender.Force.Readiness : ground?.Level ?? 0, InterceptionSource.AirDefense);
        if (crewed)
        {
            Launch(wing, pool!, count, task.Region, date);
            Lose(wing, pool!, lost, date, key);
        }
        var interceptorsLost = (int)Math.Floor(Math.Min(response, escort) * .008 + Roll("escort"));
        if (interceptorsLost > 0) Lose(defender, cover!, interceptorsLost, date, key);
        var quality = AirCapabilities.Freshness(task, date);
        var accuracy = quality * readiness * (.6 + .004 * level) * (night ? .58 + .42 * wing.Tech.Electronic : 1) *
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
            tempo with { Stores = Math.Max(0, tempo.Stores - count - escort) };
        var outcome = new AirRaidOutcome(count, lost, (int)defender.Force.Readiness, engagements.ToImmutable());
        var incident = new StrategicIncident(key, date, war.Id, wing.Id, task.Region, StrategicIncidentKind.Bombardment);
        return new(incident, key, missile ? null : outcome, missile ? outcome : null)
        {
            Mission = new(task, platform, origin, escort, night, refuel, quality, hits)
            {
                Assessed = Roll("assessment") < quality + .18 * wing.Tech.Recon,
                InterceptorsLost = interceptorsLost
            }
        };
    }
}
