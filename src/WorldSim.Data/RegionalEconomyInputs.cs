using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed record RegionalEconomyInputs(int Year, Dictionary<string, RegionalEconomyInputs.Cell> Output,
    Dictionary<string, RegionalEconomyInputs.Site> Power, Dictionary<string, RegionalEconomyInputs.SectorHours> Hours,
    Dictionary<string, RegionalEconomyInputs.Rates> AreaHours,
    Dictionary<string, RegionalEconomyInputs.Rates> Activity, Dictionary<string, RegionalEconomyInputs.Rates> Unemployment)
{
    internal sealed record Cell(double RelativeOutput, int Cells);
    internal sealed record Site(int Plants, double CapacityMW);
    internal sealed record SectorHours(int Year, string Survey, double Industry, double Services, double? Agriculture);
    internal sealed record Rates(int Year, string Survey, double Urban, double Rural);

    internal static RegionalEconomyInputs? Load(Scenario world, string path)
    {
        if (world.Id != "world-2000" || world.OpeningCalibrationCatalog != "opening-calibration-2000.json") return null;
        var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "..", "catalogs", "regional-economy-2000.json");
        using var stream = File.OpenRead(file);
        var data = JsonSerializer.Deserialize<RegionalEconomyInputs>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing regional economic inputs.");
        var countries = world.Countries.Select(c => c.Id).ToHashSet();
        var regions = world.Countries.SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
        bool InvalidSurvey(string id, int year, string survey) =>
            !countries.Contains(id) || string.IsNullOrWhiteSpace(survey) || year < data.Year - 5 || year > data.Year;
        if (data.Year != world.Start.Year || data.Output is not { Count: > 0 } || data.Power is not { Count: > 0 } ||
            data.Activity is not { Count: > 0 } || data.Unemployment is not { Count: > 0 } || data.Hours is not { Count: > 0 } ||
            data.Output.Any(p => !regions.Contains(p.Key) || p.Value is not { Cells: > 0, RelativeOutput: > 0 }) ||
            data.Power.Any(p => !regions.Contains(p.Key) || p.Value is not { Plants: > 0, CapacityMW: > 0 }) ||
            data.Hours.Any(p => p.Value is not
            {
                Industry: >= 5 and <= 85, Services: >= 5 and <= 85,
                Agriculture: null or >= 5 and <= 85
            } || InvalidSurvey(p.Key, p.Value.Year, p.Value.Survey)) ||
            data.AreaHours is not { Count: > 0 } ||
            data.AreaHours.Any(p => p.Value is not { Urban: >= 5 and <= 85, Rural: >= 5 and <= 85 }
                || InvalidSurvey(p.Key, p.Value.Year, p.Value.Survey)) ||
            data.Activity.Concat(data.Unemployment).Any(p => p.Value is not { Urban: >= 0 and <= 1, Rural: >= 0 and <= 1 }
                || InvalidSurvey(p.Key, p.Value.Year, p.Value.Survey)))
            throw new InvalidDataException("Invalid regional economic input.");
        return data;
    }

    // Some original totals were rounded after distribution by population.
    // Use this tolerance only for amounts per resident, never for survey rates.
    private static bool Uniform(double[] values, double tolerance = 1e-10) =>
        values.Max() - values.Min() <= tolerance * values.Max();

    private static double Mean(double[] values, double[] weights) =>
        values.Select((value, i) => value * weights[i]).Sum() / weights.Sum();

    // Centre a local differential on the appropriate national control. A single
    // scaling factor keeps even the extreme regions in bounds without losing mass.
    private static double[] Spread(double[] values, double[] weights, double[] differences,
        double minimum, double maximum, double tolerance = 1e-10)
    {
        if (!Uniform(values, tolerance)) return values;
        var center = Mean(differences, weights);
        var factor = 1d;
        for (var i = 0; i < values.Length; i++)
        {
            var change = differences[i] - center;
            if (change > 0) factor = Math.Min(factor, (maximum - values[i]) / change);
            if (change < 0) factor = Math.Min(factor, (minimum - values[i]) / change);
        }
        if (factor <= 0) return values;
        return [.. values.Select((value, i) => Math.Clamp(value + factor * (differences[i] - center), minimum, maximum))];
    }

    // Where jobless rates, hours or industrial jobs are already local, varying
    // participation also changes the weights of those surveys. Remove projections
    // onto their centred columns so all three national totals remain unchanged.
    private static void PreserveWorkforce(double[] shift, double[] population, params double[][] controls)
    {
        var basis = new List<double[]>();
        double Product(double[] a, double[] b) => a.Select((v, i) => v * b[i] * population[i]).Sum();

        void Remove(double[] values, double[] direction)
        {
            var coefficient = Product(values, direction) / Product(direction, direction);
            for (var i = 0; i < values.Length; i++) values[i] -= coefficient * direction[i];
        }

        foreach (var column in controls)
        {
            var mean = Mean(column, population);
            var vector = column.Select(v => v - mean).ToArray();
            foreach (var direction in basis) Remove(vector, direction);
            if (Product(vector, vector) <= 1e-16 * population.Sum()) continue;
            Remove(shift, vector);
            basis.Add(vector);
        }
    }

    internal CountryDefinition Complete(CountryDefinition country, Scenario world, IReadOnlyDictionary<string, double> exports)
    {
        var regions = country.Regions;
        if (regions.Length < 2) return country;
        var indices = Enumerable.Range(0, regions.Length).ToArray();
        double[] Values(Func<int, double> field) => [.. indices.Select(field)];
        var initial = regions.Select(r => r.Opening ?? country.Opening ?? OpeningStatistics.Default).ToArray();
        var labor = regions.Select(r => r.Labor!).ToArray();
        var population = Values(i => regions[i].Population);
        var urban = Values(i => regions[i].OpeningUrban!.Value);
        var density = Values(i => Math.Log(1 + population[i] / Math.Max(1, regions[i].AreaKm2)));
        var meanDensity = Mean(density, population);
        var meanUrban = Mean(urban, population);
        var access = Values(i => urban[i] - meanUrban + .06 * Math.Clamp(density[i] - meanDensity, -4, 4));
        var product = Values(i => regions[i].MonthlyOutputMillions);
        var perHead = Values(i => product[i] / population[i]);
        var average = Mean(perHead, population);
        if (Uniform(perHead, .001) && !regions.Any(r => world.OriginalRegionalOutput?.ContainsKey(r.Id) == true))
        {
            // A one-degree cell may cover both the city and its hinterland.
            // Retain a smaller density gradient even within the same cell.
            var signal = Values(i => Math.Clamp(Math.Log(Output.GetValueOrDefault(regions[i].Id)?.RelativeOutput ?? 1), -1, 1));
            perHead = Spread(perHead, population, Values(i => average * (.50 * signal[i] + .36 * access[i])),
                .40 * average, 2 * average, .001);
            product = Values(i => perHead[i] * population[i]);
        }
        var relative = Values(i => Math.Clamp(Math.Log(perHead[i] / average), -.85, .85));
        var industry = Spread(Values(i => regions[i].IndustrialShare), product,
            Values(i => .06 * relative[i] - .07 * access[i] + (RegionalProfile.Specialization(regions[i].Id) switch
            {
                "Mining" or "Energy" or "Vehicles" or "Electronics" => .12,
                "Finance" or "Tourism" or "Agriculture" => -.07,
                _ => 0
            })), .001, .97);
        var activity = Activity.GetValueOrDefault(country.Id);
        var unemployment = Unemployment.GetValueOrDefault(country.Id);
        var employment = Values(i => initial[i].Employment);
        var participation = Values(i => initial[i].LaborForceShare);
        var shift = Values(i => .025 * relative[i] + (activity == null ? .012 * access[i] :
            .65 * (activity.Urban - activity.Rural) * (urban[i] - meanUrban)));
        if (Uniform(participation) && !Uniform(employment))
            PreserveWorkforce(shift, population, employment, Values(i => employment[i] * labor[i].IndustrialJobShare),
                Values(i => employment[i] * labor[i].MonthlyHoursPerJob));
        participation = Spread(participation, population, shift, .01, 1);
        var workforce = Values(i => population[i] * participation[i]);
        employment = Spread(employment, workforce, Values(i => .018 * relative[i] -
            (unemployment == null ? .019 * access[i] : (unemployment.Urban - unemployment.Rural) * (urban[i] - meanUrban))), .01, 1);
        var jobs = Values(i => workforce[i] * employment[i]);
        var industrialJobs = Spread(Values(i => labor[i].IndustrialJobShare), jobs, industry, 0, 1);
        var wage = Spread(Values(i => labor[i].WageMultiplier), product, Values(i => -.18 * relative[i]), .5, 1.5);
        var technology = Spread(Values(i => regions[i].OpeningTechnology), product,
            Values(i => regions[i].OpeningTechnology * (.075 * relative[i] + .025 * access[i])), .1, 2);
        var purchasing = Spread(Values(i => initial[i].PurchasingPower), population,
            Values(i => initial[i].PurchasingPower * .50 * relative[i]), .001, double.MaxValue);
        var education = Spread(Values(i => initial[i].EducationCoverage), population,
            Values(i => .045 * access[i] + .025 * relative[i]), .01, 1);
        var health = Spread(Values(i => initial[i].HealthCoverage), population,
            Values(i => .035 * access[i] + .02 * relative[i]), .01, 1);
        var satisfaction = Spread(Values(i => initial[i].Satisfaction), population,
            Values(i => 3 * access[i] + 4 * relative[i] + 16 * (employment[i] - initial[i].Employment)), 0, 100);

        // Industry and agriculture relative to services. Missing survey ratios
        // use rounded medians of the matched ILO country pairs.
        var survey = Hours.GetValueOrDefault(country.Id);
        var industrialGap = survey == null ? .019 : survey.Industry / survey.Services - 1;
        var farmGap = survey?.Agriculture is { } agr ? agr / survey.Services - 1 : .068;
        var farming = RuralProfile.For(country.Id)?.Farm ?? 0;
        var areaHours = AreaHours.GetValueOrDefault(country.Id);
        // Where a survey is missing, interpolate the urban premium between
        // samples with low and high agricultural employment.
        var urbanGap = areaHours == null ? -.015 + .149 * Math.Clamp((farming - .10) / .30, 0, 1)
            : areaHours.Urban / areaHours.Rural - 1;
        var hours = Spread(Values(i => labor[i].MonthlyHoursPerJob), jobs, Values(i =>
        {
            var farm = RegionalProfile.For(regions[i].Id)?.Farm ??
                Math.Min(1 - industrialJobs[i], farming * (1 - urban[i]) / Math.Max(.15, 1 - meanUrban));
            // The urban/rural contrast partly reflects the same sector mix.
            // Combine the two estimates before centring, without clipping both
            // endpoints of a high-contrast survey to the same value.
            var sector = industrialGap * industrialJobs[i] + farmGap * farm;
            return labor[i].MonthlyHoursPerJob * .5 * (sector + urbanGap * (urban[i] - meanUrban));
        }), .85 * labor[0].MonthlyHoursPerJob, 1.15 * labor[0].MonthlyHoursPerJob);

        // Work in per-capita units to detect allocations copied from population.
        double[] Energy(Func<RegionDefinition, double> field, Func<int, double> change)
        {
            var totals = Values(i => field(regions[i]));
            var rates = Values(i => totals[i] / population[i]);
            if (!Uniform(rates, .001) || totals.Sum() == 0) return totals;
            var rate = Mean(rates, population);
            var local = Spread(rates, population, Values(i => rate * change(i)), .5 * rate, 1.5 * rate, .001);
            return Values(i => local[i] * population[i]);
        }
        var demand = Energy(r => r.EssentialEnergy, i => .08 * access[i] + .05 * relative[i]);
        var industrial = Energy(r => r.IndustrialEnergy, i => .12 * relative[i] + .30 * industry[i]);
        var production = Energy(r => r.EnergyProduction, i => .06 * relative[i] + .20 * industry[i] +
            .05 * Math.Log(1 + (Power.GetValueOrDefault(regions[i].Id)?.CapacityMW ?? 0) * 1000 / population[i]));
        // Never reallocate power already committed to a supply route.
        if (indices.Any(i => production[i] < exports.GetValueOrDefault(regions[i].Id)))
            production = Values(i => regions[i].EnergyProduction);
        return country with
        {
            Regions = [.. indices.Select(i =>
            {
                var old = labor[i];
                var baseline = old.ReferenceMonthlyHoursPerJob ?? old.MonthlyHoursPerJob;
                return regions[i] with
                {
                    MonthlyOutputMillions = product[i], IndustrialShare = industry[i], OpeningTechnology = technology[i],
                    EssentialEnergy = demand[i], IndustrialEnergy = industrial[i], EnergyProduction = production[i],
                    Labor = old with
                    {
                        IndustrialJobShare = industrialJobs[i], WageMultiplier = wage[i], MonthlyHoursPerJob = hours[i],
                        // An opening difference in hours is not a reduction in capacity.
                        ReferenceMonthlyHoursPerJob = hours[i] == old.MonthlyHoursPerJob ? old.ReferenceMonthlyHoursPerJob :
                            baseline * (hours[i] / old.MonthlyHoursPerJob)
                    },
                    Opening = initial[i] with
                    {
                        Employment = employment[i], LaborForceShare = participation[i], PurchasingPower = purchasing[i],
                        EducationCoverage = education[i], HealthCoverage = health[i], Satisfaction = satisfaction[i]
                    }
                };
            })]
        };
    }
}
