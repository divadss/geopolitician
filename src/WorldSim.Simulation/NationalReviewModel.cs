using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class NationalReviewModel
{
    internal static int Months(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month;

    internal static double Policy(CountryState country, string goal)
    {
        if (country.Progress?.Review?.Strategy is not { } s || s.Reform != goal) return 0;
        // Once a target is reached, maintain it with less effort. A relapse
        // restores priority without restarting the implementation clock.
        var achieved = goal is "Solvency" or "Recovery" ? s.Current <= s.Target : s.Current >= s.Target;
        var effort = s.Implementation * (s.Goal != goal ? .65 : achieved ? .5 : 1);
        return effort * (1 - .5 * NationalPlanning.Stress(country.EconomyReport));
    }

    internal static DevelopmentStrategy Plan(CountryState c, NationalCourse course, DevelopmentStrategy? old, DateOnly date)
    {
        var e = c.EconomyReport!;
        var d = c.Development!;
        var o = d.Observation;
        var renew = old == null || Months(old.Adopted, date) >= 120;
        var goal = renew ? course.Priority : old!.Goal;
        var current = goal switch
        {
            "Solvency" => e.Treasury.DebtRatio,
            "Industry" => e.RealPerCapita,
            "Security" => d.InputCoverage,
            "Resilience" => e.External.ReservesUsd / Math.Max(.001, e.External.ImportsUsd),
            "Recovery" => c.Progress!.Damage,
            _ => o.Employment
        };
        var baseline = renew ? current : old!.Baseline;
        var target = goal switch
        {
            "Solvency" or "Recovery" => baseline * .75,
            "Industry" => baseline * 1.30,
            "Resilience" => Math.Max(4, baseline),
            _ => baseline + .4 * (1 - baseline)
        };
        var same = old?.Reform == course.Priority;
        var enacted = same ? old!.Enacted : date;
        var lag = course.Priority switch { "Industry" => 12, "Households" => 4, "Solvency" => 3, _ => 6 };
        var delivery = Math.Clamp((c.Society?.Administration ?? 50) / 100, .1, 1)
            * (1 - .65 * NationalPlanning.Stress(e)) * (c.Assembly?.Caretaker == true ? .4 : 1);
        var implementation = same ? old!.Implementation : 0;
        if (Months(enacted, date) >= lag)
            implementation += (1 - implementation) * delivery / 12;
        var legacy = .95 * (old?.Legacy ?? 0) + (!same ? .4 * (old?.Implementation ?? 0) : 0);
        return new(goal, renew ? date : old!.Adopted, baseline, target, current, course.Priority, enacted,
            implementation, Math.Min(1, legacy));
    }

    internal static NationalYear Year(CountryState c, NationalReview? old, DateOnly date, bool war)
    {
        var year = date.AddMonths(-1).Year;
        var e = c.EconomyReport!;
        var p = c.Progress!;
        var o = c.Development!.Observation;
        var previous = old?.Period.Year == year ? old.Period : null;
        var months = (previous?.Months ?? 0) + 1;
        double Mean(double? prior, double now) => ((prior ?? 0) * (months - 1) + now) / months;
        var output = (previous?.Output ?? 0) + o.RealOutputUsd;
        double? growth = months == 12 && old?.Annual is { Output: > 0 } last && last.Year == year - 1
            ? output / last.Output - 1 : null;
        var fx = e.External;
        return new(year, months, o.Population, (previous?.Births ?? 0) + o.Births, (previous?.Deaths ?? 0) + o.Deaths,
            (previous?.Migration ?? 0) + o.NetMigration, output, Mean(previous?.Employment, o.Employment),
            (previous?.Imports ?? 0) + fx.ImportsUsd, (previous?.Exports ?? 0) + fx.ExportsUsd,
            (previous?.Investment ?? 0) + fx.InvestmentInUsd, fx.ReservesUsd, e.Treasury.DebtRatio,
            Mean(previous?.Shortfall, o.Shortfall), p.LifeExpectancy, c.GovernmentSupport, growth,
            (previous?.SkilledBalance ?? 0) + (long)p.SkillBalance,
            (previous?.CrisisMonths ?? 0) + (NationalPlanning.Stress(e) > .5 || e.Treasury.Rating == "D" ? 1 : 0),
            (previous?.WarMonths ?? 0) + (war ? 1 : 0));
    }

    internal static double Influence(CountryState c, string partner)
    {
        foreach (var link in c.Progress?.Review?.Partners ?? [])
            if (link.Country == partner) return link.Weight;
        return 0;
    }

    // Aid, trade and military protection confer influence without granting control.
    // Rank competing powers, with inertia and immediate exclusion of belligerents.
    internal static ImmutableArray<ForeignPartner> Partners(CountryState c, IReadOnlyDictionary<string, CountryState> countries,
        IEnumerable<string> allies, IEnumerable<(string Id, double Aid)> sponsors, IReadOnlySet<string> enemies)
    {
        var p = c.Progress!;
        var values = new Dictionary<string, (double Economy, double Defense)>();
        var output = Math.Max(.001, c.Development!.Observation.NominalOutputUsd);
        foreach (var x in p.Finance.Investors)
            if (x.Influence > 0) values[x.Partner] = (.55 * x.Influence / 100, 0);
        foreach (var (id, aid) in sponsors)
            values[id] = (values.GetValueOrDefault(id).Economy + Math.Min(.5, aid / output * 8), 0);
        foreach (var x in c.EconomyReport!.Suppliers)
            values[x.Supplier] = (values.GetValueOrDefault(x.Supplier).Economy +
                .32 * x.DeliveredUsd / Math.Max(.001, c.EconomyReport.External.ImportsUsd), 0);
        foreach (var ore in p.Minerals)
        {
            if (ore.Deliveries.IsDefaultOrEmpty || ore.Demand <= 0) continue;
            foreach (var d in ore.Deliveries)
            {
                var leverage = d.Delivered / Math.Max(ore.Demand, ore.Imported);
                if (leverage < .38) continue;
                var premium = ore.Critical ? .022 : .007;
                values[d.Supplier] = (values.GetValueOrDefault(d.Supplier).Economy + premium * leverage * leverage, 0);
            }
        }
        foreach (var id in allies)
            if (countries.TryGetValue(id, out var ally) && ally.Development != null)
            {
                var size = Math.Clamp(Math.Log(1 + ally.Development.Observation.NominalOutputUsd / output) / 5, 0, 1);
                values[id] = (values.GetValueOrDefault(id).Economy, .4 * size * (.5 + (StrategicReview.Last(ally)?.Credibility ?? .5)));
            }
        var prior = p.Review?.Partners ?? [];
        foreach (var link in prior) values.TryAdd(link.Country, default);
        return [.. values.Where(x => x.Key != c.Id && countries.ContainsKey(x.Key) &&
                !enemies.Contains(BilateralDiplomacy.Key(c.Id, x.Key))).Select(x =>
            {
                var exposure = Math.Clamp(x.Value.Economy, 0, 1);
                var affinity = .7 + .3 * (CivilRelations.Link(c, x.Key)?.Commerce ?? 0);
                var score = Math.Clamp((exposure + x.Value.Defense) * affinity, 0, 1);
                var previous = prior.FirstOrDefault(a => a.Country == x.Key)?.Weight ?? 0;
                return new ForeignPartner(x.Key, .85 * previous + .15 * score, exposure, x.Value.Defense);
            }).Where(x => x.Weight > .001).OrderByDescending(x => x.Weight).ThenBy(x => x.Country, StringComparer.Ordinal).Take(3)];
    }
}
