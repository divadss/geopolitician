using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PrimarySector
{
    // One cohort per planting year. Site conversion removes both area and standing wood.
    private static ForestMonth Forest(ForestMonth prior, ref LandUse land, double cleared, Inputs x, RegionState r,
        RegionDefinition def, DateOnly month, int seed, bool occupied, bool fire)
    {
        var north = Unit(Math.Abs(def.Latitude) / 75);
        var dry = Unit(r.Community?.DroughtStress ?? 0);
        var temperature = r.Community?.Warming ?? 0;
        var protection = (x.Policy?.Protected ?? 10) / 100d;
        var area = Math.Max(0, land.Woods - cleared);
        var young = land.Young;
        var years = prior.Plantings;
        var maturity = 18 + (int)(north * 34);
        var mature = 0d;
        var planted = 0d;
        if (month.Month == 1)
        {
            var room = Math.Max(0, land.Area - land.Built - land.Fields - land.Pasture - area);
            planted = Math.Min(room, (.00012 + .004 * x.Plant) * land.Area * (1 - dry) *
                Unit(.1 + 6 * Share(land.BaseWoods, land.Area)));
            if (years.Length >= maturity)
            {
                mature = years[0];
                years = years.RemoveAt(0);
            }
            years = years.Add(planted);
            area += planted;
            young = Math.Max(0, young + planted - mature);
        }
        else if (x.Plant > 0)
        {
            planted = Math.Min(Math.Max(0, land.Area - land.Built - land.Fields - land.Pasture - area),
                x.Plant * .004 * land.Area * (1 - dry));
            area += planted;
            young += planted;
            years = years.IsEmpty ? [planted] : years.SetItem(years.Length - 1, years[^1] + planted);
        }
        var active = Math.Max(0, area - young);
        var removed = Math.Min(prior.Volume, prior.Volume * Share(cleared, land.Woods - land.Young));
        var volume = prior.Volume - removed;
        var ceiling = active * prior.Density * 1.34;
        var growth = Math.Min(Math.Max(0, ceiling - volume), mature * prior.Density * .55 +
            active * (5.8 - 3.4 * north) / 12 * (1 - .63 * dry) * Math.Clamp(1 - .05 * temperature, .4, 1.15) *
            Math.Clamp(1.35 - Share(volume, ceiling), .15, 1));
        volume += growth;
        var draw = RandomEventCalendar.Sample(seed, month, def.Id, "woodland");
        var hazard = volume <= 0 ? null : fire || draw < .00025 + .0025 * dry ? "fire" :
            draw < .0006 + .0036 * dry ? "pests" : draw < .0012 + .0036 * dry ? "wind" : null;
        var damage = hazard == null ? 0 : volume * (.007 + .065 * RandomEventCalendar.Sample(seed, month, def.Id, "loss"));
        volume -= damage;
        var access = r.Transport is { } t ? Math.Clamp(.58 + .0025 * t.MotorwayAccess + .002 * t.RailAccess +
            .13 * (t.Activity?.Navigability ?? 0), .52, 1.16) : .93;
        var margin = Math.Clamp((x.Price - .24 * (x.DieselPrice - 1)) * (.88 + .16 * access), .35, 1.24);
        var desired = Math.Max(prior.AnnualCut / 10, .3 * growth * x.Mill) * margin;
        var capacity = Math.Max(0, prior.Capacity + .018 * (desired - prior.Capacity) * x.Investment +
            .01 * x.Mill * desired);
        var feasible = capacity * (.65 + .35 * access) * (1 - InfrastructureLedger.Transport(r)) *
            x.Labour * (.25 + .75 * x.Oil) * (occupied ? .48 : 1);
        var commercial = Math.Min(volume * (1 - protection), feasible * .89 * margin *
            ((x.Policy?.Logging ?? 100) / 100d) * (1 - protection) / .9);
        var illegal = Math.Min(Math.Max(0, volume - commercial), feasible * .065 * (1 - x.Governance));
        var salvage = Math.Min(damage * (hazard == "fire" ? .18 : .61), feasible * .62);
        var harvest = commercial + illegal + salvage + .65 * removed;
        var remaining = Math.Max(0, volume - commercial - illegal);
        // Persistent overcutting can leave forest land below the canopy threshold.
        var degraded = Math.Min(active * .003, Math.Max(0, commercial + illegal + damage - growth) /
            prior.Density * (.065 + .22 * (1 - x.Governance)));
        area -= degraded;
        cleared += degraded;
        var lost = damage - salvage + .35 * removed;
        var carbon = (remaining - prior.Volume) * .245;
        land = land with { Woods = area, Young = young, Protected = area * protection, Carbon = land.Carbon + carbon };
        return new(remaining, growth, harvest, illegal, damage, salvage, planted, cleared, capacity, carbon, hazard,
            prior.Density, prior.AnnualCut, lost, mature)
        { Plantings = years };
    }
}

