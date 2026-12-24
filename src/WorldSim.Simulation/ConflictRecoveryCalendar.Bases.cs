using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // One transition per occupation. Evacuate to a reachable, friendly station.
    // Personnel unable to escape enter the existing prisoner/release ledger.
    private SecurityState LostBases(SecurityState state, DateOnly date, List<CrewClaim> claims)
    {
        if (_patrolRoutes == null || state.Occupations is not { Length: > 0 } zones ||
            !zones.Any(o => o.Since == date)) return state;
        var forces = state.Defense.ToBuilder();
        var control = ArmyFormations.Controllers(state);
        foreach (var zone in zones.Where(o => o.Since == date))
        {
            var force = forces.FirstOrDefault(f => f.CountryId == zone.Sovereign);
            if (force?.Composition?.Formations is not { } roster) continue;
            var index = forces.IndexOf(force);
            var groups = roster.ToBuilder();
            var accessible = ScenarioIndex.For(scenario).Countries[zone.Sovereign].Regions.Select(r => r.Id)
                .Where(r => control.GetValueOrDefault(r, zone.Sovereign) == zone.Sovereign).ToHashSet();
            foreach (var (i, unit) in roster.Index())
            {
                if (unit.RegionId != zone.RegionId || unit.Movement != null || unit.Mission != null ||
                    unit.Branch is not (MilitaryBranch.Air or MilitaryBranch.Navy) || unit.Personnel <= 0) continue;
                var route = accessible.Where(r => _patrolRoutes.CanStation(unit.Branch, r))
                    .OrderBy(r => _patrolRoutes.Distance(unit.RegionId, r)).ThenBy(r => r, StringComparer.Ordinal)
                    .Select(r => (Destination: r, Path: _patrolRoutes.Find(unit, r, accessible, date: date)))
                    .FirstOrDefault(p => p.Path != null);
                if (route.Path is { } path)
                {
                    groups[i] = unit with
                    {
                        HomeRegionId = route.Destination,
                        Movement = new(route.Destination, date.AddDays(Math.Max(1, path.Days)),
                            zone.BattleId + "/evacuate/" + unit.Id, MarchPurpose.Return, path.Regions, date, path.LegArrivalDays)
                    };
                }
                else claims.Add(new(zone.DisputeId, zone.Sovereign, unit.Branch, unit.Personnel,
                    0, zone.RegionId, Cause: "base capture", Formation: unit.Id));
            }
            // Only equipment assigned to this base is exposed. Dispersed aircraft
            // and ships already at sea are outside the local personnel pool.
            foreach (var branch in new[] { MilitaryBranch.Air, MilitaryBranch.Navy })
            {
                var exposed = roster.Where(g => g.Branch == branch && g.Mission == null && g.RegionId == zone.RegionId &&
                    g.Movement == null).Sum(g => g.Personnel);
                if (exposed <= 0) continue;
                var category = branch == MilitaryBranch.Navy ? EquipmentCategory.SurfaceShips : EquipmentCategory.Aircraft;
                var local = EquipmentRoster.ForRegion(EquipmentRoster.DetailedAt(definition, zone.Sovereign, date, force),
                    force.Composition!, zone.RegionId, category).Where(e => e.Category == category).Sum(e => e.Count ?? 0);
                var share = groups.Any(g => g.Branch == branch && g.RegionId == zone.RegionId &&
                    g.Movement?.StartedOn == date) ? .08 : .55;
                var lost = (int)Math.Floor(Math.Min(local, exposed / 10) * share);
                if (lost == 0) continue;
                force = DamageEquipment(force, date, category, lost, 0, out var destroyed, out _);
                claims.Add(new(zone.DisputeId, zone.Sovereign, branch, 0, 0,
                    Sunk: branch == MilitaryBranch.Navy ? destroyed : 0, Aircraft: branch == MilitaryBranch.Air ? destroyed : 0));
            }
            forces[index] = force with { Composition = ArmyFormations.Apply(force.Composition!, groups, date) };
        }
        return state with { Defense = forces.MoveToImmutable() };
    }
}
