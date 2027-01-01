using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PrimarySector
{
    private sealed class Totals
    {
        internal double Produced, N, Feed, FeedProduction, Wood, Demand, Mills, Fuel, Paper, Forest, Volume, Growth,
            Damage, Licensed, Pumping, Water, Storage, Annual, Catch, Marine, Population, Protest, JobLoss, Crop, Meat, Fish,
            Stock, Reserve, Need, Consumption, Imports, Exports, FarmWeight, FarmJobs, FeedScale;
    }

    // Allocate the previous agricultural payroll only to districts with
    // both workers and farmland. The geometric mean limits the influence
    // of very extensive pasture and of populous urban districts.
    internal static double FarmWeight(LandUse land, double workforce) =>
        Math.Sqrt(Math.Max(0, workforce) * Math.Max(0, land.Fields + land.Pasture));

    internal static double AffectedJobs(double jobs, double weight, double total, double workforce, double failures) =>
        Math.Min(Math.Max(0, workforce), Math.Max(0, jobs) * Unit(Share(weight, total))) * Unit(failures);

    // Animals and current deliveries have priority. Carry-over above four
    // months of local needs and external sales curbs the following feed crop.
    internal static double FeedPlanting(RuralGoods? prior)
    {
        if (prior is not { Closing: > 0 }) return 1;
        var monthly = prior.Demand + prior.Exports;
        return monthly > 0 ? Math.Clamp((12 - prior.Closing / monthly) / 8, 0, 1) : 0;
    }

    // Dry feed grain can be kept through a season. Consume the oldest lots
    // first. Unsheltered grain then spoils faster than grain in a silo.
    internal static double FeedStorageLoss(double opening, double remaining, double used, double exports, double demand)
    {
        var carried = Math.Clamp(opening - used - exports, 0, Math.Max(0, remaining));
        var stored = Math.Min(carried, 6 * (demand + exports));
        return .003 * stored + .08 * (carried - stored);
    }

    internal static WorldState Prepare(WorldState world, Scenario scenario, RegionDefinition[] definitions, int[] owners,
        DateOnly month, IReadOnlyDictionary<int, HarvestAdjustment>? weather, RandomEventMonth? events = null)
    {
        if (!scenario.GlobalCalibration || scenario.FoodMarket == null || scenario.History?.PhysicalAtlas == null) return world;
        var basis = Opening.GetValue(scenario, Allocate);
        var countries = world.Countries.ToArray();
        var regions = world.Regions.ToArray();
        var defense = (world.Security?.Defense ?? []).ToDictionary(d => d.CountryId);
        var occupied = (world.Security?.Occupations ?? []).Where(o => o.Since <= world.Date &&
            !(o.WithdrawalOn <= world.Date) && !(o.CessionOn <= world.Date)).Select(o => o.RegionId).ToHashSet();
        var totals = countries.Select(_ => new Totals()).ToArray();
        var factors = countries.Select(c => Factors(world, c, defense.GetValueOrDefault(c.Id), Active(world, c))).ToArray();
        var positions = new (double Workforce, double Weight)[regions.Length];
        foreach (var (j, r) in regions.Index())
        {
            var b = basis[r.Id];
            var workforce = r.Accounts?.LaborForce ?? b.Population * (definitions[j].Opening?.LaborForceShare ?? .5);
            var weight = FarmWeight((r.RuralLand ?? b.District).Land, workforce);
            positions[j] = (workforce, weight);
            totals[owners[j]].FarmWeight += weight;
            totals[owners[j]].Population += b.Population;
        }
        foreach (var (i, c) in countries.Index())
        {
            totals[i].FarmJobs = c.EconomyReport?.Industries.FirstOrDefault(b => b.Name == "Agriculture")?.Workers
                ?? totals[i].Population * .04;
            totals[i].FeedScale = FeedPlanting(c.InheritedRural == null ? c.Primary?.Feed : null);
        }
        foreach (var (j, r) in regions.Index())
        {
            var i = owners[j];
            var x = factors[i];
            var b = basis[r.Id];
            var past = r.RuralLand ?? b.District;
            var district = Landscape(past, b, r, definitions[j], x, month, scenario.EventSeed, occupied.Contains(r.Id),
                weather?.GetValueOrDefault(j).LostShare ?? 0,
                r.Hazard?.Fire == true || events?.Get("production", j).Cause?.Contains("/forest_fire_disruption/", StringComparison.Ordinal) == true);
            var land = district.Land;
            var farm = district.Farm;
            var forest = district.Forest;
            var t = totals[i];
            var area = land.BaseFields > 0 ? Math.Clamp(land.Fields / land.BaseFields, .2, 1.65) : 1;
            var feed = b.Feed * farm.Herd;
            // A portion of gross field production is routed to feed before food leaves the farm.
            // The opening food balance is net of this portion, including the opening share of imports.
            var cropFactor = Math.Clamp(1 + .21 * (farm.Machinery - b.District.Farm.Machinery) +
                .42 * (farm.Skills - .5) + .27 * (farm.Seed - .5) + .16 * (land.Irrigation - b.District.Land.Irrigation) +
                .35 * Math.Max(-.6, r.Technology - definitions[j].OpeningTechnology) * x.Investment +
                .11 * (farm.Labour - 1) - .18 * farm.Failures, .45, 1.65);
            cropFactor *= land.Fertility / b.District.Land.Fertility * (1 - .32 * farm.Machinery * (1 - x.Oil)) *
                (1 - .68 * farm.Damage) * (1 - .12 * land.FarmWaterStress) *
                (1 - .21 * (1 - x.N) * (.44 + .56 * b.Dependence));
            var climate = Math.Clamp(1 + .005 * (r.Community?.Warming ?? 0) * (Math.Abs(definitions[j].Latitude) - 42), .72, 1.15);
            var local = RandomEventCalendar.Sample(scenario.EventSeed, month, r.Id, "field-hazards");
            var risk = Unit((r.Community?.DroughtStress ?? 0) + .2 * (r.Community?.Warming ?? 0));
            var extreme = local < .002 * (1 + risk) ? .83 : local < .004 + .002 * risk ? .91 : 1;
            var cold = Math.Abs(definitions[j].Latitude) > 38 && month.Month == (definitions[j].Latitude > 0 ? 5 : 11);
            if (cold && local > .972) extreme *= .87;
            cropFactor *= climate * extreme * (1 - .08 * Unit((r.Community?.Rainfall ?? 1) - 1.25));
            // Buy for the planting decision already known when inputs are ordered.
            var sown = FoodMarket.SownArea(land, r.Accounts?.Food?.Cultivation ?? 1);
            var grossFeed = b.FeedProduction * sown * cropFactor * t.FeedScale;
            t.FeedProduction += grossFeed;
            t.Feed += feed;
            t.Produced += b.Production * x.Gas * x.AmmoniaUse * (.7 + .3 * r.EnergyCoverage) * (1 - farm.Damage);
            t.N += b.Nitrogen * sown * (1 + .18 * (farm.Seed - .5));
            t.Wood += forest.Harvest + b.Farmwood * Math.Min(1.05, area) * (1 - .5 * land.FarmWaterStress);
            t.Demand += b.WoodDemand;
            t.Mills += b.Mills;
            t.Paper += b.Paper;
            t.Fuel += b.Fuel;
            t.Annual += b.Annual;
            t.Forest += land.Woods;
            t.Volume += forest.Volume;
            t.Growth += forest.Growth;
            t.Damage += forest.Damage;
            t.Licensed += Math.Max(0, forest.Harvest - forest.Illegal);
            t.Catch += district.FishTonnes;
            t.Marine += district.FishTonnes * district.Marine;
            t.Pumping += land.Pumping;
            t.Water += land.Water;
            t.Storage += farm.Storage;
            t.Protest += farm.Protest * b.Population;
            var affected = AffectedJobs(t.FarmJobs, positions[j].Weight, t.FarmWeight, positions[j].Workforce, farm.Failures);
            t.JobLoss += affected;
            var livestock = farm.Herd * (.54 + .46 * x.Feed) * (.8 + .2 * farm.Recovery) *
                (1 - .11 * land.FarmWaterStress) * (1 - .34 * farm.Damage);
            // Multipliers are consumed once by the food close and replaced with actual quantities at publication.
            regions[j] = r with
            {
                RuralLand = district with
                {
                    Farm = farm with
                    {
                        AffectedJobs = affected,
                        Crops = cropFactor,
                        Animals = livestock,
                        Fish = Share(district.FishTonnes * 12, district.AnnualCatch),
                        Feed = grossFeed,
                        TargetStock = x.Emergency ? Math.Max(60, farm.TargetStock) : farm.TargetStock
                    }
                }
            };
        }
        var trade = new MaterialMarket.PrimaryTrade(world, scenario);
        var n = trade.Settle("Nitrogen", totals.Select(t => t.Produced).ToArray(),
            totals.Select(t => t.N).ToArray(), r => r.Nitrogen);
        var feedTrade = trade.Settle("Feed", totals.Select(t => t.FeedProduction).ToArray(),
            totals.Select(t => t.Feed).ToArray(), r => r.Feed);
        var wood = trade.Settle("Timber", totals.Select(t => t.Wood).ToArray(), totals.Index().Select(p =>
        {
            var f = factors[p.Index];
            var prior = countries[p.Index].Primary;
            var inherited = countries[p.Index].InheritedRural;
            var t = p.Item;
            return Math.Max(0, t.Demand * Math.Clamp(1 + .28 * (f.Investment - .7) - .16 * (f.Price - 1), .72, 1.38)
                + .42 * Math.Max(0, (inherited?.MillCapacity ?? prior?.MillCapacity ?? 0) - t.Mills) - (inherited?.Recycled ?? prior?.Recycled ?? 0) * .19);
        }).ToArray(), r => r.Timber);
        foreach (var (i, c) in countries.Index())
        {
            var t = totals[i];
            var old = c.Primary;
            var x = factors[i];
            var logs = wood[i];
            var fuel = Math.Min(logs.Used, t.Fuel);
            var mill = Math.Min(Math.Max(t.Mills, t.Demand * 1.6), (c.InheritedRural?.MillCapacity ?? old?.MillCapacity ?? t.Mills) +
                .001 * t.Mills * x.Investment + .065 * x.Mill * (t.Mills + t.Wood));
            var input = Math.Min(mill, logs.Used - fuel);
            var pulpShare = Math.Clamp(Share(t.Paper * 2, t.Mills), .06, .82);
            var sawn = input * (1 - pulpShare) / 1.65;
            var pulp = input * pulpShare / 3.2;
            var recycled = Math.Min(t.Paper * .55, (c.InheritedRural?.Paper ?? old?.Paper ?? t.Paper) * (.15 + .35 * x.Technology));
            var paper = Math.Min(t.Paper + x.Mill * .05 * t.Wood, pulp + recycled);
            var heating = (fuel + .32 * sawn + .53 * pulp) * .0000019;
            var fees = Math.Min(t.Licensed * 4.2 * logs.Price * x.Governance / 1e6,
                .002 * (c.Development?.Observation.NominalOutputUsd ?? 0));
            var jobs = Math.Min(t.FarmJobs * .65, t.Catch * 12 / (3 + 47 * x.Technology));
            var policy = x.Policy;
            if (policy != null && !policy.Grants.IsDefaultOrEmpty) policy = policy with { Grants = default };
            countries[i] = c with
            {
                InheritedRural = null,
                LandPolicy = policy is { Mandate: > 0 } ? policy : null,
                Primary = new(month.AddMonths(1), logs, n[i], feedTrade[i], mill, sawn, pulp, paper, recycled,
                    heating, fuel, fees, 0, 0, 0, t.Catch, jobs, t.Catch * .00084, old?.Balance ?? 1, old?.Stock ?? 1,
                    t.Water, t.Pumping, t.Storage, 0, t.Forest, t.Volume, t.Growth, t.Damage,
                    t.JobLoss, Share(t.Protest, t.Population), 0,
                    Unit(Share(feedTrade[i].Imports, t.Feed)), Unit(Share(logs.Imports, logs.Demand)),
                    Unit(Share(n[i].Imports, t.N)), x.Emergency, old?.History ?? [])
                { MarineCatch = t.Marine }
            };
        }
        return world with { Countries = [.. countries], Regions = [.. regions] };
    }

    internal static WorldState Publish(WorldState world, int[] owners, IReadOnlyDictionary<string, int> regionIndex)
    {
        var countries = world.Countries.ToArray();
        var totals = countries.Select(_ => new Totals()).ToArray();
        foreach (var (j, region) in world.Regions.Index())
        {
            if (region.RuralLand is not { } d || region.Accounts?.Food is not { } food) continue;
            var t = totals[owners[j]];
            t.Need += food.Demand;
            t.Consumption += food.Consumed;
            t.Crop += d.Farm.Crops;
            t.Meat += d.Farm.Animals;
            t.Fish += d.Farm.Fish;
            t.Stock += region.FoodStock;
            t.Reserve += d.Farm.StockReserve;
        }
        // Purchases between regions of the same administration do not cross a border.
        if (world.FoodMarket is { } market)
            foreach (var shipment in market.Flows)
            {
                if (shipment.Delivered <= 0) continue;
                var from = owners[regionIndex[shipment.FromRegionId]];
                var to = owners[regionIndex[shipment.ToRegionId]];
                if (from == to) continue;
                totals[from].Exports += shipment.Delivered;
                totals[to].Imports += shipment.Delivered;
            }
        foreach (var (i, c) in countries.Index())
        {
            if (c.Primary is not { } a) continue;
            var t = totals[i];
            var month = new RuralYear(a.Date, t.Crop + t.Meat + t.Fish, t.Need, a.Catch, a.Timber.Produced, a.Forest, t.Stock, a.Volume, t.Crop);
            var history = a.History.Add(month);
            if (history.Length > 60) history = history.RemoveAt(0);
            var year = history.Skip(Math.Max(0, history.Length - 12));
            var balance = Share(year.Sum(r => r.Food), year.Sum(r => r.Demand));
            countries[i] = c with
            {
                Primary = a with
                {
                    History = history,
                    CropOutput = t.Crop,
                    AnimalOutput = t.Meat,
                    FishOutput = t.Fish,
                    Balance = balance,
                    Stock = Share(t.Stock, t.Need),
                    Reserve = t.Reserve,
                    Consumption = t.Consumption,
                    FoodExports = t.Exports,
                    FoodImportShare = Unit(Share(t.Imports, t.Need + t.Exports))
                }
            };
        }
        return world with { Countries = [.. countries] };
    }
}
