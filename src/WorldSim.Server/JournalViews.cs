using WorldSim.Core;

namespace WorldSim.Server;

internal static class JournalViews
{
    public static IResult Read(string id, Worlds worlds, string country, string? partner, DateOnly? date,
        DateOnly? through, int? days, bool? local, int? page, bool? fullHistory)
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
            Sections = news.GroupBy(Section).OrderByDescending(g => g.Count())
                .Select(g => new { Name = g.Key, Count = g.Count(), Lead = WorldViews.DescribeEvent(runner.Scenario, g.First()) }),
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
                History = runner.Observations(state.Id, world.Date, fullHistory == true),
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
                    d.Health,
                    Society = state.Society is not { } s ? null : new
                    {
                        s.Published,
                        s.Strata,
                        s.Administration,
                        s.LivingStandard,
                        s.HouseholdConfidence,
                        s.BusinessConfidence,
                        s.LocalBudget,
                        s.Urban,
                        s.WaterStress,
                        s.Pollution,
                        s.Resources,
                        s.GenerationShift,
                        s.Mobility,
                        s.Priority,
                        s.Reason,
                        s.DecisionId,
                        s.Relations,
                        s.Talks,
                        Forums = (world.Forums ?? []).Where(f => f.Members.Contains(state.Id)),
                        Currency = runner.Scenario.At(world).Countries.First(c => c.Id == state.Id).CurrencyId
                    }
                }
            };
        }
    }

    public static IResult Causes(string id, Worlds worlds, string eventId, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        if (date.HasValue && !runner.Checkpoints().Contains(date.Value)) return Results.NotFound();
        var limit = date ?? runner.Current.World.Date;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<EventView> links = [];
        string? key = eventId;
        while (key != null && links.Count < 32 && seen.Add(key) && runner.Event(key) is { } item && item.Date <= limit)
        {
            links.Add(WorldViews.DescribeEvent(runner.Scenario, item));
            key = item.CauseId;
            limit = item.Date;
        }
        if (links.Count == 0) return Results.NotFound();
        links.Reverse();
        return Results.Ok(new { Links = links, Complete = key == null });
    }

    public static IResult Chronicle(string id, Worlds worlds, int year, DateOnly? date, string? country, string? section, int? page)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        if (date.HasValue && !runner.Checkpoints().Contains(date.Value)) return Results.NotFound();
        var ceiling = date ?? runner.Current.World.Date;
        if (year < runner.Scenario.Start.Year || year > ceiling.Year || page is < 0 or > 10000) return Results.BadRequest();
        if (country != null && !(date.HasValue ? runner.Checkpoint(date.Value)! : runner.Current).World.Countries.Any(c => c.Id == country)) return Results.NotFound();
        var from = new DateOnly(year, 1, 1);
        var end = year == ceiling.Year ? ceiling : new DateOnly(year, 12, 31);
        var events = runner.Edition(from, end).Where(e => (country == null || country == e.CountryId ||
            country == e.PartnerCountryId) && Significance(e) > 0).ToArray();
        var filtered = events.Where(e => section == null || Section(e) == section).ToArray();
        var leads = filtered.GroupBy(e => e.Date.Month).OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(Significance).ThenBy(e => e.Id, StringComparer.Ordinal).First());
        const int size = 40;
        return Results.Ok(new
        {
            From = from,
            Through = end,
            Total = filtered.Length,
            PageSize = size,
            Sections = events.GroupBy(Section).Select(g => new { Name = g.Key, Count = g.Count() }).OrderBy(x => x.Name),
            Highlights = leads.Select(e => WorldViews.DescribeEvent(runner.Scenario, e)),
            Items = filtered.Skip((page ?? 0) * size).Take(size).Select(e => WorldViews.DescribeEvent(runner.Scenario, e))
        });
    }

    private static string Section(WorldEvent e) => e.Type switch
    {
        "territorial_cession_effective" or "cooperation_forum" or "negotiation" or "strategic_interest" or "tariff_dispute" => "Diplomacy",
        "technology_milestone" => "Technology",
        "constitutional_change" or "national_priority" or "cabinet_review" or "political_change" or "cabinet_formed" => "Government",
        "supply_chain" or "business_cycle" or "funding_squeeze" or "debt_distress" or "currency_float"
            or "financial_stress" or "fund_program" => "Economy",
        _ when e.Type.Contains("election", StringComparison.Ordinal) || e.Type.Contains("reform", StringComparison.Ordinal) => "Government",
        _ when e.Type.Contains("war_", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) => "International",
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => "Society",
        _ => "Other"
    };

    private static int Significance(WorldEvent e) => e.Type switch
    {
        "debt_distress" or "financial_stress" or "currency_float" => 5,
        "living_costs_confidence_crisis" or "technology_milestone" or "political_change" => 4,
        "cabinet_formed" or "cooperation_forum" or "fund_program" or "funding_squeeze" => 3,
        "constitutional_change" or "territorial_cession_effective" => 5,
        "tariff_dispute" => 4,
        "business_cycle" or "player_intervention" => 2,
        "national_priority" or "negotiation" => 1,
        _ when e.Type.Contains("reform", StringComparison.Ordinal) => 2,
        _ when e.Type.Contains("election", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) ||
            e.Type.Contains("war_", StringComparison.Ordinal) => 3,
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => 2,
        "cabinet_review" or "strategic_interest" or "supply_chain" => 1,
        _ => 0
    };
}
