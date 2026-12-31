using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class FaithAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Countries.Length != 198) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Console.WriteLine("seed,month,id,none,practice,freedom,tolerance,tension,exclusion,schools,services,grants,refugees,protest,rights,sites,aid,mediation");
        for (var month = 0; month <= months; month++)
        {
            var end = scenario.Start.AddMonths(month);
            var events = new Dictionary<(string, string), int>();
            while (world.Date < end)
            {
                world = engine.Advance(world, true);
                foreach (var e in world.Events)
                {
                    if (e.Type is not ("faith_protest" or "community_relief" or "interfaith_mediation" or "regional_incident" or "faith_asylum")) continue;
                    var key = (e.CountryId, e.Type == "regional_incident" ? e.Title : e.Type);
                    events[key] = events.GetValueOrDefault(key) + 1;
                }
            }
            foreach (var r in world.Regions)
            {
                Check(r.Id, r.Faith!.Shares);
                Scores(r.Id, r.Faith.Practice, r.Faith.Tension, r.Faith.Exclusion, r.Faith.Outreach);
            }
            foreach (var c in world.Countries)
            {
                var f = c.Faith!;
                Check(c.Id, f.Shares);
                Scores(c.Id, f.Practice, f.Freedom, f.Tolerance, f.Tension, f.Exclusion, f.SchoolInfluence, f.Services);
                var none = f.Shares[Beliefs.None];
                int Count(string key) => events.GetValueOrDefault((c.Id, key));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{seed},{month},{c.Id},{none:F8},{f.Practice:F3},{f.Freedom:F3},{f.Tolerance:F3},{f.Tension:F3},{f.Exclusion:F3},{f.SchoolInfluence:F3},{f.Services:F3},{f.Grants:F6},{f.Refugees},{Count("faith_protest")},{Count("Religious minority rights")},{Count("Access to holy sites")},{Count("community_relief")},{Count("interfaith_mediation")}"));
            }
            Console.Error.WriteLine($"{seed} {month} {world.Date:yyyy-MM-dd} {world.Countries.Length} {world.Regions.Length}");
        }
        return 0;
    }
    private static void Check(string id, ImmutableArray<double> shares)
    {
        if (shares.Length != Beliefs.Names.Length || Math.Abs(shares.Sum() - 1) > 1e-8 ||
            shares.Any(x => !double.IsFinite(x) || x is < 0 or > 1)) throw new InvalidDataException(id);
    }
    private static void Scores(string id, params ReadOnlySpan<double> scores)
    {
        foreach (var x in scores)
            if (!double.IsFinite(x) || x is < 0 or > 100) throw new InvalidDataException(id);
    }
}
