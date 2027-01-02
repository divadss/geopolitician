using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FoodSupply(double Demand, double Harvest, double Imports, double Exports,
    double UnitPriceUsd, double TradePriceUsd, double ReferencePriceUsd, bool ExposedToShortfall, double Cultivation = 1,
    double LastHarvestLoss = 0, double IslandReserveMonths = 0, double TransitChange = 0, double InTransit = 0, double Animals = 0, double Fish = 0);

internal sealed record FoodSettlement(FoodSupply?[] Supplies, FoodMarketState Market);

internal sealed partial class FoodMarket
{
    internal bool UseSimd { get; init; }

    private readonly InlandTrade? _inland;
    private readonly Dictionary<int, double> _reserveMonths = [];
    private readonly Dictionary<int, double> _landRoom = [];
    private readonly double[] _baseDemand;
    private readonly int[] _flexible;
    private readonly (int Link, int Gateway)[] _distribution = [];
    private readonly FoodMarketDefinition _definition;
    private readonly (int Index, StapleRegion Profile)[] _profiles;
    private readonly CapacitatedLink[] _routes;
    private readonly (int Index, IslandSupply? From, IslandSupply? To)[] _islandRoutes;
    private readonly int _shortfallIndex;
    private readonly int _openingYear;
    private readonly IReadOnlyDictionary<string, long>? _openingPopulation;

    internal static double Delivery(RegionalTransport road, double congestion)
    {
        // The configured route already includes ordinary regional roads.
        var paved = road.MotorwayAccess * road.MotorwayQuality / 10000;
        var rail = road.RailAccess * road.RailQuality / 10000;
        var water = road.Activity?.Navigability ?? 0;
        return Math.Clamp(.89 + .22 * paved + .16 * rail + .12 * water, .89, 1) *
            (1 - .18 * Math.Clamp(congestion, 0, 1));
    }

