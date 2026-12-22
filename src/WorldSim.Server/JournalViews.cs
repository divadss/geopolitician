using WorldSim.Application;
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
        var unions = world.Constitution?.Federations ?? [];
        bool Known(string key) => world.Countries.Any(c => c.Id == key) || unions.Any(f => f.Id == key);
        if (!Known(country) || partner != null && !Known(partner)) return Results.NotFound();
        var members = unions.FirstOrDefault(f => f.Id == country)?.Members ?? [country];
        var start = DateOnly.FromDayNumber(Math.Max(runner.Scenario.Start.DayNumber, end.DayNumber - (days ?? 7) + 1));
        var news = runner.Edition(start, end, world.Revision, local == true ? members : null)
            .OrderByDescending(Significance).ThenByDescending(e => e.Date).ThenBy(e => e.Id, StringComparer.Ordinal).ToArray();
        var digest = Group(news);
        const int pageSize = 25;
        return Results.Ok(new
        {
            world.Date,
            Opening = runner.Scenario.Start,
            From = start,
            Through = end,
            Total = digest.Length,
            Reports = news.Length,
            PageSize = pageSize,
            Countries = news.Select(e => e.CountryId).Distinct().Count(),
            Sections = digest.GroupBy(g => Section(g.First())).OrderByDescending(g => g.Count())
                .Select(g => new { Name = g.Key, Count = g.Count(), Lead = WorldViews.DescribeEvent(runner.Scenario, g.First().First()) }),
            Items = digest.Skip((page ?? 0) * pageSize).Take(pageSize).Select(g => Describe(runner.Scenario, g)),
            Primary = Profile(country),
            Comparison = partner == null ? null : Profile(partner)
        });

        object Profile(string key)
        {
            if (unions.FirstOrDefault(f => f.Id == key) is { } federation)
            {
                // Membership is fixed at ratification. Never project it into the pre-union series.
                var since = RankingViews.ComparableSince(world, federation.Members, federation.Since);
                var observations = federation.Members
                    .SelectMany(m => runner.Observations(m, world.Date, fullHistory == true))
                    .Where(o => o.Published > since)
                    .GroupBy(o => o.Published).Where(g => g.Count() == federation.Members.Length)
                    .OrderBy(g => g.Key);
                return new
                {
                    federation.Id,
                    federation.Name,
                    History = observations.Select(g => new
                    {
                        Published = g.Key,
                        Population = g.Sum(o => o.Population),
                        RealOutputUsd = g.Sum(o => o.RealOutputUsd),
                        NominalOutputUsd = g.Sum(o => o.NominalOutputUsd),
                        DebtUsd = g.Sum(o => o.DebtUsd),
                        Births = g.Sum(o => o.Births),
                        Deaths = g.Sum(o => o.Deaths),
                        NetMigration = g.Sum(o => o.NetMigration)
                    })
                };
            }
            var state = world.Countries.First(c => c.Id == key);
            var currency = runner.Scenario.At(world).Countries.First(c => c.Id == state.Id).CurrencyId;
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
                        s.ReefHealth,
                        s.Civic,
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
                        Currency = IslandEconomy.Issuer(currency) ?? currency
                    }
                }
            };
        }
    }

    // Keep originals available for map navigation, traces and raw exports.
    // Group before pagination so no country-month is split across pages.
    private static WorldEvent[][] Group(IEnumerable<WorldEvent> events) =>
        events.GroupBy(GroupKey).Select(g => g.ToArray()).ToArray();

    private static string GroupKey(WorldEvent e)
    {
        if (e.Type is "residential_migration" or "political_migration")
            return $"migration/{e.CountryId}/{e.Date:yyyyMM}";
        if (e.Type is "war_entry" or "negotiation" && e.Id.Contains("/talks/", StringComparison.Ordinal))
        {
            var talk = e.Type == "war_entry" ? e.CauseId ?? e.Id : e.Id;
            return "talks/" + talk[..talk.LastIndexOf('/')];
        }
        if (e.Type is "foreign_response" or "allied_refusal" && e.CauseId?.Contains("/council/", StringComparison.Ordinal) == true)
            return "council/" + e.CauseId;
        if (e.Type is "coalition_joined" or "coalition_left" && e.Id.EndsWith("-" + e.CountryId, StringComparison.Ordinal))
            return "roster/" + e.Id[..^(1 + e.CountryId.Length)];
        return "event/" + e.Id;
    }

    private static EventView Describe(Scenario scenario, WorldEvent[] reports)
    {
        var lead = WorldViews.DescribeEvent(scenario, reports[0]);
        if (reports.Length == 1) return lead;
        return lead with
        {
            Reports = [.. reports.Select(r => WorldViews.DescribeEvent(scenario, r))],
            Title = lead.Type switch
            {
                "war_entry" or "negotiation" => "Coalition negotiations and entries",
                "foreign_response" or "allied_refusal" => "Allied responses",
                "coalition_joined" or "coalition_left" => "Regional participation changes",
                _ => "Monthly migration reports"
            },
            Explanation = $"{reports.Length} · {lead.CountryId}",
            RegionId = null,
            CauseId = null
        };
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldState, EventView[]> Feeds = new();

    private static IOrderedEnumerable<WorldEvent> HeadlineOrder(IEnumerable<WorldEvent> items) =>
        items.OrderByDescending(e => e.Date).ThenByDescending(Significance).ThenByDescending(e => e.Id, StringComparer.Ordinal);

    // A monthly settlement can still be the oldest day of the 50 recent
    // reports for several ticks. Keep just one edition per runner. Cache raw
    // events so titles and country names are resolved against the viewed date.
    private sealed class CutoffEdition
    {
        private readonly Lock _gate = new();
        private (Guid Branch, DateOnly Day, long Version)? _key;
        private WorldEvent[] _reports = [];

        public WorldEvent[] Read(WorldRunner runner, DateOnly day, long revision)
        {
            var key = (runner.Current.BranchId, day, runner.EventDayVersion(day, revision));
            lock (_gate)
            {
                if (_key == key) return _reports;
                var edition = runner.Edition(day, day, revision);
                // Beyond the first 50 groups only reports that can join a
                // newer group matter. Individual event IDs are branch-unique.
                _reports = [.. HeadlineOrder(edition).GroupBy(GroupKey)
                    .Where((g, i) => i < 50 || !g.Key.StartsWith("event/", StringComparison.Ordinal))
                    .SelectMany(g => g)];
                _key = key;
                return _reports;
            }
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldRunner, CutoffEdition> Cutoffs = new();

    public static EventView[] Recent(WorldRunner runner, Scenario scenario, WorldState world) =>
        Feeds.GetValue(world, _ =>
        {
            var items = runner.Events(world.Date, world.Revision);
            if (scenario.Id != "world-2000") return [.. items.Select(e => WorldViews.DescribeEvent(scenario, e))];
            // Complete the oldest day before choosing the headlines. Otherwise an
            // alphabetical SQL limit can hide major news during a monthly settlement.
            IEnumerable<WorldEvent> source = HeadlineOrder(items);
            if (items.Count == 50)
            {
                var cutoff = items[^1].Date;
                var oldest = Cutoffs.GetOrCreateValue(runner).Read(runner, cutoff, world.Revision);
                source = HeadlineOrder(items.Where(e => e.Date > cutoff)).Concat(oldest);
            }
            return [.. Group(source).Take(50).Select(g => Describe(scenario, g))];
        });

    public static IResult Causes(string id, Worlds worlds, string eventId, DateOnly? date)
    {
        if (worlds.Find(id) is not { } runner) return Results.NotFound();
        var snapshot = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (snapshot == null) return Results.NotFound();
        var limit = snapshot.World.Date;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<EventView> links = [];
        string? key = eventId;
        while (key != null && links.Count < 32 && seen.Add(key) && runner.Event(key, snapshot.World.Revision) is { } item && item.Date <= limit)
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
        var snapshot = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
        if (snapshot == null) return Results.NotFound();
        var ceiling = snapshot.World.Date;
        if (year < runner.Scenario.Start.Year || year > ceiling.Year || page is < 0 or > 10000) return Results.BadRequest();
        if (country != null && !snapshot.World.Countries.Any(c => c.Id == country)) return Results.NotFound();
        var from = new DateOnly(year, 1, 1);
        var end = year == ceiling.Year ? ceiling : new DateOnly(year, 12, 31);
        var events = runner.Edition(from, end, snapshot.World.Revision, country == null ? null : [country])
            .Where(e => Significance(e) > 0).ToArray();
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
        "opinion_crisis" or "opinion_crisis_closed" or "territorial_cession_effective" or "cooperation_forum" or "negotiation" or "strategic_interest" or "tariff_dispute" => "Diplomacy",
        "air_raid" or "civil_damage_air" or "civil_damage_sea" or "strategic_crisis_report"
            or "intercontinental_missile_intercepted" or "intercontinental_missile_impact"
            or "fictional_nuclear_use" or "fictional_bombardment" or "nuclear_economic_shock"
            or "nuclear_crisis_report" or "nuclear_use" or "collective_defense" or "overseas_arrival" or "campaign_joined"
            or "overseas_contact" or "offshore_contact" or "intelligence_warning" => "International",
        "coalition_consultation" or "defense_requested" or "separate_armistice" or "defense_council" or "foreign_response" or "allied_refusal" or "defense_founded" or "defense_membership"
            or "defense_dissolved" => "Diplomacy",
        "civil_conflict_phase" or "civil_transfer" => "Government",
        "technology_milestone" => "Technology",
        "constitutional_change" or "national_priority" or "cabinet_review" or "political_change" or "cabinet_formed" => "Government",
        "supply_chain" or "business_cycle" or "funding_squeeze" or "debt_distress" or "currency_float"
            or "financial_stress" or "fund_program" => "Economy",
        _ when e.Type.Contains("election", StringComparison.Ordinal) || e.Type.Contains("reform", StringComparison.Ordinal) => "Government",
        _ when e.Type.Contains("war_", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) => "International",
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => "Society",
        _ => "Other"
    };

    internal static int Priority(WorldEvent e) => Significance(e) switch
    {
        >= 5 => 4,
        4 => 3,
        3 or 2 => 2,
        _ => e.RegionId != null ? 1 : 0
    };

    private static int Significance(WorldEvent e) => e.Type switch
    {
        "war_opened" or "war_renewed" or "war_declared" or "war_started" or "peace_agreement" or "peace_signed" or "state_collapse" => 6,
        "nuclear_crisis_report" or "nuclear_use" or "fictional_nuclear_use" or "strategic_crisis_report" => 6,
        "air_raid" or "civil_damage_air" or "civil_damage_sea" or "fictional_bombardment"
            or "intercontinental_missile_intercepted" or "intercontinental_missile_impact" or "nuclear_economic_shock" => 4,
        "collective_defense" or "defense_founded" or "defense_dissolved" or "campaign_joined" or "overseas_contact" => 5,
        "civil_transfer" => 6,
        "civil_conflict_phase" or "war_entry" or "war_withdrawal" or "separate_armistice" or "defense_requested" => 4,
        "allied_refusal" or "defense_membership" or "defense_council" => 4,
        "debt_distress" or "financial_stress" or "currency_float" => 5,
        "living_costs_confidence_crisis" or "technology_milestone" or "political_change" => 4,
        "cabinet_formed" or "cooperation_forum" or "fund_program" or "funding_squeeze" => 3,
        "constitutional_change" or "territorial_cession_effective" => 5,
        "tariff_dispute" or "opinion_crisis" => 4,
        "opinion_crisis_closed" => 3,
        "business_cycle" or "player_intervention" or "intelligence_warning" => 2,
        "national_priority" or "negotiation" or "coalition_consultation" => 1,
        _ when e.Type.Contains("reform", StringComparison.Ordinal) => 2,
        _ when e.Type.Contains("election", StringComparison.Ordinal) || e.Type.Contains("peace", StringComparison.Ordinal) ||
            e.Type.Contains("war_", StringComparison.Ordinal) => 3,
        _ when e.Type.StartsWith("random_", StringComparison.Ordinal) || e.Type.StartsWith("living_costs_", StringComparison.Ordinal) => 2,
        "cabinet_review" or "strategic_interest" or "supply_chain" => 1,
        _ => 0
    };
}
