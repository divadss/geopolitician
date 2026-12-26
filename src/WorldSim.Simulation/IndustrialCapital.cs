using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Allocate existing bilateral payments. Moving productive capacity uses a
// subset of the payment, and has exactly one origin and one destination.
internal static class IndustrialCapital
{
    private sealed class Position
    {
        public double Inflow, Technology, In, Out;
    }

    private static bool Mobile(string name) => name is "Metals" or "Chemicals" or "Machinery" or
        "Vehicles" or "Electronics" or "Textiles" or "IT and communications";

    internal static double Return(CountryState target)
    {
        if (target.EconomyReport is not { } e) return 0;
        var margin = e.Industries.Sum(b => b.Profit) / Math.Max(.001, e.Industries.Sum(b => b.ValueAdded));
        return Math.Clamp(.7 * margin + (e.AnnualGrowth ?? 0) - .45 * NationalPlanning.Stress(e)
            - .25 * (target.Progress?.Course?.Flight ?? 0) - .15 * (target.Progress?.Damage ?? 0), -.6, .35);
    }

    // Compare payroll per worker relative to output per worker in the same currency.
    internal static double LabourCost(CountryState country) => country.EconomyReport is { } e
        ? e.Industries.Sum(x => x.Payroll) / Math.Max(.001, e.Industries.Sum(x => x.ValueAdded)) : 0;

    internal static double CostGap(CountryState source, CountryState target, double? sourceCost = null, double? targetCost = null)
    {
        var home = source.EconomyReport?.RealPerCapita ?? 0;
        var host = target.EconomyReport?.RealPerCapita ?? 0;
        if (home <= 0 || host <= 0 || target.Development is not { } d) return 0;
        var links = target.Progress?.Review?.Affairs?.Production;
        var wage = (targetCost ?? LabourCost(target)) / Math.Max(.01, sourceCost ?? LabourCost(source));
        var conditions = Math.Clamp(1.05 - .12 * (wage - 1) - .25 * (links?.Disruption ?? 0)
            - .25 * (target.Exposure?.PaymentBlock ?? 0) - .3 * (target.Progress?.Damage ?? 0), .3, 1.15);
        return Math.Clamp((1 - host / home) * conditions, 0, 1) * d.InputCoverage * d.Observation.EnergyCoverage *
            (.4 + .6 * d.Education) * (1 - NationalPlanning.Stress(target.EconomyReport));
    }

    internal static Dictionary<string, ImmutableArray<IndustryCapital>> Allocate(WorldState world, Dictionary<string, CountryState> countries)
    {
        var books = countries.Values.Where(c => c.EconomyReport != null && c.Development != null)
            .ToDictionary(c => c.Id, c => c.EconomyReport!.Industries.ToDictionary(b => b.Name, _ => new Position()));
        foreach (var target in world.Countries.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            if (target.Progress == null || !books.TryGetValue(target.Id, out var ledger) || ledger.Count == 0) continue;
            var branches = target.EconomyReport!.Industries;
            var costs = new double[branches.Length];
            foreach (var link in target.Progress.Finance.Investors)
            {
                if (link.NewInvestmentUsd <= 0 || !countries.TryGetValue(link.Partner, out var source)) continue;
                var gap = CostGap(source, target);
                var total = 0d;
                for (var j = 0; j < branches.Length; j++)
                {
                    var b = branches[j];
                    var margin = Math.Clamp(b.Profit / Math.Max(.001, b.ValueAdded), -.5, .5);
                    costs[j] = Math.Max(.001, b.Investment + .1 * b.Demand) * (1 + margin)
                        * (Mobile(b.Name) ? 1 + gap + NationalReviewModel.Policy(target, "Industry") : 1);
                    total += costs[j];
                }
                var remainder = link.NewInvestmentUsd;
                for (var j = 0; j < branches.Length; j++)
                {
                    var b = branches[j];
                    var paid = j == branches.Length - 1 ? remainder : Math.Min(remainder, link.NewInvestmentUsd * costs[j] / total);
                    remainder -= paid;
                    var row = ledger[b.Name];
                    row.Inflow += paid;
                    if (!books.TryGetValue(source.Id, out var origin) || !origin.TryGetValue(b.Name, out var sender)) continue;
                    var home = source.EconomyReport!.Industries.First(x => x.Name == b.Name);
                    var knowledge = Math.Max(0, source.Development!.Education - target.Development!.Education);
                    row.Technology += paid * Math.Min(1, .6 * gap + knowledge);
                    if (!Mobile(b.Name) || home.ValueAdded <= 0 ||
                        source.Institutions?.HasState != true || target.Institutions?.HasState != true) continue;
                    var size = home.ValueAdded / Math.Max(.001, source.EconomyReport.Industries.Sum(x => Math.Max(0, x.ValueAdded)));
                    var room = .025 * size * source.Development.Observation.NominalOutputUsd;
                    var moved = Math.Min(Math.Max(0, room - sender.Out), .35 * paid * gap);
                    sender.Out += moved;
                    row.In += moved;
                }
            }
        }
        var result = new Dictionary<string, ImmutableArray<IndustryCapital>>();
        foreach (var c in countries.Values)
        {
            if (!books.TryGetValue(c.Id, out var ledger)) continue;
            var d = c.Development!;
            var industries = c.EconomyReport!.Industries;
            var total = Math.Max(.001, industries.Sum(b => Math.Max(0, b.ValueAdded)));
            var investmentRate = industries.Sum(b => b.Investment) / total;
            var prior = c.Progress?.Review?.Industries;
            var items = ImmutableArray.CreateBuilder<IndustryCapital>(industries.Length);
            foreach (var b in industries)
            {
                var old = prior?.FirstOrDefault(x => x.Sector == b.Name);
                var entry = ledger[b.Name];
                var scale = Math.Max(.001, d.Observation.NominalOutputUsd * Math.Max(.01, b.ValueAdded / total));
                var transfer = Math.Clamp(.996 * (old?.Transfer ?? 0) +
                    .025 * Math.Min(.5, entry.Technology / scale) * d.Education * d.InputCoverage, 0, .13);
                // Aggregate capital deepening is already in Development.Trend.
                // Only credit the sector's deviation from economy-wide investment.
                var intensity = b.Investment / Math.Max(.001, b.ValueAdded);
                var renewal = Math.Clamp((intensity - investmentRate) * .0006, -.0002, .0003);
                var efficiency = Math.Clamp(.993 * (old?.Efficiency ?? 0) + renewal * d.InputCoverage +
                    .007 * transfer + .018 * Math.Clamp((entry.In - entry.Out) / scale, -.05, .05), -.04, .16);
                items.Add(new(b.Name, entry.Inflow, .996 * (old?.Capital ?? 0) + entry.Inflow,
                    entry.In, entry.Out, transfer, efficiency));
            }
            result[c.Id] = items.MoveToImmutable();
        }
        return result;
    }
}
