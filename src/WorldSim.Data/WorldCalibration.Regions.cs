using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    // Use regional observations for relative levels. National accounts and workforce remain the controls.
    private CountryDefinition RegionalAccounts(CountryDefinition country)
    {
        if (_world.Id != "world-2000" || country.Opening is not { } national) return country;
        var agricultural = RuralProfile.For(country.Id)?.Farm >= .28;
        var estimate = RegionalProfile.ModelRegions(country.Id) && country.Id != "USA";
        var rows = country.Regions.Where(r => RegionalProfile.For(r.Id) != null ||
            (estimate || agricultural) && r.Population > 1000 && r.Id is not ("HKG" or "MAC")).ToArray();
        if (rows.Length < 2) return country;
        var profiles = rows.ToDictionary(r => r.Id, r => RegionalProfile.For(r.Id) ?? RegionalProfile.Estimate(r));
        OpeningStatistics Initial(RegionDefinition r) => r.Opening ?? national;
        var output = rows.Sum(r => r.MonthlyOutputMillions);
        var people = rows.Sum(r => (double)r.Population);
        var workforce = rows.Sum(r => r.Population * Initial(r).LaborForceShare);
        var jobless = rows.Sum(r => r.Population * Initial(r).LaborForceShare * (1 - Initial(r).Employment));
        // Published regional accounts take precedence over spatial income estimates.
        var uniform = !rows.Any(r => _world.OriginalRegionalOutput?.ContainsKey(r.Id) == true) &&
            (country.Id == "IND" || RegionalProfile.RegionalMarket(country.Id) ||
             rows.Max(r => r.MonthlyOutputMillions / r.Population) / rows.Min(r => r.MonthlyOutputMillions / r.Population) < 1.001);
        if (agricultural && uniform)
            foreach (var r in rows.Where(r => RegionalProfile.For(r.Id) == null))
                profiles[r.Id] = profiles[r.Id] with { Income = RuralProfile.RegionalIncome(r) };
        var observed = rows.Where(r => profiles[r.Id].Income is > 0).ToArray();
        var reference = observed.Length == 0 ? 1 :
            observed.Sum(r => r.Population * profiles[r.Id].Income!.Value) / observed.Sum(r => (double)r.Population);
        var provincialTotal = rows.Sum(r => EconomicHistory.Province(r.Id)?.Output ?? 0);
        // Separate statistical territories retain their own opening GDP.
        var accounts = rows.Where(r => profiles[r.Id].Output.HasValue &&
            _world.OriginalRegionalOutput?.ContainsKey(r.Id) != true).ToArray();
        var published = accounts.Sum(r => profiles[r.Id].Output ?? 0);
        var domestic = accounts.Sum(r => r.MonthlyOutputMillions);
        double Value(RegionDefinition r) => published > 0 ? profiles[r.Id].Output is { } amount &&
            _world.OriginalRegionalOutput?.ContainsKey(r.Id) != true ? domestic * amount / published : r.MonthlyOutputMillions :
            EconomicHistory.Province(r.Id) is { } province ?
            output * province.Output / provincialTotal : uniform ? output * r.Population / people *
            (profiles[r.Id].Income ?? reference) / reference : r.MonthlyOutputMillions;
        double Relative(RegionDefinition r) => Math.Clamp(Value(r) * people / (r.Population * output), .42, 2.6);
        double Participation(RegionDefinition r) => EconomicHistory.Province(r.Id) is { } province ?
            province.Employed / (double)r.Population : AmericanState.For(r.Id) is { } us ?
            us.LaborForce / (double)r.Population : profiles[r.Id].Activity ?? .65 * Math.Pow(Relative(r), .12);
        var scale = workforce / rows.Sum(r => r.Population * Participation(r));
        double Risk(RegionDefinition r) => profiles[r.Id].Unemployment ?? (1 - Initial(r).Employment) / Math.Sqrt(Relative(r));
        var riskScale = jobless / Math.Max(1e-8, rows.Sum(r => r.Population * Participation(r) * scale * Risk(r)));
        double Industry(RegionDefinition r) => profiles[r.Id].Industry ?? r.IndustrialShare;
        var industry = rows.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare);
        // Venezuela's national series reports zero through this window. Estimate value added
        // separately from the ILO employment share, since oil is capital intensive.
        if (country.Id == "VEN" && industry == 0) industry = output * .37;
        double Employed(RegionDefinition r) => r.Population * Participation(r) * scale *
            Math.Clamp(1 - Risk(r) * riskScale, .01, 1);
        var employmentScale = country.Id == "VEN" ? .2298898393 * rows.Sum(Employed) /
            rows.Sum(r => Employed(r) * Industry(r)) : 1;
        var branchScale = industry / Math.Max(.001, rows.Sum(r => Value(r) * Industry(r)));
        // Pay per worker already reflects output per head. Moderate this differential for national wage bargaining.
        double Wage(RegionDefinition r) => EconomicHistory.Province(r.Id) is { } province ?
            province.Wage * Participation(r) * r.Population / Value(r) : AmericanState.For(r.Id) is { } us ?
            Math.Clamp(us.Earnings / 37000d * Participation(r) / national.LaborForceShare / Relative(r), .67, 1.24)
            : Math.Pow(Relative(r), -.18);
        double RealIncome(RegionDefinition r) => EconomicHistory.Province(r.Id) is { } province ?
            province.Wage / Math.Pow(Relative(r), .25) : AmericanState.For(r.Id) is { } us
            ? us.PerCapita / 30000d / (.66 + .34 * us.Rent / 602d) : Math.Pow(Relative(r), .52);
        var wageScale = output / rows.Sum(r => Value(r) * Wage(r));
        var incomeScale = people / rows.Sum(r => r.Population * RealIncome(r));
        double Technology(RegionDefinition r) => AmericanState.For(r.Id) is { } data ?
            Math.Clamp(.96 + .09 * Math.Log(Relative(r)) + .65 * (data.Tech - .07), .8, 1.22) :
            Math.Pow(Relative(r), .18) * profiles[r.Id].Research;
        // Keep the output-weighted national technology baseline when introducing local dispersion.
        var large = RegionalProfile.ModelRegions(country.Id) || agricultural || country.Id is "CHE" or "JPN" or "VEN" or "ZAF";
        var techScale = large && rows.Any(r => r.OpeningTechnology > 0) ? rows.Sum(r => Value(r) * r.OpeningTechnology) /
            rows.Sum(r => Value(r) * r.OpeningTechnology * Technology(r)) : 1;
        RegionDefinition ApplyRegion(RegionDefinition r)
        {
            if (!profiles.ContainsKey(r.Id)) return r;
            var baseline = Initial(r);
            var relative = Relative(r);
            var jobs = Math.Clamp(1 - Risk(r) * riskScale, .01, 1);
            var industryShare = Math.Clamp(Industry(r) * branchScale, .015, .95);
            var access = Math.Log(relative);
            var tech = Technology(r) * techScale;
            return r with
            {
                MonthlyOutputMillions = Value(r),
                IndustrialShare = industryShare,
                Labor = new(country.Id == "VEN" ? Industry(r) * employmentScale : industryShare, (r.Labor?.MonthlyHoursPerJob ?? 160) *
                    (country.Id is "JPN" or "VEN" ? 1 + .16 * (industryShare - .325) : 1),
                    Wage(r) * wageScale, r.Labor?.ReferenceMonthlyHoursPerJob),
                OpeningTechnology = r.OpeningTechnology * tech,
                Opening = baseline with
                {
                    LaborForceShare = Participation(r) * scale,
                    Employment = jobs,
                    PurchasingPower = baseline.PurchasingPower * RealIncome(r) * incomeScale,
                    EducationCoverage = Math.Clamp(baseline.EducationCoverage + .05 * access, .01, 1),
                    HealthCoverage = Math.Clamp(baseline.HealthCoverage + .045 * access, .01, 1),
                    Satisfaction = Math.Clamp(baseline.Satisfaction + 5 * access + 16 * (jobs - baseline.Employment), 0, 100)
                }
            };
        }
        return country with { Regions = [.. country.Regions.Select(ApplyRegion)] };
    }
}
