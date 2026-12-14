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
        var initialRate = national?.Historical?.FirstOrDefault(y => y.Year == _opening.Opening.Year);
        var naturalIncrease = (initialRate?.BirthRate ?? 0) - (initialRate?.DeathRate ?? 0);
        // Pre-opening GDP growth already includes the growing domestic market.
        // Reduce the extra demand impulse when that expansion was well established.
        var overlap = Math.Clamp((trend - .02) / .025, 0, 1);
        trend += convergence * (.013 + Math.Max(0, .018 - trend)) +
            Math.Clamp((naturalIncrease - .014) * 1.6, 0, .028) * (1 - .5 * overlap);
        // The last measured expansion or recession can differ sharply from the 1996–99 median.
        // Keep this temporary demand impulse out of the long-run investment dividend.
        var cycle = 0d;
        double oilExpansion = 0, openingOil = 0;
        if (national?.OpeningGrowth is { } recent && national.PreOpeningGrowth is { } prior)
        {
            var population = country.Regions.Sum(r => r.Population);
            var debt = country.OpeningDebtMillions / (12 * country.Regions.Sum(r => r.MonthlyOutputMillions));
            var confidence = Math.Clamp(population / 750_000d, .15, 1) * Math.Clamp(2 - debt, 0, 1);
            // Persistent exceptional expansion in a net crude exporter can
            // signal new capacity. Require both pre-opening and current growth.
            if (prior > .08 && recent > .08 && _opening.EnergyOrigins.TryGetValue(country.Id, out var energy) &&
                energy.Extraction[0] > energy.Use[0])
            {
                openingOil = energy.Extraction[0] / 12;
                oilExpansion = Math.Clamp((Math.Min(prior, recent) - .08) / .12, 0, 1) *
                    (1 - energy.Use[0] / energy.Extraction[0]) * Math.Clamp((investment - .10) / .12, 0, 1);
            }
            var baseline = Math.Clamp(prior, 0, .05);
            // Exceptional growth before opening is a weak guide to the next cycle.
            var persistence = Math.Clamp(1 - Math.Max(0, prior - .09) * 10, 0, 1);
            var momentum = Math.Clamp(recent, -.06, .12);
            var rebound = Math.Clamp((.03 - prior) / .04, 0, 1);
            var recovery = Math.Max(0, momentum - baseline) * (.55 + .55 * rebound);
            var slowdown = Math.Min(0, momentum - baseline) * .35;
            // Do not count high investment twice. Persistent expansions can still
            // raise demand in exporters with a small domestic consumption basket.
            var expansion = Math.Max(0, Math.Min(momentum, prior) - .05) * (1 - convergence);
            var surplus = Math.Clamp((.50 - (national.ConsumptionShare ?? .60)) / .15, 0, 1);
            // Price inflation alone is not real catch-up. A return to growth
            // after a contraction can release idle productive capacity.
            var slack = Math.Clamp(-prior, 0, .055) * Math.Clamp(momentum / .02, 0, 1);
            // The price-level series is clipped and the domestic basket adjusts
            // gradually. Allow partial recovery of purchasing power only when
            // observed real activity was growing as well.
            var catchUp = Math.Clamp((national.Inflation ?? 0) - .04, 0, .15) *
                Math.Clamp(momentum / .025, 0, 1) * (.7 + .3 * rebound);
            var acceleration = recovery + expansion + .035 * surplus + .48 * catchUp + slack;
            cycle = Math.Clamp(confidence * (persistence * acceleration + slowdown) *
                (1 - .85 * convergence), -.08, .12);
        }
        return _workServices.CalibrateLabor(country with
        {
            ResearchOutputShare = national?.ResearchOutputShare ?? country.ResearchOutputShare,
            Historical = national?.Historical ?? country.Historical,
            OpeningDemand = new(Math.Clamp(national?.ConsumptionShare ?? 0.60, 0.38, 0.72),
                Math.Clamp(national?.InvestmentShare ?? 0.24, 0.09, 0.40),
                trend, saving, cycle, oilExpansion, openingOil),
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
                    OpeningInflation = national?.Inflation ?? initialRate?.Inflation ?? region.OpeningInflation,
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

    private HashSet<string>? ExposedRegions(IReadOnlyList<HazardLocation>? locations)
    {
        if (locations is not { Count: > 0 }) return null;
        return _regions.Where(region => locations.Any(point =>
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
            var priority = nation.Country.Access?.PriorityRegion;
            // Allocate an extra buffer to priority districts without increasing
            // the national stock. Less populated districts still retain reserves.
            double Weight(RegionDefinition r) => r.Population * (r.Id == priority ? 1.4 : 1);
            var totalWeight = modeled.Sum(Weight);
            foreach (var region in modeled)
            {
                var share = (double)region.Population / population;
                yield return new(region.Id, demandLeft * share, harvestLeft * region.AreaKm2 / area,
                    reference.HarvestMonth, stockLeft * (priority is null ? share : Weight(region) / totalWeight));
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
