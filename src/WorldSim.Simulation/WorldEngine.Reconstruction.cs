using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Use the closed ledger, before the next day's moves. Population and payments
    // have already been posted by displacement, migration and regional accounts.
    private WorldState CloseReconstruction(WorldState opening, WorldState world, int[][]? moved, SecurityState? closed)
    {
        if (_scenario.Id != "world-2000") return world;
        var month = world.Date.AddMonths(-1);
        var displaced = (closed?.Displacement ?? []).ToDictionary(d => d.OriginRegionId);
        var refugees = (world.Migration?.Refugees ?? []).ToLookup(g => g.Origin);
        var impact = (closed?.CivilianImpacts ?? []).ToDictionary(d => d.RegionId);
        var losses = (closed?.CivilianCasualties ?? []).ToDictionary(d => d.RegionId);
        var arrivals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var row in closed?.Displacement ?? [])
            if (row.LastMonthDisplaced > 0)
                arrivals[row.HostRegionId] = arrivals.GetValueOrDefault(row.HostRegionId) + row.LastMonthDisplaced;
        foreach (var camp in world.Migration?.Refugees ?? [])
            if (camp.Arrived > 0)
                arrivals[camp.Shelter] = arrivals.GetValueOrDefault(camp.Shelter) + camp.Arrived;
        var frontier = world.Technology?.Frontier;
        var countries = world.Countries.ToBuilder();
        var regions = world.Regions.ToBuilder();
        for (var i = 0; i < countries.Count; i++)
        {
            var country = countries[i];
            if (country.Progress is not { } progress || country.Development is not { } development) continue;
            long away = 0, returned = 0, priorResidents = 0;
            double loss = 0, restored = 0, spending = 0, pupils = 0, workers = 0, technology = 0;
            var recovering = 0;
            var affected = 0;
            var changed = false;
            foreach (var index in moved?[i] ?? _countryRegions[i].RegionIndexes)
            {
                var region = world.Regions[index];
                long leaving = 0, arrivingHome = 0;
                if (displaced.TryGetValue(region.Id, out var group))
                {
                    away += group.Away;
                    leaving += group.LastMonthDisplaced;
                    arrivingHome += group.LastMonthReturned;
                }
                foreach (var camp in refugees[region.Id])
                {
                    away += camp.Away;
                    leaving += camp.Arrived;
                    arrivingHome += camp.Returned;
                }
                returned += arrivingHome;
                var before = opening.Regions[index].District;
                if (before?.Treasury != null)
                {
                    priorResidents += before.Residents;
                    changed |= before.Treasury != country.Id;
                }
                else priorResidents += _regions[index].Population;
                if (region.District is { } district)
                {
                    var normal = _regions[index].Opening ?? _scenario.Countries[_regionCountries[index]].Opening ?? OpeningStatistics.Default;
                    var learning = LearningRecovery.Close(before?.Recovery, region, month, country.PublicAccounts,
                        development.Ages, impact.GetValueOrDefault(region.Id), losses.GetValueOrDefault(region.Id),
                        leaving, arrivals.GetValueOrDefault(region.Id), arrivingHome, district.Residents,
                        normal.EducationCoverage, _publicServices?.OpeningIntake(index));
                    if (learning != null)
                    {
                        affected++;
                        pupils += learning.PupilGap * district.Residents;
                        workers += learning.WorkerGap * district.Residents;
                        regions[index] = region with
                        {
                            District = district with
                            {
                                Recovery = learning,
                                Productivity = district.Productivity * learning.SkillFactor
                            }
                        };
                    }
                    if (frontier != null && region.TechnologyAdoption?.InUse is { } installed)
                        technology += .5 * district.Residents * (installed.Industry / Math.Max(1e-8, frontier.Industry) +
                            installed.Services / Math.Max(1e-8, frontier.Services));
                }
                if (region.Infrastructure is not { } ledger) continue;
                var currency = _regionCurrencies[index];
                // Constant prices for physical work, settlement rates for cash.
                var basis = _scenario.Currencies[currency].UnitsPerDollar;
                loss += ledger.TotalLoss / basis;
                restored += ledger.TotalRestored / basis;
                if (region.Accounts?.CapitalRecovery is not { } repairs) continue;
                if (repairs.Unrestored > 0 || repairs.Restored > 0) recovering++;
                spending += repairs.SettledSpending / opening.Currencies[currency].UnitsPerDollar;
            }
            var report = away == 0 && returned == 0 && recovering == 0 ? null :
                new CivilianReconstruction(away, returned, recovering,
                    loss > 0 ? Math.Clamp(restored / loss, 0, 1) : 0, spending);
            var people = Math.Max(1, development.Observation.Population);
            if (progress.History == null && opening.Countries[i].Development is { } previous && !changed)
                priorResidents = previous.Observation.Population;
            var history = DevelopmentLedger.Close(progress.History, development.Observation, development.Ages,
                priorResidents, changed, progress.LifeExpectancy, technology / people, pupils / people, workers / people,
                affected, report);
            countries[i] = country with { Progress = progress with { Reconstruction = report, History = history } };
        }
        return world with { Countries = countries.MoveToImmutable(), Regions = regions.MoveToImmutable() };
    }
}
