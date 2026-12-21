using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class InternationalReview
{
    // BCG/SIA 2020, exhibit 2: installed wafer capacity in 2000.
    // Europe and other locations are allocated to illustrative clusters.
    // Expansion weights model new investment, not future market shares.
    private static readonly (string Id, double Installed, double Expansion)[] Clusters =
    [
        ("USA", 19, 12), ("JPN", 17, 16), ("KOR", 13, 20), ("TWN", 22, 23), ("CHN", 2, 13),
        ("DEU", 7, 2.5), ("FRA", 4, 1.5), ("ITA", 3, 1), ("IRL", 3, 1.5), ("GBR", 3, .8),
        ("NLD", 2, .8), ("AUT", 2, .9), ("SGP", 1.5, 2.5), ("ISR", 1, 1.5), ("MYS", .5, 1)
    ];

    private ImmutableArray<ChipCapacity> Fabrication()
    {
        var plants = new List<ChipCapacity>();
        foreach (var (id, installed, potential) in Clusters)
        {
            if (!Live(id)) continue;
            var c = countries[id];
            var prior = old?.Chips?.FirstOrDefault(p => p.Country == id);
            var dev = c.Development;
            var branch = c.EconomyReport?.Industries.FirstOrDefault(b => b.Name == "Electronics");
            var funding = Math.Clamp((dev?.InvestmentShare ?? .2) / .2, 0, 1.8);
            var equipment = branch is { Capital: > 0 } ? Unit(100 * branch.Investment / branch.Capital) : .5;
            var inputs = c.Progress?.Chains.FirstOrDefault(b => b.Sector == "Electronics")?.Capacity ?? 1;
            var access = 1 - .75 * (c.Exposure?.PaymentBlock ?? 0);
            var investment = potential * (.5 * funding + equipment) * access * Unit(inputs);
            // Projects take several years to commission. Old saves start from opening stocks.
            var projects = prior == null ? potential : (35 * prior.Projects + investment) / 36;
            var skills = Unit((dev?.Education ?? .5) * (.6 + .4 * equipment));
            var advanced = prior?.Advanced ?? .12;
            advanced += (skills * access - advanced) / 144;
            plants.Add(new(id, prior?.Share ?? installed / 100, projects, advanced));
        }
        var previous = plants.Sum(p => p.Share);
        var building = plants.Sum(p => p.Projects);
        var replacement = old?.Chips == null || building <= 0 ? 0 : .009;
        return [.. plants.Select(p => p with
        {
            Share = (1 - replacement) * p.Share / previous +
                (building > 0 ? replacement * p.Projects / building : 0)
        })];
    }

    internal static double DigitalDemand(Development? development)
    {
        var deployment = development?.Milestones.Count(m => m.Name is "Industrial automation" or "Broadband networks"
            or "Mobile internet" or "Machine learning" or "AI-assisted services") ?? 0;
        return .5 + .1 * deployment;
    }
}
