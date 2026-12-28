using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class OfficialCredit
{
    internal static OfficialInstalments? Open(OpeningIssues? profile, double stock)
    {
        if (profile is not { Official: > 0 } || stock <= 0) return null;
        var (medium, longer) = EconomicFinance.OpeningLoans(profile, stock);
        return new(0, medium, Math.Max(0, longer - stock * profile.Unsettled));
    }

    // Only the part of the coupon paid in cash can flow abroad. Interest
    // paid to agencies with no known counterparty remains unassigned.
    internal static double Payment(OpeningIssues? profile, double outstanding, BudgetAccounts budget)
    {
        if (outstanding <= 0 || profile is not { Creditors.Length: > 0 } || budget.Interest <= 0) return 0;
        var paid = budget.InterestPaid ?? (budget.PaymentArrears > 0 ? 0 : budget.Interest);
        var rate = 0d;
        foreach (var claim in profile.Creditors) rate += claim.Share * claim.Rate;
        return Math.Min(1, outstanding * rate / (12 * budget.Interest)) * paid;
    }
}
