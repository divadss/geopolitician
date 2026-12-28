using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Topology is shared by every monthly review of the same scenario. Ownership
// is rebuilt with the scenario on succession. Occupation is resolved live.
internal sealed class ConflictConnections
{
    private readonly IReadOnlyDictionary<string, string> _home;
    private readonly Dictionary<string, string[]> _adjacent;

    internal ConflictConnections(Scenario scenario)
    {
        _home = ArmyFormations.RegionOwners(scenario);
        _adjacent = (scenario.Security?.FormationNetwork?.Links ?? [])
            .Where(x => !x.FleetOnly && !x.SeaCrossing)
            .SelectMany(x => new[] { (x.From, x.To), (x.To, x.From) })
            .GroupBy(x => x.Item1, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Item2).Distinct().Order(StringComparer.Ordinal).ToArray());
    }

    internal string[] Neighbors(string region) => _adjacent.GetValueOrDefault(region) ?? [];
    internal string? Home(string region) => _home.GetValueOrDefault(region);

    private sealed class Connection
    {
        public readonly List<string> Countries = [];
        public readonly List<string> Suppliers = [];
        public string? First, Second;
    }

    internal ConflictNetwork Review(SecurityState security, DateOnly date, ImmutableArray<WorldEvent>.Builder? events = null)
    {
        var old = security.Network;
        var wars = security.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null)
            .OrderBy(w => w.Id, StringComparer.Ordinal).ToArray();
        if (wars.Length == 0) return new(date, [], [], [], old?.Conferences ?? []);
        var episodes = wars.Select(w => new WarEpisode(w.Id, w.WarSince!.Value)).ToArray();
        var links = new Dictionary<(int Left, int Right), Connection>();
        var personnel = new Dictionary<string, List<int>>();
        var sponsors = new Dictionary<string, List<int>>();
        var sectors = new Dictionary<string, List<int>>();
        var exposure = new Dictionary<(WarEpisode War, string Country), FrontierExposure>();
        var previous = old?.Exposures.ToDictionary(e => (e.War, e.Country));
        // A newly opened war or a weekly front review must not compound a
        // full month's pressure on every refresh of the same situation.
        var inertia = old == null ? 0 : Math.Pow(.28, Math.Max(0, date.DayNumber - old.Reviewed.DayNumber) / 30d);
        var missions = (security.WarRelations?.Missions ?? []).Where(m => m.Departure <= date && m.Release > date)
            .ToLookup(m => m.War);
        var controllers = ArmyFormations.Controllers(security);
        for (var i = 0; i < wars.Length; i++)
        {
            var w = wars[i];
            foreach (var id in w.Members().Where(p => p.On <= date).Select(p => p.CountryId)
                .Append(w.SideA).Append(w.SideB).Distinct())
                Include(personnel, id, i);
            foreach (var id in missions[w.ActiveWarId ?? w.Id].Select(m => m.Donor).Distinct())
                Include(sponsors, id, i);
            foreach (var b in w.Battles)
                if (b.ClosedOn == null && b.OpenedOn <= date)
                    Include(sectors, b.RegionId, i);
        }
        // Inverted lists avoid comparing the much larger set of dormant
        // disputes. Shared suppliers alone confer neither a vote nor a mandate.
        Connect(personnel, false);
        Connect(sponsors, true);
        for (var i = 0; i < wars.Length; i++)
        {
            var w = wars[i];
            var actor = w.Initiator ?? w.SideA;
            foreach (var battle in w.Battles)
            {
                if (battle.ClosedOn != null || battle.OpenedOn > date) continue;
                var origin = battle.RegionId;
                Touch(i, origin, origin);
                if (!_adjacent.TryGetValue(origin, out var neighbors)) continue;
                foreach (var other in neighbors)
                {
                    Touch(i, origin, other);
                    if (battle.Suspended || battle.CeasefireUntil > date || WarStrategyCalendar.Paused(w)) continue;
                    var host = controllers.GetValueOrDefault(other) ?? _home.GetValueOrDefault(other);
                    if (host == null || w.Involves(host, date)) continue;
                    var key = (episodes[i], host);
                    var prior = previous?.GetValueOrDefault(key);
                    var count = 0;
                    foreach (var incident in security.WarRelations?.Incidents ?? [])
                        if (incident.Country == host && incident.Belligerent == actor && incident.Applies(w, date) &&
                            (incident.Across == null || incident.Across == origin) &&
                            (incident.Region == null || incident.Region == other))
                            count += incident.Count;
                    var intensity = Math.Clamp(battle.Line?.Intensity ?? (battle.ActiveDays > 0 ? .35 : 0), 0, 1);
                    if (intensity <= 0 && count == 0) continue;
                    var current = 19 * intensity + 14 * Math.Min(4, count);
                    var risk = prior == null ? current : Math.Max(current,
                        prior.Pressure * inertia + current / .72 * (1 - inertia));
                    risk = Math.Min(100, risk);
                    if (exposure.TryGetValue(key, out var known) && risk <= known.Pressure) continue;
                    exposure[key] = new(episodes[i], host, actor, other, origin, Math.Round(risk, 2), count, prior?.Since ?? date);
                }
            }
        }

        var existing = old?.Connections.ToDictionary(x => (x.First, x.Second));
        var result = ImmutableArray.CreateBuilder<ConflictConnection>(links.Count);
        foreach (var ((a, b), link) in links.OrderBy(x => x.Key))
        {
            var first = episodes[a];
            var second = episodes[b];
            var history = existing?.GetValueOrDefault((first, second));
            result.Add(new(first, second, history?.Since ?? date, [.. link.Countries.Order(StringComparer.Ordinal)],
                [.. link.Suppliers.Order(StringComparer.Ordinal)], link.First, link.Second));
        }
        foreach (var (key, current) in exposure)
        {
            if (current.Pressure < 30 || previous?.GetValueOrDefault(key)?.Pressure >= 30) continue;
            events?.Add(new($"{date:yyyyMMdd}/frontier/{current.War.Id}/{current.Country}", "frontier_pressure", date,
                current.Country, current.Region, "Fighting reaches the border", "Border incidents increased pressure for a response.",
                null, PartnerCountryId: current.Belligerent));
        }

        var agendas = ImmutableArray.CreateBuilder<ConferenceAgenda>();
        foreach (var (id, all) in personnel.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (all.Count < 2) continue;
            var shared = all.Where(i => Regular(wars[i]) && (wars[i].SideA == id || wars[i].SideB == id)).ToArray();
            if (shared.Length < 2) continue;
            var parties = shared.SelectMany(i => Signatories(wars[i], date)).Distinct().Order(StringComparer.Ordinal);
            agendas.Add(new(id, [.. shared.Select(i => episodes[i])], [.. parties]));
        }
        return new(date, result.MoveToImmutable(), [.. exposure.Values], agendas.ToImmutable(), old?.Conferences ?? []);

        void Connect(Dictionary<string, List<int>> index, bool aid)
        {
            foreach (var (id, list) in index)
                for (var a = 0; a < list.Count; a++)
                    for (var b = a + 1; b < list.Count; b++)
                    {
                        var edge = Get(list[a], list[b]);
                        (aid ? edge.Suppliers : edge.Countries).Add(id);
                    }
        }

        Connection Get(int a, int b)
        {
            if (!links.TryGetValue((a, b), out var edge)) links[(a, b)] = edge = new();
            return edge;
        }

        void Touch(int a, string origin, string other)
        {
            if (!sectors.TryGetValue(other, out var otherWars)) return;
            foreach (var b in otherWars)
            {
                if (a >= b) continue;
                var edge = Get(a, b);
                if (edge.First != null) continue;
                edge.First = origin;
                edge.Second = other;
            }
        }

        static void Include(Dictionary<string, List<int>> index, string id, int value)
        {
            if (!index.TryGetValue(id, out var list)) index[id] = list = [];
            if (list.Count == 0 || list[^1] != value) list.Add(value);
        }
    }

    internal static bool Regular(DisputeState w) => w.DomesticOpposition == null && w.SideA != w.SideB &&
        w.WarSince != null && w.PeaceOn == null && w.Surrender?.SignedOn == null && w.Battles.Any(b => b.ClosedOn == null);

    internal static IEnumerable<string> Signatories(DisputeState w, DateOnly on) =>
        w.Members().Where(p => p.On <= on && (p.JointDeclaration || p.JointPeace)).Select(p => p.CountryId)
            .Append(w.SideA).Append(w.SideB);
}
