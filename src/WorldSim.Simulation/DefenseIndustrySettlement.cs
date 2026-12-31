using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class DefenseIndustryMarket
{
    private DefenseState Settle(Book book, DateOnly month, Dictionary<string, double> rates,
        Dictionary<string, RegionState> regions, Dictionary<string, DefenseAllocation> allocations, DefenseReview review,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var active = book.Firms.Where(f => f.Capacity > 0).ToArray();
        var capacity = active.Sum(f => f.Capacity);
        var domesticCost = book.Cost * (book.Program is null ? 1 : .985);
        var results = new List<DefenseFirm>();
        var rate = rates[_countries[book.Id].CurrencyId];
        var spending = book.Force.LastMonthlySpending ?? 0;
        foreach (var r in book.Regions)
        {
            var a = allocations[r.Id];
            allocations[r.Id] = a with { Imports = spending > 0 ? book.Imports * rate * a.Spending / spending : 0 };
        }
        foreach (var firm in active)
        {
            var share = firm.Capacity / capacity;
            var region = regions[firm.RegionId];
            var site = book.Regions.First(r => r.Id == firm.RegionId);
            var local = rates[_currency[site.Id]];
            var output = Math.Max(0, region.NominalOutput * site.IndustrialShare / local);
            var workers = region.Accounts?.Production.Industry.Jobs ??
                site.Population * (site.Opening?.LaborForceShare ?? .45) * (site.Labor?.IndustrialJobShare ?? site.IndustrialShare) * region.Employment;
            var revenue = (book.Domestic + book.Exports) * share;
            var costs = (.20 * firm.Capacity + .68 * revenue) * domesticCost;
            var equity = Math.Min(1.5 * firm.Capacity, firm.Equity + revenue - costs);
            var losses = revenue >= costs ? 0 : firm.LossMonths + 1;
            var lost = Math.Max(0, firm.Revenue - revenue);
            var dismissed = lost > .25 * firm.Revenue ? lost : 0;
            var target = Math.Clamp((.20 * firm.Capacity + .80 * revenue) / Math.Max(.000001, output), 0, .08);
            var jobs = (int)Math.Floor(Math.Clamp(firm.Jobs == 0 ? target * workers :
                Economy.Adjust(firm.Jobs, target * workers, .4), 0, Math.Max(0, workers * .08)));
            var nextCapacity = Math.Min(output * .08, firm.Capacity * Math.Clamp(1 + .024 *
                (revenue / firm.Capacity - .84) - .009 * (domesticCost - 1), .97, 1.015));
            // Converted floor space and skilled workers cannot serve civil orders in parallel.
            var converted = Math.Min(.025, (book.Force.Sustainment?.Conversion ?? 0) * .025);
            var allocation = allocations[site.Id];
            allocations[site.Id] = allocation with
            {
                Exports = local * book.Exports * share,
                LaborShare = Math.Clamp(jobs / Math.Max(1, workers) + converted, 0, .105),
                CapitalShare = Math.Clamp(revenue / Math.Max(.000001, output) * .55 + converted, 0, .085),
                JobShock = dismissed > 0 ? Math.Clamp((firm.Jobs - jobs) / Math.Max(1, workers), 0, .08) : 0
            };
            results.Add(firm with
            {
                Capacity = nextCapacity,
                Jobs = jobs,
                Revenue = revenue,
                Costs = costs,
                Equity = equity,
                LossMonths = losses,
                Cancelled = dismissed,
                Change = dismissed > 0 ? "Order cuts" : firm.Change
            });
        }

        // Resolve distress after deliveries. No cash injection or extra government purchase is created.
        var ownership = book.Government.Institutions?.Practice.Ownership.Industry;
        Resolve(results, ownership is null ? .35 : ownership.Public / Math.Max(.001, ownership.Total));
        foreach (var f in results.Where(f => f.Change != null))
        {
            var title = f.Change switch
            {
                "Opened" => "New defence plant opened",
                "Nationalised" => "Government takes over a contractor",
                "Merged" => "Industrial firms merge",
                "Bankrupt" => "Public contractor becomes insolvent",
                _ => "Regional public orders fall"
            };
            events.Add(new($"industry-{month:yyyyMM}-{f.Id}", "IndustryChange", month.AddMonths(1), book.Id,
                f.RegionId, title, FormattableString.Invariant($"Monthly revenue USD {f.Revenue:N2} million. Jobs {f.Jobs:N0}."), null));
        }
        var report = new DefenseIndustryMonth(month, book.Budget, book.Domestic, book.Imports, book.Exports,
            Math.Max(0, book.Budget - book.Domestic - book.Imports), domesticCost, [.. results], [.. book.Deals],
            [.. book.Restrictions], book.Program, review);
        return book.Force with { Industry = report };
    }

    internal static void Resolve(List<DefenseFirm> firms, double publicShare)
    {
        for (var i = 0; i < firms.Count; i++)
        {
            var f = firms[i];
            if (f.Equity >= 0 || f.LossMonths < 3) continue;
            if (!f.Public && publicShare >= .5)
            {
                firms[i] = f with { Public = true, LossMonths = 0, Change = "Nationalised" };
                continue;
            }
            var owner = firms.FindIndex(x => x.Id != f.Id && x.Equity + f.Equity > 0 && x.Capacity > 0);
            if (owner >= 0)
            {
                var parent = firms[owner];
                firms[owner] = parent with { Capacity = parent.Capacity + .72 * f.Capacity, Equity = parent.Equity + f.Equity };
            }
            firms[i] = f with { Capacity = 0, Change = owner < 0 ? "Bankrupt" : "Merged", Equity = owner < 0 ? f.Equity : 0 };
        }
    }
}
