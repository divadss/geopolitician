using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DevelopmentLedger
{
    internal const int RetainedYears = 25;

    // Compare the same set of regions on both sides of the month. When
    // administration changes, separate the closing stock that moved with
    // the boundary from all flows recorded since then.
    internal static DevelopmentHistory Close(DevelopmentHistory? history, CountryObservation observation,
        AgeStructure ages, long priorResidentsHere, bool changed, double lifeExpectancy, double technology,
        double pupils, double workers, int affected, CivilianReconstruction? recovery)
    {
        var end = observation.Published.AddDays(-1);
        var month = new DateOnly(end.Year, end.Month, 1);
        var prior = history?.Current;
        if (history != null && history.Current.Through >= end) return history;
        var contiguous = prior != null && prior.Through.AddDays(1) == month;
        var opening = contiguous ? prior!.Population : priorResidentsHere;
        var border = priorResidentsHere - opening;
        var other = observation.Population - priorResidentsHere -
            (observation.Births - observation.Deaths + observation.NetMigration);
        ImmutableArray<DevelopmentPeriod> years = history?.Years ?? [];
        if (prior != null && prior.Through.Year < end.Year)
        {
            if (years.Length >= RetainedYears) years = years.RemoveAt(0);
            years = years.Add(prior);
        }
        var ytd = contiguous && prior!.Through.Year == end.Year ? prior : null;
        return new(new(end, (ytd?.Months ?? 0) + 1, ytd?.OpeningPopulation ?? opening,
            observation.Population, ages.WorkingAge, ages.Seniors,
            (ytd?.Births ?? 0) + observation.Births, (ytd?.Deaths ?? 0) + observation.Deaths,
            (ytd?.NetMigration ?? 0) + observation.NetMigration,
            (ytd?.TerritoryChange ?? 0) + border, (ytd?.OtherChange ?? 0) + other,
            (ytd?.Turned15 ?? 0) + ages.Turned15, (ytd?.Turned65 ?? 0) + ages.Turned65,
            (ytd?.RealOutputUsd ?? 0) + observation.RealOutputUsd,
            (ytd?.ResidentMonths ?? 0) + observation.Population,
            lifeExpectancy, Math.Clamp(technology, 0, 1), pupils, workers,
            recovery?.Displaced ?? 0, (ytd?.Returned ?? 0) + (recovery?.Returned ?? 0),
            affected, (ytd?.RepairSpendingUsd ?? 0) + (recovery?.RepairSpendingUsd ?? 0),
            changed || border != 0 || ytd?.BoundaryChange == true), years);
    }
}
