using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Finish income transfers before the country reports run in parallel. Consumption
    // has already cleared, so income and closing cash change by the same amount.
    private void SettleHouseholdFlows(WorldState opening, WorldState world, int[][]? moved,
        CrossBorder[] flows, RegionState[] regions)
    {
        int[] Districts(int i) => moved?[i] ?? _countryRegions[i].RegionIndexes;
        double Rate(int r) => opening.Currencies[_regionCurrencies[r]].UnitsPerDollar;
        bool Active(int i) => world.Countries[i].Development != null &&
            world.Countries[i].Institutions?.UsesMoney != false && Districts(i).Length > 0;
        static double Liquid(MonthlyAccounts a) => Math.Max(0, Math.Min(a.HouseholdSavings, a.HouseholdIncome));
        void AddCash(int r, double local)
        {
            if (local == 0) return;
            var region = regions[r];
            var a = region.Accounts!;
            regions[r] = region with
            {
                // Remittances and cross-border dividends arrive after retail
                // clearing. Keep real purchasing power aligned with settled income.
                PurchasingPower = a.HouseholdIncome > 0
                    ? region.PurchasingPower * ((a.HouseholdIncome + local) / a.HouseholdIncome)
                    : region.PurchasingPower,
                Accounts = a with { HouseholdIncome = a.HouseholdIncome + local, HouseholdSavings = a.HouseholdSavings + local }
            };
        }

        for (var i = 0; i < flows.Length; i++)
        {
            if (!Active(i)) continue;
            var flow = flows[i];
            var ids = Districts(i);
            if (flow.Mobility is { } m)
            {
                var income = m.CommuterIncomeUsd + m.RemittancesReceivedUsd - m.RemittancesPaidUsd;
                if (income < 0)
                {
                    var funds = ids.Sum(r => Liquid(regions[r].Accounts!) / Rate(r));
                    if (funds > 0)
                        foreach (var r in ids)
                            AddCash(r, Liquid(regions[r].Accounts!) * Math.Max(-1, income / funds));
                }
                else flow.HouseholdReceipts += income;
            }

            var country = world.Countries[i];
            var shares = Livelihoods.Owners(country, country.Development!.Observation.NominalOutputUsd,
                world.Date.AddMonths(-1));
            if (shares.Count == 0) continue;
            var owners = shares.Where(x => _countryIndex.TryGetValue(x.Key, out var owner)
                && owner != i && Active(owner)).ToArray();
            var total = owners.Sum(x => x.Value);
            if (total <= 0) continue;
            var foreign = Math.Min(.60, total);
            foreach (var r in ids)
            {
                var a = regions[r].Accounts!;
                var p = a.Production;
                var value = p.Industry.ValueAdded + p.Services.ValueAdded + p.FoodDistribution + p.Energy;
                flow.ForeignValueAdded += foreign * Math.Max(0, value) / Rate(r);
                var payment = Math.Min(Liquid(a), a.DistributableDividends * foreign);
                AddCash(r, -payment);
                flow.ProfitPaid += payment / Rate(r);
            }
            flow.Income -= flow.ProfitPaid;
            foreach (var (owner, share) in owners)
            {
                var recipient = flows[_countryIndex[owner]];
                var payment = flow.ProfitPaid * share / total;
                recipient.Income += payment;
                recipient.ProfitReceived += payment;
            }
        }

        // A receipt cannot finance another payment in the same settlement.
        for (var i = 0; i < flows.Length; i++)
        {
            var receipts = flows[i].ProfitReceived + flows[i].HouseholdReceipts;
            if (receipts <= 0) continue;
            var ids = Districts(i);
            var people = ids.Sum(r => Math.Max(1d, _regions[r].Population));
            foreach (var r in ids)
                AddCash(r, receipts * (Math.Max(1d, _regions[r].Population) / people) * Rate(r));
        }
    }
}
