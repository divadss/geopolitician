using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal int AirCapacity(DefenseState force, DateOnly date) => Aircraft(force, date).Seats;

    internal TransportFleet Aircraft(DefenseState force, DateOnly date, MovementDay? day = null)
    {
        if (force.Composition is not { } roster) return default;
        // The national lift estimate presumes the full complement of crews.
        // Stations that cannot launch today cannot contribute charter flights.
        long assigned = 0;
        double ready = 0;
        foreach (var group in ArmyFormations.For(roster))
        {
            if (group.Branch != MilitaryBranch.Air || group.Personnel <= 0) continue;
            assigned += group.Personnel;
            if (!StrikeOperations.ReadyAircrew(group, date) || day != null &&
                (day.Blocked(group.RegionId) || _routes?.CanUseAirfield(force.CountryId, group.RegionId,
                    date, day.Controllers, null, day.Security) == false)) continue;
            ready += group.Personnel * StrikeOperations.Availability(force, group.RegionId, date);
        }
        if (ready <= 0) return default;
        var inventory = EquipmentRoster.DetailedAt(scenario.Security!, force.CountryId, date, force)
            .Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
        var profile = EquipmentTechnology.Opening(force.CountryId,
            scenario.Security!.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.TechBaseline ?? 50);
        var support = AirSupport.From(force, date, profile.Air, inventory,
            scenario.Security!.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.Airframes != null);
        var fleet = TransportFleet.From(inventory, support, force.Sustainment?.FuelCoverage ?? 1);
        return ready >= assigned ? fleet : JointLogistics.Scale(fleet, ready / assigned);
    }

    private bool Controlled(CivilTerminal site, string host, MovementDay day) =>
        (site.Mode == "port" || _owners[site.RegionId] == host) && OpenRear(site.RegionId, host, day) && day.Open(site);

    private CivilTerminal? ReceivingSite(OverseasCampaign c, string mode, MovementDay day)
    {
        var host = c.StagingCountry ?? c.Defender;
        return _ports[host].FirstOrDefault(t => t.Mode == mode &&
            (c.StagingCountry == null ? t.RegionId == c.Destination : t.RegionId == c.StagingRegion &&
                _links[c.Destination!].Contains(t.RegionId)) &&
            Controlled(t, host, day) && (mode != "airport" || t.MonthlyCapacity.Passengers > 0));
    }

    // An isolated home island can receive a relief convoy even when its
    // civilian runway cannot handle an entire garrison. No hostile port access.
    private IEnumerable<OverseasCampaign> ReliefConvoys(DefenseState force, IEnumerable<FormationFront> fronts, MovementDay day)
    {
        var id = force.CountryId;
        foreach (var front in fronts.DistinctBy(f => f.BattleId))
        {
            var region = front.RegionId;
            var owner = _owners.GetValueOrDefault(region);
            if (front.Opponent == null || front.Limited || front.Commitment <= 0 || owner == null ||
                !PopulationScope.Separate(owner, region) || _links.Contains(region) || day.Blocked(region)) continue;
            var controller = day.Controllers.GetValueOrDefault(region, owner);
            // On a contested return only the sovereign and the occupying force
            // may dispatch their own ships. This does not open the port to airlift.
            if (controller != id && (id != owner || !front.MayEnter || front.Opponent != controller) ||
                controller == id && day.Severed(id).Contains(region) || Fleet(force, day.Date) <= 0) continue;
            yield return new("relief/" + front.BattleId, id, [id], [], [])
            {
                Operation = "Relief",
                Site = controller == id && Harbour(region) ? null : new(region, false, null),
                LandingBattle = front.BattleId,
                Destination = region
            };
        }
    }

    // Map distances are immutable for this calendar. Never cache permission,
    // free seats, weather, loads or sailing dates with these durations.
    private readonly Dictionary<(string Origin, string Target, bool Air), int> durations = [];

    private readonly Queue<(string From, string Target, bool Air)> oldest = new();
    // A compact directional table for the busiest air hubs. Other pairs
    // retain the exact great-circle calculation and the bounded duration cache.
    private (Dictionary<string, int> Id, double[,] Km)? hubs;
    private double AirDistance(string from, string to)
    {
        lock (durations)
        {
            if (hubs == null)
            {
                var names = _terminals.Values.Where(t => t.Mode == "airport" && _owners.ContainsKey(t.RegionId))
                    .OrderByDescending(t => t.MonthlyCapacity.Passengers).Select(t => t.RegionId)
                    .Distinct().Take(48).ToArray();
                var km = new double[names.Length, names.Length];
                for (int i = 0; i < names.Length; i++)
                    for (int j = 0; j < names.Length; j++) km[i, j] = _routes!.Distance(names[i], names[j]);
                hubs = (names.Index().ToDictionary(x => x.Item, x => x.Index), km);
            }
            var table = hubs.Value;
            if (table.Id.TryGetValue(from, out int a) && table.Id.TryGetValue(to, out int b)) return table.Km[a, b];
        }
        return _routes!.Distance(from, to);
    }

    private int TravelDays(CivilTerminal from, CivilTerminal? to, string? destination)
    {
        var target = to?.RegionId ?? destination;
        if (_routes == null || target == null) return from.Mode == "airport" ? 3 : 12;
        var key = (from.RegionId, target, from.Mode == "airport");
        lock (durations)
        {
            if (durations.TryGetValue(key, out var duration))
            {
                SettlementTimer.Lookup("duration.hit");
                return duration;
            }
            SettlementTimer.Lookup("duration.build");
            var km = from.Mode == "airport" ? AirDistance(from.RegionId, target) :
                _routes.SailingDistance(from.RegionId, target);
            if (durations.Count >= 32768) durations.Remove(oldest.Dequeue());
            oldest.Enqueue(key);
            return durations[key] = from.Mode == "airport" ? 1 + (int)Math.Ceiling(km / 4500) : SailingDays(km);
        }
    }
}
