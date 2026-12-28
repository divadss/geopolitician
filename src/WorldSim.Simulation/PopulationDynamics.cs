using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PopulationDynamics
{
    private static readonly double[] Retirement = [.34, .27, .20, .12, .07];
    private sealed record HouseholdSizes(Dictionary<string, double> National, Dictionary<string, double> Regional);
    private static readonly HouseholdSizes Sizes = Load<HouseholdSizes>("household-size-2000.json");
    private static readonly Dictionary<string, double[]> Profiles = Load<Dictionary<string, double[]>>("age-profiles-2000.json");

    private static T Load<T>(string name) where T : class
    {
        using var file = typeof(PopulationDynamics).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing population catalog {name}.");
        return JsonSerializer.Deserialize<T>(file, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"Empty population catalog {name}.");
    }

    static PopulationDynamics()
    {
        if (Profiles.Values.Any(b => b.Length != 18 || b.Any(n => n < 0 || !double.IsFinite(n)) || b.Sum() <= 0))
            throw new InvalidDataException("Invalid opening age profile.");
        if (Sizes.National.Values.Concat(Sizes.Regional.Values).Any(n => n < 1 || !double.IsFinite(n)))
            throw new InvalidDataException("Invalid opening household size.");
    }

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

    // Where child survival is high, the transition to smaller families
    // starts before the age structure itself changes appreciably. Measured
    // birth rates take precedence in the vital balance.
    internal static double FamilyTransition(HistoricalYearCalibration? opening, double education, double elapsed)
    {
        if (opening is not { BirthRate: { } births, DeathRate: { } deaths }) return 0;
        var scope = Math.Clamp((births - .010) / .010, 0, 1) * Math.Clamp((.042 - births) / .012, 0, 1);
        var survival = Math.Clamp((.014 - deaths) / .006, 0, 1);
        return .25 * scope * survival * (.65 + .35 * education) * Math.Clamp((elapsed - 5) / 13, 0, 1);
    }

    // Both sexes, ages 0–4 through 85+. The monthly update mutates its own copy.
    private static double[] Opening(string id, AgeStructure ages)
    {
        if (Profiles.TryGetValue(id, out var bands)) return [.. bands];
        return [.. Enumerable.Repeat(ages.InitialChildShare / 3, 3),
            .. Enumerable.Repeat(ages.InitialWorkingShare / 10, 10),
            .. Retirement.Select(x => x * ages.InitialSeniorShare)];
    }

    internal static double BirthExposure(string id, AgeStructure ages, double population, VitalProfile? profile)
    {
        if (profile == null || ages.Bands is not { } current || !Profiles.TryGetValue(id, out var initial))
            return ages.WorkingAge / (population * ages.InitialWorkingShare);
        // Compare age composition using the same maternal schedule in both
        // periods. Historical national birth rates already capture its level.
        var n = profile.Exposure.Length;
        var opening = NumericBatch.OrderedDot(profile.Exposure, initial.AsSpan(2, n));
        var present = NumericBatch.OrderedDot(profile.Exposure, current.AsSpan(2, n));
        return present * initial.Sum() / Math.Max(1e-9, opening * population);
    }

    internal static Movement Migrants(CountryState origin, CountryState destination, long people, bool forced)
    {
        var opportunity = destination.Development?.Observation.Employment ?? .85;
        var education = origin.Development?.Education ?? .5;
        var children = (long)Math.Round(people * (forced ? .32 : .15 - .06 * opportunity));
        var seniors = (long)Math.Round(people * (forced ? .09 : .025));
        var workers = people - children - seniors;
        var educated = (long)Math.Round(workers * Math.Clamp(.22 + .65 * education +
            (forced ? 0 : .10 * opportunity), 0, 1));
        return new(children, workers, seniors, educated, 0);
    }

    // Long after the recorded period a fixed crude rate reproduces the opening
    // age mix indefinitely. Use today's parent cohorts and survival by age instead.
    internal static (double Births, double Deaths) CohortRates(Development d)
    {
        var ages = d.Ages;
        var total = Math.Max(1, ages.Children + ages.WorkingAge + ages.Seniors);
        var parents = 0d;
        if (ages.Bands is { Length: 18 } bands)
        {
            // Five-year maternal age groups. Education shifts the peak to later ages.
            ReadOnlySpan<double> early = [.55, 1.65, 1.85, 1.45, .95, .45, .10];
            ReadOnlySpan<double> late = [.15, .95, 1.75, 2.00, 1.50, .55, .10];
            for (var i = 0; i < 7; i++)
                parents += bands[i + 3] * (early[i] + d.Education * (late[i] - early[i]));
        }
        else parents = ages.WorkingAge * .7;
        // An opening generation cannot instantly converge to the same family size.
        // Retain more of the inherited age profile where schooling and care are scarce.
        var inherited = Math.Clamp((ages.InitialChildShare - .23) / .20, -.30, 1);
        var familySize = 1.49 + .65 * (1 - d.Education) + .23 * (1 - d.Health)
            + inherited * (.50 + 1.55 * (1 - d.Education));
        familySize *= Math.Clamp(1 + .16 * (d.FertilityFactor - .85), .94, 1.06);
        var births = .49 * parents / total * familySize / 35 *
            (1 - .15 * d.Observation.Shortfall - .05 * (1 - d.Observation.Employment));
        var careGap = 1 - d.Health;
        var deaths = (ages.Children * (.0007 + .007 * careGap * careGap)
            + ages.WorkingAge * (.0019 + .0026 * careGap)
            + ages.Seniors * (.046 + .016 * careGap)) / total;
        return (births, deaths * (1 + .2 * d.Observation.Shortfall));
    }

    internal static double CohortWeight(DateOnly month, int lastObservedYear)
    {
        var years = month.Year - lastObservedYear - 1 + month.Month / 12d;
        return years <= 0 ? 0 : 1 - Math.Exp(-years / 9);
    }

    internal static AgeStructure Advance(string id, AgeStructure? prior, AgeStructure estimate, CountryObservation month,
        double[]? observedMortality = null, long? underFive = null, MigrationProfile? migration = null, long nutritionDeaths = 0)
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
        // The life table distributes deaths already settled for the month.
        // Its absolute level must not generate a second set of deaths.
        double[] risks = observedMortality ?? [.6, .12, .12, .23, .3, .38, .45, .6, .85, 1.3, 1.9, 3, 4.6, 7, 11, 17, 28, 48];
        nutritionDeaths = Math.Clamp(nutritionDeaths, 0, month.Deaths);
        var ordinary = month.Deaths - nutritionDeaths;
        var youngest = underFive.HasValue ? Math.Clamp(underFive.Value, 0, ordinary) : 0;
        // The first band includes infants. Weight the first year more strongly than ages 1–4.
        static double Vulnerability(int i) => i switch { 0 => (8 + 4 * 3) / 5d, < 3 => 1.5, >= 13 => 3, _ => 1 };
        var susceptible = nutritionDeaths == 0 ? 1 : Math.Max(1, bands.Select((n, i) => n * Vulnerability(i)).Sum());
        var youngestLoss = nutritionDeaths * bands[0] * Vulnerability(0) / susceptible;
        var weight = bands.Select((n, i) => i == 0 && underFive.HasValue ? 0 : n * risks[i]).Sum();
        for (var i = 0; i < bands.Length; i++)
        {
            var deaths = i == 0 && underFive.HasValue ? youngest : (ordinary - youngest) * bands[i] * risks[i] / Math.Max(1e-12, weight);
            deaths += nutritionDeaths * bands[i] * Vulnerability(i) / susceptible;
            bands[i] = Math.Max(0, bands[i] * start / total - deaths);
        }
        // Five birth years per band plus arrivals since January. Separate them so a large
        // cohort passes through retirement once, without immediately ageing its successors.
        var cohorts = prior?.YearCohorts is { Length: 102 } years ? years.ToArray() : new double[102];
        var calendar = month.Published.AddMonths(-1).Month;
        for (var i = 0; i < 17; i++)
        {
            var bucket = cohorts.AsSpan(i * 6, 6);
            double survivors = 0;
            foreach (var n in bucket) survivors += n;
            if (survivors == 0)
            {
                bucket.Fill(bands[i] / 5);
                bucket[0] *= (calendar - 1) / 12d;
                bucket[5] *= (13 - calendar) / 12d;
            }
            else NumericBatch.Scale(bucket, bands[i] / survivors);
            if (i == 0 && youngestLoss > 0 && bands[0] > 0)
            {
                // Shift the excess risk within ages 0–4 toward infants. The band has
                // already lost youngestLoss, so redistribute survivors without subtracting twice.
                var infantShare = (13 - calendar) / 12d;
                var infants = bucket[0] + infantShare * bucket[1];
                var shift = Math.Min(infants, youngestLoss * 5 * infants / (3 * bands[0] + 5 * infants) *
                    (1 - infants / bands[0]));
                if (shift > 0 && infants < bands[0])
                {
                    for (var j = 0; j < bucket.Length; j++)
                    {
                        var baby = j == 0 ? 1 : j == 1 ? infantShare : 0;
                        bucket[j] *= 1 + shift * ((1 - baby) / (bands[0] - infants) - baby / infants);
                    }
                }
            }
        }
        // Capture the same fractional transitions used to move residents.
        // Rounding only once in the view matters for small states.
        double turned15 = 0, turned65 = 0;
        // Descending order prevents double ageing.
        for (var i = 16; i >= 0; i--)
        {
            var ageing = cohorts[i * 6 + 5] / (13 - calendar);
            if (i == 2) turned15 = ageing;
            if (i == 12) turned65 = ageing;
            cohorts[i * 6 + 5] -= ageing;
            if (i < 16) cohorts[(i + 1) * 6] += ageing;
            bands[i] -= ageing;
            bands[i + 1] += ageing;
        }
        bands[0] += month.Births;
        cohorts[0] += month.Births;
        if (calendar == 12)
            for (var i = 0; i < cohorts.Length; i += 6)
            {
                Array.Copy(cohorts, i, cohorts, i + 1, 5);
                cohorts[i] = 0;
            }
        var residual = month.NetMigration - (migration?.Arrivals.People ?? 0) + (migration?.Departures.People ?? 0);
        for (var i = 0; i < bands.Length; i++)
        {
            double Share(Movement m) => i < 3 ? m.Children / 3d : i < 13 ? m.Working / 10d : m.Seniors / 5d;
            var flow = migration == null ? 0 : Share(migration.Arrivals) - Share(migration.Departures);
            bands[i] = Math.Max(0, bands[i] + flow + residual * (i < 3 ? .06 : i < 13 ? .078 : .008));
        }
        var scale = month.Population / Math.Max(1e-9, bands.Sum());
        NumericBatch.Scale(bands, scale);
        // Keep the single-year populations reconciled after net migration.
        for (var i = 0; i < 17; i++)
        {
            var bucket = cohorts.AsSpan(i * 6, 6);
            double sum = 0;
            foreach (var n in bucket) sum += n;
            if (sum == 0) bucket[calendar == 12 ? 1 : 0] = bands[i];
            else NumericBatch.Scale(bucket, bands[i] / sum);
            // Publish the sum of the actual birth years, avoiding a second,
            // independently rounded total at half-micro boundaries.
            double reconciled = 0;
            foreach (var n in bucket) reconciled += n;
            bands[i] = reconciled;
        }
        var young = (long)Math.Round(bands.Take(3).Sum());
        var old = Math.Min(month.Population - young, (long)Math.Round(bands.Skip(13).Sum()));
        return initial with
        {
            Bands = [.. bands],
            YearCohorts = [.. cohorts],
            Turned15 = turned15,
            Turned65 = turned65,
            Children = young,
            Seniors = old,
            WorkingAge = month.Population - young - old,
            ChildRemainder = 0,
            SeniorRemainder = 0
        };
    }

    internal static double HouseholdSize(RegionDefinition r, CountryState country, double usdRate)
    {
        if (Sizes.Regional.TryGetValue(r.Id, out var local)) return local;
        if (Sizes.National.TryGetValue(country.Id, out var national)) return national;
        var income = r.MonthlyOutputMillions * 12e6 / usdRate / Math.Max(1, r.Population);
        var young = country.Development?.Ages.InitialChildShare ?? .25;
        var baseSize = 1.77 + 1.8 * young + 2.45 / (1 + income / 2100);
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
