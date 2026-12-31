using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ForwardSupply
{
    internal static SecurityState Close(SecurityState state, DateOnly date)
    {
        if (!state.Disputes.Any(w => w.WarSince != null && w.PeaceOn == null) &&
            !state.Defense.Any(f => !f.Depots.IsDefaultOrEmpty)) return state;
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in state.Disputes)
            if (war.WarSince != null && war.PeaceOn == null)
            {
                active.Add(war.SideA);
                active.Add(war.SideB);
                foreach (var member in war.Members()) active.Add(member.CountryId);
            }
        ImmutableArray<DefenseState>.Builder? changes = null;
        for (int i = 0; i < state.Defense.Length; i++)
        {
            var f = state.Defense[i];
            var fighting = active.Contains(f.CountryId);
            if (!fighting && f.Depots.IsDefaultOrEmpty) continue;
            var depots = fighting ? Distribute(f, date) : default;
            var lessons = fighting && f.ActiveDaysThisMonth > 0 ? .00035 * (1 - f.Practice) : 0;
            (changes ??= state.Defense.ToBuilder())[i] = f with { Depots = depots, Practice = f.Practice + lessons };
        }
        return changes == null ? state : state with { Defense = changes.MoveToImmutable() };
    }

    internal static ImmutableArray<ForwardDepot> Distribute(DefenseState force, DateOnly date)
    {
        if (force.DeploymentSupply is not { Regions.Length: > 0 } supply) return default;
        var rows = supply.Regions.Where(r => r.Personnel > 0).OrderBy(r => r.RegionId, StringComparer.Ordinal).ToArray();
        if (rows.Length == 0) return default;
        var mass = rows.Sum(r => Math.Sqrt(r.Personnel));
        var columns = MissileLogistics.Kinds;
        var stock = columns.Select(k => force.Conventional?[k].Quantity ?? 0).ToArray();
        var national = (int[])stock.Clone();
        var result = ImmutableArray.CreateBuilder<ForwardDepot>(rows.Length);
        var skilled = force.Sustainment?.SkilledLabour ?? .75;
        var callup = Math.Clamp(force.MobilizedPersonnel / Math.Max(1d, force.ActivePersonnel ?? 0), 0, 1);
        var load = Math.Clamp(force.Sustainment?.TransportLoad ?? 0, 0, 1);
        var weights = national.Sum(n => Math.Sqrt(n));
        foreach (var r in rows)
        {
            var old = force.Depot(r.RegionId);
            var drivers = Math.Clamp(.8 + .2 * skilled - .22 * callup - .15 * load, .35, 1);
            var mechanics = Math.Clamp(.55 + .45 * skilled - .18 * callup, .3, 1);
            var wear = Math.Clamp((old?.Wear ?? 0) + .014 * load + .007 * (1 - r.Coverage) -
                .012 * mechanics * r.Coverage, 0, 1);
            var access = Math.Clamp((old?.Access ?? .4) + .08 * drivers * (1 - .7 * wear) -
                (r.ConsecutiveShortfallDays > 2 ? .09 : 0), 0, 1);
            var cycle = 2 + (int)Math.Ceiling(4 * (1 - drivers) + 3 * wear + 2 * (1 - access));
            var room = Math.Max(0, (int)Math.Min(int.MaxValue, (r.Facility is { } site ?
                site.BuiltTons * site.Condition : Math.Sqrt(r.Personnel) * 2) + Math.Sqrt(r.Personnel)));
            var due = old == null || date >= old.NextDelivery;
            var share = .65 * Math.Sqrt(r.Personnel) / mass;
            var rounds = ImmutableArray.CreateBuilder<int>(columns.Length);
            var left = room;
            // Allocate proportional slots first, so a large pool of SAMs cannot
            // fill all space before the first anti-armour round is considered.
            foreach (var kind in columns)
            {
                var j = (int)kind;
                var before = old?.Rounds[j] ?? 0;
                var goal = (int)Math.Min(national[j] * share, room * Math.Sqrt(national[j]) / Math.Max(1, weights));
                var flow = r.WithdrawUntil > date ? 0 : r.Coverage * drivers * access * (1 - .85 * wear);
                var amount = due ? before + (int)Math.Ceiling((goal - before) * Math.Clamp(flow, 0, 1)) : before;
                amount = Math.Clamp(amount, 0, Math.Min(left, stock[j]));
                rounds.Add(amount);
                left -= amount;
                stock[j] -= amount;
            }
            result.Add(new(r.RegionId, rounds.MoveToImmutable(), due ? date.AddDays(cycle) : old!.NextDelivery,
                drivers, mechanics, wear, access, room, load));
        }
        return result.MoveToImmutable();
    }

    internal static double Efficiency(ForwardDepot? depot) => depot == null ? 1 :
        (.82 + .18 * depot.Drivers) * (1 - .2 * depot.Wear) * (.8 + .2 * depot.Access) * (1 - .07 * depot.CivilLoad);
}
