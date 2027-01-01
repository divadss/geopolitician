using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    public double RegionalHazardRisk(string region) => _hazards.Value.Cells[_regionIndex[region]].Risk;

    internal WorldState SeedDisaster(WorldState state, string region, string kind, double strength, bool offshore = false)
    {
        var pending = (state.Disasters?.Pending ?? []).ToBuilder();
        Trace(pending, state.Date.AddDays(1), _regionIndex[region], kind, strength, offshore);
        return state with { Disasters = new([.. pending.OrderBy(x => x.Date)], state.Disasters?.History ?? []) };
    }

    private void Trace(ImmutableArray<HazardWave>.Builder waves, DateOnly start, int index, string kind,
        double strength, bool offshore)
    {
        var cells = _hazards.Value.Cells;
        var origin = _regions[index];
        var id = $"{start:yyyyMMdd}/{kind}/{origin.Id}";
        double Roll(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, start, key, id);
        void Add(string hazard, string region, int delay, double intensity)
        {
            if (intensity >= .09) waves.Add(new(id, start.AddDays(delay), region, hazard, Math.Min(1, intensity)));
        }
        // Ground shaking weakens with distance from an offshore epicentre.
        var ground = kind == "quake" && offshore && cells[index].Coast
            ? strength * (.42 + .23 * Math.Pow(strength, 12)) : strength;
        Add(kind, origin.Id, 0, ground);
        if (kind is "flood" or "thaw" or "flash")
        {
            var seen = new HashSet<string> { origin.Id };
            var queue = new Queue<(string Id, string? River, int Day, double Wave)>();
            queue.Enqueue((origin.Id, null, 0, strength));
            while (queue.TryDequeue(out var front) && front.Day < 20)
            {
                foreach (var (river, target, next) in _hazards.Value.Downstream[front.Id])
                {
                    if (front.River != null && front.River != river) continue;
                    if (!seen.Add(target) || !_regionIndex.TryGetValue(target, out var j)) continue;
                    var wave = front.Wave * (kind == "flash" ? .48 : .82);
                    var breach = cells[j].Reservoir && wave > .65 && Roll(target) < .08 * wave;
                    if (cells[j].Reservoir) wave *= breach ? 1.24 : .88;
                    if (wave < .11) continue;
                    Add(breach ? "breach" : "flood", target, front.Day + 2, wave);
                    queue.Enqueue((target, next, front.Day + 2, wave));
                }
            }
            return;
        }
        var tsunami = kind == "quake" && offshore && strength >= .74 && cells[index].Coast;
        if (kind == "quake" && strength > .5)
            Add("aftershock", origin.Id, 1 + (int)(Roll("delay") * 12), ground * (.26 + .34 * Roll("replica")));
        if (kind == "cyclone" && cells[index].Coast) Add("surge", origin.Id, 0, strength * .76);
        var seaWave = tsunami ? .95 * Math.Pow(strength, 11) : 0;
        if (tsunami) Add("tsunami", origin.Id, 0, seaWave);
        if (kind is "tornado" or "hail") return;
        // Tropical systems initially move west, then curve towards the pole.
        // atan2 convention: positive y is north on both hemispheres.
        var turn = .14 + .049 * Math.Max(0, Math.Abs(origin.Latitude) - 9) + .82 * Roll("angle");
        var heading = kind == "cyclone" ? Math.PI - Math.Sign(origin.Latitude) * turn : 2 * Math.PI * Roll("angle");
        var radius = kind switch
        {
            "quake" => offshore ? 245 : 370,
            "drought" => 810,
            "fire" => Math.Clamp(Math.Sqrt(origin.AreaKm2) * 1.2, 420, 1200),
            "cyclone" => 890,
            "eruption" => 1400,
            _ => 420
        } * (.4 + .6 * strength);
        for (var j = 0; j < _regions.Length; j++)
        {
            if (j == index) continue;
            var target = _regions[j];
            var d = DisasterAtlas.Distance(origin, target);
            if (tsunami && cells[j].Coast && d < 3600 && seaWave * Math.Exp(-d / 1140) > .1)
            {
                var path = FreightChart.Sail(new(origin.Longitude, origin.Latitude), new(target.Longitude, target.Latitude));
                // Land shadows and long detours dissipate the wave. Never use a canal as a shortcut.
                var distance = Math.Max(d, path.Km);
                if (distance < d * 1.7 + 260)
                    Add("tsunami", target.Id, (int)(distance / 1800), seaWave * .88 * Math.Exp(-distance / 1140));
            }
            if (d >= radius) continue;
            var x = 111 * Math.IEEERemainder(target.Longitude - origin.Longitude, 360) * Math.Cos(origin.Latitude * Math.PI / 180);
            var y = 111 * (target.Latitude - origin.Latitude);
            var along = x * Math.Cos(heading) + y * Math.Sin(heading);
            var across = Math.Abs(y * Math.Cos(heading) - x * Math.Sin(heading));
            var intensity = ground * (1 - d / radius);
            if (kind == "quake")
            {
                Add(kind, target.Id, 0, intensity);
                if (cells[j].Rugged > .35 && intensity > .5) Add("landslide", target.Id, 1, intensity * .4);
            }
            else if (kind == "cyclone")
            {
                // A storm can clip a large region even if its centre lies outside
                // the wind field. Taper the exposure at the edge of the swath.
                var extent = Math.Min(210, .4 * Math.Sqrt(target.AreaKm2));
                var landfall = Math.Clamp(Math.Sqrt(origin.AreaKm2) * .55, 85, 270);
                if (along < -landfall || across > 195 + extent) continue;
                var wind = intensity * (1 - .75 * across / (195 + extent));
                Add(kind, target.Id, (int)(d / 275), wind);
                if (cells[j].Coast) Add("surge", target.Id, (int)(d / 275), wind * .68);
            }
            else if (kind is "fire" or "eruption")
            {
                var spread = kind == "fire" ? Math.Min(380, Math.Sqrt(origin.AreaKm2) * .42) : 0;
                if (along < -40 - spread || across > 75 + .23 * d + spread) continue;
                Add(kind == "fire" ? "smoke" : "ash", target.Id, 1 + (int)(d / 320), intensity);
                if (kind == "fire" && cells[j].Forest > .12 && d < 225 + spread)
                    Add(kind, target.Id, 2 + (int)(d / 50), intensity * .56);
            }
            else Add(kind, target.Id, (int)(d / 200), intensity);
        }
    }

    private WorldState AdvanceDisasters(WorldState world)
    {
        var date = world.Date;
        var history = world.Disasters?.History ?? [];
        var pending = world.Disasters?.Pending ?? [];
        var reset = date.Day == 1;
        if (!reset && date != _scenario.Start.AddDays(1) && (pending.IsEmpty || pending[0].Date > date)) return world;
        var regions = world.Regions.ToBuilder();
        if (reset || date == _scenario.Start.AddDays(1))
        {
            var plans = pending.ToBuilder();
            // The catalogue can also initiate an incident. Its original market
            // signal belongs to the closed month, physical recovery starts now.
            foreach (var e in world.Events)
            {
                if (e.RegionId == null || !_regionIndex.TryGetValue(e.RegionId, out var j)) continue;
                var kind = e.Type switch
                {
                    "random_major_quake" => "quake",
                    "random_river_flood" => "flood",
                    "random_spring_snowmelt_flood" => "thaw",
                    "random_tropical_storm_disruption" => "cyclone",
                    "random_mountain_landslide" => "landslide",
                    "random_ice_storm_breaks" => "snow",
                    "random_harvest_hail" => "hail",
                    "random_forest_fire_disruption" => "fire",
                    "random_prolonged_heatwave" => "heat",
                    "random_basin_drought" => "drought",
                    _ => null
                };
                if (kind == null) continue;
                var size = .29 + .34 * RandomEventCalendar.Sample(_scenario.EventSeed, date, "catalogue", e.Id);
                // The catalogue specifies local events. Avoid generating another
                // regional epicentre for each area of a shared shock.
                plans.Add(new(e.Id, date, e.RegionId, kind, size));
            }
            var month = new DateOnly(date.Year, date.Month, 1);
            var days = DateTime.DaysInMonth(date.Year, date.Month) - date.Day + 1;
            var warming = Math.Clamp(1 + .005 * (date.Year - _scenario.Start.Year), .9, 1.6);
            for (var j = 0; j < regions.Count; j++)
            {
                var r = regions[j];
                if (reset && r.Hazard is { } past)
                    regions[j] = r with { Hazard = CivilProtection.Carry(past, date) };
                double Roll(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, month, key, r.Id);
                var kind = _hazards.Value.Cells[j].Draw(Roll("hazard"), date.Month, warming, r.Community?.DroughtStress ?? 0);
                if (kind == null) continue;
                var intensity = .17 + .83 * Math.Pow(Roll("severity"), 5);
                Trace(plans, date.AddDays((int)(days * Roll("arrival"))), j, kind, intensity, Roll("offshore") < .35);
            }
            pending = [.. plans.OrderBy(x => x.Date)];
            history = [.. history.Where(h => h.Date >= date.AddYears(-5))];
        }
        var count = 0;
        var events = world.Events.ToBuilder();
        if (!pending.IsEmpty && pending[0].Date <= date)
        {
            var owners = CommercialNetwork.AccountingOwners(_regionCountries, AccountingRegions(world.Security));
            var delta = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
            var log = history.ToBuilder();
            var responders = new Dictionary<string, int>();
            foreach (var wave in pending)
            {
                if (wave.Date > date) break;
                count++;
                var j = _regionIndex[wave.Region];
                var region = regions[j];
                var country = world.Countries[owners[j]];
                var population = Math.Max(1, _regions[j].Population + delta.GetValueOrDefault(region.Id)
                    - (region.Hazard?.Deaths ?? 0));
                var usd = world.Currencies[_regionCurrencies[j]].UnitsPerDollar;
                // Do not dispatch the same soldiers twice for a compound incident.
                if (!responders.TryGetValue(country.Id, out var available))
                {
                    var force = world.Security?.Defense.FirstOrDefault(d => d.CountryId == country.Id);
                    available = force?.ActiveDaysThisMonth == 0 ? (force.ActivePersonnel ?? 0) / 12 : 0;
                    available -= history.Where(h => h.Country == country.Id && h.Date > date.AddDays(-7)).Sum(h => h.Rescuers);
                }
                var impact = CivilProtection.Assess(country, region, _regions[j], _hazards.Value.Cells[j],
                    wave, population, usd, _scenario.EventSeed, Math.Max(0, available));
                responders[country.Id] = available - impact.Rescuers;
                log.Add(impact);
                regions[j] = CivilProtection.Apply(region, impact, population);
                if (!wave.Incident.StartsWith("random/", StringComparison.Ordinal) &&
                    (impact.Strength >= .42 || impact.Deaths > 10 || wave.Incident.EndsWith("/" + wave.Region, StringComparison.Ordinal)))
                    events.Add(new($"{wave.Incident}/{wave.Kind}/{region.Id}", "regional_hazard", date,
                        country.Id, region.Id, CivilProtection.Title(wave.Kind),
                        $"{_regions[j].Name} · {impact.Deaths} dead, {impact.Injured} injured, {impact.Evacuated} evacuated.", null));
            }
            history = log.ToImmutable();
        }
        return world with
        {
            Regions = regions.ToImmutable(),
            Events = events.ToImmutable(),
            Disasters = new(pending.RemoveRange(0, count), history)
        };
    }
}
