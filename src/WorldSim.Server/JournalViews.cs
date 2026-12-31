using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

internal static partial class JournalViews
{
    private static Func<WorldEvent, bool> WarFilter(WorldState world, string conflicts)
    {
        var ids = conflicts.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var tests = new List<Func<WorldEvent, bool>>();
        foreach (var d in world.Security?.Disputes ?? [])
        {
            void Include(string id, DateOnly? start, DateOnly? end, IEnumerable<BattleState> battles,
                IEnumerable<string> participants)
            {
                if (!ids.Contains(id)) return;
                var places = battles.Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
                var countries = participants.Append(d.SideA).Append(d.SideB).ToHashSet(StringComparer.Ordinal);
                tests.Add(e => !(e.Date < start || e.Date > end) && (e.Id == id || e.CauseId == id ||
                    countries.Contains(e.CountryId) && (e.RegionId != null && places.Contains(e.RegionId) ||
                    e.PartnerCountryId != null && countries.Contains(e.PartnerCountryId)) && MilitaryReport(e.Type)));
            }

            // Resolve membership from the displayed checkpoint, including previous wars between the same sides.
            if (ids.Contains(d.ActiveWarId ?? d.Id))
                Include(d.ActiveWarId ?? d.Id, d.WarSince, d.PeaceOn, d.Battles,
                    SecurityViews.Participants(d.Chronicle, d.Campaign, d.Battles, d.Members().Where(p => p.On <= world.Date)));
            foreach (var p in d.EarlierWars ?? [])
                if (ids.Contains(p.Id))
                    Include(p.Id, p.BeganOn, p.EndedOn, p.Battles,
                        SecurityViews.Participants(p.Chronicle, p.Campaign, p.Battles,
                            WarCoalition.Members(p.Partners, p.Councils).Where(m => m.On <= world.Date)));
        }
        return e => tests.Any(test => test(e));
    }

    private static readonly string[] MilitaryTopics = ["war", "military", "front", "army", "battle", "occupation",
        "peace", "strike", "bombard", "naval", "siege", "invasion", "air_raid", "armistice", "ceasefire", "missile"];

    private static bool MilitaryReport(string type) =>
        MilitaryTopics.Any(topic => type.Contains(topic, StringComparison.Ordinal));

    public static IResult Read(string id, Worlds worlds, string country, string? partner, DateOnly? date,
        DateOnly? through, int? days, bool? local, int? page, bool? fullHistory,
        string? watched = null, bool? major = null, string? conflicts = null, string? extra = null,
        bool? milestones = null, DateOnly? since = null, bool? abroad = null, string? topic = null,
        string? section = null, bool? newest = null)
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
        var peers = (extra ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        if (peers.Length > 3 || peers.Any(k => !Known(k) || k == partner || k == country) ||
            since > end || topic?.Length > 120 || section?.Length > 60) return Results.BadRequest();
        var members = unions.FirstOrDefault(f => f.Id == country)?.Members ?? [country];
        var start = DateOnly.FromDayNumber(Math.Max(runner.Scenario.Start.DayNumber, end.DayNumber - (days ?? 7) + 1));
        if (since is { } first)
            start = DateOnly.FromDayNumber(Math.Max(Math.Max(first.DayNumber, runner.Scenario.Start.DayNumber), end.DayNumber - 365));
        // Filter before grouping and paging so sparse matches remain discoverable in long editions.
        IReadOnlyCollection<string>? selected = local == true ? members : null;
        if (watched != null)
        {
            var ids = watched.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            selected = world.Countries.Where(c => ids.Contains(c.Id)).Select(c => c.Id)
                .Concat(unions.Where(u => ids.Contains(u.Id)).SelectMany(u => u.Members)).Distinct().ToArray();
        }
        var wars = conflicts == null ? null : WarFilter(world, conflicts);
        var entries = runner.Edition(start, end, world.Revision, selected)
            .Where(e => (topic == null || e.Type == topic) && (abroad != true ||
                (!members.Contains(e.CountryId) && (e.PartnerCountryId == null || !members.Contains(e.PartnerCountryId)))))
            .Where(e => (major != true || Priority(e) >= 3) && (wars == null || wars(e)));
        var ordered = newest == true
            ? entries.OrderByDescending(e => e.Date).ThenByDescending(Significance)
            : entries.OrderByDescending(Significance).ThenByDescending(e => e.Date);
        var news = ordered.ThenBy(e => e.Id, StringComparer.Ordinal).ToArray();
        var digest = Group(news);
        // Keep the entire edition's section counts available when switching
        // sections. Filter complete stories, including related migration reports.
        var stories = section == null ? digest : digest.Where(g => Section(g[0]) == section).ToArray();
        var reports = section == null ? news : stories.SelectMany(g => g);
        const int pageSize = 25;
        return Results.Ok(new
        {
            world.Date,
            Opening = runner.Scenario.Start,
            From = start,
            Through = end,
            Total = stories.Length,
            Reports = section == null ? news.Length : stories.Sum(g => g.Length),
            PageSize = pageSize,
            Countries = reports.Select(e => e.CountryId).Distinct().Count(),
            Sections = digest.GroupBy(g => Section(g.First())).OrderByDescending(g => g.Count())
                .Select(g => new { Name = g.Key, Count = g.Count(), Lead = WorldViews.DescribeEvent(runner.Scenario, g.First().First()) }),
            Items = stories.Skip((page ?? 0) * pageSize).Take(pageSize).Select(g => Describe(runner.Scenario, g)),
            Peers = peers.Select(Profile),
            Milestones = milestones == true ? runner.Edition(
                    fullHistory == true || world.Date.Year < 51 ? runner.Scenario.Start :
                        DateOnly.FromDayNumber(Math.Max(runner.Scenario.Start.DayNumber, world.Date.AddYears(-50).DayNumber)),
                    world.Date, world.Revision, members)
                .Where(e => e.Type is "war_opened" or "war_renewed" or "war_declared" or "war_started" or
                    "peace_agreement" or "peace_signed" or "war_entry" or "war_withdrawal" or "separate_armistice" ||
                    GovernmentNews(e.Type) >= 4 || e.Type is "cabinet_formed" or "executive_inauguration")
                .Select(e => WorldViews.DescribeEvent(runner.Scenario, e)) : null,
            Primary = Profile(country),
            Comparison = partner == null ? null : Profile(partner)
        });

        object Profile(string key)
        {
            if (unions.FirstOrDefault(f => f.Id == key) is { } federation)
            {
                // Membership is fixed at ratification. Never project it into the pre-union series.
                var since = FiscalIndicators.ComparableSince(world, federation.Members, federation.Since);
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
                        Relations = DiplomaticViews.Summary(s, world.Date),
                        Talks = s.Talks is { Confidential: false } talks && talks.Updated <= world.Date
                            ? talks with { Terms = null, Review = null } : null,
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
            Annual = filtered.GroupBy(Section).OrderByDescending(group => group.Count())
                .Select(group => WorldViews.DescribeEvent(runner.Scenario,
                    group.OrderByDescending(Significance).ThenBy(e => e.Id, StringComparer.Ordinal).First())),
            Highlights = leads.Select(e => WorldViews.DescribeEvent(runner.Scenario, e)),
            Items = filtered.Skip((page ?? 0) * size).Take(size).Select(e => WorldViews.DescribeEvent(runner.Scenario, e))
        });
    }

}
