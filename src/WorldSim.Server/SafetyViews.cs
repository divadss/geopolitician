using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record SafetySummary(double? RecordedPer100k, int CoveredMonths, int OpenIssues);

internal sealed record SafetyDetail(string Territory, long Population, DateOnly AsOf, SafetySummary Summary,
    IReadOnlyList<SafetyMonth> Months, IReadOnlyList<CivicIssue> Issues);

internal static class SafetyViews
{
    public static SafetySummary? Summary(SafetyState? state, long population)
    {
        if (state is null) return null;
        var months = state.Months.Length;
        // The annual rate uses the population exposed in each settled month.
        // Old snapshots may contain reports without a population.
        var average = months == 12 ? state.Months.Average(month => (double)(month.Population ?? population)) : 0;
        double? rate = average > 0
            ? state.Months.Sum(month => month.Crime.Sum(category => category.Recorded)) * 100_000.0 / average
            : null;
        return new(rate, months, state.Issues.Count(issue => issue.Status != "Resolved"));
    }

    public static SafetyDetail? Detail(SafetyState? state, long population, string territory, DateOnly date,
        SafetySummary? summary, string? regionId)
    {
        if (state is null || summary is null) return null;
        // Crime and court reports are national. Civic requests have a specific location.
        IReadOnlyList<CivicIssue> issues = state.Issues;
        if (regionId is not null)
        {
            issues = state.Issues.Where(issue => issue.RegionId == regionId).ToArray();
            summary = summary with { OpenIssues = issues.Count(issue => issue.Status != "Resolved") };
        }
        return new(territory, population, date, summary, state.Months, issues);
    }

    public static SafetyDetail? Find(WorldRunner runner, string territory, DateOnly? date)
    {
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Observe().State;
        if (run is null) return null;

        for (var index = 0; index < runner.Scenario.Countries.Length; index++)
        {
            var country = runner.Scenario.Countries[index];
            if (country.Id != territory && !country.Regions.Any(region => region.Id == territory)) continue;

            var state = run.World.Countries[index].Safety;
            var changes = DisplacementLedger.PresenceChanges(run.World.Security, run.World.Migration);
            var population = country.Regions.Sum(region => region.Population + changes.GetValueOrDefault(region.Id));
            return Detail(state, population, country.Name, run.World.Date, Summary(state, population),
                territory == country.Id ? null : territory);
        }
        return null;
    }
}
