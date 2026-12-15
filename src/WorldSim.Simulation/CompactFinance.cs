using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct CompactPayment(double Operating, double Projects, double Contribution, double Materials = 0);

public sealed partial class WorldEngine
{
    // Millions of USD. Capital aid reimburses completed expenditure one month
    // in arrears. Grants never become household transfers or additional output.
    private Dictionary<string, CompactPayment>? CompactPayments(WorldState opening, DateOnly month)
    {
        if (_scenario.Id != "world-2000" || !_countryIndex.TryGetValue("USA", out var donor)) return null;
        var payer = opening.Countries[donor];
        if (payer.Institutions is { HasState: false } or { UsesMoney: false }) return null;
        var coverage = payer.Budget is { PaymentArrears: > 0 } b
            ? Math.Clamp(b.Revenue / Math.Max(.001, b.Revenue + b.PaymentArrears), 0, 1) : 1;
        Dictionary<string, CompactPayment> payments = [];
        double total = 0;
        foreach (var id in new[] { "PLW", "FSM", "MHL" })
        {
            if (!_countryIndex.TryGetValue(id, out var i)) continue;
            var recipient = opening.Countries[i];
            if (recipient.Institutions is { HasState: false } or { UsesMoney: false } ||
                opening.Security?.Disputes.Any(d => d.WarSince <= month && d.PeaceOn == null &&
                    (d.SideA == id && d.SideB == "USA" || d.SideB == id && d.SideA == "USA")) == true) continue;
            var (annual, ceiling, end) = id switch
            {
                "PLW" => (8, 4, 2009),
                "FSM" => (56, 14, 2023),
                _ => (28, 8, 2023)
            };
            var factor = coverage * Math.Clamp((end + 5 - month.Year) / 5d, 0, 1);
            if (factor <= 0) continue;
            var quote = opening.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            var paid = recipient.Budget is { } prior ? Math.Max(0, prior.PublicInvestment - prior.PaymentArrears) / quote : 0;
            var operating = annual * factor / 12;
            var projects = Math.Min(ceiling / 12d, .8 * paid) * factor;
            // Imported inputs are paid directly to the US supplier.
            // Only work already done locally can release a shipment.
            var materials = Math.Min(ceiling / 12d - projects, .65 * projects);
            payments[id] = new(operating, projects, 0, materials);
            total += operating + projects + materials;
        }
        payments["USA"] = new(0, 0, total);
        return payments;
    }

    // One opening endowment, then returns, contributions and withdrawals.
    // Sales finance the treasury without increasing operating revenue.
    internal static BudgetAccounts CloseCompactFund(string id, DateOnly month, BudgetAccounts budget,
        BudgetAccounts? prior, double quote, double annualReturn)
    {
        var palau = id == "PLW";
        var opening = palau && month == new DateOnly(2000, 1, 1) ? 70 : prior?.ForeignFundUsd ?? 0;
        var assets = opening * Math.Pow(1 + Math.Clamp(annualReturn, -.15, .12), 1d / 12);
        var deposit = !palau && month.Year is >= 2004 and <= 2023
            ? Math.Min(.12 * budget.CompactGrants, Math.Max(0, budget.Cash - budget.PaymentArrears)) : 0;
        var draw = palau ? Math.Min(4d / 12, assets * .005) : month.Year > 2023 ? assets * .003 : 0;
        var purchase = deposit - draw * quote;
        return budget with
        {
            ForeignFundUsd = assets + purchase / quote,
            ForeignFundPurchase = purchase,
            Cash = budget.Cash - purchase
        };
    }
}
