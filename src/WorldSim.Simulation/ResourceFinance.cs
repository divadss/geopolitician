using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ResourceFinance
{
    // Physical fuel output is valued in million USD/TWh. Refined oil and power
    // are downstream products, so they never attract a second extraction levy.
    internal static double Assessment(PowerSystem power, PowerAccount account)
    {
        double Value(int i) => account.Fuels[i].Production * PowerMarket.FuelValue(i, power.Prices[i]);
        return .09 * Value(0) + .065 * Value(1) + .03 * Value(2);
    }

    internal static double Weight(RegionDefinition region) =>
        region.MonthlyOutputMillions * (RegionalProfile.Specialization(region.Id) == "Mining" ? 3 : 1);

    // Ring-fenced liquid reserves are included in Treasury cash, never counted
    // as a new receipt. Only banked taxes can be saved, after arrears and expenses.
    internal static double Saving(string id, DateOnly month, double collected, double revenue)
    {
        var rate = id switch
        {
            "RUS" when month.Year >= 2004 => .5,
            "KAZ" when month.Year >= 2001 => .5,
            "NOR" => .75,
            "AZE" when month.Year >= 2001 => .55,
            "KWT" or "ARE" or "OMN" => .45,
            _ => 0
        };
        return rate * Math.Max(0, collected - .02 * revenue);
    }

    internal static double Balance(double opening, double saving, BudgetAccounts budget, double priorArrears)
    {
        var surplus = Math.Max(0, budget.Balance - priorArrears);
        return Math.Clamp(opening + Math.Min(saving, surplus), 0, budget.Cash);
    }
}
