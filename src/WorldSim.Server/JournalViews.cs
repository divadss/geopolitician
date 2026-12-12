using WorldSim.Core;

namespace WorldSim.Server;

internal static class JournalViews
{
    public static IResult Read(string id, Worlds worlds, string country, string? partner, DateOnly? date,
        DateOnly? through, int? days, bool? local, int? page)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (run is null) return Results.NotFound();
        var world = run.World;
        var end = through ?? world.Date;
        if (end > world.Date || end < runner.Scenario.Start || days is not (null or 1 or 7 or 31) || page is < 0 or > 10000)
            return Results.BadRequest();
        var first = world.Countries.FirstOrDefault(c => c.Id == country);
        var second = world.Countries.FirstOrDefault(c => c.Id == partner);
        if (first is null || partner is not null && second is null) return Results.NotFound();
        var start = DateOnly.FromDayNumber(Math.Max(runner.Scenario.Start.DayNumber, end.DayNumber - (days ?? 7) + 1));
        var news = runner.Edition(start, end).Where(e => local != true || e.CountryId == country || e.PartnerCountryId == country)
            .OrderByDescending(Significance).ThenByDescending(e => e.Date).ThenBy(e => e.Id, StringComparer.Ordinal).ToArray();
        const int pageSize = 25;
        return Results.Ok(new
        {
            world.Date,
            Opening = runner.Scenario.Start,
            From = start,
            Through = end,
            Total = news.Length,
            PageSize = pageSize,
            Countries = news.Select(e => e.CountryId).Distinct().Count(),
            Items = news.Skip((page ?? 0) * pageSize).Take(pageSize).Select(e => WorldViews.DescribeEvent(runner.Scenario, e)),
            Primary = Profile(first),
            Comparison = second is null ? null : Profile(second)
        });

        object Profile(CountryState state)
        {
            // No internal scoring, growth multipliers or undisclosed decisions in the observer view.
            var d = state.Development;
            return new
            {
                state.Id,
                History = runner.Observations(state.Id, world.Date),
                Report = d is null ? null : new
                {
                    d.Ages.Children,
                    d.Ages.WorkingAge,
                    d.Ages.Seniors,
                    d.Policy.Priority,
                    d.Policy.Reason,
                    d.Policy.Since,
                    d.Pressure,
                    d.Interest,
                    d.InputCoverage,
                    d.InputReserve,
                    d.Milestones,
                    d.InvestmentShare,
                    d.Education,
                    d.Health
                }
            };
        }
    }

    private static int Significance(WorldEvent e) => e.Type switch
    {
        "living_costs_confidence_crisis" or "technology_milestone" => 4,
        _ when e.Type.Contains("election", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) ||
            e.Type.Contains("war_", StringComparison.Ordinal) => 3,
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => 2,
        "cabinet_review" or "strategic_interest" or "supply_chain" => 1,
        _ => 0
    };
}
