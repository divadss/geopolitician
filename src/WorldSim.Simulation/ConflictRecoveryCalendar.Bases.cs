using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // Review the actual post, including units released from a mission after
    // the occupation began. A return order or capture removes it from the
    // next review. Never move a column already in transit or still fighting.
    private SecurityState LostBases(SecurityState state, DateOnly date, List<CrewClaim> claims)
    {
        if (_patrolRoutes == null || state.Occupations is not { Length: > 0 } zones) return state;
        static bool Exposed(ArmyFormation unit, string region) =>
            unit.RegionId == region && unit.Movement == null && unit.Mission == null && unit.Personnel > 0 &&
            unit.Branch is MilitaryBranch.Air or MilitaryBranch.Navy or MilitaryBranch.Land or MilitaryBranch.Joint;

        ImmutableArray<DefenseState>.Builder? forces = null;
        MovementDay? day = null;
        foreach (var zone in zones)
        {
            if (zone.Since > date || zone.Controller == zone.Sovereign || zone.CessionOn != null ||
                zone.WithdrawalOn != null) continue;
            var index = 0;
            while (index < state.Defense.Length && state.Defense[index].CountryId != zone.Sovereign) index++;
            if (index == state.Defense.Length) continue;
            var force = forces?[index] ?? state.Defense[index];
            if (force.Composition?.Formations is not { } roster) continue;
            var first = 0;
            while (first < roster.Length && !Exposed(roster[first], zone.RegionId)) first++;
            if (first == roster.Length) continue;
            var war = state.Disputes.FirstOrDefault(w => w.Id == zone.DisputeId);
            if (war == null || (war.ActiveWarId ?? war.Id) != zone.WarId ||
                !war.Opposes(zone.Sovereign, zone.Controller, date) || CeasefireNegotiations.General(war, state.CeasefireOffers, date))
                continue;
            day ??= new(scenario, state, ImmutableDictionary<string, CountryState>.Empty, date, null, null);
            if (day.Contested.Contains(zone.RegionId) || day.Controllers.GetValueOrDefault(zone.RegionId) != zone.Controller) continue;
            var accessible = day.Stations(ArmyFormations.RegionOwners(scenario), zone.Sovereign);
            accessible.ExceptWith(day.Contested);
            accessible.ExceptWith(day.Severed(zone.Sovereign));
            accessible.RemoveWhere(day.Blocked);
            var groups = roster.ToBuilder();
            for (var i = first; i < roster.Length; i++)
            {
                var unit = roster[i];
                if (!Exposed(unit, zone.RegionId)) continue;
                var sites = accessible;
                foreach (var permit in state.Stations?.Agreements ?? [])
                {
                    if (permit.Guest != force.CountryId || sites.Contains(permit.Region) ||
                        !permit.Usable(unit.Branch, date, state, day.Controllers) ||
                        day.Contested.Contains(permit.Region) || day.Blocked(permit.Region)) continue;
                    if (ReferenceEquals(sites, accessible)) sites = new(accessible, StringComparer.Ordinal);
                    sites.Add(permit.Region);
                }
                var route = sites.Where(r => _patrolRoutes.CanStation(unit.Branch, r))
                    .OrderBy(r => _patrolRoutes.Distance(unit.RegionId, r)).ThenBy(r => r, StringComparer.Ordinal)
                    .Select(r => (Destination: r, Path: _patrolRoutes.Find(unit, r, sites, date: date)))
                    .FirstOrDefault(p => p.Path is { Days: > 0 });
                if (route.Path is { } path)
                {
                    var arrival = date.AddDays(Math.Min(path.Days, DateOnly.MaxValue.DayNumber - date.DayNumber));
                    groups[i] = unit with
                    {
                        HomeRegionId = route.Destination,
                        Movement = new(route.Destination, arrival,
                            zone.BattleId + "/evacuate/" + unit.Id, MarchPurpose.Return, path.Regions, date, path.LegArrivalDays)
                    };
                }
                else claims.Add(new(zone.DisputeId, zone.Sovereign, unit.Branch, unit.Personnel,
                    0, zone.RegionId, Cause: "base capture", Formation: unit.Id));
            }
            // Equipment is exposed once, on the day the base falls. A later
            // withdrawal or surrender must not charge the same damage again.
            ReadOnlySpan<MilitaryBranch> exposedBranches = zone.Since == date ?
                [MilitaryBranch.Air, MilitaryBranch.Navy] : [];
            foreach (var branch in exposedBranches)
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
            (forces ??= state.Defense.ToBuilder())[index] = force with
            {
                Composition = ArmyFormations.Apply(force.Composition!, groups, date)
            };
        }
        return forces == null ? state : state with { Defense = forces.MoveToImmutable() };
    }
}
