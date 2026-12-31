using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class CommunityAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Countries.Length != 198) throw new InvalidDataException("Expected full world");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var initialPopulation = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.Sum(r => r.Population));
        var opening = world.Countries.ToDictionary(c => c.Id, c => c.Communities!);
        Console.WriteLine("seed,month,id,primary,native,nation,affiliation,fr,en,integration,barrier,exclusion,grievance,voice,party,incident,population,arrivals,returns,origin,originCount,labels");
        for (var month = 0; month <= months; month++)
        {
            var end = scenario.Start.AddMonths(month);
            var incidents = new Dictionary<string, int>();
            while (world.Date < end)
            {
                world = engine.Advance(world, true);
                foreach (var e in world.Events)
                    if (e.Type == "regional_incident" && e.Title == "Práva národnostních menšin")
                        incidents[e.CountryId] = incidents.GetValueOrDefault(e.CountryId) + 1;
            }
            foreach (var r in world.Regions)
            {
                var d = r.Communities!;
                Check(r.Id, d.Native, d.Nationalities, d.Learned, d.Integration, d.Autonomy, d.Barrier,
                    d.Exclusion, d.Grievance, d.Arrivals * 100);
            }
            var incoming = (world.Migration?.Flows ?? []).Where(x => x.Moved > 0 && x.FromCountryId != x.ToCountryId)
                .ToLookup(x => x.ToCountryId);
            foreach (var c in world.Countries)
            {
                var f = c.Communities!;
                var arrivals = incoming[c.Id].Sum(x => (long)x.Moved);
                var source = incoming[c.Id].GroupBy(x => x.FromCountryId)
                    .Select(g => new { Name = g.Key, Count = g.Sum(x => (long)x.Moved) }).MaxBy(g => g.Count);
                var returns = c.Progress?.Diaspora.Sum(x => x.Returned) ?? 0;
                Check(c.Id, f.Native, f.Nationalities, f.Learned, f.Integration, f.Autonomy, f.Barrier,
                    f.Exclusion, f.Grievance, f.DiasporaVoice);
                var first = opening.GetValueOrDefault(c.Id, f);
                var primary = first.Native.Leading().Name;
                var nation = first.Nationalities.Leading().Name;
                var party = c.Politics?.Parties.Count(p => p.Organization?.Origin == "Minority") ?? 0;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{seed},{month},{c.Id},{primary},{f.Native.Share(primary):F8},{nation},{f.Nationalities.Share(nation):F8},{f.Native.Share("francouzština"):F8},{f.Native.Share("angličtina"):F8},{f.Integration:F3},{f.Barrier:F3},{f.Exclusion:F3},{f.Grievance:F3},{f.DiasporaVoice:F3},{party},{incidents.GetValueOrDefault(c.Id)},{c.Development?.Observation.Population ?? initialPopulation.GetValueOrDefault(c.Id)},{arrivals},{returns},{source?.Name},{source?.Count ?? 0},{f.Nationalities.Length}"));
            }
            Console.Error.WriteLine($"{seed} {month} {world.Date:yyyy-MM-dd} {world.Countries.Length} {world.Regions.Length}");
        }
        return 0;
    }
    private static void Check(string id, ImmutableArray<GroupShare> native, ImmutableArray<GroupShare> nations,
        ImmutableArray<GroupShare> learned, params ReadOnlySpan<double> scores)
    {
        static bool Invalid(ImmutableArray<GroupShare> rows) => Math.Abs(rows.Sum(x => x.Share) - 1) > 1e-8 ||
            rows.Any(x => !double.IsFinite(x.Share) || x.Share is < 0 or > 1);
        if (Invalid(native) || Invalid(nations) || learned.Any(x => !double.IsFinite(x.Share) ||
            x.Share < 0 || native.Share(x.Name) + x.Share > 1.00000001)) throw new InvalidDataException(id);
        foreach (var x in scores)
            if (!double.IsFinite(x) || x < -1e-8 || x > 100.00000001) throw new InvalidDataException(id);
    }
}
