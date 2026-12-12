using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private CountryDefinition CalibrateOpening(CountryDefinition country)
    {
        // Shift the density gradient until clipping even the densest cities preserves the national total.
        static double Urban(RegionDefinition r, double offset) =>
            Math.Clamp(offset + .22 * Math.Log10(1 + r.Population / Math.Max(1, r.AreaKm2)), 0, 1);
        var offset = .07;
        if (_opening.UrbanShares.TryGetValue(country.Id, out var share))
        {
            var target = country.Regions.Sum(r => r.Population) * share;
            double low = -3, high = 1;
            for (int step = 0; step < 36; step++)
            {
                offset = (high + low) / 2;
                if (country.Regions.Sum(r => Urban(r, offset) * r.Population) < target) low = offset;
                else high = offset;
            }
        }
        var national = _opening.Countries.GetValueOrDefault(country.Id);
        var incomeCoverage = country.Regions.Where(region => _opening.Regions.GetValueOrDefault(region.Id)?.IncomePerResident is not null).ToArray();
        var referenceIncome = incomeCoverage.Length == 0 ? 1 :
            incomeCoverage.Sum(region => (double)_opening.Regions[region.Id].IncomePerResident!.Value * region.Population) /
            incomeCoverage.Sum(region => region.Population);
        var tech = national?.Productivity is { } productivity ? Math.Clamp(Math.Sqrt(productivity), 0.4, 1.6) : 1;
        var season = national?.ElectricityUse is { } electricityUse ? Normalize(electricityUse, 12) : null;
        // Smooth unusually strong pre-opening cycles in mature economies. Regional technology
        // and capital investment also raise output independently of the demand trend.
        var trend = Math.Clamp(national?.PreOpeningGrowth ?? .02, 0, .05);
        var maturity = Math.Clamp(((national?.Productivity ?? .35) - .35) / .65, 0, 1);
        trend *= 1 - .58 * maturity;
        var investment = national?.InvestmentShare ?? .24;
        var saving = national?.GrossSavingShare ?? .20;
        var funded = Math.Min(investment, saving + .04);
        var convergence = Math.Clamp((funded - .245) / .08, 0, 1) * (1 - maturity);
        var initialRate = national?.Historical is { Count: > 0 } series ? series[0] : null;
        var naturalIncrease = (initialRate?.BirthRate ?? 0) - (initialRate?.DeathRate ?? 0);
        // Investment supports catch-up. Fast population growth also expands domestic demand.
        trend += convergence * (.013 + Math.Max(0, .018 - trend)) +
            Math.Clamp((naturalIncrease - .014) * 1.6, 0, .028);
        return _workServices.CalibrateLabor(country with
        {
            ResearchOutputShare = national?.ResearchOutputShare ?? country.ResearchOutputShare,
            Historical = national?.Historical ?? country.Historical,
            OpeningDemand = new(Math.Clamp(national?.ConsumptionShare ?? 0.60, 0.38, 0.72),
                Math.Clamp(national?.InvestmentShare ?? 0.24, 0.09, 0.40),
                trend, national?.GrossSavingShare ?? 0.20),
            Regions = [.. country.Regions.Select(region =>
            {
                var local = _opening.Regions.GetValueOrDefault(region.Id);
                var statistics = region.Opening ?? country.Opening ?? OpeningStatistics.Default;
                var income = local?.IncomePerResident is { } observed ? statistics.PurchasingPower * observed / referenceIncome : statistics.PurchasingPower;
                var labor = region.Labor ?? (national?.MonthlyHours is { } hours
                    ? new RegionalLaborBaseline(region.IndustrialShare, hours, 1, hours) : null);
                return region with
                {
                    OpeningUrban = Urban(region, offset),
                    Opening = local is null ? region.Opening : statistics with
                    {
                        Employment = local.Unemployment is { } unemployment ? 1 - unemployment : statistics.Employment,
                        PurchasingPower = income,
                    },
                    Labor = labor,
                    OpeningTechnology = national?.Productivity is null ? region.OpeningTechnology : tech,
                    OpeningInflation = national?.Inflation ?? region.OpeningInflation,
                    HouseholdEnergySeason = season ?? region.HouseholdEnergySeason,
                };
            })],
        });
    }

    private IndustrialTradeLink[] IndustrialTrade()
    {
        if (_opening.IndustrialTrade is not { Count: > 0 } links) return [];
        var hubs = _nations.ToDictionary(nation => nation.Id, nation => nation.Country.Regions
            .MaxBy(region => region.MonthlyOutputMillions * region.IndustrialShare)!.Id, StringComparer.Ordinal);
        return [.. links.Select(link =>
        {
            if (!hubs.TryGetValue(link.FromCountryId, out var from) || !hubs.TryGetValue(link.ToCountryId, out var to))
                throw new InvalidDataException("Unknown country in the industrial trade calibration.");
            return new IndustrialTradeLink(from, to, link.MonthlyValueUsdMillions);
        })];
    }

    private HashSet<string>? VolcanicRegions()
    {
        if (_opening.Volcanoes is not { Count: > 0 } volcanoes) return null;
        return _regions.Where(region => volcanoes.Any(point =>
                Math.Abs(point.Latitude - region.Latitude) < 3 &&
                Distance(region.Latitude, region.Longitude, point.Latitude, point.Longitude) <= 300))
            .Select(region => region.Id).ToHashSet(StringComparer.Ordinal);
    }

    private IEnumerable<StapleRegion> CalibratedFood(FoodMarketDefinition original)
    {
        var known = original.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        foreach (var nation in _nations)
        {
            var modeled = nation.Country.Regions.Where(region => !known.ContainsKey(region.Id)).ToArray();
            if (modeled.Length == 0) continue;
            var indicators = _opening.Countries.GetValueOrDefault(nation.Id);
            var reference = indicators?.Food;
            if (reference is null)
            {
                var cerealPerResident = indicators?.CerealTonnes is { } tonnes ? tonnes / nation.Population : (double?)null;
                var selfSupply = cerealPerResident is { } local ? Math.Clamp(local / 0.32, 0, 2) : 1;
                foreach (var region in modeled)
                {
                    var demand = region.Population / 40_000d;
                    var month = HarvestMonth(region.Latitude);
                    // Grain output is one component of the aggregate food unit. The remaining supply is estimated.
                    yield return new(region.Id, demand, demand * (12.35 + (selfSupply - 1) * 1.5), month, demand * (month + 2.5));
                }
                continue;
            }

            var pilots = nation.Country.Regions.Where(region => known.ContainsKey(region.Id)).Select(region => known[region.Id]).ToArray();
            var demandLeft = reference.AnnualDemand / 12 - pilots.Sum(item => item.MonthlyDemand);
            var harvestLeft = reference.AnnualHarvest - pilots.Sum(item => item.AnnualHarvest);
            var stockLeft = reference.OpeningStock - pilots.Sum(item => item.OpeningStock);
            if (demandLeft <= 0 || harvestLeft < 0 || stockLeft < 0)
                throw new InvalidDataException($"The food totals for {nation.Id} must cover its authored regional pilots.");
            var population = modeled.Sum(region => region.Population);
            var area = modeled.Sum(region => region.AreaKm2);
            foreach (var region in modeled)
            {
                var share = (double)region.Population / population;
                yield return new(region.Id, demandLeft * share, harvestLeft * region.AreaKm2 / area,
                    reference.HarvestMonth, stockLeft * share);
            }
        }
    }

    private IEnumerable<MigrationRoute> CalibratedMigration(MigrationDefinition existing)
    {
        foreach (var pilot in _opening.Migration)
        {
            if (!_owners.TryGetValue(pilot.FromRegionId, out var origin) ||
                !_owners.TryGetValue(pilot.ToRegionId, out var target)) continue;
            if (origin.Id == target.Id) throw new InvalidDataException("A registered cross-border flow requires two countries.");
            var existingPairs = existing.Routes.Where(route => _owners[route.FromRegionId].Id == origin.Id &&
                _owners[route.ToRegionId].Id == target.Id).Sum(route => route.BaseMonthlyDemand);
            var firstShare = (double)_regionById[pilot.FromRegionId].Population / origin.Population;
            var secondShare = (double)_regionById[pilot.ToRegionId].Population / target.Population;
            var unallocated = Math.Max(0, pilot.AnnualRegisteredMoves / 12d - existingPairs);
            var demand = (int)Math.Round(unallocated * firstShare * secondShare);
            if (demand == 0) continue;
            yield return new("calibrated-" + pilot.FromRegionId + "-to-" + pilot.ToRegionId,
                pilot.FromRegionId, pilot.ToRegionId, 2 * demand, demand);
        }
    }

    private Dictionary<string, int> EstimatedHospitalBeds()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var nation in _nations)
        {
            if (_opening.Countries.GetValueOrDefault(nation.Id)?.CurativeBeds is not { } beds) continue;
            var missing = nation.Country.Regions.Where(region => _workServices.CurativeBeds(region.Id) is null).ToArray();
            var known = nation.Country.Regions.Sum(region => _workServices.CurativeBeds(region.Id) ?? 0);
            var available = Math.Max(0, beds - known);
            var population = missing.Sum(region => region.Population);
            foreach (var region in missing)
                result.Add(region.Id, (int)Math.Round((double)available * region.Population / population));
        }
        return result;
    }

    private static double[] Normalize(IReadOnlyList<double> values, double total)
    {
        var sum = values.Sum();
        return [.. values.Select(value => value / sum * total)];
    }
}
