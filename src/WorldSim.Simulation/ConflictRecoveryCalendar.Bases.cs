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
        if (_patrolRoutes == null || !state.Disputes.Any(w => w.WarSince <= date && w.PeaceOn == null &&
                w.DomesticOpposition == null)) return state;
        static bool Exposed(ArmyFormation unit, string region, string? exchange) =>
            unit.RegionId == region && unit.Movement == null && unit.Mission == null && unit.Personnel > 0 &&
            (exchange == null || unit.Home == region && (unit.Id == exchange || unit.DetachmentOf == exchange)) &&
            unit.Branch is MilitaryBranch.Air or MilitaryBranch.Navy or MilitaryBranch.Land or MilitaryBranch.Joint;

        ImmutableArray<DefenseState>.Builder? forces = null;
        MovementDay? day = null;
        foreach (var zone in state.Occupations ?? [])
        {
            if (zone.Since > date || zone.Controller == zone.Sovereign || zone.CessionOn != null ||
                zone.WithdrawalOn != null) continue;
            Review(zone.Sovereign, zone.RegionId, zone.Controller, zone, null);
        }
        // A host can become an enemy without its own territory changing hands.
        // Check the actual garrison even after a monthly review ended the treaty.
        // A guest on campaign or already on the way out retains its orders.
        if (state.Stations is { Agreements.Length: > 0 } book)
        {
            var control = day?.Controllers;
            if (control == null && (state.Administration is { Length: > 0 } || state.Occupations is { Length: > 0 }))
                control = ArmyFormations.Controllers(state);
            foreach (var post in book.Agreements)
            {
                if (post.From > date) continue;
                var controller = control?.GetValueOrDefault(post.Region, post.Host) ?? post.Host;
                if (controller == post.Guest || !state.AtWar(post.Guest, controller, date)) continue;
                Review(post.Guest, post.Region, controller, null, StationCalendar.ExchangeId(post.Host));
            }
        }
        return forces == null ? state : state with { Defense = forces.MoveToImmutable() };

        void Review(string country, string region, string controller, RegionalOccupation? zone, string? exchange)
        {
            var index = 0;
            while (index < state.Defense.Length && state.Defense[index].CountryId != country) index++;
            if (index == state.Defense.Length) return;
            var force = forces?[index] ?? state.Defense[index];
            if (force.Composition?.Formations is not { } roster) return;
            var first = 0;
            while (first < roster.Length && !Exposed(roster[first], region, exchange)) first++;
            if (first == roster.Length) return;
            var war = zone == null ? state.Disputes.FirstOrDefault(w => w.Opposes(country, controller, date)) :
                state.Disputes.FirstOrDefault(w => w.Id == zone.DisputeId && (w.ActiveWarId ?? w.Id) == zone.WarId &&
                    w.Opposes(country, controller, date));
            if (war == null || CeasefireNegotiations.General(war, state.CeasefireOffers, date) ||
                war.Battles.Any(b => b.RegionId == region && b.ClosedOn == null)) return;
            day ??= new(scenario, state, ImmutableDictionary<string, CountryState>.Empty, date, null, null);
            if (day.Contested.Contains(region) || day.Controllers.GetValueOrDefault(region, controller) != controller) return;
            var accessible = day.Stations(ArmyFormations.RegionOwners(scenario), country);
            accessible.ExceptWith(day.Contested);
            accessible.ExceptWith(day.Severed(country));
            accessible.RemoveWhere(day.Blocked);
            var groups = roster.ToBuilder();
            for (var i = first; i < roster.Length; i++)
            {
                var unit = roster[i];
                if (!Exposed(unit, region, exchange)) continue;
                var sites = accessible;
                foreach (var permit in state.Stations?.Agreements ?? [])
                {
                    if (permit.Guest != country || sites.Contains(permit.Region) || permit.Capacity < unit.Personnel ||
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
                            (zone?.BattleId ?? war.Id) + "/evacuate/" + unit.Id, MarchPurpose.Return, path.Regions, date, path.LegArrivalDays)
                    };
                }
                else if (!claims.Any(c => c.Country == country && c.Formation == unit.Id))
                    claims.Add(new(war.Id, country, unit.Branch, unit.Personnel,
                        0, region, Cause: "base capture", Formation: unit.Id));
            }
            // Equipment is exposed once, on the day the base falls. A later
            // withdrawal or surrender must not charge the same damage again.
            ReadOnlySpan<MilitaryBranch> exposedBranches = zone?.Since == date ?
                [MilitaryBranch.Air, MilitaryBranch.Navy] : [];
            foreach (var branch in exposedBranches)
            {
                var exposed = roster.Where(g => g.Branch == branch && g.Mission == null && g.RegionId == region &&
                    g.Movement == null).Sum(g => g.Personnel);
                if (exposed <= 0) continue;
                var category = branch == MilitaryBranch.Navy ? EquipmentCategory.SurfaceShips : EquipmentCategory.Aircraft;
                var local = EquipmentRoster.ForRegion(EquipmentRoster.DetailedAt(definition, country, date, force),
                    force.Composition!, region, category).Where(e => e.Category == category).Sum(e => e.Count ?? 0);
                var share = groups.Any(g => g.Branch == branch && g.RegionId == region &&
                    g.Movement?.StartedOn == date) ? .08 : .55;
                var lost = (int)Math.Floor(Math.Min(local, exposed / 10) * share);
                if (lost == 0) continue;
                force = DamageEquipment(force, date, category, lost, 0, out var destroyed, out _);
                claims.Add(new(war.Id, country, branch, 0, 0,
                    Sunk: branch == MilitaryBranch.Navy ? destroyed : 0, Aircraft: branch == MilitaryBranch.Air ? destroyed : 0));
            }
            (forces ??= state.Defense.ToBuilder())[index] = force with
            {
                Composition = ArmyFormations.Apply(force.Composition!, groups, date)
            };
        }
    }
}
