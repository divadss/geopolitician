using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    private void Invest(Book b, DateOnly month, double[] prices, double winter, double wind)
    {
        var old = b.Old;
        var years = Math.Max(0, month.Year - _scenario.Start.Year);
        var normal = old is { History.Length: > 0 } ? old.History.TakeLast(12).Average(h => h.Demand) /
            (.895 + .06 * b.Wealth) : b.Origin.Demand / 12;
        var outageRisk = old is { Demand: > 0 } ? Math.Min(.2, old.Unserved / old.Demand) : 0;
        var target = (.8 * normal + .2 * b.Need[4]) * (1.055 + outageRisk);
        var existing = old?.Plants.Sum(p => p.Capacity + p.Building) ?? b.Origin.Generation.Sum() / 12;
        var gap = Math.Max(0, target - existing);
        var costs = new double[8];
        var best = 0;
        var bestCost = double.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var learning = i == 6 ? .076 : i == 5 ? .035 : .004;
            var raw = i < 3 ? prices[2 - i] : 1;
            costs[i] = UnitCost[i] * (.35 + .65 * raw) * Math.Max(.17, Math.Exp(-learning * years)) /
                Math.Pow(b.Technology, .18);
            if (i is 3 or 4 or 7 && b.Origin.Generation[i] == 0) continue;
            var score = costs[i] * (i < 3 ? 1 + .65 * b.Green : i is 5 or 6 ? 1 - .5 * b.Green : 1);
            if (i == 4 && (old?.Plants[i].Capacity ?? 0) > b.Origin.Generation[i] / 10) continue;
            if (i == 3) score *= 1.48;
            if (i == 4) score *= 2.15;
            if (i == 7) score *= 1.25;
            if (i is 5 or 6)
            {
                var variableShare = ((old?.Plants[5].Capacity ?? 0) + (old?.Plants[6].Capacity ?? 0)) / Math.Max(.001, target);
                score *= 1 + 4 * variableShare * variableShare / b.Technology;
            }
            if (i < 3 && b.Origin.Extraction[2 - i] == 0) score *= 1.25;
            if (score < bestCost) (best, bestCost) = (i, score);
        }
        var sites = b.Country.Regions.OrderByDescending(r => r.EnergyProduction + r.MonthlyOutputMillions * .0001).ToArray();
        for (var i = 0; i < 8; i++)
        {
            var last = old?.Plants[i];
            var site = last is not null && b.Country.Regions.Any(r => r.Id == last.Region) ? last.Region : sites[i % sites.Length].Id;
            var capacity = last?.Capacity ?? b.Origin.Generation[i] / 12 * 1.04;
            var age = (last?.Age ?? Life[i] * (.16 + .53 * RandomEventCalendar.Sample(_scenario.EventSeed,
                _scenario.Start, "plant-age-" + i, b.Id))) + 1d / 12;
            var retired = capacity * Math.Clamp((age / Life[i] - .65) * .013, 0, .018);
            var project = last?.Building ?? 0;
            var progress = last?.Progress ?? 0;
            var duration = i switch { 3 => 84, 4 => 54, 5 or 6 => 12, _ => 30 };
            if (project <= 0 && i == best && gap > 0)
                project = Math.Min(gap, Math.Min(target * (i is 5 or 6 ? .042 : .075), b.Gdp * .006 * duration / (costs[i] * 110))) * b.Finance;
            capacity -= retired;
            if (project > 0)
            {
                b.Investment += project * costs[i] * 110 / duration;
                if (++progress >= duration)
                {
                    age *= capacity / (capacity + project);
                    capacity += project;
                    project = 0;
                    progress = 0;
                }
            }
            var outage = .018 + .035 * age / Life[i] + (b.Accident == site ? .45 : 0);
            var weather = i switch
            {
                4 => b.Runoff,
                5 => .68 + .55 * wind + .12 * winter,
                6 => 1 - .42 * winter,
                _ => 1
            };
            var potential = capacity * (1 - Math.Min(.85, outage)) * weather;
            b.Plants[i] = new(site, capacity, potential, age, capacity * outage, retired, project, progress, costs[i],
                capacity * (i is 5 or 6 ? 265 : 510) + project * 1550);
        }
        // Gross consumption includes distribution losses. Reduce fossil dispatch as new sources enter.
        var supply = b.Plants.Sum(p => p.Output);
        var surplus = Math.Max(0, supply - Math.Max(b.Need[4], b.Origin.Generation.Sum() / 12));
        foreach (var i in Enumerable.Range(0, 3).OrderByDescending(i => costs[i]))
        {
            var cut = Math.Min(surplus, b.Plants[i].Output);
            b.Plants[i] = b.Plants[i] with { Output = b.Plants[i].Output - cut };
            surplus -= cut;
        }
    }

    private static void Dispatch(Book b)
    {
        for (var i = 0; i < 3; i++)
        {
            var f = b.Fuels[i switch { 0 => 2, 1 => 1, _ => 3 }];
            var share = f.Demand > 0 ? f.Used / f.Demand : 1;
            b.Plants[i] = b.Plants[i] with { Output = b.Plants[i].Output * share };
        }
        b.Output[4] = b.Plants.Sum(p => p.Output);
    }

    private static PowerAccount Settle(Book b, DateOnly month, ImmutableArray<WorldEvent>.Builder events)
    {
        var old = b.Old;
        var total = b.Need[4];
        var generation = b.Output[4];
        // Isolated territories receive their own share of generation. Only
        // mainland load can use national storage and cross-border transfers.
        var connected = Math.Clamp(1 - b.IslandShare, 0, 1);
        var mainDemand = total * connected;
        var pool = Math.Max(0, generation * connected + b.Imports[4] - b.Exports[4]);
        var storage = new StorageBook[2];
        for (var i = 0; i < storage.Length; i++)
        {
            var last = old?.Storage[i];
            var eta = i == 0 ? .77 : .89;
            var ceiling = i == 0 ? b.Origin.Generation[4] * .0018 :
                total * Math.Clamp(.00012 * Math.Pow(b.Technology, 2) * Math.Exp(Math.Min(6, (month.Year - 2000) * .11)), 0, .04);
            var cap = last is null ? ceiling : last.Capacity + Math.Max(0, ceiling - last.Capacity) * .06 * b.Finance;
            var initial = last?.Closing ?? cap * .5;
            var charge = Math.Min(Math.Max(0, pool - mainDemand), (cap - initial) / eta);
            var discharge = Math.Min(Math.Max(0, mainDemand - pool), initial);
            pool += discharge - charge;
            storage[i] = new(cap, initial, charge, discharge, Math.Clamp(initial + eta * charge - discharge, 0, cap), eta);
        }
        var spill = Math.Max(0, pool - mainDemand);
        pool = Math.Min(pool, mainDemand);
        var mainlandProduction = b.Country.Regions.Where(r => !Atlas.Islands.Contains(r.Id)).Sum(r => r.EnergyProduction);
        var mainlandPlants = b.Plants.Where(p => !Atlas.Islands.Contains(p.Region)).Sum(p => p.Output);
        var regions = b.Country.Regions;
        var useWeight = regions.Sum(r => r.MonthlyOutputMillions);
        var population = regions.Sum(r => (double)r.Population);
        var prior = old?.Regions.ToDictionary(r => r.Region);
        var grid = new PowerGrid[regions.Length];
        var surplus = 0d;
        var deficit = 0d;
        var lossRate = Math.Clamp(.105 - .06 * b.Wealth - .018 * (b.Efficiency - 1), .03, .12);
        var net = total * (1 - lossRate);
        for (var i = 0; i < regions.Length; i++)
        {
            var r = regions[i];
            var weight = .48 * r.Population / population + .52 * r.MonthlyOutputMillions / useWeight;
            var isolated = Atlas.Islands.Contains(r.Id);
            var share = weight;
            if (!isolated && mainlandProduction > 0)
                share = .75 * weight + .25 * connected * r.EnergyProduction / mainlandProduction;
            if (!isolated && mainlandPlants > 0)
                share = .95 * share + .05 * connected * b.Plants.Where(p => p.Region == r.Id).Sum(p => p.Output) / mainlandPlants;
            var previous = prior?.GetValueOrDefault(r.Id);
            var cap = previous?.Capacity ?? total * (.36 * weight + .16 * share);
            var addition = b.Finance * (.0007 * cap + .028 * (previous?.Unserved ?? 0));
            b.Investment += addition * 65;
            cap += addition;
            if (isolated)
            {
                var available = Math.Min(generation, total) * weight;
                spill += Math.Max(0, generation - total) * weight;
                grid[i] = new(r.Id, generation * weight, net * weight, 0, available * lossRate,
                    (total * weight - available) * (1 - lossRate), 0, 0);
                continue;
            }
            var difference = pool * share / Math.Max(1e-12, connected) - total * weight;
            surplus += Math.Max(0, difference);
            deficit += Math.Min(cap, Math.Max(0, -difference));
            grid[i] = new(r.Id, generation * share, net * weight, difference, 0, 0, cap, 0);
        }
        var transferred = Math.Min(surplus, deficit);
        spill += surplus - transferred;
        var lost = 0d;
        var unserved = 0d;
        for (var i = 0; i < grid.Length; i++)
        {
            var g = grid[i];
            if (Atlas.Islands.Contains(g.Region))
            {
                lost += g.Lost;
                unserved += g.Unserved;
                continue;
            }
            var difference = g.NetIn;
            var flow = difference > 0 ? -transferred * difference / surplus :
                deficit > 0 ? transferred * Math.Min(g.Capacity, -difference) / deficit : 0;
            var shortage = Math.Max(0, -difference - flow) * (1 - lossRate);
            var loss = (g.Demand - shortage) * lossRate / (1 - lossRate);
            unserved += shortage;
            lost += loss;
            grid[i] = g with { NetIn = flow, Unserved = shortage, Lost = loss };
        }
        var outage = Math.Clamp(unserved / Math.Max(1e-12, net), 0, 1);
        var fuel = b.Prices[2] * b.Plants[0].Output + b.Prices[1] * b.Plants[1].Output + b.Prices[3] * b.Plants[2].Output;
        var cost = generation > 0 ? b.Plants.Sum(p => p.Cost * p.Output) / generation : 45;
        var baseCost = .56 + .009 * cost + .22 * (fuel - b.Plants.Take(3).Sum(p => p.Output)) / Math.Max(.001, total);
        var fx = .26 * (b.Fx - 1);
        var gridCost = 1.55 * outage + (.16 + .6 * (b.Prices[4] - 1)) * b.Imports[4] / Math.Max(.001, total);
        var wholesale = Math.Clamp(baseCost + b.Weather + fx + gridCost, .4, 4);
        var discount = Math.Max(0, wholesale - (1.36 - .33 * b.Welfare)) * b.Welfare * b.Finance;
        var relief = Math.Min(.018, discount * total * 45 / b.Gdp);
        discount = relief * b.Gdp / Math.Max(1e-10, total * 45);
        var price = wholesale - discount;
        var poverty = Math.Clamp((.015 + .21 * (1 - Math.Sqrt(b.Wealth))) * price / b.Efficiency + .24 * outage, 0, 1);
        for (var i = 0; i < grid.Length; i++)
            grid[i] = grid[i] with { Price = price * (1 + .33 * (grid[i].Unserved / Math.Max(1e-10, grid[i].Demand) - outage)) };
        var point = new PowerPoint(month, price, net, generation, wholesale - 1 - b.Weather - fx - gridCost,
            b.Weather, fx, gridCost, -discount);
        if (outage > .15 && (old is null || old.Unserved < .15 * old.Demand))
            events.Add(new($"power-outage-{b.Id}-{month:yyyyMM}", "Blackout", month.AddMonths(1), b.Id,
                grid.MaxBy(g => g.Unserved)!.Region, "Rolling blackouts", "Electricity shortages disrupted production and public services.", null));
        var imports = b.Purchases.Sum(f => f.Volume);
        var concentration = imports <= 0 ? 0 : b.Purchases.GroupBy(f => f.Supplier).Sum(g => Math.Pow(g.Sum(f => f.Volume) / imports, 2));
        var primary = b.Need[0] + b.Need[1] + b.Need[2] + Math.Max(0, b.Need[3] - b.Output[3]) + total;
        return new(b.Fuels, b.Plants, grid, [.. b.Purchases], storage, b.Sectors, generation, net, b.Imports[4], b.Exports[4],
            Math.Max(0, net - unserved), lost, spill, unserved, price, b.Efficiency, poverty, relief, b.Investment,
            b.Plants.Sum(p => p.Jobs), Math.Clamp(1 - imports / Math.Max(1e-10, primary), 0, 1), concentration,
            b.Lng, b.Sent, b.AtSea, b.Fees, b.Quota, b.Compliance, b.Temperature, b.Runoff, b.Accident,
            [.. (old?.History ?? []).TakeLast(59), point], new(b.Paid, b.Earned, b.Fees), [.. b.Lines],
            [.. b.Contracts], b.Prices[1], b.Wholesale, b.Receive, b.Liquefy);
    }
}
