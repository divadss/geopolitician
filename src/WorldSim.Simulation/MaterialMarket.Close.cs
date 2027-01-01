using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    internal static int MineralCount => Ores.Length;

    internal static ImmutableArray<MineralAccount>[] Clear(WorldState world, Scenario scenario)
    {
        var countries = world.Countries;
        var count = countries.Length;
        var ids = countries.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var geography = new Geography(world, scenario, ids);
        var routes = new Routes(world, scenario, geography, ids);
        var forces = (world.Security?.Defense ?? []).ToDictionary(d => d.CountryId);
        var works = countries.Index().Select(p => Works.Read(world, p.Item, forces.GetValueOrDefault(p.Item.Id), geography.Damage[p.Index])).ToArray();
        var rows = countries.Select(_ => ImmutableArray.CreateBuilder<MineralAccount>(Ores.Length)).ToArray();
        var baseIndustry = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions * .77 * r.IndustrialShare) /
            scenario.Currencies.First(x => x.Id == c.CurrencyId).UnitsPerDollar);
        var years = Math.Clamp((world.Date.DayNumber - scenario.Start.DayNumber) / 365.25, 0, 80);
        var volume = works.Sum(w => w.Industry) / Math.Max(1, baseIndustry) / Math.Pow(1.011, years);
        var cells = countries.Select(BatteryShare).ToArray();
        var energy = countries.Select(c => Math.Clamp(c.Development?.Observation.EnergyCoverage ?? 1, 0, 1)).ToArray();
        var inputs = countries.Select(c => Math.Clamp(c.Development?.InputCoverage ?? 1, 0, 1)).ToArray();
        var capital = countries.Select(c => c.Progress?.Finance.Investors.Where(a => a.Partner != c.Id && ids.ContainsKey(a.Partner))
            .MaxBy(a => a.NewInvestmentUsd)).ToArray();
        var mining = countries.Select(c => (c.Progress?.Minerals ?? []).Sum(m => (m.Deposit?.AnnualTonnes ?? 0) * m.WorldPrice / 1e6)).ToArray();
        var old = new MineralAccount?[count];
        var demand = new double[count];
        var stocks = new double[count];
        var orders = new double[count];
        var offers = new double[count];
        var policy = new MineralDirective?[count];
        var month = new MineralAccount[count];
        foreach (var (k, ore) in Ores.Index())
        {
            var sites = geography.Allocate(world, scenario, k);
            double need = 0, supply = 0, unsold = 0, load = 0, first = 0, second = 0;
            for (var i = 0; i < count; i++)
            {
                old[i] = Previous(countries[i], k);
                policy[i] = Active(countries[i], world, ore.Name);
                if (old[i] is { } prior)
                {
                    need += Math.Max(0, prior.Demand - (prior.Processing?.Recycled ?? 0));
                    supply += prior.Extracted;
                    unsold += Math.Max(0, prior.Inventory - (prior.Processing?.StrategicStock ?? 0) - prior.Demand);
                    if (prior.Extracted >= first) (first, second) = (prior.Extracted, first);
                    else second = Math.Max(second, prior.Extracted);
                }
                demand[i] = works[i].Load(k, cells[i]);
                load += demand[i] + works[i].Armaments * DefenceIntensity(k);
            }
            var tightness = need <= 0 ? 0 : Math.Clamp(need / Math.Max(1e-10, supply + .18 * unsold) - 1, -.28, 1);
            var ratio = 1 + .64 * tightness;
            var price = ore.Cost * ratio;
            var intensity = k switch
            {
                2 or 12 or 14 => 1 + works.Index().Sum(pair => pair.Item.Industry * (cells[pair.Index] - .045)) / Math.Max(1, works.Sum(w => w.Industry)) * 2,
                6 or 20 or 22 or 23 or 24 => 1 + .28 * Math.Max(0, works.Average(w => w.Skill) - .65),
                _ => 1
            };
            var factor = ore.WorldTonnes / 12 * .86 * volume * intensity / Math.Max(1e-10, load);
            var arms = DefenceIntensity(k);
            var coordinated = supply > 0 && second > .12 * supply && first + second > .62 * supply && ratio < .97;
            for (var i = 0; i < count; i++)
            {
                var country = countries[i];
                var before = old[i];
                var rule = policy[i];
                var w = works[i];
                var military = w.Armaments * arms * factor;
                // Abstract strategic procurement competes for the same upstream supply.
                // No finished civil fuel is diverted. Opening inventories are not reseeded.
                if (k == 4 && world.Security?.NuclearAffairs?.Countries.GetValueOrDefault(country.Id) is { } nuclear &&
                    nuclear.Programme?.Policy is not ("freeze" or "reduce") &&
                    (nuclear.Doctrine?.Reserve > 0 || nuclear.Programme?.Status is "Programme" or "Inputs"))
                    military = Math.Min(1, w.Armaments / Math.Max(1, w.Industry));
                var gross = (k == 4 ? w.Uranium : demand[i] * factor) + military;
                // Fertiliser is purchased for a growing season, not exclusively during the harvest.
                if (k is 7 or 21 && before is { Demand: > 0 }) gross = .82 * before.Demand + .18 * gross;
                var automatic = world.PlayerStates?.Find(country.Id)?.HasExecutive != true;
                var emergency = (automatic || rule?.EmergencyMandate == true) && before is { Critical: true };
                var days = rule?.TargetDays ?? (int)Math.Round((k == 4 ? 120 : arms > 0 ? 45 : 30) * (.62 + .48 * w.Skill));
                var cartel = coordinated && automatic && before is { Extracted: > 0 } && before.Extracted >= second;
                var quota = (rule?.ExportPercent ?? 100) / 100d * (cartel ? .88 : 1);
                if (emergency) quota = Math.Min(quota, .20);
                var opening = before?.Inventory ?? gross * (.65 + .65 * w.Skill + Math.Min(2, days / 90d));
                var process = Prepare(w, before, k, gross, military, days, energy[i], ratio, opening, quota, cartel, emergency);
                var primary = Math.Max(0, gross - process.Substituted - process.Recycled);
                var survey = Surveys[k].GetValueOrDefault(country.Id);
                double cost = 0, capacity = 0, extracted = 0, discovery = 0, remaining = 0, initial = 0, annual = 0, quality = 0;
                MineralDeposit? deposit = null;
                if (sites[i] is { Count: > 0 } mines)
                {
                    var tech = Math.Clamp(.85 + .25 * w.Skill, .78, 1.3);
                    var openingSites = mines.Count;
                    for (var n = 0; n < openingSites; n++)
                    {
                        var funding = capital[i];
                        var backed = funding is { NewInvestmentUsd: > 0 } && funding.Partner != country.Id &&
                            routes.Between(ids[funding.Partner], i).Access > .4;
                        var site = Ownership(world, scenario, country, mines[n], rule, automatic, backed ? funding : null, mining[i], ore);
                        var mine = Operate(world, scenario, geography, country, site, k, price, tech, rule, openingSites, out var unit);
                        // Excess stocks idle shifts before additional ore leaves the ground.
                        var limit = Math.Max(0, opening - primary - process.StrategicStock) / Math.Max(1e-10, (before?.Capacity ?? 0) * 4);
                        var idle = mine.Output * Math.Clamp((limit - .35) * .6, 0, 1);
                        if (idle > 0 && before is { Capacity: > 0 })
                            mine = mine with { Output = mine.Output - idle, Economic = mine.Economic + idle, Geological = mine.Geological + idle };
                        mines[n] = mine;
                        StartShaft(mines, n, price, unit, rule?.ExplorationUsd ?? 0);
                        cost += unit * mine.Annual;
                        capacity += mine.Capacity;
                        extracted += mine.Output;
                        discovery += mine.Discovery;
                        remaining += mine.Economic;
                        initial += mine.Initial;
                        annual += mine.Annual;
                        quality += mine.Annual * mine.Quality;
                    }
                    for (var n = openingSites; n < mines.Count; n++)
                    {
                        var shaft = mines[n];
                        annual += shaft.Annual;
                        quality += shaft.Annual * shaft.Quality;
                        initial += shaft.Initial;
                        cost += ore.Cost * shaft.Annual;
                    }
                    cost = annual > 0 ? cost / annual : mines.Average(s => ore.Cost / s.Grade);
                    deposit = new(annual, initial, annual > 0 ? quality / annual : 1, mines.All(m => m.Finite));
                }
                stocks[i] = opening + extracted;
                var refill = ratio <= 1.06 || emergency ? Math.Min(Math.Max(0, days * gross / 30d - process.StrategicStock), gross * (emergency ? .35 : .10)) : 0;
                var target = primary * 1.45 + process.StrategicStock + refill;
                offers[i] = annual > 0 ? Math.Min(Math.Max(0, stocks[i] - target), Math.Max(capacity, annual / 12) * 1.3) * quota : 0;
                orders[i] = Math.Max(0, target - stocks[i]) * inputs[i];
                var depletion = initial > 0 ? Math.Clamp(1 - remaining / initial, 0, 1) : 0;
                month[i] = new(ore.Name, remaining, extracted, discovery, cost, gross, 0, 0, 0, 0, survey.Output, survey.Reserves, depletion, capacity)
                { Deposit = deposit, WorldPrice = price, Processing = process, Sites = sites[i] is { } list ? [.. list] : default };
            }
            Trade(world, ids, routes, k, month, offers, orders, policy);
            for (var i = 0; i < count; i++)
                rows[i].Add(Finish(month[i], works[i], energy[i], Math.Max(0, stocks[i] + month[i].Imported - month[i].Exported), ratio));
        }
        return [.. rows.Select(r => r.MoveToImmutable())];
    }
}
