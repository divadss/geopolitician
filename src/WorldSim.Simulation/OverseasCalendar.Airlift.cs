using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // Personnel-equivalent seats per day, shared between every air mission and its cargo.
    internal int AirCapacity(DefenseState force, DateOnly date)
    {
        if (force.Composition is not { } roster || !ArmyFormations.For(roster).Any(g =>
            g.Branch == MilitaryBranch.Air && g.Personnel > 0 && g.Movement == null)) return 0;
        var ready = EquipmentRoster.DetailedAt(scenario.Security!, force.CountryId, date, force)
            .Concat(EquipmentRoster.PurchasesAt(force, date)).Where(e => e.Category == EquipmentCategory.Aircraft)
            .Sum(e => e.Groups?.Where(g => g.Type == EquipmentType.TransportAircraft)
                .Sum(g => Math.Min(g.ReadyCount ?? g.Count, g.Count)) ??
                (e.Type == EquipmentType.TransportAircraft ? e.Count ?? 0 : 0));
        return (int)Math.Floor(ready * 48d * (force.Stores?.Availability ?? 1));
    }

    private bool Controlled(CivilTerminal site, string host, MovementDay day) =>
        _owners[site.RegionId] == host && day.Controllers.GetValueOrDefault(site.RegionId, host) == host &&
        !day.Contested.Contains(site.RegionId) && !day.Severed(host).Contains(site.RegionId) &&
        !day.Blocked(site.RegionId) && day.Open(site);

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
                LandingBattle = front.BattleId,
                Destination = region
            };
        }
    }

    private IEnumerable<OverseasCampaign> AirBridges(DefenseState force, IEnumerable<FormationFront> fronts, MovementDay day)
    {
        var id = force.CountryId;
        foreach (var front in fronts.DistinctBy(f => f.BattleId))
        {
            if (front.Limited || front.Commitment <= 0 || !_owners.TryGetValue(front.RegionId, out var host) ||
                host != id && !day.CanReinforce(id, host, front.BattleId)) continue;
            var key = "air/" + front.BattleId;
            var groups = ArmyFormations.For(force.Composition!);
            // Prefer a regular ground deployment. An established bridge remains
            // assigned until withdrawal, even if a surface route subsequently opens.
            if (!groups.Any(g => g.Mission?.BattleId == key) &&
                groups.Any(g => g.Branch == MilitaryBranch.Land && g.Mission?.BattleId == front.BattleId &&
                    (g.Movement == null || g.Movement.WaitingDays < 7))) continue;
            var operation = new OverseasCampaign(key, host, [], [], [])
            {
                Operation = "Airlift",
                LandingBattle = front.BattleId,
                Destination = front.RegionId
            };
            if (ReceivingSite(operation, "airport", day) != null) yield return operation;
        }
    }

    private int TravelDays(CivilTerminal from, CivilTerminal? to, string? destination)
    {
        var target = to?.RegionId ?? destination;
        if (_routes == null || target == null) return from.Mode == "airport" ? 3 : 12;
        var km = _routes.Distance(from.RegionId, target);
        var transfer = to != null && target != destination ? (int)Math.Ceiling(_routes.Distance(target, destination!) / 120) : 0;
        return transfer + (from.Mode == "airport" ? 1 + (int)Math.Ceiling(km / 4500) : 2 + (int)Math.Ceiling(km / 650));
    }
}
