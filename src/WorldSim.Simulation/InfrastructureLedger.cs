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
        var loss = accounts.ConflictCapitalLoss;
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
        // Fixed regional allocation, proportional repairs. Keep the residual in services.
        var power = outstanding * .2;
        var transport = outstanding * .25;
        var industry = outstanding * Math.Clamp(region.IndustrialShare, .15, .4);
        return new(power, transport, industry, outstanding - power - transport - industry,
            Math.Clamp(outstanding / stock, 0, 1), (old?.TotalLoss ?? opening) + loss,
            (old?.TotalRestored ?? 0) + restored, (old?.TotalSpending ?? 0) + spent,
            (old?.TotalGrants ?? 0) + grants, history.Add(entry), cause ?? old?.CauseId);
    }

    // Only use previously settled accounts for network capacity and household decisions.
    private static double Loss(RegionState region, double amount, double multiplier)
    {
        if (amount <= 0 || region.Accounts is not { CapitalRecovery: { } repair } accounts) return 0;
        return Math.Min(.5, amount * multiplier / Math.Max(.000001, accounts.ProductiveCapital + repair.Unrestored));
    }

    internal static double Power(RegionState r) => Loss(r, r.Infrastructure?.Power ?? 0, 16);
    internal static double Transport(RegionState r) => Loss(r, r.Infrastructure?.Transport ?? 0, 12);
    internal static double Services(RegionState r) => Loss(r, r.Infrastructure?.Services ?? 0, 10);
    internal static double Industry(RegionState r) => Loss(r, r.Infrastructure?.Industry ?? 0, 8);
    internal static double Relief(RegionState r) => Math.Min(.01, .5 * (r.Infrastructure?.CapitalShare ?? 0));
}
