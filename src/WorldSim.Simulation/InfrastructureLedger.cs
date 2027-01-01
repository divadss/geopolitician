using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class InfrastructureLedger
{
    // Use the settled balance after grant reimbursements. No second capital write-off or fiscal charge.
    internal static InfrastructureRecovery? Settle(RegionDefinition region, RegionState before, MonthlyAccounts accounts,
        DateOnly month, ImmutableArray<CivilDamageReport> reports, string? cause)
    {
        var old = before.Infrastructure;
        var repairs = accounts.CapitalRecovery;
        var loss = accounts.ConflictCapitalLoss + accounts.DisasterCapitalLoss;
        if (repairs is null && loss == 0 && reports.IsEmpty) return old;
        var restored = repairs?.Restored ?? 0;
        var spent = repairs?.SettledSpending ?? 0;
        var grants = repairs?.ExternalGrantSpending ?? 0;
        var outstanding = repairs?.Unrestored ?? loss;
        var opening = before.Accounts?.CapitalRecovery?.Unrestored ?? before.Accounts?.ConflictCapitalLoss ?? 0;
        var stock = Math.Max(.000001, accounts.ProductiveCapital + outstanding);
        var entry = new DamageMonth(month, loss, restored, spent, grants, outstanding,
            reports.Count(r => r.Source == "air"), reports.Count(r => r.Source == "sea"));
        var history = old?.History ?? [];
        if (history.Length >= 60) history = history.RemoveAt(0);
        // Keep the remaining work in its original sectors. A legacy save without a
        // breakdown allocates the opening balance using the same shares as new damage.
        var unassigned = loss + (old is null ? opening : 0);
        // The regional account already booked this part of the capital loss.
        var incident = before.ServiceDamage?.On == month ? before.ServiceDamage : null;
        var direct = Math.Min(accounts.ConflictCapitalLoss, (incident?.CapitalShare ?? 0) *
            Math.Max(0, (before.Accounts?.ProductiveCapital ?? stock) - accounts.ConflictCapitalLoss) /
            Math.Max(.001, 1 - (incident?.CapitalShare ?? 0)));
        unassigned -= direct;
        var share = Math.Clamp(region.IndustrialShare, .15, .4);
        var power = (old?.Power ?? 0) + unassigned * .2;
        var transport = (old?.Transport ?? 0) + unassigned * .25;
        var industry = (old?.Industry ?? 0) + unassigned * share;
        var services = (old?.Services ?? 0) + unassigned * (.55 - share);
        switch (incident?.Sector)
        {
            case "power": power += direct; break;
            case "transport" or "supply": transport += direct; break;
            case "factory": industry += direct; break;
            default: services += direct; break;
        }
        // Prioritize essential connections and public services. Spread the
        // balance over all remaining work, keeping the settled total binding.
        var priority = .6 * restored;
        var amount = Math.Min(power, priority);
        power -= amount;
        priority -= amount;
        amount = Math.Min(transport, priority);
        transport -= amount;
        priority -= amount;
        services -= Math.Min(services, priority);
        var remaining = power + transport + industry + services;
        var scale = remaining > 0 ? outstanding / remaining : 0;
        return new(power * scale, transport * scale, industry * scale, services * scale,
            Math.Clamp(outstanding / stock, 0, 1), (old?.TotalLoss ?? opening) + loss,
            (old?.TotalRestored ?? 0) + restored, (old?.TotalSpending ?? 0) + spent,
            (old?.TotalGrants ?? 0) + grants, history.Add(entry), cause ?? old?.CauseId);
    }

    internal static double RepairLimit(RegionState region, DateOnly month, double capital, bool newDamage)
    {
        if (newDamage) return capital * .0002;
        var last = region.Infrastructure?.History.LastOrDefault(h => h.Loss > 0)?.Month;
        var months = last is { } whenLost
            ? (month.Year - whenLost.Year) * 12 + month.Month - whenLost.Month : 12;
        var access = 1 - .5 * (Transport(region) + Power(region));
        if (region.District is { Damage: > 0 })
        {
            var labour = Math.Clamp(.55 + .45 * region.Employment - .3 * (region.Hazard?.Care ?? 0), .25, 1);
            var supplies = Math.Clamp(.55 + .45 * region.EnergyCoverage - .2 * (region.Hazard?.Port ?? 0), .25, 1);
            access *= Math.Min(labour, supplies);
        }
        var outstanding = region.Accounts?.CapitalRecovery?.Unrestored ?? 0;
        var backlog = Math.Clamp(outstanding / Math.Max(.001, capital * .1), 0, 1);
        var bottleneck = 1 - .35 * backlog * Math.Clamp(1 - months / 36d, 0, 1);
        return capital * (.0004 + .001 * Math.Clamp(months / 12d, 0, 1)) * access * bottleneck;
    }

    // Only use previously settled accounts for network capacity and household decisions.
    private static double Loss(RegionState region, double amount, double multiplier)
    {
        if (amount <= 0 || region.Accounts is not { CapitalRecovery: { } repair } accounts) return 0;
        return Math.Min(.5, amount * multiplier / Math.Max(.000001, accounts.ProductiveCapital + repair.Unrestored));
    }

    internal static double Power(RegionState r) => Math.Max(r.Hazard?.Power ?? 0, Loss(r, r.Infrastructure?.Power ?? 0, 16));
    internal static double Transport(RegionState r) => Math.Max(((r.Hazard?.Road ?? 0) + (r.Hazard?.Rail ?? 0)) * .5, Loss(r, r.Infrastructure?.Transport ?? 0, 12));
    internal static double Services(RegionState r) => Math.Max(r.Hazard?.Communications ?? 0, Loss(r, r.Infrastructure?.Services ?? 0, 10));
    internal static double Industry(RegionState r) => Loss(r, r.Infrastructure?.Industry ?? 0, 8);
    internal static double Relief(RegionState r) => Math.Min(.01, .5 * (r.Infrastructure?.CapitalShare ?? 0));
}