// Reuse the physical transport graph, bilateral restrictions and contract/spot clearing.
// These quantities are parts of existing industrial and farm invoices.
internal static partial class MaterialMarket
{
    internal sealed class PrimaryTrade
    {
        private readonly WorldState _world;
        private readonly Dictionary<string, int> _ids;
        private readonly Routes _routes;
        internal PrimaryTrade(WorldState world, Scenario scenario)
        {
            _world = world;
            _ids = world.Countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
            _routes = new(world, scenario, new Geography(world, scenario, _ids), _ids);
        }

        internal RuralGoods[] Settle(string name, double[] production, double[] demand, Func<RuralReport, RuralGoods> get)
        {
            var n = demand.Length;
            var offers = new double[n];
            var orders = new double[n];
            var stock = new double[n];
            var rows = new MineralAccount[n];
            var prior = new ImmutableArray<MineralDelivery>[n];
            double basePrice = 1, inventory = 0;
            foreach (var (i, c) in _world.Countries.Index())
            {
                var old = c.Primary == null ? null : get(c.Primary);
                if (old != null) basePrice = old.Price;
                prior[i] = old?.Deliveries ?? [];
                stock[i] = c.InheritedRural is { } inherited ? name switch
                {
                    "Nitrogen" => inherited.Nitrogen,
                    "Feed" => inherited.Feed,
                    "Timber" => inherited.Timber,
                    _ => throw new ArgumentOutOfRangeException(nameof(name))
                } : old?.Closing ?? demand[i] * 1.5;
                inventory += stock[i];
                var available = stock[i] + production[i];
                var tariff = Math.Clamp(c.EconomyReport?.Customs?.Primary ?? 0, 0, 1);
                var target = demand[i] * (2.35 - .35 * tariff);
                offers[i] = Math.Max(0, available - target);
                orders[i] = Math.Max(0, target - available) * (1 - .28 * tariff);
                rows[i] = new(name, 0, production[i], 0, 0, demand[i], 0, 0, 0, 0, false, false);
            }
            var need = Math.Max(1, demand.Sum());
            var targetPrice = 1 + .83 * (1 - production.Sum() / need) + .13 * (1.5 - inventory / need);
            var price = Math.Clamp(.81 * basePrice + .19 * targetPrice, .55, 3.6);
            Trade(_world, _ids, _routes, -1, rows, offers, orders, new MineralDirective?[n], prior);
            var result = new RuralGoods[n];
            foreach (var (i, row) in rows.Index())
            {
                var total = Math.Max(0, stock[i] + production[i] + row.Imported - row.Exported);
                var use = Math.Min(total, demand[i]);
                var loss = name == "Feed" ? PrimarySector.FeedStorageLoss(stock[i], total - use, use, row.Exported, demand[i]) : 0;
                result[i] = new(stock[i], production[i], demand[i], row.Imported, row.Exported, use,
                    total - use - loss, price, row.Deliveries.IsDefault ? [] : row.Deliveries)
                { StorageLoss = loss };
            }
            return result;
        }
    }
}
