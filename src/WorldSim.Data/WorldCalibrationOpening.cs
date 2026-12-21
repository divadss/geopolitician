using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private CountryDefinition CalibrateOpening(CountryDefinition country)
    {
        // Shift the density gradient until clipping even the densest cities preserves the national total.
        static double Urban(RegionDefinition r, double offset) =>
            r.Id == "HKG" ? 1 : r.Id == "MAC" ? .999958 :
            Math.Clamp(offset + (EconomicHistory.Province(r.Id)?.Urban ?? RegionalProfile.For(r.Id)?.Urban ??
                .22 * Math.Log10(1 + r.Population / Math.Max(1, r.AreaKm2))), 0, 1);
        var offset = .07;
        if (_opening.UrbanShares.TryGetValue(country.Id, out var share))
        {
            var target = country.Regions.Sum(r => r.Population *
                (EconomicHistory.Local(r.Id) != null ? Urban(r, 0) : share));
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
        // Use the same partial adjustment for equipment and the mature
        // component of growth when TFP comes from comparable economies.
        // Otherwise new investment earns a catch-up return on top of the original trend.
        const double peerWeight = .20;
        if (national?.EstimatedProductivity == true) tech = 1 + peerWeight * (tech - 1);
        var season = national?.ElectricityUse is { } electricityUse ? Normalize(electricityUse, 12) : null;
        // Smooth unusually strong pre-opening cycles in mature economies. Regional technology
        // and capital investment also raise output independently of the demand trend.
        var trend = Math.Clamp(national?.PreOpeningGrowth ?? .02, 0, .05);
        var maturity = Math.Clamp(((national?.Productivity ?? .35) - .35) / .65, 0, 1);
        if (national?.EstimatedProductivity == true) maturity *= peerWeight;
        trend *= 1 - .58 * maturity;
        var investment = national?.InvestmentShare ?? .24;
        var saving = national?.GrossSavingShare ?? .20;
        var external = EconomicHistory.Development(country.Id)?.ProjectShare ?? 0;
        var funded = Math.Min(investment, saving + .04 + external);
        var convergence = Math.Clamp((funded - .245) / .08, 0, 1) * (1 - maturity);
        var initialRate = national?.Historical?.FirstOrDefault(y => y.Year == _opening.Opening.Year);
        var naturalIncrease = (initialRate?.BirthRate ?? 0) - (initialRate?.DeathRate ?? 0);
        // Pre-opening GDP growth already includes the growing domestic market.
        // Reduce the extra demand impulse when that expansion was well established.
        var overlap = Math.Clamp((trend - .02) / .025, 0, 1);
        // Subsistence output is already included in real growth. Additional consumers
        // on farms translate only partly into new cash demand, especially off grid.
        var profile = RuralProfile.For(country.Id);
        var farmExposure = Math.Clamp(((profile?.Farm ?? 0) - .16) / .40, 0, 1);
        var cashConstraint = farmExposure * (1 - .7 * (profile?.Electricity ?? .5)) *
            Math.Clamp(trend / .025, 0, 1);
        trend += convergence * (.013 + Math.Max(0, .018 - trend)) +
            Math.Clamp((naturalIncrease - .014) * 1.6, 0, .028) * (1 - .5 * overlap) * (1 - .78 * cashConstraint);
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
            var acceleration = recovery + expansion + .035 * surplus + .48 * catchUp * (1 - cashConstraint) + slack;
            cycle = Math.Clamp(confidence * (persistence * acceleration + slowdown) *
                (1 - .85 * convergence), -.08, .12);
            // After a recession, a domestically funded export recovery sustains investment
            // beyond the initial demand rebound. Keep the two channels from overlapping.
            if (prior < 0 && recent > 0 && _opening.EnergyOrigins.TryGetValue(country.Id, out var fuels))
            {
                var exports = Math.Max(0, fuels.Extraction[0] - fuels.Use[0]) / Math.Max(1, fuels.Extraction[0]);
                var funding = Math.Clamp((saving - investment) / .16, 0, 1);
                var exportRecovery = exports * funding * Math.Clamp(recent / .08, 0, 1);
                trend += .024 * exportRecovery;
                cycle *= Math.Max(0, 1 - 1.22 * exportRecovery);
            }
        }
        // A net oil exporter with strong inward investment can retain a small
        // part of pre-opening growth above the trend cap. Only the opening cycle
        // changes. Dedicated capacity plans already include this channel.
        if (oilExpansion == 0 && ExporterProfile.For(country.Id) == null &&
            national?.PreOpeningGrowth is > .05 and < .10 &&
            EconomicHistory.Commerce(country.Id) is { Investment: > .05 } capital &&
            _opening.EnergyOrigins.TryGetValue(country.Id, out var crude) && crude.Extraction[0] > crude.Use[0])
        {
            var financed = Math.Clamp((capital.Investment - .05) / .05, 0, 1);
            var retained = Math.Min(.002, national.PreOpeningGrowth.Value - .05);
            cycle += retained * financed * (1 - crude.Use[0] / crude.Extraction[0]);
        }
        double openingGas = 0;
        if (ExporterProfile.For(country.Id) is { } exporter && _opening.EnergyOrigins.TryGetValue(country.Id, out var origin))
        {
            openingOil = origin.Extraction[0] / 12;
            openingGas = origin.Extraction[1] / 12;
            // Separate opening non-resource momentum from the funded
            // capacity programme. Avoid counting the same expansion twice.
            if (country.Id is "IRN" or "EGY" or "KAZ")
            {
                trend *= country.Id == "KAZ" ? .66 : .68;
                cycle *= .78;
            }
            // In high-slack economies, employment recovery already raises
            // production. In the Caspian investment corridor, local construction
            // demand precedes deliveries from the new fields.
            if (country.Id == "DZA") trend *= .53;
            if (country.Id == "AZE") trend += .018 * Math.Clamp(funded / .24, 0, 1);
            // Do not extrapolate an oil boom through the decline of mature fields.
            if (exporter.OilGrowth < -.04)
            {
                trend *= .42;
                cycle *= .32;
            }
            else if (exporter.PublicTake > .1 && exporter.GasExpansion is > .05 and < .25)
            {
                // In established exporters with limited new capacity, part of
                // opening momentum already belongs to physical extraction.
                trend *= .68;
                cycle *= .8;
            }
        }
        if (IslandEconomy.For(country.Id) is { } small)
        {
            // Short pre-opening booms in construction or export markets should not compound forever.
            cycle = Math.Clamp(.25 * cycle + 1.65 * Math.Min(0, small.DomesticGrowth), -.08, .08);
            trend = Math.Max(0, small.DomesticGrowth);
        }
        // Historic demand includes investment and productivity growth which the
        // engine also generates endogenously. Remove only the overlapping component.
        if (EconomicHistory.Emerging(country.Id) is { } economy)
        {
            // A temporary export slowdown can offset part of a strong opening cycle.
            var excess = Math.Max(0, economy.GrowthOverlap - trend);
            trend = Math.Max(0, trend - economy.GrowthOverlap);
            cycle = Math.Max(-.06, cycle - 1.65 * excess);
        }
        if (EconomicHistory.Advanced(country.Id) is { } advanced)
            trend = Math.Max(0, trend - advanced.Overlap);
        else if (EconomicHistory.Emerging(country.Id) == null && ExporterProfile.For(country.Id) == null &&
            IslandEconomy.For(country.Id) == null && national?.PreOpeningGrowth is { } priorGrowth)
        {
            // With heavy investment but weak prior growth the recovery mostly
            // reflects new capital. It already raises productive capacity.
            var overlapShare = convergence * Math.Clamp((.025 - priorGrowth) / .02, 0, 1) *
                Math.Clamp(maturity * 5, 0, 1);
            trend *= 1 - overlapShare;
            cycle *= 1 - overlapShare;
        }
        // The opening financial boom is followed by a slowdown. Commuter capacity
        // and service exports already enter the production and demand accounts.
        if (country.Id == "CHE") cycle = Math.Clamp(cycle - .036, -.05, .02);
        return _workServices.CalibrateLabor(country with
        {
            ResearchOutputShare = national?.ResearchOutputShare ?? country.ResearchOutputShare,
            Historical = national?.Historical ?? country.Historical,
            OpeningDemand = new(Math.Clamp(national?.ConsumptionShare ?? 0.60, 0.38, 0.72),
                Math.Clamp(investment, .09, 1 - Math.Clamp(national?.ConsumptionShare ?? .60, .38, .72)),
                trend, saving, cycle, oilExpansion, openingOil, openingGas, national?.IncomeShares),
            Regions = [.. country.Regions.Select(region =>
            {
                var local = _opening.Regions.GetValueOrDefault(region.Id);
                var statistics = region.Opening ?? country.Opening ?? OpeningStatistics.Default;
                var income = local?.IncomePerResident is { } observed ? statistics.PurchasingPower * observed / referenceIncome : statistics.PurchasingPower;
                var labor = region.Labor ?? (national?.MonthlyHours is { } hours
                    ? new RegionalLaborBaseline(region.IndustrialShare, hours, 1, hours) : null);
                return region with
                {
                    Name = region.Id == "DK-84" ? "Capital Region of Denmark" : region.Name,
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

    private HashSet<string>? SeismicExposure()
    {
        var exposed = ExposedRegions(_opening.Epicentres);
        if (_opening.PeakGroundAcceleration.Count == 0) return exposed;
        exposed ??= new(StringComparer.Ordinal);
        foreach (var (id, pga) in _opening.PeakGroundAcceleration)
        {
            if (!_regionById.ContainsKey(id)) throw new InvalidDataException($"Unknown GSHAP region {id}.");
            // The GSHAP high-hazard class supplements the short earthquake record.
            // PGA is in m/s². Its 475-year return level is not an event probability.
            if (pga > 2.4) exposed.Add(id);
        }
        return exposed;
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
                var supply = _opening.FoodSupply.GetValueOrDefault(nation.Id);
                var cereals = indicators?.CerealTonnes ?? supply?.CerealTonnes;
                var grainIndex = cereals is { } tonnes ? Math.Clamp(tonnes / nation.Population / 0.32, 0, 2) : 1;
                // A calorie-based balance supersedes the grain proxy, including where the harvest exceeds annual needs.
                var monthsProduced = supply?.SelfSufficiency is { } share ? 12 * share : 12.35 + (grainIndex - 1) * 1.5;
                var demandPerResident = supply?.AnnualDemand is { } annualDemand
                    ? annualDemand / 12 / nation.Population : 1 / 40_000d;
                var rural = RuralProfile.For(nation.Id);
                // Distribute the annual harvest without changing the national food balance.
                double Land(RegionDefinition r) => nation.Id is "JPN" or "BRA" or "CHE" or "ZAF" ? RegionalProfile.For(r.Id)?.Farm ?? 1 : EconomicHistory.Northern(nation.Id) ? r.Id switch
                {
                    "GRL" or "NO-21" => .035,
                    "FRO" or "ALD" => .42,
                    "DK-84" or "SE-AB" or "FI-18" or "NO-03" or "IS-0" => .09,
                    "DK-81" or "DK-83" or "DK-85" or "SE-M" => 1.65,
                    _ => Math.Clamp((1.85 - 1.1 * (r.OpeningUrban ?? .7)) *
                        Math.Clamp((70 - r.Latitude) / 10, .22, 1), .16, 1.6)
                } : nation.Id == "RUS" ? RussianHarvest(r) :
                    ExporterProfile.For(nation.Id)?.Gulf == true ? ExporterProfile.LocalSector(r.Id) switch
                    {
                        "Finance" => .12,
                        "Agriculture" => 2.8,
                        "Energy" => .7,
                        _ => 1.45 - .5 * (r.OpeningUrban ?? .65)
                    } : rural?.Farm >= .28 ?
                    Math.Clamp(1.13 - .57 * (r.OpeningUrban ?? .3) + .11 * (r.OpeningTechnology - 1), .65, 1.24) : 1;
                var average = modeled.Sum(r => Land(r) * r.Population) / Math.Max(1d, modeled.Sum(r => r.Population));
                foreach (var region in modeled)
                {
                    var demand = region.Population * demandPerResident;
                    var rain = RuralProfile.Rains(nation.Id, region);
                    var month = rain.First == 0 ? HarvestMonth(region.Latitude) : (rain.First + 1) % 12 + 1;
                    var second = rain.Second == 0 ? 0 : (rain.Second + 1) % 12 + 1;
                    var fraction = second == 0 ? 0 : .46;
                    var yield = demand * monthsProduced * Land(region) / average;
                    if (nation.Id is "BRA" or "CHE" or "ZAF")
                    {
                        // Relative production weights keep the national food account unchanged.
                        var (main, later, laterShare) = region.Id switch
                        {
                            "ZA-WC" or "ZA-NC" => (11, 3, .24),
                            _ when nation.Id == "ZAF" => (5, 10, .18),
                            "CH-TI" or "CH-VS" or "CH-VD" or "CH-GE" => (9, 6, .28),
                            "CH-UR" or "CH-GR" or "CH-OW" or "CH-AI" => (9, 7, .19),
                            _ when nation.Id == "CHE" => (8, 10, .25),
                            "BR-MT" or "BR-MS" or "BR-GO" or "BR-PR" => (3, 7, .28),
                            "BR-RS" or "BR-SC" => (4, 11, .19),
                            "BR-BA" or "BR-PE" or "BR-AL" or "BR-SE" or "BR-CE" or "BR-PB" or "BR-RN" => (6, 11, .32),
                            "BR-AM" or "BR-AC" or "BR-PA" or "BR-AP" or "BR-RR" => (5, 10, .36),
                            _ => (4, 9, .24)
                        };
                        var crop = new StapleRegion(region.Id, demand, yield, main, 0,
                            SecondHarvest: later, SecondShare: laterShare, YieldPotential: Math.Clamp(region.OpeningTechnology, .1, 2))
                        { ContinuousShare = nation.Id == "CHE" ? .55 : .38 };
                        var monthly = yield / 12;
                        var deficit = 0d;
                        var bridge = 0d;
                        for (var m = 1; m <= 12; m++)
                        {
                            deficit += monthly - yield * crop.Fraction(m);
                            bridge = Math.Max(bridge, deficit);
                        }
                        yield return crop with { OpeningStock = bridge + 3 * demand };
                        continue;
                    }
                    if (nation.Id == "JPN")
                    {
                        var autumn = region.Latitude >= 39 ? 10 : region.Latitude < 30 ? 7 : 9;
                        var crop = new StapleRegion(region.Id, demand, yield, autumn, 0,
                            SecondHarvest: autumn == 7 ? 11 : 6, SecondShare: .21)
                        { ContinuousShare = .38 };
                        var gap = 0d;
                        var bridge = 0d;
                        for (var m = 1; m <= 12; m++)
                        {
                            gap += Math.Min(demand, yield / 12) - yield * crop.Fraction(m);
                            bridge = Math.Max(bridge, gap);
                        }
                        yield return crop with { OpeningStock = bridge + demand * (region.Id == "JP-47" ? 5 : 3.5) };
                        continue;
                    }
                    if (EconomicHistory.Northern(nation.Id))
                    {
                        var remote = region.Id is "GRL" or "FRO" or "NO-21" or "ALD";
                        var continuous = remote ? .9 : nation.Id is "DNK" or "ISL" ? .62 : .46;
                        var harvest = region.Latitude >= 58 ? 9 : 8;
                        var bridge = Math.Max(0, Math.Min(demand, yield / 12) - yield * continuous / 12) * (harvest - 1);
                        yield return new StapleRegion(region.Id, demand, yield, harvest,
                            bridge + demand * (remote ? 4 : 1.6))
                        { ContinuousShare = continuous };
                        continue;
                    }
                    if (EconomicHistory.Emerging(nation.Id) is { FoodReserve: > 0 } farming && supply?.Grant == null)
                    {
                        var irrigated = RegionalProfile.For(region.Id)?.Irrigated ?? farming.Irrigated;
                        var tropical = Math.Abs(region.Latitude) < 14;
                        var rice = nation.Id is "BGD" or "PHL" or "VNM" or "IDN";
                        var winter = region.Latitude < 0 ? 9 : region.Latitude > 28 ? 5 : 4;
                        var main = region.Latitude < 0 ? 3 : region.Id is "IN-TN" or "IN-KL" or "IN-AP" ? 11 : 10;
                        var crop = new StapleRegion(region.Id, demand, yield, main, 0,
                            SecondHarvest: winter, SecondShare: (rice ? .33 : .21) + .34 * irrigated)
                        { ContinuousShare = tropical || rice ? .45 : .26 };
                        if (RegionalProfile.RegionalMarket(nation.Id))
                        {
                            var calendar = nation.Id switch
                            {
                                "IDN" => (3, 8),
                                "MYS" => (2, 7),
                                "LKA" => (3, 9),
                                "VNM" when region.Latitude < 12 => (3, 8),
                                "THA" when region.Latitude < 11 => (2, 8),
                                "THA" when region.Latitude >= 17 => (10, 4),
                                "MMR" or "KHM" => (12, 5),
                                _ => (11, 4)
                            };
                            // Intensive irrigated districts can harvest a third
                            // time. Redistribute the existing annual volume.
                            var third = irrigated >= .60 && nation.Id is "THA" or "VNM";
                            // Non-seasonal production stays in the same staple balance.
                            crop = crop with
                            {
                                HarvestMonth = calendar.Item1,
                                SecondHarvest = calendar.Item2,
                                SecondShare = third ? .31 : .11 + .47 * irrigated,
                                ThirdHarvest = third ? (calendar.Item1 == 3 ? 11 : 8) : 0,
                                ThirdShare = third ? .19 : 0,
                                ContinuousShare = tropical ? .44 : .30
                            };
                        }
                        double deficit = 0, bridge = 0;
                        for (var m = 1; m <= 12; m++)
                        {
                            deficit += Math.Min(demand, yield / 12) - yield * crop.Fraction(m);
                            bridge = Math.Max(bridge, deficit);
                        }
                        yield return crop with { OpeningStock = bridge + demand * farming.FoodReserve };
                        continue;
                    }
                    if (DrylandProfile.For(nation.Id) is { } basin && supply?.Grant == null && rain.First == 0 && nation.Id != "SAU")
                    {
                        // Early grain in the south, later grain on the plateau,
                        // autumn crops and a steady component in the same unit.
                        var first = region.Latitude switch { < 27 => 4, < 32 => 5, < 36 => 6, _ => 7 };
                        var crop = new StapleRegion(region.Id, demand, yield, first, 0,
                            SecondHarvest: first + 4, SecondShare: .34)
                        { ContinuousShare = .38 };
                        double balance = 0, bridge = 0;
                        for (var m = 1; m <= 12; m++)
                        {
                            balance += Math.Min(demand, yield / 12) - yield * crop.Fraction(m);
                            bridge = Math.Max(bridge, balance);
                        }
                        yield return crop with { OpeningStock = bridge + demand * basin.Buffer };
                        continue;
                    }
                    // Bridge the longest cumulative deficit before the next crop. Allow
                    // for normal imports rather than stockpiling a full year's deficit.
                    var cover = 0d;
                    for (int m = 1; m <= 12; m++)
                    {
                        var prior = (m > month ? 1 - fraction : 0) + (second > 0 && m > second ? fraction : 0);
                        cover = Math.Max(cover, (m - 1) * Math.Min(1, monthsProduced / 12) - prior * monthsProduced);
                    }
                    if (demand > 0 && (second > 0 || rain.First > 0 && rural?.Smallholders >= .45))
                    {
                        // Carry rain-fed crops through the lean season, even when it
                        // falls across New Year. Do not assume timely replenishment of
                        // a modest domestic deficit or perfect yields on rain-fed farms.
                        var nextCycle = 12 + (second == 0 ? month : Math.Min(month, second)) - 1;
                        var buffer = .12 * Math.Clamp(1 - (rural?.Productivity ?? 1), 0, 1);
                        var expected = yield / demand * (1 - buffer);
                        var shortage = Math.Clamp(nextCycle - expected - cover, 0, 2.5);
                        cover += shortage;
                    }
                    if (IslandEconomy.For(nation.Id) is { } island)
                    {
                        var later = (month + 5) % 12 + 1;
                        yield return new(region.Id, demand, yield, month, demand * island.FoodMonths,
                            SecondHarvest: later, SecondShare: .46)
                        { ContinuousShare = .78 };
                        continue;
                    }
                    var reserve = .75 + .75 * (rural?.Electricity ?? .6);
                    // A pledged donor cannot turn incoming cargo into relief. Keep
                    // domestic stocks through the programme plus its protected floor.
                    if (supply?.Grant is { } grant && grant.FirstMonth.Year == _world.Start.Year)
                    {
                        cover = Math.Max(cover, Math.Min(month - 1, grant.FinalMonth.Month));
                        reserve = 3;
                    }
                    var productivity = Math.Clamp((rural?.Productivity ?? 1) * region.OpeningTechnology, .1, 2);
                    yield return new(region.Id, demand, yield, month, demand * (cover + reserve),
                        SecondHarvest: second, SecondShare: fraction, YieldPotential: productivity);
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
            var weights = RegionalHarvestWeights(nation);
            var harvestWeight = weights is null ? area : modeled.Sum(r => weights[r.Id]);
            var priority = nation.Country.Access?.PriorityRegion;
            // Allocate an extra buffer to priority districts without increasing
            // the national stock. Less populated districts still retain reserves.
            double Weight(RegionDefinition r) => r.Population * (r.Id == priority ? 1.4 : 1);
            var totalWeight = modeled.Sum(Weight);
            foreach (var region in modeled)
            {
                var share = (double)region.Population / population;
                var production = (weights?[region.Id] ?? region.AreaKm2) / harvestWeight;
                var stored = priority != null ? Weight(region) / totalWeight :
                    weights is null ? share : (share + production) / 2;
                yield return new(region.Id, demandLeft * share, harvestLeft * production,
                    reference.HarvestMonth, stockLeft * stored);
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

    private IEnumerable<RegionalServiceDefinition> OpeningServices(Nation nation,
        IReadOnlyDictionary<string, RegionalServiceDefinition> prior)
    {
        var regions = nation.Country.Regions;
        var calibration = _opening.Countries.GetValueOrDefault(nation.Id);
        var primary = calibration?.PrimarySchool;
        var pupilsPerTeacher = calibration?.PupilsPerTeacher ?? 18;
        var schools = regions.Select(r => prior.GetValueOrDefault(r.Id)?.Education ??
            _workServices.School(r.Id, pupilsPerTeacher)).ToArray();
        var entrants = Allocate(primary?.AnnualCohort, i => schools[i]?.Demand);
        var teachers = Allocate(primary?.IntakeTeachers, i => schools[i]?.StaffFte, whole: false);
        var hospitals = regions.Select(r => _workServices.Hospital(r.Id)).ToArray();
        var localCare = regions.Select((r, i) => prior.GetValueOrDefault(r.Id)?.Healthcare ?? hospitals[i]?.Healthcare).ToArray();
        // Insurer cases and institutional beds cover a broader scope than curative
        // care. Use their geographic shares to apportion the national residual.
        var patients = Allocate(calibration?.AnnualDischarges / 12d, i => localCare[i]?.Demand,
            weights: i => hospitals[i]?.InsuredAdmissions);
        var beds = Allocate(calibration?.CurativeBeds, i => _workServices.CurativeBeds(regions[i].Id),
            weights: i => hospitals[i]?.InstitutionalBeds);
        for (var i = 0; i < regions.Length; i++)
        {
            var region = regions[i];
            var known = prior.GetValueOrDefault(region.Id);
            var opening = region.Opening ?? nation.Country.Opening ?? OpeningStatistics.Default;
            var education = schools[i] ?? Capacity((int?)entrants[i] ?? Count(region.Population * .014),
                opening.EducationCoverage, pupilsPerTeacher, .13, teachers[i]);
            int? treatments = beds[i] is { } count
                ? (int)Math.Round(count * (365d / 12) * .85 / (calibration?.AverageHospitalStay ?? 9.5)) : null;
            var physicians = hospitals[i] is { InpatientPhysicians: { } staff, InstitutionalBeds: { } stock }
                ? staff * beds[i] / stock : null;
            var healthcare = localCare[i] ?? Capacity((int?)patients[i] ?? Count(region.Population * .013),
                opening.HealthCoverage, 10, .1, physicians, treatments);
            yield return new(region.Id, education, healthcare, known?.AdmissionMonth ?? calibration?.SchoolAdmissionMonth);
        }

        static ServiceCapacityDefinition Capacity(int demand, double coverage, int unitsPerStaff, double budget,
            double? staff = null, int? physical = null)
        {
            var funded = demand == 0 ? 0 : Count(demand * Math.Clamp(coverage, .15, 1));
            return new(demand, funded, physical ?? Count(demand * 1.18), staff ?? (double)(physical ?? funded) / unitsPerStaff,
                unitsPerStaff, budget);
        }

        // Deduct observed local values first. Cumulative rounding preserves the remaining national total.
        double?[] Allocate(double? total, Func<int, double?> local, bool whole = true, Func<int, int?>? weights = null)
        {
            var values = Enumerable.Range(0, regions.Length).Select(local).ToArray();
            if (total is null) return values;
            var missing = Enumerable.Range(0, regions.Length).Where(i => values[i] is null).ToArray();
            var observed = weights != null && missing.All(i => weights(i) > 0);
            long Weight(int i) => observed ? weights!(i)!.Value : regions[i].Population;
            var population = missing.Sum(Weight);
            if (population == 0) return values;
            var balance = Math.Max(0, total.Value - values.Sum(v => v ?? 0));
            long people = 0;
            var allocated = 0d;
            foreach (var i in missing)
            {
                people += Weight(i);
                var target = balance * people / population;
                if (whole) target = Math.Round(target);
                values[i] = target - allocated;
                allocated = target;
            }
            return values;
        }
    }

    // Relative food output per resident. The national harvest is fixed by the food balance.
    private static double RussianHarvest(RegionDefinition region) => region.Id switch
    {
        "RU-KDA" or "RU-STA" or "RU-ROS" or "RU-ALT" or "RU-BEL" or "RU-VOR" or "RU-TAM" or "RU-KRS" => 1.85,
        "RU-SAR" or "RU-ORE" or "RU-VGG" or "RU-OMS" or "RU-TA" or "RU-BA" or "RU-KGN" => 1.36,
        "RU-MOS" or "RU-SPE" => .08,
        "RU-YAN" or "RU-KHM" or "RU-CHU" or "RU-NEN" or "RU-SA" or "RU-MAG" or "RU-MUR" => .18,
        _ => Math.Clamp(1.33 - .045 * Math.Max(0, region.Latitude - 50) - .32 * (region.OpeningUrban ?? .6), .25, 1.45)
    };

    private static double[] Normalize(IReadOnlyList<double> values, double total)
    {
        var sum = values.Sum();
        return [.. values.Select(value => value / sum * total)];
    }
}
