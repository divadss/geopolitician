using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal int AirCapacity(DefenseState force, DateOnly date) => Aircraft(force, date).Seats;

    internal TransportFleet Aircraft(DefenseState force, DateOnly date)
    {
        if (force.Composition is not { } roster || !ArmyFormations.For(roster).Any(g =>
            g.Branch == MilitaryBranch.Air && g.Personnel > 0 && g.Movement == null)) return default;
        var inventory = EquipmentRoster.DetailedAt(scenario.Security!, force.CountryId, date, force)
            .Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
        var profile = EquipmentTechnology.Opening(force.CountryId,
            scenario.Security!.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.TechBaseline ?? 50);
        var support = AirSupport.From(force, date, profile.Air, inventory,
            scenario.Security!.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.Airframes != null);
        return TransportFleet.From(inventory, support, force.Sustainment?.FuelCoverage ?? 1);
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
                controller == id && day.Severed(id).Contains(region) || Fleet(force) <= 0) continue;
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
    private int TravelDays(CivilTerminal from, CivilTerminal? to, string? destination)
    {
        var target = to?.RegionId ?? destination;
        if (_routes == null || target == null) return from.Mode == "airport" ? 3 : 12;
        var key = (from.RegionId, target, from.Mode == "airport");
        lock (durations)
        {
            if (durations.TryGetValue(key, out var duration)) return duration;
            var km = from.Mode == "airport" ? _routes.Distance(from.RegionId, target) :
                _routes.SailingDistance(from.RegionId, target);
            if (durations.Count >= 32768) durations.Remove(oldest.Dequeue());
            oldest.Enqueue(key);
            return durations[key] = from.Mode == "airport" ? 1 + (int)Math.Ceiling(km / 4500) : 2 + (int)Math.Ceiling(km / 650);
        }
    }
}
