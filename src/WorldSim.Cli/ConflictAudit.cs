using System.Globalization;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class ConflictAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length < 4 || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var end) ||
            end is < 2001 or > 9999 || args.Skip(3).Any(s => !int.TryParse(s, CultureInfo.InvariantCulture, out _)))
        {
            Console.Error.WriteLine("conflict-audit <world-2000.json> <end-year> <seed> [more-seeds...]");
            return 2;
        }
        var original = ScenarioLoader.Load(args[1]);
        if (original.Id != "world-2000") return 2;
        var relations = original.Security!.OpeningRelationships!;
        foreach (var country in original.Countries)
        {
            var rows = relations[country.Id];
            if (rows.Length != original.Countries.Length - 1 ||
                rows.DistinctBy(x => x.PartnerId).Count() != rows.Length) return 1;
            foreach (var r in rows)
            {
                var other = relations[r.PartnerId].Single(x => x.PartnerId == country.Id);
                if (r.PartnerId == country.Id || !double.IsFinite(r.TowardPartner) ||
                    Math.Abs(r.TowardPartner) > 100 || r.TowardPartner != other.FromPartner) return 1;
            }
        }
        Write(new { directions = relations.Values.Sum(x => x.Length), hostile = relations.Values.Sum(x => x.Count(r => r.TowardPartner <= -35)) });
        foreach (var seed in args.Skip(3).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).Distinct())
        {
            var scenario = original with { EventSeed = seed };
            var engine = new WorldEngine(scenario);
            var world = engine.Create();
            int domestic = 0, wars = 0, renewals = 0, expansions = 0, mandates = 0, domesticMandates = 0, incidents = 0, hybrid = 0, peace = 0;
            var contact = new HashSet<(string, DateOnly)>();
            var fronts = new HashSet<(string, DateOnly)>();
            var started = new HashSet<(string, DateOnly)>();
            while (world.Date < new DateOnly(end, 1, 1))
            {
                world = engine.Advance(world, true);
                var security = world.Security!;
                foreach (var e in world.Events)
                {
                    if (e.Type == "war_renewed") renewals++;
                    if (e.Type == "crisis_spreads") expansions++;
                    if (e.Type != "war_opened") continue;
                    if (DomainAudit.Domestic(world, e)) domestic++;
                    else wars++;
                }
                if (world.Date.Day == 1 && security.Geopolitics is { } geo)
                {
                    incidents += geo.Incidents.Count(i => i.On == world.Date);
                    hybrid += geo.Rivalries.Count(r => r.HybridMonths == 1);
                }
                foreach (var d in security.Disputes)
                {
                    if (d.WarSince is not { } since || since <= scenario.Start) continue;
                    var key = (d.Id, since);
                    if (world.Date == since)
                    {
                        if (d.DomesticOpposition == null) { mandates++; started.Add(key); }
                        else domesticMandates++;
                        Write(new
                        {
                            seed,
                            since,
                            d.Id,
                            d.Initiator,
                            d.SideA,
                            d.SideB,
                            cause = d.Politics?.Cause,
                            areas = d.Battles.Select(b => b.RegionId)
                        });
                    }
                    if (!started.Contains(key)) continue;
                    if (d.Chronicle?.FirstContact == world.Date && contact.Add(key))
                        Write(new { seed, d.Id, firstContact = world.Date, d.Chronicle.OpeningActions });
                    if (d.Battles.Any(b => b.ActiveDays > 0)) fronts.Add(key);
                    if (d.PeaceOn == world.Date)
                    {
                        peace++;
                        Write(new
                        {
                            seed,
                            ended = world.Date,
                            d.Id,
                            opened = since,
                            d.Decision,
                            contacted = contact.Contains(key),
                            ground = fronts.Contains(key),
                            treaty = d.Chronicle?.Agreement != null
                        });
                    }
                }
                if (world.Date is { Month: 1, Day: 1 })
                    Write(new
                    {
                        seed,
                        through = world.Date,
                        wars,
                        domestic,
                        renewals,
                        expansions,
                        mandates,
                        domesticMandates,
                        peace,
                        incidents,
                        hybrid,
                        contacts = contact.Count,
                        land = fronts.Count,
                        stalled = security.Disputes.Count(d => d.PeaceOn == null && d.DomesticOpposition == null &&
                            d.Chronicle is { QuietDays: > 190, FirstContact: null } && d.WarSince > scenario.Start)
                    });
            }
        }
        return 0;
    }

    private static void Write<T>(T row) => Console.WriteLine(JsonSerializer.Serialize(row));
}
