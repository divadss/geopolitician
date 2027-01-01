using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class OfficialCredit
{
    // The opening share is a denomination, not an extra loan. Once
    // recorded, subsequent settlements and state divisions carry the
    // remaining principal at current quotes, never the opening fraction.
    internal static ForeignPrincipal? Dollars(OpeningIssues? profile, double stock, CurrencyDefinition currency)
    {
        if (profile?.DollarShare is not { } share || stock <= 0 || currency.Id == "USD" || currency.UnitsPerDollar <= 0)
            return null;
        return new("USD", stock * share / currency.UnitsPerDollar, 0, currency.UnitsPerDollar, 0);
    }

    internal static OfficialInstalments? Open(OpeningIssues? profile, double stock)
    {
        if (profile is not { Official: > 0 } || stock <= 0) return null;
        var (medium, longer) = EconomicFinance.OpeningLoans(profile, stock);
        return new(0, medium, Math.Max(0, longer - stock * profile.Unsettled))
        { DollarShare = profile.OfficialDollarShare };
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
