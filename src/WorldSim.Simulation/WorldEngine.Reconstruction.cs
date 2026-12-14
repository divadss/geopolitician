using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Use the closed ledger, before the next day's moves. Population and payments
    // have already been posted by displacement, migration and regional accounts.
    private WorldState CloseReconstruction(WorldState world, int[][]? moved, SecurityState? closed,
        ImmutableArray<CurrencyState> rates)
    {
        if (_scenario.Id != "world-2000") return world;
        var displaced = (closed?.Displacement ?? []).ToDictionary(d => d.OriginRegionId);
        var refugees = (world.Migration?.Refugees ?? []).ToLookup(g => g.Origin);
        var countries = world.Countries.ToBuilder();
        for (var i = 0; i < countries.Count; i++)
        {
            var country = countries[i];
            if (country.Progress is not { } progress) continue;
            long away = 0, returned = 0;
            double loss = 0, restored = 0, spending = 0;
            var recovering = 0;
            foreach (var index in moved?[i] ?? _countryRegions[i].RegionIndexes)
            {
                var region = world.Regions[index];
                if (displaced.TryGetValue(region.Id, out var group))
                {
                    away += group.Away;
                    returned += group.LastMonthReturned;
                }
                foreach (var camp in refugees[region.Id])
                {
                    away += camp.Away;
                    returned += camp.Returned;
                }
                if (region.Infrastructure is not { } ledger) continue;
                var currency = _regionCurrencies[index];
                // Constant prices for physical work, settlement rates for cash.
                var basis = _scenario.Currencies[currency].UnitsPerDollar;
                loss += ledger.TotalLoss / basis;
                restored += ledger.TotalRestored / basis;
                if (region.Accounts?.CapitalRecovery is not { } repairs) continue;
                if (repairs.Unrestored > 0 || repairs.Restored > 0) recovering++;
                spending += repairs.SettledSpending / rates[currency].UnitsPerDollar;
            }
            if (away == 0 && returned == 0 && recovering == 0) continue;
            var report = new CivilianReconstruction(away, returned, recovering,
                loss > 0 ? Math.Clamp(restored / loss, 0, 1) : 0, spending);
            countries[i] = country with { Progress = progress with { Reconstruction = report } };
        }
        return world with { Countries = countries.MoveToImmutable() };
    }
}
