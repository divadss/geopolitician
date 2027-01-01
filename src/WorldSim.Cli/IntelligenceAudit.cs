using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Count flows at each close, before the bounded in-game histories roll over.
internal static class IntelligenceAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Security == null || scenario.Start.Day != 1)
            throw new InvalidDataException("Expected full world with security");
        var exposure = new Dictionary<string, WorldEngine.ThreatReview>();
        var engine = new WorldEngine(scenario) { ObserveThreats = x => exposure.Add(x.Country, x) };
        var world = engine.Create();
        var pending = new HashSet<string>();
        Console.WriteLine("seed,date,state,foreign,counter,guard,networks,ready,reach,exposure,hybrid,operations,failed,research,political,outages,damage,networksLost,cases,closed,days,correct,wrong,unknown,domestic,prevented,injured,fatal,war,safety,sector,expectedPlots,expectedLeaderAttempts,expectedLeaderDeaths,leaderTarget,miss,foiled,extremist");
        for (var month = 1; month <= months; month++)
        {
            exposure.Clear();
            var date = scenario.Start.AddMonths(month);
            while (world.Date < date) world = engine.Advance(world, true);
            if (world.Security?.Intelligence == null) throw new InvalidDataException("Missing services");
            var rivals = (world.Security.Geopolitics?.Rivalries ?? []).Where(r => r.HybridMonths > 0).ToLookup(r => r.Actor);
            var threats = (world.Security.Geopolitics?.Organizations ?? []).Where(g => g.Strength > 20)
                .Select(g => g.Host).ToHashSet();
            var events = world.Events.ToLookup(e => e.CountryId);
            var incidents = world.Regions.Where(r => r.ServiceDamage != null).ToDictionary(r => r.Id, r => r.ServiceDamage!);
            var active = 0;
            foreach (var c in world.Countries)
            {
                if (c.Institutions?.HasState != true) continue;
                if (c.Bureau is not { Skills: { } s } b || b.Reviewed != date)
                    throw new InvalidDataException($"Missing review {c.Id} {date:yyyy-MM-dd}");
                active++;
                var nets = b.Networks.Where(n => n.ClosedUntil == null).ToArray();
                if (b.Networks.Length > 12 || b.Networks.Select(n => n.Country).Distinct().Count() != b.Networks.Length ||
                    b.Networks.Any(n => n.Country == c.Id || n.Reach is < 0 or > 100 || n.Exposure is < 0 or > 100))
                    throw new InvalidDataException($"Invalid networks {c.Id}");
                var opened = b.Cases.Where(f => f.On == date).ToArray();
                var closed = b.Cases.Where(f => f.Closed == date).ToArray();
                foreach (var f in opened)
                    if (!pending.Add(f.Id)) throw new InvalidDataException($"Duplicate case {f.Id}");
                foreach (var f in closed)
                    if (!pending.Remove(f.Id) || f.On >= date || f.Origin == null && f.Finding != null)
                        throw new InvalidDataException($"Invalid finding {f.Id}");
                var damage = opened.Where(f => f.Region != null).Select(f => incidents[f.Region!]).ToArray();
                var reports = b.Digest.Where(n => n.On == date && n.Country != null).ToArray();
                int Count(string type) => events[c.Id].Count(e => e.Type == type);
                if (damage.Length != Count("service_outage") || damage.Any(d => d.On != date || !(d.CapitalShare is > 0 and <= .005)))
                    throw new InvalidDataException($"Outage mismatch {c.Id} {date:yyyy-MM-dd}");
                var war = world.Security.Disputes.Any(w => w.Involves(c.Id, date));
                var review = exposure.GetValueOrDefault(c.Id);
                var intercepted = b.LastOperation == date && reports.Any(n => n.Kind == "lost");
                if (b.LastOperation == date && reports.Count(n => n.Kind is not ("accord" or "inquiry")) != 1)
                    throw new InvalidDataException($"Missing operation outcome {c.Id} {date:yyyy-MM-dd}");
                object[] row = [
                    seed, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), c.Id, s.Foreign, s.Counter, s.Guard,
                    nets.Length, nets.Count(n => n.Reach >= 20), nets.Sum(n => n.Reach), nets.Sum(n => n.Exposure),
                    rivals[c.Id].Count(), b.LastOperation == date ? 1 : 0, reports.Count(n => n.Kind == "failed"),
                    reports.Count(n => n.Kind is "industry" or "technology"),
                    reports.Count(n => n.Kind is "party" or "opposition" or "election" or "disinformation" or "protest" or "coup"),
                    damage.Length, damage.Sum(d => d.CapitalShare), reports.Count(n => n.Kind == "lost"),
                    opened.Length, closed.Length, closed.Sum(f => date.DayNumber - f.On.DayNumber),
                    closed.Count(f => f.Origin != null && f.Finding == f.Origin),
                    closed.Count(f => f.Finding != null && f.Finding != f.Origin),
                    closed.Count(f => f.Finding == null && !f.Domestic), closed.Count(f => f.Domestic),
                    Count("political_prevented"), Count("political_injury"), Count("political_fatal"),
                    war ? 1 : 0, c.Safety?.SenseOfSafety ?? -1, string.Join('|', damage.Select(d => d.Sector)),
                    review.ExpectedPlots, review.ExpectedLeaderAttempts, review.ExpectedLeaderDeaths,
                    review.LeaderTarget ? 1 : 0, Count("political_miss"), intercepted ? 1 : 0,
                    threats.Contains(c.Id) ? 1 : 0
                ];
                Console.WriteLine(string.Join(',', row.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
            }
            if (active == 0 || exposure.Count == 0 || incidents.Count != events.Sum(g => g.Count(e => e.Type == "service_outage")))
                throw new InvalidDataException("Missing country or incident");
            Console.Error.WriteLine($"{seed} {month} {date:yyyy-MM-dd} states={active} pending={pending.Count}");
        }
        if (!engine.CanRestore(world)) throw new InvalidDataException("Unrestorable world");
        return 0;
    }
}
