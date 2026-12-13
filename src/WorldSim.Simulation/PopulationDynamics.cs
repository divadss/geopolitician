using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PopulationDynamics
{
    private static readonly double[] Retirement = [.34, .27, .20, .12, .07];

    // Where mortality is already low relative to fertility, allow family size
    // to adjust before the long-term transition. The calendar phases the change
    // in only once measured rates run out.
    internal static double EarlyFertilityAdjustment(HistoricalYearCalibration? opening, double education)
    {
        if (opening is not { BirthRate: { } births, DeathRate: { } deaths }) return 0;
        var fertility = Math.Clamp((births - .012) / .016, 0, 1);
        var survival = Math.Clamp((.015 - deaths) / .008, 0, 1);
        return .075 * fertility * survival * (.5 + .5 * education);
    }

    // Eurostat demo_pjangroup, 1 January 2000, both sexes, last band 85+.
    private static double[] Opening(string id, AgeStructure ages) => id switch
    {
        "CZE" => [455091, 603655, 648459, 699532, 889266, 825430, 686393, 672585, 712006, 803947, 789582, 619194, 454880, 454157, 405919, 320787, 114392, 122823],
        "DEU" => [3947634, 4251603, 4697777, 4633105, 4526392, 5219556, 6947660, 7143979, 6213687, 5660794, 4615244, 5424896, 5529896, 4012918, 3553035, 2850469, 1299693, 1635137],
        _ => [.. Enumerable.Repeat(ages.InitialChildShare / 3, 3),
            .. Enumerable.Repeat(ages.InitialWorkingShare / 10, 10),
            .. Retirement.Select(x => x * ages.InitialSeniorShare)]
    };

    internal static AgeStructure Advance(string id, AgeStructure? prior, AgeStructure estimate, CountryObservation month)
    {
        var bands = prior?.Bands?.ToArray() ?? Opening(id, estimate);
        var total = Math.Max(1, bands.Sum());
        var start = Math.Max(1, month.Population - month.Births + month.Deaths - month.NetMigration);
        var initial = prior == null ? estimate with
        {
            InitialChildShare = bands.Take(3).Sum() / total,
            InitialWorkingShare = bands.Skip(3).Take(10).Sum() / total,
            InitialSeniorShare = bands.Skip(13).Sum() / total
        } : estimate;
        double[] risks = [.6, .12, .12, .23, .3, .38, .45, .6, .85, 1.3, 1.9, 3, 4.6, 7, 11, 17, 28, 48];
        var weight = bands.Select((n, i) => n * risks[i]).Sum();
        for (var i = 0; i < bands.Length; i++)
        {
            var deaths = month.Deaths * bands[i] * risks[i] / Math.Max(1e-12, weight);
            bands[i] = Math.Max(0, bands[i] * start / total - deaths);
        }
        // Move one month of each five-year band. Descending order prevents double ageing.
        for (var i = 16; i >= 0; i--)
        {
            var ageing = bands[i] / 60;
            bands[i] -= ageing;
            bands[i + 1] += ageing;
        }
        bands[0] += month.Births;
        for (var i = 0; i < bands.Length; i++)
            bands[i] = Math.Max(0, bands[i] + month.NetMigration * (i < 3 ? .06 : i < 13 ? .078 : .008));
        var scale = month.Population / Math.Max(1e-9, bands.Sum());
        for (var i = 0; i < bands.Length; i++) bands[i] *= scale;
        var young = (long)Math.Round(bands.Take(3).Sum());
        var old = Math.Min(month.Population - young, (long)Math.Round(bands.Skip(13).Sum()));
        return initial with
        {
            Bands = [.. bands],
            Children = young,
            Seniors = old,
            WorkingAge = month.Population - young - old,
            ChildRemainder = 0,
            SeniorRemainder = 0
        };
    }

    internal static double HouseholdSize(RegionDefinition r, CountryState country, double usdRate)
    {
        var income = r.MonthlyOutputMillions * 12e6 / usdRate / Math.Max(1, r.Population);
        var young = country.Development?.Ages.InitialChildShare ?? .25;
        var baseSize = country.Id switch
        {
            "CZE" => 2.5,
            "DEU" => 2.16,
            "USA" => 2.59,
            "JPN" => 2.67,
            "IND" => 5.3,
            "CHN" => 3.45,
            _ => 1.77 + 1.8 * young + 2.45 / (1 + income / 2100)
        };
        return Math.Clamp(baseSize + .48 * (.55 - (r.OpeningUrban ?? .55)), 1.7, 6.8);
    }

    // Piecewise linear distribution between quintile means, with extrapolated tails.
    internal static double Poverty(double[] incomes)
    {
        var sorted = incomes.Order().ToArray();
        if (sorted[2] <= 0) return 1;
        var threshold = sorted[2] * .6;
        var lower = Math.Max(0, sorted[0] - (sorted[1] - sorted[0]) / 2);
        if (threshold <= lower) return 0;
        if (threshold < sorted[0]) return .1 * (threshold - lower) / (sorted[0] - lower);
        for (var i = 1; i < sorted.Length; i++)
            if (sorted[i] > threshold)
                return .1 + .2 * (i - 1 + (threshold - sorted[i - 1]) / (sorted[i] - sorted[i - 1]));
        return 1;
    }

    // Adjacent quintiles exchange the same number of people, carrying their savings.
    internal static double[] SavingsChanges(ImmutableArray<IncomeGroup> previous, double share)
    {
        var savings = new double[previous.Length];
        for (var i = 1; i < savings.Length; i++)
        {
            var flow = share * (previous[i].Savings - previous[i - 1].Savings);
            savings[i - 1] += flow;
            savings[i] -= flow;
        }
        savings[^1] = -savings[..^1].Sum();
        return savings;
    }
}
