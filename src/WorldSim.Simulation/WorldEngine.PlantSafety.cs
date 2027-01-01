using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal SecurityState SettlePlantSafety(SecurityState security, PowerSystem power, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (security.NuclearAffairs is not { } affairs) return security;
        var bans = affairs.SafetyRestrictions;
        if (bans?.Any(b => b.Until <= date) == true)
            bans = [.. bans.Value.Where(b => b.Until > date)];
        foreach (var (owner, account) in power.Countries)
        {
            if (account.Nuclear is not { Stations.Length: > 0 } sector) continue;
            foreach (var (index, site) in sector.Stations.Index())
            {
                if (site.Safety is not { } safety) continue;
                var entry = safety.History.LastOrDefault();
                if (entry == null || entry.On != date) continue;
                var source = site.Region;
                // Do not infer the attacker from the plant's location. In a mixed
                // engagement only attribute a raid if all confirmed reports agree.
                var reports = security.CivilianImpacts?.FirstOrDefault(i => i.RegionId == source)?.Reports;
                var raids = (reports ?? []).Where(r => r.On >= date.AddMonths(-1) && r.On < date &&
                    r.Source is "air" or "sea" or "missile").Select(r => r.EventId).ToHashSet();
                var actors = raids.Count == 0 ? [] : (security.StrategicHistory ?? [])
                    .Where(i => raids.Contains(i.EventId)).Select(i => i.Incident.CountryId).Distinct().ToArray();
                var damaged = entry.Kind is "damage" or "destroyed" or "accident";
                var actor = affairs.Reports?.LastOrDefault(r => r.On >= date.AddMonths(-1) && r.On < date &&
                    r.Action is { Reached: > 0 } a && a.RegionId == source)?.Action?.Actor ??
                    (damaged && actors.Length == 1 ? actors[0] :
                        entry.Kind == "occupation" || damaged && actors.Length == 0 ? entry.Controller : null);
                if (actor != null && actor != owner && bans?.Any(b => b.Country == actor) != true)
                {
                    bans = (bans ?? []).Add(new(actor, date, date.AddMonths(6)));
                    security = IntelligenceDirectorate.Respond(_scenario.Security, security, owner, actor, 8);
                    events.Add(new($"plant-restriction-{actor}-{date:yyyyMM}", "PlantRestriction", date,
                        actor, source, "Civil nuclear safety", "Nuclear service export restrictions", null));
                }
                if (entry.Kind is not ("accident" or "destroyed")) continue;
                var cause = $"civil-nuclear-{source}-{index}-{date.AddMonths(-1):yyyyMM}";
                void Expose(string region, double load, long shelter)
                {
                    if (!_regionIndex.TryGetValue(region, out var index)) return;
                    var country = security.SovereignAt(region, date) ?? _scenario.Countries[_regionCountries[index]].Id;
                    var population = _regions[index].Population;
                    var exclusion = .12 * Math.Max(0, load - .35);
                    var target = Math.Max(shelter, (long)(population * Math.Max(exclusion, .015 * load)));
                    affairs = NuclearAftermath.Spill(affairs, region, country, cause, date,
                        new(date, source, load, .75 * load, exclusion, target));
                }
                Expose(source, entry.Release, entry.Shelter);
                if (entry.Release == 0) continue;
                // One hop across the land adjacency graph, including international borders.
                var neighbours = new HashSet<string> { source };
                foreach (var link in _scenario.Security?.FormationNetwork?.Links ?? [])
                {
                    if (link.SeaCrossing || link.From != source && link.To != source) continue;
                    var region = link.From == source ? link.To : link.From;
                    if (neighbours.Add(region)) Expose(region, .20 * entry.Release, 0);
                }
            }
        }
        if (bans != affairs.SafetyRestrictions) affairs = affairs with { SafetyRestrictions = bans };
        return ReferenceEquals(affairs, security.NuclearAffairs) ? security : security with { NuclearAffairs = affairs };
    }
}
