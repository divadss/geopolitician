using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class HouseholdBudget
{
    private readonly double[] _orders = new double[5];
    private readonly double[] _committed = new double[5];
    public double Orders { get; private set; }

    // Use the last settled income and deposit distribution. Basic bills
    // and tickets have already cleared before discretionary orders open.
    internal static HouseholdBudget? Plan(LivingStandards? previous, double income, double deposits,
        double committed, double retail, double employment, double stress, double propensity, double renewal = 0)
    {
        if (previous is not { Groups.Length: 5 } || income < 0) return null;
        var groups = previous.Groups;
        var earnings = groups.Sum(g => g.Income);
        if (earnings <= 0) return null;
        var balances = groups.Sum(g => g.Savings);
        var plan = new HouseholdBudget();
        Span<double> cash = stackalloc double[5];
        Span<double> orders = stackalloc double[5];
        var unpaid = committed;
        var remaining = 0d;
        for (var i = 0; i < 5; i++)
        {
            var group = groups[i];
            var share = group.Income / earnings;
            var funds = deposits * (balances > 0 ? group.Savings / balances : share);
            var pay = income * share;
            var budget = funds + pay;
            var bills = Math.Min(budget, Bills(share));
            plan._committed[i] = bills;
            unpaid -= bills;
            cash[i] = budget - bills;
            remaining += cash[i];
            // A group with a large buffer may use its own savings. Lower
            // earners usually spend a larger fraction of their current income.
            var extra = MarketDynamics.SpendingFromSavings(funds, pay, employment, stress);
            var unspent = group.Income > 0 ? Math.Clamp(.78 - group.Expenses / group.Income, 0, .35) : 0;
            var buffer = pay > 0 ? Math.Clamp((funds / pay - 6) / 12, 0, 1) : 0;
            extra += .14 * unspent * buffer * pay * (1 - stress);
            // Only paid necessities can displace retail spending or justify
            // an emergency draw. General precaution is already in extra.
            var insecurity = bills > 0 ? Math.Clamp((.91 - employment) * 2 + stress, 0, 1) : 0;
            var essential = Math.Clamp(group.EssentialShare, 0, 1);
            var emergencyDraw = Math.Min(.03 * funds, insecurity * essential * pay * .12);
            orders[i] = retail * (.10 / 5 + .90 * share) * (1 - .12 * insecurity * (1 - essential))
                + propensity * extra + emergencyDraw;
            // Where liquid wealth has persisted far beyond a precautionary
            // buffer, update the opening basket from each group's own budget.
            // These are orders only. Undelivered purchases stay on deposit.
            if (renewal > 0 && pay > 0 && funds > 12 * pay)
            {
                var reserve = (12 + 6 * stress) * pay;
                var draw = Math.Clamp((funds - reserve) / 120, 0, .15 * pay);
                var desired = (.92 - .10 * (1 - employment)) * pay + draw - bills;
                var weight = renewal * Math.Clamp((funds / pay - 12) / 18, 0, 1) * (1 - stress);
                orders[i] += weight * Math.Max(0, desired - orders[i]);
            }
        }
        // Balance previously paid bills against remaining cash. Unfunded new
        // orders are dropped, never reassigned to a richer group.
        var fraction = remaining > 0 ? Math.Clamp(unpaid / remaining, 0, 1) : 0;
        var arrears = Math.Max(0, unpaid - remaining);
        for (var i = 0; i < 5; i++)
        {
            // Debt incurred on essentials belongs to the groups whose bills
            // were short. It is an expense, never a new discretionary budget.
            if (arrears > 0)
                plan._committed[i] += arrears * Math.Max(0, Bills(groups[i].Income / earnings) - plan._committed[i]) / unpaid;
            plan._committed[i] += fraction * cash[i];
            plan._orders[i] = Math.Min(cash[i] * (1 - fraction), orders[i]);
            plan.Orders += plan._orders[i];
        }
        return plan;

        double Bills(double share) => committed * (.45 / 5 + .55 * share);
    }

    internal ImmutableArray<double> Settle(double retail, double inKind)
    {
        // Contract fees can still settle in a month with no retail orders.
        var filled = Orders > 0 ? retail / Orders : 0;
        var shared = (inKind + (Orders > 0 ? 0 : retail)) / 5;
        var result = ImmutableArray.CreateBuilder<double>(5);
        for (var i = 0; i < 5; i++)
            result.Add(_committed[i] + _orders[i] * filled + shared);
        return result.MoveToImmutable();
    }
}