    public FoodMarket(FoodMarketDefinition definition, IReadOnlyDictionary<string, int> regionIndex, DateOnly start,
        IReadOnlyDictionary<string, long>? openingPopulation = null, InlandTrade? inland = null, Scenario? scenario = null)
    {
        _inland = inland;
        _flexible = [.. definition.Links.Index().Where(p => p.Item.FlexibleImport).Select(p => p.Index)];
        if (scenario != null)
            foreach (var country in scenario.Countries)
            {
                var months = IslandEconomy.For(country.Id)?.FoodMonths ?? DrylandProfile.For(country.Id)?.Buffer
                    ?? ExporterProfile.For(country.Id)?.FoodReserve ?? EconomicHistory.Emerging(country.Id)?.FoodReserve ?? 0;
                foreach (var region in country.Regions)
                {
                    var density = region.Population / Math.Max(1d, region.AreaKm2);
                    var urban = region.OpeningUrban ?? .5;
                    if (density >= 300 || density >= 100 && urban >= .8)
                        _landRoom[regionIndex[region.Id]] = .19 * Math.Clamp(400 / density, .04, 1) * (1 - .75 * urban);
                    var target = HomeRule.Applies(country.Id, region.Id) ? 4 : months;
                    if (density >= 300 && urban >= .65)
                        target = Math.Max(target, 2 + 1.5 * Math.Clamp(density / 750, 0, 1));
                    if (target > 0) _reserveMonths[regionIndex[region.Id]] = target;
                }
            }
        _definition = definition;
        _openingYear = start.Year;
        _openingPopulation = openingPopulation;
        _profiles = [.. definition.Regions.Select(profile => (regionIndex[profile.RegionId], profile))];
        _baseDemand = new double[regionIndex.Count];
        foreach (var (index, profile) in _profiles) _baseDemand[index] = profile.MonthlyDemand;
        _routes = [.. definition.Links.Select(link =>
            new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyCapacity))];
        if (scenario?.CivilTransport is { } transport)
        {
            var ports = transport.Terminals.Where(t => t.Mode == "port").ToDictionary(t => t.Id, t => regionIndex[t.RegionId]);
            var destinations = scenario.Countries.Where(c => IslandEconomy.For(c.Id) != null)
                .SelectMany(c => c.Regions.Select(r => r.Id)).ToHashSet();
            _distribution = [.. definition.Links.Index().Where(p => destinations.Contains(p.Item.ToRegionId)
                && p.Item.Shipping?.ToPort is { } port && ports.TryGetValue(port, out var gateway)
                && gateway != _routes[p.Index].To).Select(p => (p.Index, ports[p.Item.Shipping!.ToPort!]))];
        }
        _standby = StandbyLinks(scenario?.CivilTransport, definition, regionIndex);
        _standbyLinks = [.. _standby.Select(entry => entry.Link)];
        var islands = _profiles.Where(p => p.Profile.Island != null).ToDictionary(p => p.Index, p => p.Profile.Island);
        _islandRoutes = [.. _routes.Index().Select(pair => (pair.Index,
                From: islands.GetValueOrDefault(pair.Item.From), To: islands.GetValueOrDefault(pair.Item.To)))
            .Where(link => link.From?.Land != link.To?.Land)];
        _shortfallIndex = definition.Shortfall is { } shortfall ? regionIndex[shortfall.RegionId] : -1;
    }

    public FoodSettlement Close(WorldState world, DateOnly month, bool shortfallEnabled,
        CivilTransportNetwork.TerminalMonth? terminals = null, FoodAidAllocation[]? aid = null, double[]? stapleCapacities = null,
        bool recordTerminals = true, IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments = null,
        IReadOnlyDictionary<string, long>? populationChanges = null, int[]? owners = null)
    {
        var supplies = new FoodSupply?[world.Regions.Length];
        var (routes, flows, price) = Clear(world, month, shortfallEnabled, terminals, aid, stapleCapacities,
            recordTerminals, harvestAdjustments, populationChanges, owners, supplies);
        var shipments = ImmutableArray.CreateBuilder<FoodTradeFlow>(routes.Length);
        for (var i = 0; i < routes.Length; i++)
        {
            var link = _definition.Links[i];
            shipments.Add(new(link.FromRegionId, link.ToRegionId, routes[i].Capacity, flows[i], link.Shipping));
        }
        return new(supplies, new(price, shipments.MoveToImmutable()));
    }

    // The comparison still clears the entire network, since other buyers compete for
    // the same stock and port capacity. Only the disputed routes need a report.
    internal (double Capacity, double Delivered) CompareTrade(WorldState world, DateOnly month, bool shortfallEnabled,
        CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid, double[] stapleCapacities,
        IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments, IReadOnlyDictionary<string, long>? populationChanges,
        ReadOnlySpan<int> selected, int[]? owners = null)
    {
        var (routes, flows, _) = Clear(world, month, shortfallEnabled, terminals, aid, stapleCapacities,
            false, harvestAdjustments, populationChanges, owners, supplies: null);
        double capacity = 0, delivered = 0;
        foreach (var i in selected)
        {
            capacity += routes[i].Capacity;
            delivered += flows[i];
        }
        return (capacity, delivered);
    }

    private (CapacitatedLink[] Routes, double[] Flows, double Price) Clear(WorldState world, DateOnly month,
        bool shortfallEnabled, CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid,
        double[]? stapleCapacities, bool recordTerminals, IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments,
        IReadOnlyDictionary<string, long>? populationChanges, int[]? owners, FoodSupply?[]? supplies)
    {
        var routes = _routes;
        if (stapleCapacities != null)
        {
            routes = new CapacitatedLink[_routes.Length];
            for (var i = 0; i < routes.Length; i++)
                routes[i] = _routes[i] with { Capacity = stapleCapacities[i] };
        }
        if (owners != null && _inland != null && WarCoalition.HostilePairs(world.Security) is { Count: > 0 } wars)
        {
            // Commercial routes only. Humanitarian assistance is accounted for separately.
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (i, route) in routes.Index())
            {
                var a = owners[route.From];
                var b = owners[route.To];
                if (a != b && wars.Contains(BilateralDiplomacy.Key(world.Countries[a].Id, world.Countries[b].Id)))
                    routes[i] = route with { Capacity = 0 };
            }
        }
        if (owners != null && world.Countries.Any(c => c.EconomyReport?.Petroleum?.FuelGap > .01))
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (i, route) in routes.Index())
            {
                double Gap(int region) => world.Countries[owners[region]].EconomyReport?.Petroleum?.FuelGap ?? 0;
                routes[i] = route with { Capacity = route.Capacity * (1 - .6 * Math.Max(Gap(route.From), Gap(route.To))) };
            }
        }
        double withheld = 0;
        if (owners != null && world.Countries.Any(c => c.LandPolicy is { Export: < 100 } || c.Primary?.Emergency == true))
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (i, route) in routes.Index())
            {
                if (owners[route.From] == owners[route.To]) continue;
                var source = world.Countries[owners[route.From]];
                var quota = Math.Min(source.LandPolicy?.Export ?? 100, source.Primary?.Emergency == true ? 25 : 100);
                if (quota < 100) routes[i] = route with { Capacity = route.Capacity * quota / 100 };
            }
        }
        if (owners != null && world.Regions.Any(r => r.Accounts?.Food?.Nutrition is { Stage: >= 3 }))
        {
            var bans = ExportBans(world.Regions, owners);
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (i, route) in routes.Index())
            {
                var country = owners[route.From];
                if (country != owners[route.To] && bans.Contains(country))
                {
                    // Price pressure is based only on previously delivered foreign cargo.
                    if (world.FoodMarket?.Flows is { } previous && i < previous.Length &&
                        previous[i].FromRegionId == world.Regions[route.From].Id &&
                        previous[i].ToRegionId == world.Regions[route.To].Id)
                        withheld += Math.Min(route.Capacity, previous[i].Delivered);
                    routes[i] = route with { Capacity = 0 };
                    continue;
                }
                var disruption = Math.Max(Nutrition.Risk(world.Regions[route.From]), Nutrition.Risk(world.Regions[route.To]));
                if (disruption > .35)
                    routes[i] = route with { Capacity = route.Capacity * (1 - .32 * disruption) };
            }
        }
        // Farm-to-market capacity responds to the last completed transport month,
        // before any port or shipping allocation. Never mutate the opening routes.
        if (owners != null)
        {
            foreach (var (i, route) in routes.Index())
            {
                if (world.Regions[route.From].Transport is not { } road) continue;
                if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
                var external = owners[route.From] != owners[route.To];
                var congestion = external ? world.Regions[route.From].Community?.Resilience?.Congestion ?? 0 : 0;
                routes[i] = route with { Capacity = route.Capacity * Delivery(road, congestion) };
            }
        }
        if (_inland != null)
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            _inland.LimitFood(world, routes);
        }
        if (terminals == null && _definition.Links.Any(l => l.Shipping != null))
            routes = [.. routes.Select((r, i) => _definition.Links[i].Shipping == null ? r : r with { Capacity = 0 })];
        if (_islandRoutes.Length > 0)
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (index, from, to) in _islandRoutes)
            {
                var risk = Math.Max(SeasonalClimate.SeaRisk(from, month.Month), SeasonalClimate.SeaRisk(to, month.Month));
                var link = routes[index];
                routes[index] = link with { Capacity = terminals == null ? 0 : link.Capacity * (1 - .25 * risk) };
            }
        }
        // A through contract consumes port space once. Capacity on the
        // final road or bridge can bind even when unloading is unconstrained.
        if (_distribution.Length > 0)
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])_routes.Clone();
            foreach (var (index, gateway) in _distribution)
            {
                var route = routes[index];
                var leg = RegionalBalance.IslandTransfer(world.Regions[gateway], world.Regions[route.To]);
                routes[index] = route with { Capacity = route.Capacity * leg };
            }
        }
        var count = world.Regions.Length;
        var harvests = new double[count];
        var cultivation = new double[count];
        var losses = new double[count];
        var offers = new double[count];
        var needs = new double[count];
        var imports = new double[count];
        var priorReceipts = terminals?.Shipping != null ? new double[count] : null;
        // Hold extra safety stock where a significant part of local demand
        // was in transit at the previous settlement. The previous manifest
        // is known even when a new closure now prevents those arrivals.
        double ShippingBuffer(string region, double consumption) => consumption > 0 && terminals?.Shipping != null
            ? Math.Min(.5, terminals.Shipping.Transit("food", region).Opening / consumption) : 0;
        var exports = new double[count];
        var demand = new double[count];
        var islandReserve = new double[count];
        if (_openingPopulation is not null)
            populationChanges ??= DisplacementLedger.PresenceChanges(world.Security, world.Migration);

        var shortfall = shortfallEnabled && _definition.Shortfall?.Month == month ? _definition.Shortfall : null;
        // Scenarios without a land atlas retain the aggregate calibration of their crop profiles.
        var aggregateGrowth = _openingPopulation == null || world.Countries.Any(c => c.Primary != null) ? 1 :
            Math.Pow(1.0125, Math.Clamp(month.Year - _openingYear, 0, 30)) *
            Math.Pow(1.006, Math.Clamp(month.Year - _openingYear - 30, 0, 30));
        var animalOutput = new double[count];
        var fishOutput = new double[count];
        // Opening harvests already incorporate the dated evidence, including the Slovak drought.
        double LocalYield(int index)
        {
            var crops = world.Security?.PlayerEffects?.GetValueOrDefault(world.Regions[index].Id)?.Crops ?? 1;
            if (month.Year == _openingYear) return crops;
            var region = world.Regions[index];
            var yield = (region.Community?.HarvestFactor ?? 1) * crops;
            if (owners != null && world.Countries[owners[index]].Progress is { } progress)
            {
                // The detailed crop account already charges nitrogen shortages,
                // lost labour and farm failures. Retain the residual disruption
                // to land tenure, and use the full proxy only without a farm.
                if (region.RuralLand != null) yield *= 1 - .29 * progress.FarmDisruption;
                else
                {
                    yield *= 1 - .58 * progress.FarmDisruption;
                    var fertiliser = progress.Chains.FirstOrDefault(s => s.Sector == "Fertiliser");
                    if (fertiliser != null) yield *= 1 - .19 * (1 - fertiliser.MaterialCoverage);
                }
            }
            if (_openingPopulation == null || month.Year <= _openingYear + 5 || region.Accounts?.Food is not { Demand: > 0 } food)
                return yield;
            // Under pressure from a growing resident population, funded technology adoption
            // can raise yields. Local water stress and weather still apply to the entire harvest.
            var growth = populationChanges!.GetValueOrDefault(region.Id) / (double)Math.Max(1L, _openingPopulation[region.Id]);
            var adoption = region.Technology / Math.Max(.01, region.TechnologyReference ?? 1) - 1;
            var gain = Math.Clamp(Math.Min(growth * .5, adoption * .5), 0, .18);
            var scarce = Math.Clamp(1 - region.FoodStock / (food.Demand * 4), 0, 1);
            var years = month.Year - _openingYear - 5;
            // Improved seed, irrigation and storage diffuse slowly on land already
            // under cultivation. Water stress and a lack of inputs limit the gain.
            var intensification = 0d;
            if (owners != null && world.Countries[owners[index]].Development is { } d)
            {
                var resources = Math.Clamp(d.InvestmentShare / .2, 0, 1) * d.InputCoverage *
                    Math.Clamp(1 - .75 * (region.Community?.Stress ?? 0), 0, 1);
                var pressure = Math.Clamp(growth / 2, 0, 1);
                intensification = Math.Min(1, .6 + .4 * adoption) * resources * pressure *
                    (1 - Math.Exp(-years / 32d));
            }
            return yield * (1 + gain * scarce * Math.Clamp(years / 5d, 0, 1) + intensification);
        }
        double totalDemand = 0, normalHarvest = 0;
        foreach (var (index, profile) in _profiles)
        {
            var region = world.Regions[index];
            var prior = region.Accounts?.Food;
            var fraction = profile.Fraction(month.Month);
            var harvesting = fraction > 0;
            // Commit the rotation before the seasonal harvest. A continuous
            // crop profile has one main planting decision each year.
            var lead = region.RuralLand == null ? 0 : 3;
            var targetMonth = (month.Month + lead - 1) % 12 + 1;
            var planting = (targetMonth == profile.HarvestMonth ||
                profile.ContinuousShare == 0 && (targetMonth == profile.SecondHarvest || targetMonth == profile.ThirdHarvest))
                && (month.Year > _openingYear || targetMonth < month.Month);
            var localYield = harvesting || planting ? LocalYield(index) : 1;
            cultivation[index] = prior?.Cultivation ?? 1;
            // Nitrogen and feed have already been ordered for the standing crop.
            // A change in the planting plan can only affect the next sowing.
            var planted = region.RuralLand is { } field ? SownArea(field.Land, cultivation[index]) : cultivation[index];
            if (planting && _openingPopulation is not null &&
                profile.AnnualHarvest > 0 && prior is { Demand: > 0 })
            {
                var coverage = profile.AnnualHarvest * aggregateGrowth * planted / (12 * prior.Demand);
                // Respond to actual lost consumption as well as today's inventory.
                // A chronically undersupplied season needs planting before the last bag is gone.
                var stockMonths = Math.Max(0, region.FoodStock / prior.Demand -
                    LeadTimeCover(profile, month.Month - 1, prior.Demand, planted, lead));
                var expectedYield = localYield * (1 - .5 * prior.LastHarvestLoss);
                var pressure = Math.Clamp(1 - coverage * expectedYield, 0, .12);
                var response = pressure * Math.Clamp(1 - stockMonths / 3, 0, 1);
                var proposed = Math.Min(1.50, NextCultivation(prior.Cultivation, stockMonths, coverage)
                    + prior.Cultivation * response);
                if (_landRoom.TryGetValue(index, out var room))
                {
                    // Dependable imports reduce the incentive to cultivate expensive marginal land.
                    var imported = Math.Clamp((prior.Imports - prior.Exports) / prior.Demand, 0, 1);
                    var incentive = Math.Clamp(.25 + response * 5 - .22 * imported, .025, 1);
                    if (proposed > prior.Cultivation)
                        proposed = prior.Cultivation + incentive * (proposed - prior.Cultivation);
                    proposed = Math.Min(proposed, 1 + room);
                }
                cultivation[index] = proposed;
            }
            // Less productive farms have less capital for buffering a bad season.
            var shortfallRisk = Math.Clamp(1 - profile.YieldPotential, 0, 1);
            var stress = world.Regions[index].Community?.DroughtStress ?? 0;
            var resilience = 1 - .12 * shortfallRisk * Math.Clamp(stress, 0, 1);
            if (region.Community?.Resilience is { IrrigationShortage: > 0 } water)
            {
                var country = owners != null ? world.Countries[owners[index]].Id : "";
                resilience *= IrrigationModel.HarvestFactor(IrrigationModel.Coverage(region, country), water.IrrigationShortage);
            }
            if (region.Accounts?.Food?.Nutrition is { } nutrition)
                resilience *= 1 - .22 * nutrition.Wasting - .09 * nutrition.Unrest;
            var potential = harvesting ? fraction * profile.AnnualHarvest : 0;
            var lost = harvestAdjustments?.GetValueOrDefault(index).LostShare ?? 0;
            var expectedHarvest = potential * resilience * aggregateGrowth * cultivation[index] * localYield;
            var harvest = expectedHarvest * (1 - lost);
            if (region.RuralLand is { } district)
            {
                var herd = district.HerdShare;
                var fish = district.FishShare;
                if (month.Year > _openingYear)
                {
                    // Annual profiles are net of livestock feed. Only field production follows
                    // the crop calendar. The other streams enter the same store every month.
                    var farm = district.Farm;
                    animalOutput[index] = profile.AnnualHarvest / 12 * herd * farm.Animals;
                    fishOutput[index] = profile.AnnualHarvest / 12 * fish * farm.Fish;
                    var fields = potential * (1 - herd - fish) * farm.Crops * resilience * localYield * planted;
                    var other = animalOutput[index] + fishOutput[index];
                    expectedHarvest = fields + other;
                    harvest = fields * (1 - lost) + other;
                }
                else
                {
                    animalOutput[index] = harvest * herd;
                    fishOutput[index] = harvest * fish;
                }
            }
            if (shortfall is not null && index == _shortfallIndex)
            {
                normalHarvest = harvest;
                harvest *= 1 - shortfall.LostShare;
                animalOutput[index] *= 1 - shortfall.LostShare;
                fishOutput[index] *= 1 - shortfall.LostShare;
            }

            // Continuous animal and fish deliveries are not a new field harvest.
            // They cannot erase a crop loss before the next planting decision.
            losses[index] = harvesting && expectedHarvest > 0
                ? Math.Clamp(1 - harvest / expectedHarvest, 0, 1) : prior?.LastHarvestLoss ?? 0;
            harvests[index] = harvest;
            var humanitarian = aid?[index] ?? default;
            var available = world.Regions[index].FoodStock + harvest + humanitarian.Received - humanitarian.Sent;
            var people = _openingPopulation?.GetValueOrDefault(profile.RegionId) ?? 0;
            demand[index] = people > 0 ? profile.MonthlyDemand * Math.Max(1, people + populationChanges!.GetValueOrDefault(profile.RegionId)) / people
                : profile.MonthlyDemand;
            offers[index] = ExportOffer(index, profile, available, demand[index], humanitarian.Received);
            if (owners != null && world.Countries[owners[index]] is { Directives: { } order } holder &&
                order.Term == holder.GovernmentTerm && order.Safeguards?.Food > world.Date)
                offers[index] = Math.Min(offers[index], Math.Max(0, available - 2 * demand[index] - humanitarian.Received));
            if (region.RuralLand is { } sector)
            {
                if (owners != null && world.Countries[owners[index]] is { } gov &&
                    (gov.LandPolicy != null || gov.Primary?.Emergency == true))
                    offers[index] = Math.Min(offers[index], Math.Max(0, available - demand[index] *
                        (1 + sector.Farm.TargetStock / 30d) - humanitarian.Received));
                offers[index] *= .72 + .28 * sector.Farm.Recovery;
            }
            if (priorReceipts != null) priorReceipts[index] = terminals!.OpeningFood(profile.RegionId);
            needs[index] = Math.Max(0, demand[index] - available - (priorReceipts?[index] ?? 0));
            totalDemand += demand[index];
        }

        // Keep emergency purchases out of the regular and comparison rounds.
        var alternatives = ReserveStandby(world, ref routes, owners, terminals);
        double[]? normalImports = null;
        if (shortfall is not null)
        {
            var profile = _profiles.First(item => item.Index == _shortfallIndex).Profile;
            var normalOffers = (double[])offers.Clone();
            var normalNeeds = (double[])needs.Clone();
            var humanitarian = aid?[_shortfallIndex] ?? default;
            var affectedDemand = demand[_shortfallIndex];
            var normalBalance = world.Regions[_shortfallIndex].FoodStock + normalHarvest +
                humanitarian.Received - humanitarian.Sent - affectedDemand;
            normalOffers[_shortfallIndex] = ExportOffer(_shortfallIndex, profile, normalBalance + affectedDemand, affectedDemand, humanitarian.Received);
            normalNeeds[_shortfallIndex] = Math.Max(0, -normalBalance - (priorReceipts?[_shortfallIndex] ?? 0));
            normalImports = new double[count];
            Allocate(routes, normalOffers, normalNeeds, normalImports, new double[count], terminals, record: false, world: world, owners: owners);
        }

        if (_flexible.Length > 0)
        {
            if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])routes.Clone();
            foreach (var i in _flexible)
            {
                var route = routes[i];
                var j = route.To;
                var growth = demand[j] / Math.Max(1e-10, _baseDemand[j]);
                var lowStock = world.Regions[j].FoodStock < demand[j] * _reserveMonths.GetValueOrDefault(j);
                // Open spare contracts before rationing. Sanctions and damage
                // already limit route.Capacity, which remains a hard ceiling.
                var use = Math.Clamp((growth + (lowStock ? .75 : .32)) / 1.95, 0, 1);
                routes[i] = route with { Capacity = route.Capacity * use };
            }
        }
        var flows = Allocate(routes, offers, needs, imports, exports, terminals, record: recordTerminals, world: world, owners: owners);
        if (priorReceipts != null)
            foreach (var (i, profile) in _profiles)
            {
                if (imports[i] <= 0) continue;
                // Urgent inland substitution remains possible while an already
                // purchased consignment is afloat. Do not send it back to market.
                var landed = terminals!.FoodReceipts(profile.RegionId, imports[i], recordTerminals);
                needs[i] += Math.Max(0, imports[i] + priorReceipts[i] - landed);
            }
        if (_openingPopulation is not null)
        {
            // Reserve purchases use only spare capacity after actual consumption orders.
            // Both the route and its terminals must still have space.
            var spare = new CapacitatedLink[routes.Length];
            for (var i = 0; i < routes.Length; i++)
                spare[i] = routes[i] with { Capacity = Math.Max(0, routes[i].Capacity - flows[i]) };
            // Bindings from older scenarios can make even an unlabelled
            // route a sea crossing. Never release it as an inland delivery.
            var sea = terminals?.SeparateSeaRoutes(spare, flows, recordTerminals);
            if (owners != null && needs.Any(n => n > CapacityAllocator.QuantityTolerance))
                ReleaseDomesticStocks(world, owners, aid, spare, flows, demand, needs, offers, imports, exports);
            var restock = new double[count];
            foreach (var (index, profile) in _profiles)
            {
                var assistance = aid?[index] ?? default;
                var available = world.Regions[index].FoodStock + harvests[index] + assistance.Received -
                    assistance.Sent - exports[index] + imports[index] + (priorReceipts?[index] ?? 0);
                var remaining = available - demand[index];
                var untilHarvest = profile.ContinuousShare > 0 ? 1 : profile.MonthsUntilNext(month.Month);
                var extra = SeasonalClimate.ExtraReserve(profile.Island, month.Month,
                    world.Regions[index].Community?.DroughtStress ?? 0);
                var reserve = _reserveMonths.GetValueOrDefault(index);
                if (owners != null && world.Countries[owners[index]] is { } gov &&
                    (gov.LandPolicy != null || gov.Primary?.Emergency == true))
                    reserve = (world.Regions[index].RuralLand?.Farm.TargetStock ?? 30) / 30d;
                var target = profile.ContinuousShare > 0 ? reserve + extra : Math.Max(reserve, Math.Min(2, untilHarvest) + extra);
                if (profile.ContinuousShare is > 0 and < .7 && reserve > 0)
                    target += LeadTimeCover(profile, month.Month, demand[index], cultivation[index], 8);
                target += ShippingBuffer(profile.RegionId, demand[index]);
                if (profile.Island != null) islandReserve[index] = target;
                // Keep the entire remaining season at the origin for discretionary sales.
                var local = available - assistance.Received - (priorReceipts?[index] ?? 0);
                // The second round may narrow an offer but cannot undo a cabinet
                // safeguard, sell a protected farm reserve or reuse a shipment.
                var surplus = Math.Min(local,
                    remaining - demand[index] * (profile.ContinuousShare > 0 ? target : untilHarvest + extra));
                offers[index] = imports[index] > 0 ? 0 : Math.Max(0, Math.Min(offers[index], surplus));
                if (exports[index] == 0 && needs[index] <= CapacityAllocator.QuantityTolerance)
                {
                    var seasonalGap = demand[index] * (untilHarvest + extra) - remaining;
                    var replenishment = reserve > 0 ? 1.35 : profile.RegionId.StartsWith("RU-", StringComparison.Ordinal)
                        ? Math.Clamp(1.15 - profile.AnnualHarvest / (12 * demand[index]), .65, 1.15) : .65;
                    restock[index] = Math.Max(0, Math.Min(demand[index] * (replenishment + .25 * extra),
                        Math.Max(demand[index] * target - remaining,
                            seasonalGap / Math.Max(1, untilHarvest))));
                }
            }
            // Keep existing inland orders first. The second allocation sees
            // only unsold surplus and the part of the seasonal gap still open.
            // After a shipping constraint, give residual orders priority over
            // stockpiling on alternative land routes, respecting export reserves.
            if (sea != null && needs.Any(n => n > CapacityAllocator.QuantityTolerance))
            {
                var substitute = CapacityAllocator.Allocate(spare, offers, needs, imports, exports);
                for (int i = 0; i < flows.Length; i++)
                {
                    flows[i] += substitute[i];
                    spare[i] = spare[i] with { Capacity = Math.Max(0, spare[i].Capacity - substitute[i]) };
                }
            }
            // Cabotage has to wait for an available berth. Use domestic
            // stocks before arranging a new foreign emergency purchase.
            if (sea != null && terminals != null && owners != null && needs.Any(n => n > CapacityAllocator.QuantityTolerance))
                ReleaseDomesticStocks(world, owners, aid, sea, flows, demand, needs, offers, imports, exports,
                    terminals, recordTerminals, priorReceipts, restock);
            if (alternatives != null && terminals != null && owners != null)
                EmergencyImports(world, month, owners, terminals, recordTerminals, routes, alternatives,
                    flows, offers, needs, imports, exports, priorReceipts);
            var inland = CapacityAllocator.Allocate(spare, offers, restock, imports, exports);
            var overseas = sea == null ? null :
                Allocate(sea, offers, restock, imports, exports, terminals, recordTerminals, flows);
            AddDeliveries(flows, inland, overseas, UseSimd);
        }
        var scarcity = (needs.Sum() + Math.Min(.15 * totalDemand, withheld)) / totalDemand;
        var price = _definition.ReferencePriceUsd * (1 + 0.6 * scarcity) * (1 + .4 * (world.Security?.NuclearAffairs?.MarketShock ?? 0));
        if (supplies is null) return (routes, flows, price);
        foreach (var (index, _) in _profiles)
        {
            var dispatched = imports[index];
            if (priorReceipts != null)
                imports[index] = terminals!.FoodReceipts(world.Regions[index].Id, dispatched, recordTerminals);
            var localPrice = price;
            if (_definition.LocalPrices)
            {
                var assistance = aid?[index] ?? default;
                var remaining = world.Regions[index].FoodStock + harvests[index] + imports[index] - exports[index] +
                    assistance.Received - assistance.Sent - demand[index];
                var lowStock = Math.Clamp(1 - remaining / demand[index], 0, 1);
                var unmetShare = Math.Clamp(needs[index] / demand[index], 0, 1);
                var importShare = Math.Clamp(imports[index] / demand[index], 0, 1);
                // Freight and unloading enter the retail margin, never the producer's invoice.
                var island = RegionalProfile.For(world.Regions[index].Id)?.Island != null;
                var crossing = island ? (.055 + .08 * lowStock) * importShare : 0;
                localPrice *= 1 + 0.10 * lowStock + 0.65 * unmetShare + 0.06 * importShare + crossing;
            }
            if (world.Regions[index].RuralLand is { } rural && month.Year > _openingYear)
                localPrice *= Math.Clamp(1 + .26 * (rural.Farm.Cost - 1) + .21 * rural.Farm.Panic, .91, 1.45);
            supplies[index] = new(demand[index], harvests[index], imports[index], exports[index],
                localPrice, price, _definition.ReferencePriceUsd,
                normalImports is not null && normalImports[index] - imports[index] > CapacityAllocator.QuantityTolerance,
                cultivation[index], losses[index], islandReserve[index], dispatched - imports[index],
                recordTerminals ? terminals?.Shipping?.Transit("food", world.Regions[index].Id).Closing ?? 0 : 0,
                animalOutput[index], fishOutput[index]);
        }
        return (routes, flows, price);

        double ExportOffer(int index, StapleRegion profile, double available, double domesticDemand, double humanitarianReceipts)
        {
            var untilHarvest = profile.MonthsUntilNext(month.Month);
            // Household stocks cover local needs in an emergency. They
            // belong inside the regional buffer, never in the sales book.
            var privateStock = world.Regions[index].Accounts?.Food?.HouseholdStock ?? 0;
            if (profile.ContinuousShare > 0)
            {
                var floor = _reserveMonths.GetValueOrDefault(index);
                if (floor > 0 && profile.ContinuousShare < .7)
                    floor += LeadTimeCover(profile, month.Month, domesticDemand, cultivation[index], 8);
                floor += ShippingBuffer(profile.RegionId, domesticDemand);
                var retained = Math.Max(domesticDemand * (1 + floor), domesticDemand + privateStock);
                return Math.Max(0, available - retained - humanitarianReceipts);
            }
            var protection = profile.SecondHarvest == 0 ? .72 : 1;
            var reserve = _openingPopulation is null ? 0 : domesticDemand * protection * untilHarvest;
            var local = domesticDemand + Math.Max(privateStock, reserve);
            return Math.Max(0, available - Math.Max(local, humanitarianReceipts));
        }
    }

    // Standing reserves meet ordinary gaps. In a serious shortage other districts
    // can also release grain, keeping three months for their own consumers.
    // A shipment may use neither private pantries nor this month's imports or aid.
    private void ReleaseDomesticStocks(WorldState world, int[] owners, FoodAidAllocation[]? aid,
        CapacitatedLink[] spare, double[] flows, double[] demand, double[] needs, double[] offers,
        double[] imports, double[] exports, CivilTransportNetwork.TerminalMonth? terminals = null,
        bool record = false, double[]? priorReceipts = null, double[]? restock = null)
    {
        List<int>? roads = null;
        double[]? release = null;
        double[]? gaps = null;
        for (var i = 0; i < spare.Length; i++)
        {
            var (from, to, room) = spare[i];
            if (room <= CapacityAllocator.QuantityTolerance || needs[to] <= CapacityAllocator.QuantityTolerance ||
                owners[from] != owners[to] || demand[from] <= 0) continue;
            var standing = _reserveMonths.ContainsKey(from) && _reserveMonths.ContainsKey(to);
            var gap = needs[to];
            if (terminals != null && priorReceipts != null)
                gap -= Math.Max(0, imports[to] + priorReceipts[to] -
                    terminals.FoodReceipts(world.Regions[to].Id, imports[to], record));
            if (gap <= CapacityAllocator.QuantityTolerance || !standing && gap < .20 * demand[to]) continue;
            var origin = world.Regions[from];
            var prior = origin.Accounts?.Food;
            if (prior?.Nutrition is { Stage: >= 3 }) continue;
            var buffer = Math.Max(standing ? .75 * demand[from] : 2 * demand[from], prior?.HouseholdStock ?? 0);
            var available = origin.FoodStock - exports[from] - (aid?[from].Sent ?? 0) - demand[from] - buffer;
            if (available <= CapacityAllocator.QuantityTolerance) continue;
            if (terminals != null)
            {
                gaps ??= new double[demand.Length];
                gaps[to] = gap;
            }
            release ??= new double[demand.Length];
            // A district may supply several towns. Apply a single stock limit.
            release[from] = release[from] > 0 ? Math.Min(release[from], available) : available;
            (roads ??= []).Add(i);
        }
        if (roads == null) return;
        var active = roads.Select(i => spare[i]).ToArray();
        var sent = terminals == null ? CapacityAllocator.Allocate(active, release!, needs, imports, exports) :
            DispatchEmergencyCargo(world, terminals, record, flows, [.. roads], active, release!, gaps!, needs, imports, exports);
        for (int j = 0; j < roads.Count; j++)
        {
            var i = roads[j];
            var route = spare[i];
            if (sent[j] <= 0) continue;
            if (terminals == null) flows[i] += sent[j];
            if (restock != null) restock[route.From] = 0;
            offers[route.From] = Math.Max(0, offers[route.From] - sent[j]);
            spare[i] = route with { Capacity = Math.Max(0, route.Capacity - sent[j]) };
        }
    }

    internal static HashSet<int> ExportBans(ImmutableArray<RegionState> regions, int[] owners)
    {
        var total = new Dictionary<int, double>();
        var crisis = new Dictionary<int, double>();
        foreach (var (i, region) in regions.Index())
        {
            if (region.Accounts?.Food is not { Demand: > 0 } food) continue;
            var owner = owners[i];
            total[owner] = total.GetValueOrDefault(owner) + food.Demand;
            if (food.Nutrition?.ExportBan == true)
                crisis[owner] = crisis.GetValueOrDefault(owner) + food.Demand;
        }
        return crisis.Where(p => p.Value >= .05 * total[p.Key]).Select(p => p.Key).ToHashSet();
    }

    internal static double StorageLoss(double opening, double demand, double circulated)
    {
        // Old stock goes first. Only the carry-over above a year's demand
        // incurs this estimated loss in kind, never the incoming harvest.
        return demand > 0 ? .004 * Math.Max(0, opening - circulated - 12 * demand) : 0;
    }

    internal static double WarehouseLoss(double opening, double demand, double circulated, double remaining,
        double capacity, double quality, double pantry)
    {
        if (remaining <= 0) return 0;
        // Move old lots under cover first. Separate household and commercial stores
        // so that improvements to a full warehouse cannot protect goods outside it.
        var warehouse = Math.Max(0, capacity);
        var sheltered = warehouse + Math.Clamp(pantry, 0, .35 * Math.Max(0, demand));
        var carried = Math.Clamp(opening - circulated, 0, remaining);
        var aged = StorageLoss(Math.Min(carried, warehouse), demand, 0) * (1 - .6 * Math.Clamp(quality, 0, 1));
        var exposed = Math.Max(0, carried - sheltered);
        var fresh = Math.Max(0, remaining - Math.Max(carried, sheltered));
        // A newly arrived lot incurs handling losses only. Repeated exposure
        // halves an unprotected mixed food surplus in just over three months.
        return Math.Min(remaining, aged + .20 * exposed + .009 * fresh);
    }

    // Largest cumulative shortfall through the planning horizon, in months of demand.
    internal static double LeadTimeCover(StapleRegion profile, int month, double demand, double cultivation, int horizon = 3)
    {
        if (demand <= 0) return 0;
        double gap = 0, peak = 0;
        for (var ahead = 1; ahead <= horizon; ahead++)
        {
            gap += 1 - profile.Fraction((month + ahead - 1) % 12 + 1) * profile.AnnualHarvest * cultivation / demand;
            peak = Math.Max(peak, gap);
        }
        return peak;
    }

    // Rotations are bounded per current hectare. A fixed ceiling against the
    // initial area would make newly cleared fields produce nothing once reached.
    // Permanent crops stay planted even when annual crops are left fallow.
    internal static double SownArea(LandUse land, double cultivation) =>
        land.BaseFields > 0 ? SownArea(land.Fields / land.BaseFields, cultivation,
            land.Fields > 0 ? Math.Clamp(land.Permanent / land.Fields, 0, 1) : 0) : 0;

    internal static double SownArea(double acreage, double cultivation, double permanent = 0) =>
        Math.Max(0, acreage) * (permanent + (1 - permanent) * Math.Clamp(cultivation, 0, 1.5));

    // One adjustment per harvest. Last season's sparse reserves encourage planting,
    // while repeated unsold surpluses reduce cultivation. Weather affects yield separately.
    internal static double NextCultivation(double previous, double monthsInStock, double harvestCoverage = 1)
    {
        var adjustment = Math.Clamp(.008 * (2.75 - monthsInStock), -.05, .015);
        // Empty granaries and an undersized local harvest justify a faster response.
        var extra = Math.Clamp(1 - harvestCoverage, 0, .07) * Math.Clamp(1 - monthsInStock, 0, 1);
        return Math.Clamp(previous * (1 + adjustment) + previous * extra, .10, 1.50);
    }

    internal static void AddDeliveries(double[] flows, double[] inland, double[]? overseas, bool useSimd)
    {
        var i = 0;
        if (useSimd && Vector.IsHardwareAccelerated)
        {
            // Cast only whole vectors. The scalar tail uses the same grouping of additions.
            var result = MemoryMarshal.Cast<double, Vector<double>>(flows.AsSpan());
            var land = MemoryMarshal.Cast<double, Vector<double>>(inland.AsSpan());
            var sea = MemoryMarshal.Cast<double, Vector<double>>(overseas.AsSpan());
            for (var j = 0; j < result.Length; j++)
                result[j] += land[j] + (overseas is null ? Vector<double>.Zero : sea[j]);
            i = result.Length * Vector<double>.Count;
        }
        for (; i < flows.Length; i++) flows[i] += inland[i] + (overseas?[i] ?? 0);
    }

    private static double[] Allocate(CapacitatedLink[] routes, double[] offers, double[] needs, double[] imports, double[] exports,
        CivilTransportNetwork.TerminalMonth? terminals, bool record, double[]? priorDeliveries = null,
        WorldState? world = null, int[]? owners = null)
    {
        var intended = world == null || owners == null ? CapacityAllocator.Allocate(routes, offers, needs, imports, exports) :
            FoodCommitments.Allocate(world.Countries, owners, routes, offers, needs, imports, exports);
        if (terminals is null)
        {
            return intended;
        }

        var delivered = terminals.Settle(TerminalTraffic.Food, intended, record, priorDeliveries);
        for (var index = 0; index < routes.Length; index++)
        {
            var undelivered = intended[index] - delivered[index];
            var route = routes[index];
            imports[route.To] -= undelivered;
            exports[route.From] -= undelivered;
            offers[route.From] += undelivered;
            needs[route.To] += undelivered;
        }
        return delivered;
    }
}
