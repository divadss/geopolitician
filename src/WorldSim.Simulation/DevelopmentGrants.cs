using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Match the budget-support component of development aid in one clearing
    // currency. Donor limits are ceilings, never guaranteed receipts. Net out
    // flows already settled through a treaty or a common regional budget.
    private double[] DevelopmentGrants(WorldState world, FiscalPolicy[] plans, EuropeanSettlement? european,
        Dictionary<string, CompactPayment>? compact)
    {
        var transfers = new double[plans.Length];
        double offers = 0, requests = 0;
        for (var i = 0; i < transfers.Length; i++)
        {
            var c = world.Countries[i];
            if (plans[i].Taxes == null || c.PublicAccounts is not { } book ||
                _scenario.Countries[i].Fiscal?.Treasury is not { } profile) continue;
            var quote = world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            var local = compact?.GetValueOrDefault(c.Id) ?? default;
            var common = european?.Accounts.GetValueOrDefault(c.Id);
            var prior = c.Budget;
            var year = book.Law;
            if (profile.Assistance > 0)
            {
                if (prior?.PaymentArrears > 0 || year.Status == "Shutdown") continue;
                var margin = (prior?.GrantCapacity ?? 0) + (plans[i].Credit?.Limit ?? 0);
                var solidarity = Math.Clamp(.80 + .004 * (c.Politics?.Direction?.Platform.Openness ?? 50) -
                    .50 * (c.EconomyReport?.Funding?.Stress ?? 0), .25, 1.15);
                var commitment = profile.Assistance * solidarity * year.ReferenceOutput / 12;
                var available = Math.Min(commitment, margin * .20);
                var grant = Math.Max(0, available / quote - local.Contribution);
                transfers[i] = -grant;
                offers += grant;
            }
            else
            {
                var grants = year.Current.Revenue.Grants / (12 * quote);
                // Unreimbursed project costs or a suspended grant do not become
                // unconditional claims on the other contributors.
                var gap = Math.Max(0, grants - (common?.Received ?? 0) - local.Earmarked);
                var access = Math.Clamp(1 - .5 * (c.EconomyReport?.External.FrozenUsd > 0 ? 1 : 0)
                    - .003 * Math.Max(0, (c.Politics?.Power.Corruption ?? 35) - 45), 0, 1);
                transfers[i] = gap * access;
                requests += transfers[i];
            }
        }
        var matched = Math.Min(offers, requests);
        for (var i = 0; i < transfers.Length; i++)
        {
            if (transfers[i] != 0) transfers[i] *= matched / (transfers[i] < 0 ? offers : requests);
        }
        return transfers;
    }
}
