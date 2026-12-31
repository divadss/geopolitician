using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class InputSecurity
{
    // Use observed commercial deliveries and dependency, never a future path
    // of prices or disruptions. The first balance replaces the old stock in
    // months of use. Subsequent balances retain quantities across demand shocks.
    internal static InputStocks Close(InputStocks? previous, double openingMonths, int days, double orders,
        double receipts, double inTransit, double nominal, IReadOnlyList<SupplyContract> contracts,
        bool publicReserve, double stress)
    {
        var dispatched = 0d;
        var replacement = 0d;
        var concentration = 0d;
        var largest = 0d;
        string? supplier = null;
        var operating = 0d;
        foreach (var c in contracts)
        {
            var volume = c.DeliveredUsd + c.ExportDiscountUsd;
            dispatched += volume;
            replacement += c.ReplacementUsd;
            var order = c.OrderedUsd + c.ExportDiscountUsd;
            operating += order;
            concentration += order * order;
            if (order <= largest) continue;
            largest = order;
            supplier = c.Supplier;
        }
        var mainShare = operating > 0 ? largest / operating : 0;
        var hhi = operating > 0 ? Unit(concentration / (operating * operating)) : 0;
        // A cancelled or embargoed contract cannot switch off a factory's
        // requirements instantly. Over time its customers switch inputs.
        var normal = .9 * orders;
        var demand = previous is { DemandUsd: > 0 }
            ? Math.Max(.85 * previous.DemandUsd, .65 * normal + .35 * previous.DemandUsd)
            : normal;
        if (demand < 1e-8) demand = 0;
        var opening = previous?.ClosingUsd ?? openingMonths * demand;
        var dependence = nominal > 0 ? Unit(demand / (.025 * nominal)) : 0;
        var due = Math.Max(demand, orders);
        var fulfilled = due > 0 ? Unit(dispatched / due) : 1;
        var regular = demand > 0 ? Unit(receipts / demand) : 1;
        var reliability = .8 * (previous?.Reliability ?? 1) + .2 * (.6 * fulfilled + .4 * regular);
        var pipeline = demand > 0 ? Unit(inTransit / demand) : 0;
        var risk = Unit(.33 * dependence + .2 * hhi + .35 * (1 - reliability) + .12 * pipeline);
        var target = Math.Clamp(8 + 30 * risk - 4 * stress, 6, 38);
        var targetValue = demand * target / days;
        var strategicTarget = publicReserve ? targetValue * (.12 + .25 * risk) * (1 - .7 * stress) : 0;
        var protectedStock = Math.Min(opening, previous?.StrategicUsd ?? strategicTarget);
        var adapted = previous?.AdaptingUsd ?? 0;
        var shortage = Math.Max(0, demand - receipts - adapted);
        var emergency = Math.Max(0, shortage - (opening - protectedStock));
        var release = Math.Min(protectedStock, emergency);
        var available = receipts + opening + adapted;
        // Surplus deliveries beyond the storage target go straight into
        // ordinary intermediate use. Only actual arrivals can replenish stocks.
        var closing = Math.Clamp(available - demand, 0, Math.Max(targetValue, opening));
        var earmarked = Math.Min(closing, Math.Min(strategicTarget,
            protectedStock - release + Math.Max(0, closing - opening) * .4));
        var used = available - closing;
        var gap = demand > 0 ? Unit(1 - used / demand) : 0;
        var months = gap > .05 ? Math.Min(120, (previous?.ShortMonths ?? 0) + 1) : 0;
        // Back orders first affect shifts, then investment and hiring. A
        // restored supply takes several settlements to unwind the backlog.
        var pressure = .68 * (previous?.Pressure ?? 0) + .32 * gap * (.25 + .75 * dependence);
        return new(opening, dispatched, receipts, inTransit, demand, used, closing, earmarked, release,
            demand > 0 ? days * closing / demand : 0, target, dependence, reliability, hhi,
            supplier, mainShare, pressure, months, replacement)
        { AdaptedUsd = adapted };
    }

    // Only the uncovered order and the uncovered part of the stock target
    // are eligible for a spot purchase. A paid conversion will be available
    // at this close. Allow for half the nominal volume still in transit.
    private static double Outstanding(InputStocks store)
    {
        var unmet = Math.Max(0, store.DemandUsd - store.UsedUsd);
        var replenish = store.DemandUsd * (store.TargetDays - store.Days) / 30;
        var outstanding = Math.Max(0, replenish - .5 * store.InTransitUsd);
        return Math.Max(0, unmet + outstanding - store.AdaptingUsd);
    }

    // Only part of a rush order can use new credit. Fund the rest by moving
    // existing purchases into the priority basket before matching suppliers.
    internal static (double Order, double Shifted) SpotOrder(InputStocks? store, double parts, double funding)
    {
        if (store == null || store.DemandUsd <= 0 || parts <= 0) return default;
        var order = Math.Min(parts * Contingency(store), Outstanding(store));
        var shifted = (1 - .5 * Math.Clamp(funding, 0, 1)) * order;
        return (order, shifted);
    }

    // Only invoiced spare parts left after complementary input needs can
    // enter the workshop. The conversion line has limited monthly throughput.
    internal static double Adapt(InputStocks? store, double received, double required, double ordered, double invoiced)
    {
        if (store == null || store.DemandUsd <= 0 || received <= required || ordered <= required || invoiced <= 0) return 0;
        // A draw on old inventory can cover ordinary needs, but it does not
        // fulfil this month's spot purchase. Require both a match and delivery.
        var spare = Math.Min(invoiced, Math.Min(received, ordered) - required);
        var shortfall = Math.Max(0, store.DemandUsd - store.UsedUsd);
        var restock = Math.Max(0, (store.TargetDays - store.Days) * store.DemandUsd / 30 - .5 * store.InTransitUsd);
        return Math.Min(.5 * spare, Math.Min(.1 * store.DemandUsd, shortfall + restock));
    }

    // Importers may need to finance a replacement before the first cargo
    // clears. Allow a liquidity margin for replenishment and shipping risk,
    // never larger than a quarter of normal monthly foreign purchases.
    internal static double LiquidityMonths(InputStocks? store, double purchases)
    {
        if (purchases <= 0 || store == null || store.DemandUsd <= 0) return 0;
        var gap = Math.Max(0, store.TargetDays - store.Days) * store.DemandUsd / 30;
        var exposed = store.InTransitUsd * (.25 + .75 * (1 - store.Reliability));
        return Math.Min(.25, (gap + exposed) / purchases);
    }

    // When bills already paid for cannot be resold, a second purchase
    // needs liquid currency. Deduct part of cargo under way from the stock
    // gap. Only the unreliable share of orders risks a second payment.
    internal static double ImportBuffer(InputStocks? store, double parts, double purchases)
    {
        if (purchases <= 0 || store == null || store.DemandUsd <= 0) return 0;
        var gap = Math.Max(0, (store.TargetDays - store.Days) * store.DemandUsd / 30 - .5 * store.InTransitUsd);
        var unfilled = Math.Max(0, store.DemandUsd - store.UsedUsd);
        var exposed = (store.InTransitUsd + parts) * (1 - store.Reliability);
        return Math.Min(.25, (gap + unfilled + exposed) / purchases);
    }

    // Firms source interchangeable parts on the spot market while they
    // rebuild their core stocks. Use only a fraction of the uncovered need,
    // with an allowance for recent cargo already paid for and on the way.
    internal static double Contingency(InputStocks? store)
    {
        if (store == null || store.DemandUsd <= 0) return 0;
        var pipeline = Unit(store.InTransitUsd / store.DemandUsd);
        var uncovered = Unit((store.TargetDays - store.Days) / 30 - .5 * pipeline);
        return Math.Min(.15, .25 * uncovered * store.Dependence + .1 * store.Pressure +
            .08 * pipeline * (1 - store.Reliability));
    }

    // A single late order normally costs hours first. Persistent shortages
    // lower the industrial employment target by up to six percentage points.
    // Pressure already carries the backlog through the recovery.
    internal static double HiringLoss(InputStocks? store) =>
        store is { DemandUsd: > 0 } ? .06 * Unit((store.Pressure - .25) / .75) : 0;

    internal static double Search(InputStocks? store)
    {
        if (store == null || store.DemandUsd <= 0) return 0;
        var gap = Unit(1 - store.Days / Math.Max(1, store.TargetDays));
        return Unit(gap * (2 * Math.Max(0, .9 - store.Reliability) + store.Pressure +
            .45 * Math.Max(0, store.MainShare - .65)));
    }

    // A trade concession reduces the invoice, not the number of parts
    // received. A new counterparty starts without a proven delivery record.
    internal static double Fulfilment(SupplyContract? prior) => prior is { OrderedUsd: > 0 }
        ? Unit((prior.DeliveredUsd + prior.ExportDiscountUsd) / (prior.OrderedUsd + prior.ExportDiscountUsd))
        : .85;

    // Opening a standby slot must not dilute reliable suppliers by the same
    // amount as those missing deliveries. Bids still compete for one budget.
    internal static double RetainedShare(SupplyContract? prior, double regular, double expanded) =>
        prior is { OrderedUsd: > 0 } ? expanded + Fulfilment(prior) * (regular - expanded) : expanded;

    // Only shift existing orders, at most the supplier's remaining expansion
    // margin. Goods already loaded cannot be transferred to another seller.
    internal static double Reassign(double need, double share, double access, double fulfilled,
        double alternativeAccess, double spare, double premium, double stress)
    {
        var interruption = Unit(1 - Math.Min(access, fulfilled));
        if (interruption < .12 || alternativeAccess <= Math.Min(access, fulfilled) + .1 || spare <= 0) return 0;
        var affordable = Unit(1 - Math.Max(0, premium) * (2 + 5 * stress));
        return Math.Min(spare, need * Math.Min(.5, interruption * share) * affordable);
    }

    private static double Unit(double value) => Math.Clamp(value, 0, 1);
}
