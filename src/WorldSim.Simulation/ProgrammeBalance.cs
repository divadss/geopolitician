using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record RailCondition(string Region, double Quality, bool InProgress, double PaidUsd, double? CostUsd);

// Use the same observed values for the private desk, admissibility and the
// final review. Debt is compared with the year's enacted output reference.
public sealed record ProgrammeBalance(double? DebtRatio, double? Employment, ImmutableArray<RailCondition> Rail)
{
    public static ProgrammeBalance Read(Scenario scenario, WorldState world, CountryState country, StateFrontier frontier)
    {
        var index = ScenarioIndex.For(scenario);
        var rail = ImmutableArray.CreateBuilder<RailCondition>();
        double jobs = 0, workers = 0;
        foreach (var district in frontier.Districts)
        {
            if (district.Treasury != country.Id || index.Observation(world.Regions, district.Region) is not { } region) continue;
            if (region.Accounts?.LaborForce is > 0 and { } supply)
            {
                jobs += supply * region.Employment;
                workers += supply;
            }
            if (!district.Open || district.Administrator != country.Id ||
                region.Transport is not { RailAccess: > 0, Activity: not null } network) continue;
            var works = network.Project is { Kind: "railQuality", CompletedOn: null } project ? project : null;
            rail.Add(new(region.Id, network.RailQuality / 100, works != null, works?.SpentMillionsUsd ?? 0, works?.CostMillionsUsd));
        }
        var annual = country.PublicAccounts?.Law.ReferenceOutput;
        return new(annual > 0 ? country.Debt / annual : null, workers > 0 ? jobs / workers : null, rail.ToImmutable());
    }

    internal double? Value(string metric, string? region) => metric switch
    {
        "debtRatio" => DebtRatio,
        "jobs" => Employment,
        "rail" => Rail.FirstOrDefault(r => r.Region == region)?.Quality,
        _ => null
    };
}
