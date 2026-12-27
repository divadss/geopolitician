using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Measure the opening reserve in complete individual loads. All fronts
    // submit their claims before any one of them can draw from the stock.
    internal sealed class OpeningSupply(AssemblyPlan plan)
    {
        private readonly Dictionary<string, int> claims = new(StringComparer.Ordinal);

        internal int For(string battle) => claims.GetValueOrDefault(battle);

        internal void Request(string battle, int people) => claims[battle] = people;

        internal void Divide()
        {
            var available = Math.Min(plan.Stores, Math.Min(3L * plan.Ammunition, 2L * plan.Equipment));
            var demand = claims.Values.Sum(n => (long)n);
            if (demand <= available) return;
            var left = (int)available;
            var rank = new List<(string Battle, long Remainder)>(claims.Count);
            foreach (var (battle, people) in claims)
            {
                var weight = available * people;
                var count = (int)(weight / demand);
                claims[battle] = count;
                left -= count;
                rank.Add((battle, weight % demand));
            }
            foreach (var (battle, _) in rank.OrderByDescending(r => r.Remainder)
                .ThenBy(r => r.Battle, StringComparer.Ordinal).Take(left))
                claims[battle]++;
        }

        // A cancelled attack or a scout still awaiting the main body draws
        // nothing. Round packages once for the whole day's actual issues.
        internal AssemblyPlan? Settle(HashSet<string> active)
        {
            var used = claims.Where(c => active.Contains(c.Key)).Sum(c => c.Value);
            if (used == 0) return plan;
            var remaining = plan with
            {
                Stores = plan.Stores - used,
                Ammunition = plan.Ammunition - (int)((used + 2L) / 3),
                Equipment = plan.Equipment - (int)((used + 1L) / 2)
            };
            return remaining is { Stores: > 0, Equipment: > 0, Ammunition: > 0 } ? remaining : null;
        }
    }

    internal void ReserveOpening(DefenseState force, DisputeState war, BattleState battle,
        ConflictSide side, int people, MovementDay day, List<string[]> paths)
    {
        if (battle.Line != null || battle.ActiveDays != 0 || people <= 0 ||
            force.Assembly is not { Stores: > 0, Equipment: > 0, Ammunition: > 0 } plan || plan.Since > day.Date) return;
        var enemy = side == ConflictSide.A ? battle.LocalParties?.SideB ?? war.SideB : battle.LocalParties?.SideA ?? war.SideA;
        var id = force.CountryId;
        if (enemy != plan.Opponent || !war.Opposes(id, enemy, day.Date) || day.Blocked(battle.RegionId)) return;
        foreach (var site in plan.Sites)
        {
            if (!owners.TryGetValue(site, out var host) || day.Blocked(site) ||
                !(id == host ? day.Domestic(id, site) : day.StationAccess(id, host, site))) continue;
            // Stores at the front are already there. A rear site needs a
            // usable approach or a delivered convoy from its own terminal.
            if (site != battle.RegionId)
            {
                if (day.Contested.Contains(site) || day.Severed(id).Contains(site)) continue;
                if (!land[battle.RegionId].Contains(site) && !paths.Any(path => path.Contains(site)) &&
                    !DeliveredFrom(site)) continue;
            }
            var stocks = day.OpeningStores ??= new(StringComparer.Ordinal);
            if (!stocks.TryGetValue(id, out var supply)) stocks[id] = supply = new(plan);
            supply.Request(battle.Id, people);
            return;
        }

        bool DeliveredFrom(string site)
        {
            foreach (var group in Present(force, battle, day))
                if (group.Personnel > 0 && group.Mission?.Lift is { Equipped: true } lift &&
                    (scenario.CivilTransport?.Terminals ?? []).Any(t =>
                        t.Id == (lift.Freight?.Terminal ?? lift.Terminal) && t.RegionId == site)) return true;
            return false;
        }
    }

    internal static ImmutableArray<DefenseState> SettleOpening(ImmutableArray<DefenseState> forces,
        Dictionary<string, OpeningSupply> stocks, ImmutableArray<BattleDay>.Builder updates)
    {
        var active = updates.Where(b => b.Calculation != null).Select(b => b.BattleId).ToHashSet(StringComparer.Ordinal);
        if (active.Count == 0) return forces;
        var revised = forces.ToBuilder();
        foreach (var (i, force) in forces.Index())
            if (stocks.TryGetValue(force.CountryId, out var issue))
                revised[i] = force with { Assembly = issue.Settle(active) };
        return revised.MoveToImmutable();
    }
}
