using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class InterventionMarket
{
    private void DemographyAndOutput()
    {
        var metric = _metric.Id;
        var before = _all.Sum(People);
        var target = _targets.Sum(People);
        var area = _targets.Sum(i => _definitions[i].AreaKm2);
        var nominal = _targets.Sum(i => _regions[i].NominalOutput / _rates[i]) * 12;
        var real = _targets.Sum(i => _regions[i].RealOutput / _reference[i]) * 12;
        var originalReal = _all.Sum(i => _regions[i].RealOutput / _reference[i]);
        var originalNominal = _all.Sum(i => _regions[i].NominalOutput / _rates[i]);
        // Per-capita output uses the same production change and price basis as GDP.
        // Only an explicit population or density order changes the resident register.
        var peopleFactor = metric is "density" or "population" ? _factor : 1;
        var outputFactor = metric is "gdp" or "realGdp" or "perCapita" ? _factor : 1;
        // Round cumulative quotas, so a change of one resident is allocated once.
        double cumulative = 0, carry = 0;
        long allocated = 0;
        if (peopleFactor != 1)
        {
            foreach (var i in _targets)
            {
                var r = _regions[i];
                var effect = Effect(i);
                var prior = People(i);
                var exact = (prior + effect.Remainder) * peopleFactor;
                carry += effect.Remainder;
                cumulative += exact - prior;
                if (!double.IsFinite(cumulative) || Math.Abs(cumulative) >= long.MaxValue / 2d) throw Invalid();
                var change = (long)Math.Round(cumulative) - allocated;
                var count = prior + change;
                if (count < 1 || count > int.MaxValue) throw Invalid();
                allocated += change;
                effect = effect with { Population = effect.Population + change, Remainder = exact - count };
                _presence[r.Id] = _presence.GetValueOrDefault(r.Id) + change;
                if (r.Accounts is { } accounts)
                    r = r with { Accounts = accounts with { LaborForce = accounts.LaborForce * count / prior } };
                if (r.Housing is { } homes)
                    r = r with
                    {
                        Housing = homes with
                        {
                            Vacancy = Math.Max(0, 1 - count /
                        Math.Max(1, homes.Homes * (r.District?.HouseholdSize ?? 2.55) * (1 - (r.District?.Damage ?? 0))))
                        }
                    };
                SetEffect(i, effect);
                _regions[i] = r;
            }
        }
        var residents = target + allocated;
        if (outputFactor != 1)
        {
            foreach (var i in _targets)
            {
                var r = _regions[i];
                var increment = r.NominalOutput * (outputFactor - 1);
                var a = r.Accounts;
                _regions[i] = r with
                {
                    NominalOutput = Valid(r.NominalOutput * outputFactor),
                    RealOutput = Valid(r.RealOutput * outputFactor),
                    OutputExpenditure = r.OutputExpenditure + increment,
                    Accounts = a == null ? null : a with
                    {
                        RealGdp = a.RealGdp * outputFactor,
                        Production = a.Production with { PlayerOutput = a.Production.PlayerOutput + increment },
                        Expenditure = a.Expenditure with { PlayerOutput = a.Expenditure.PlayerOutput + increment }
                    }
                };
                SetEffect(i, Effect(i) with { Productivity = Valid(Effect(i).Productivity * outputFactor, .001, 1000) });
            }
        }
        Record("gdp", nominal, nominal * outputFactor, "mil. USD/rok");
        Record("realGdp", real, real * outputFactor, "mil. USD/rok");
        Record("population", target, residents, "os.");
        Record("Reálné HDP na obyvatele", real * 1e6 / target, real * outputFactor * 1e6 / residents, "USD/rok");
        if (peopleFactor != 1 && allocated == 0) Record("Zbytek populace", carry, cumulative, "os.");
        if (area > 0) Record("density", target / area, residents / area, "os./km²");
        Record("perCapita", nominal * 1e6 / target, nominal * outputFactor * 1e6 / residents, "USD/rok");
        var total = before + allocated;
        var newReal = _all.Sum(i => _regions[i].RealOutput / _reference[i]);
        var newNominal = _all.Sum(i => _regions[i].NominalOutput / _rates[i]);
        if (_order.Region != null)
        {
            Record("HDP země", originalNominal * 12, newNominal * 12, "mil. USD/rok");
            Record("Obyvatelstvo země", before, total, "os.");
            Record("HDP na obyvatele země", originalNominal * 12e6 / before, newNominal * 12e6 / total, "USD/rok");
        }
        if (_country.Development is { } d)
        {
            var ages = d.Ages;
            long Scale(long n) => (long)Math.Round(n * ((double)total / before));
            var children = Scale(ages.Children);
            var seniors = Math.Min(total - children, Scale(ages.Seniors));
            _country = _country with
            {
                Development = d with
                {
                    Observation = d.Observation with
                    {
                        Population = allocated == 0 ? d.Observation.Population : total,
                        RealOutputUsd = newReal,
                        NominalOutputUsd = newNominal
                    },
                    Ages = allocated == 0 ? ages : ages with
                    {
                        Children = children,
                        Seniors = seniors,
                        WorkingAge = total - children - seniors,
                        Bands = ages.Bands is { } bands ? [.. bands.Select(b => b * total / before)] : null
                    }
                }
            };
        }
        if (_country.EconomyReport is { } e)
        {
            var perPerson = newReal / Math.Max(1e-12, originalReal) * before / total;
            // The intervention changes one monthly flow, not all twelve observations.
            var quote = _currencies.First(c => c.Id == _scenario.Countries[_index].CurrencyId).UnitsPerDollar;
            var annual = e.Treasury.AnnualNominal + (newNominal - originalNominal) * quote;
            var debtRatio = annual is > 0 ? _country.Debt / annual.Value : e.Treasury.DebtRatio;
            _country = _country with
            {
                EconomyReport = e with
                {
                    RealPerCapita = e.RealPerCapita * perPerson,
                    PurchasingPowerPerCapita = e.PurchasingPowerPerCapita * perPerson,
                    Treasury = e.Treasury with { DebtRatio = debtRatio, AnnualNominal = annual }
                }
            };
        }
        if (_country.Politics is { } politics && allocated != 0)
            _country = _country with
            {
                Politics = politics with
                {
                    Regions = [.. politics.Regions.Select(r => _targets.Any(i => _regions[i].Id == r.Id)
                    ? r with { Eligible = (long)Math.Round(r.Eligible * (double)residents / target) } : r)]
                }
            };
        if (_power?.Countries.GetValueOrDefault(_country.Id) is { } electricity)
            Record("Spotřeba na osobu", electricity.Used * 1e9 / before, electricity.Used * 1e9 / total, "kWh");
        Record("Dluh na osobu", _country.Debt * 1e6 / before, _country.Debt * 1e6 / total,
            _scenario.Countries[_index].CurrencyId);
        if (allocated != 0)
        {
            RefreshHousing();
            RefreshCommunity();
            RefreshLabour();
            if (_country.Development is { } development)
                _country = _country with
                {
                    Development = development with
                    {
                        Education = _all.Sum(i => _regions[i].EducationCoverage * People(i)) / total,
                        Health = _all.Sum(i => _regions[i].HealthCoverage * People(i)) / total,
                        Observation = development.Observation with
                        {
                            EnergyCoverage = _all.Sum(i => _regions[i].EnergyCoverage * People(i)) / total
                        }
                    }
                };
            Record("Zásoby jídla na osobu", _targets.Sum(i => _regions[i].FoodStock) / target,
                _targets.Sum(i => _regions[i].FoodStock) / residents, "j.");
        }
    }

    private void RefreshCommunity()
    {
        if (_country.Society is not { } s || _all.Any(i => _regions[i].Community == null)) return;
        var total = _all.Sum(People);
        double Mean(Func<Community, double> read) => _all.Sum(i => read(_regions[i].Community!) * People(i)) / total;
        _country = _country with
        {
            Society = s with
            {
                Urban = Mean(c => c.Urban),
                WaterStress = Mean(c => c.Stress),
                Resources = Mean(c => c.Resources),
                Pollution = Mean(c => c.Pollution)
            }
        };
    }

    private void RefreshHousing()
    {
        if (_country.EconomyReport is not { } e || _all.Any(i => _regions[i].Housing == null)) return;
        var homes = _all.Select(i => _regions[i].Housing!).ToArray();
        var count = homes.Sum(h => h.Homes);
        double Mean(Func<HousingMarket, double> read) => homes.Sum(h => h.Homes * read(h)) / Math.Max(1, count);
        _country = _country with
        {
            EconomyReport = e with
            {
                Housing = e.Housing with
                {
                    Homes = count,
                    Vacancy = Mean(h => h.Vacancy),
                    Price = Mean(h => h.Price),
                    Rent = Mean(h => h.Rent),
                    MortgageBurden = Mean(h => h.MortgageBurden),
                    RentBurden = Mean(h => h.RentBurden)
                }
            }
        };
    }

    private void Regional()
    {
        var key = _metric.Id;
        var multiple = _metric.Mode == "factor";
        var share = _metric.Mode == "pp";
        var sum = key is "food" or "energyStock" or "homes";
        var targets = _targets.Where(i => key switch
        {
            "rail" => _regions[i].Transport?.RailAccess > 0,
            "road" => _regions[i].Transport?.MotorwayAccess > 0,
            "attractiveness" => _regions[i].Community != null && _scenario.Migration != null,
            "employment" or "unemployment" => _regions[i].Accounts?.LaborForce != 0,
            _ => true
        }).ToArray();
        if (targets.Length == 0) throw Invalid();
        double Measure(int i)
        {
            var r = _regions[i];
            return key switch
            {
                "productivity" => Effect(i).Productivity,
                "wage" => Effect(i).Wages,
                "fertility" => Effect(i).Births,
                "mortality" => Effect(i).Deaths,
                "crops" => Effect(i).Crops,
                "food" => r.FoodStock,
                "energyStock" => r.EnergyStock,
                "technology" => r.Technology,
                "cars" => r.Transport?.CarsPerThousand ?? throw Invalid(),
                "urban" => r.Community?.Urban ?? throw Invalid(),
                "attractiveness" => r.Community?.Attractiveness ?? throw Invalid(),
                "delivery" => r.Community?.Delivery ?? throw Invalid(),
                "resources" => r.Community?.Resources ?? throw Invalid(),
                "pollution" => r.Community?.Pollution ?? throw Invalid(),
                "waterStress" => r.Community?.Stress ?? throw Invalid(),
                "homes" => r.Housing?.Homes ?? throw Invalid(),
                "housePrice" => r.Housing?.Price ?? throw Invalid(),
                "rent" => r.Housing?.Rent ?? throw Invalid(),
                "satisfaction" => r.Satisfaction,
                "employment" => r.Employment,
                "unemployment" => 1 - r.Employment,
                "health" => r.HealthCoverage,
                "education" => r.EducationCoverage,
                "road" => r.Transport?.MotorwayQuality ?? throw Invalid(),
                "rail" => r.Transport?.RailQuality ?? throw Invalid(),
                "roadAccess" => r.Transport?.MotorwayAccess ?? throw Invalid(),
                "railAccess" => r.Transport?.RailAccess ?? throw Invalid(),
                _ => throw Invalid()
            };
        }
        double Weight(int i) => key is "rent" or "housePrice" ? _regions[i].Housing?.Homes ?? 0 :
            key is "employment" or "unemployment" ? _regions[i].Accounts?.LaborForce ?? People(i) : People(i);
        var value = sum ? targets.Sum(Measure) : targets.Sum(i => Measure(i) * Weight(i)) / targets.Sum(Weight);
        var max = share ? 1 : 100;
        var unit = key switch
        {
            "homes" => "bytů",
            "cars" => "aut/1 000",
            "food" or "energyStock" => "j.",
            _ => multiple ? "×" : "b."
        };
        // A civilian jobs intervention cannot demobilise soldiers. Distribute
        // losses across occupied civilian posts and hiring across vacancies.
        var labour = key is "employment" or "unemployment";
        double Serving(int i) => _regions[i].Accounts?.DefensePersonnel ?? 0;
        var floor = labour ? targets.Sum(Serving) / targets.Sum(Weight) : 0;
        var next = Change(value, multiple ? double.MaxValue : key == "unemployment" ? 1 - floor : max,
            key == "employment" ? floor : 0, unit);
        if (key is "employment" or "unemployment")
            Record(key == "employment" ? "unemployment" : "employment", 1 - value, 1 - next, "share");
        foreach (var i in targets)
        {
            var r = _regions[i];
            var effect = Effect(i);
            var v = Measure(i);
            // Distribute a bounded change by available headroom. Even when
            // some regions are saturated the weighted national target is exact.
            var x = multiple ? Valid(v * _factor) : Math.Clamp(next > value ?
                v + (max - v) * (next - value) / (max - value) : v * next / value, 0, max);
            if (labour && floor > 0 && (key == "employment" ? next < value : next > value))
            {
                var oldJobs = key == "employment" ? value : 1 - value;
                var keep = ((key == "employment" ? next : 1 - next) - floor) / (oldJobs - floor);
                var serving = Serving(i) / Weight(i);
                var jobs = serving + Math.Max(0, r.Employment - serving) * keep;
                x = key == "employment" ? jobs : 1 - jobs;
            }
            if (multiple && !sum) Valid(x, .001, 1000);
            switch (key)
            {
                case "productivity": SetEffect(i, effect with { Productivity = x }); break;
                case "wage": SetEffect(i, effect with { Wages = x }); break;
                case "fertility": SetEffect(i, effect with { Births = x }); break;
                case "mortality": SetEffect(i, effect with { Deaths = x }); break;
                case "crops": SetEffect(i, effect with { Crops = x }); break;
                case "cars": r = r with { Transport = r.Transport! with { CarsPerThousand = x } }; break;
                case "urban": r = r with { Community = r.Community! with { Urban = x } }; break;
                case "attractiveness":
                    var community = r.Community!;
                    r = r with
                    {
                        Community = community with { Attractiveness = x, AttractionShift = community.AttractionShift + (x - v) }
                    };
                    break;
                case "delivery": r = r with { Community = r.Community! with { Delivery = x } }; break;
                case "resources": r = r with { Community = r.Community! with { Resources = x } }; break;
                case "pollution": r = r with { Community = r.Community! with { Pollution = x } }; break;
                case "waterStress":
                    // Stress also reflects demand, drought and visitors. It
                    // cannot be inverted to reconstruct reservoir levels.
                    r = r with
                    {
                        Community = r.Community! with { Stress = x, WaterStressShift = r.Community.WaterStressShift + (x - v) }
                    };
                    break;
                case "housePrice":
                    r = r with
                    {
                        Housing = r.Housing! with
                        { Price = Valid(x, .35, 4), MortgageBurden = r.Housing.MortgageBurden * _factor }
                    };
                    break;
                case "rent":
                    r = r with
                    {
                        Housing = r.Housing! with
                        { Rent = Valid(x, .45, 3.5), RentBurden = r.Housing.RentBurden * _factor }
                    };
                    break;
                case "homes":
                    r = r with
                    {
                        Housing = r.Housing! with
                        {
                            Homes = x,
                            Vacancy = Math.Max(0, 1 - People(i) /
                        Math.Max(1, x * (r.District?.HouseholdSize ?? 2.55) * (1 - (r.District?.Damage ?? 0))))
                        }
                    };
                    break;
                case "food":
                    SetEffect(i, effect with { StockChanged = true });
                    r = r with { FoodStock = x };
                    if (r.Accounts?.Food is { } food)
                        r = r with
                        {
                            Accounts = r.Accounts with
                            {
                                Food = food with
                                { ClosingStock = x, ImportedStock = Math.Min(x, food.ImportedStock * Math.Min(1, _factor)) }
                            }
                        };
                    break;
                case "energyStock": r = r with { EnergyStock = x }; break;
                case "satisfaction": r = r with { Satisfaction = x }; break;
                case "employment": r = r with { Employment = x }; break;
                case "unemployment": r = r with { Employment = 1 - x }; break;
                case "health":
                    SetEffect(i, effect with { CareEfficiency = Valid(effect.CareEfficiency + (x - v), -1, 1) });
                    r = r with { HealthCoverage = x };
                    break;
                case "education":
                    SetEffect(i, effect with { TeachingEfficiency = Valid(effect.TeachingEfficiency + (x - v), -1, 1) });
                    r = r with { EducationCoverage = x };
                    break;
                case "road": r = r with { Transport = r.Transport! with { MotorwayQuality = x } }; break;
                case "rail": r = r with { Transport = r.Transport! with { RailQuality = x } }; break;
                case "roadAccess": r = r with { Transport = r.Transport! with { MotorwayAccess = x } }; break;
                case "railAccess": r = r with { Transport = r.Transport! with { RailAccess = x } }; break;
                case "technology":
                    var a = r.TechnologyAdoption;
                    r = r with
                    {
                        Technology = x,
                        TechnologyAdoption = a == null ? null : a with
                        { InUse = new(a.InUse.Industry * _factor, a.InUse.Services * _factor) }
                    };
                    break;
                default: throw Invalid();
            }
            _regions[i] = r;
        }
        if (key is "urban" or "pollution" or "resources" or "waterStress") RefreshCommunity();
        if (key is "rent" or "homes" or "housePrice") RefreshHousing();
        if (key is "education" or "health" && _country.Development is { } development)
            _country = _country with
            {
                Development = development with
                {
                    Education = _all.Sum(i => _regions[i].EducationCoverage * People(i)) / _all.Sum(People),
                    Health = _all.Sum(i => _regions[i].HealthCoverage * People(i)) / _all.Sum(People)
                }
            };
        if (key is "employment" or "unemployment") RefreshLabour();
    }

    private void RefreshLabour()
    {
        // Use the same region weights as the monthly employment accounts.
        double Workers(int i) => _regions[i].Accounts?.LaborForce ?? People(i);
        var workforce = _all.Sum(Workers);
        var employed = _all.Sum(i => _regions[i].Employment * Workers(i));
        var unemployed = Math.Max(0, workforce - employed);
        if (_country.Development is { } d)
            _country = _country with
            {
                Development = d with
                {
                    Observation = d.Observation with
                    { Employment = employed / Math.Max(1, workforce) }
                }
            };
        if (_country.EconomyReport is { } e)
            _country = _country with
            {
                EconomyReport = e with
                {
                    Labour = e.Labour with
                    {
                        Workforce = workforce,
                        Unemployed = unemployed,
                        LongTerm = Math.Min(e.Labour.LongTerm, unemployed),
                        Vacancies = Math.Min(e.Labour.Vacancies, workforce),
                        Mismatch = Math.Min(e.Labour.Mismatch, unemployed),
                        YouthRate = SouthernAfrica.Labour(_country.Id) == null
                            ? Math.Min(1, 1.75 * unemployed / Math.Max(1, workforce))
                            : Math.Clamp(e.Labour.YouthRate + 1.32 * (unemployed / Math.Max(1, workforce)
                                - e.Labour.Unemployed / Math.Max(1, e.Labour.Workforce)), 0, 1)
                    }
                }
            };
    }
}
