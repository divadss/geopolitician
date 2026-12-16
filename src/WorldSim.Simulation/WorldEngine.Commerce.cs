using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Imported turbines and machinery peak during installation. Staging matters
    // because equipment is paid abroad while civil works use local resources.
    private static double ProjectImports(CountryState country, DateOnly month)
    {
        if (country.Progress?.Finance.ProjectFundingUsd is not > 0) return 0;
        var share = country.Progress.Industry is { Sector: "Hydropower" } ?
            .05 + .62 * Math.Clamp((month.Year - 2001 + (month.Month - 1) / 12d) / 4, 0, 1) : .42;
        return share * country.Progress.Finance.ProjectFundingUsd;
    }

    // Destinations compete for the same capital. Existing suppliers and
    // established capital exporters can finance projects independently of cargo.
    private void ForeignInvestment(WorldState world, CrossBorder[] accounts, HashSet<string> sanctioned,
        HashSet<string>? un, Func<int, double> recovery)
    {
        var month = world.Date.AddMonths(-1);
        var wars = WarCoalition.Hostilities(world.Security);
        var budget = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            (c.Development?.Observation.NominalOutputUsd ?? 0) * (EconomicHistory.Commerce(c.Id)?.Outward ?? 0)
            * (1 - .6 * (c.EconomyReport?.Funding?.Stress ?? 0))).ToArray();
        var projects = new double[budget.Length];
        var offers = new List<(int Buyer, int Seller, double Priority)>();
        foreach (var (buyer, target) in world.Countries.Index())
        {
            if (target.Development == null || target.Institutions?.UsesMoney == false ||
                EconomicHistory.Commerce(target.Id) is not { Investment: > 0 } baseline) continue;
            var risk = target.Banking?.Balance.Equity < 0 ? 1 : target.Banking?.Balance.NonperformingShare ?? 0;
            // Observed flows already include opening restrictions. Apply the
            // subsequent change in financial access, including special zones.
            var access = target.Access is { } control && AccessState.Open(_scenario.Countries[buyer]) is { } initial ?
                Math.Clamp(control.FinancialAccess / Math.Max(.05, initial.FinancialAccess), 0, 1.25) : 1;
            projects[buyer] = target.Development.Observation.NominalOutputUsd * baseline.Investment * access *
                (1 - risk) * (.66 + Appeal(target)) * (1 - .55 * recovery(buyer));
            projects[buyer] *= target.EconomyReport?.ExportCycle?.InvestmentFactor ?? 1;
            projects[buyer] *= 1 - .78 * (target.EconomyReport?.Petroleum?.InvestorRisk ?? 0);
            if (projects[buyer] <= 0) continue;
            foreach (var (seller, source) in world.Countries.Index())
            {
                if (seller == buyer || budget[seller] <= 0 || sanctioned.Contains(target.Id) && un!.Contains(source.Id)
                    || wars.Count > 0 && wars.Contains(BilateralDiplomacy.Key(target.Id, source.Id))
                    || TradeAccess.Fraction(source.Id, target.Id, month, TradeSector.Investment) <= 0) continue;
                var ties = CivilRelations.Link(target, source.Id)?.Commerce ?? 0;
                var supplier = accounts[buyer].Investors.ContainsKey(source.Id);
                var network = source.Progress?.Diaspora.FirstOrDefault(x => x.Host == target.Id)?.Residents ?? 0;
                var priority = 6 * ties + (supplier ? 3 : 0) + Math.Min(1, network / 100000d);
                // Prefer projects of a similar size when relationships are equal.
                priority -= .1 * Math.Abs(Math.Log(budget[seller] / projects[buyer]));
                offers.Add((buyer, seller, priority));
            }
        }
        var available = (double[])budget.Clone();
        var outstanding = (double[])projects.Clone();
        var ranked = offers.OrderByDescending(x => x.Priority).ToArray();
        // Diversify first, then place any uncommitted funds with eligible partners.
        for (var pass = 0; pass < 2; pass++)
            foreach (var (buyer, seller, _) in ranked)
            {
                var paid = Math.Min(available[seller], outstanding[buyer]);
                if (paid <= 0) continue;
                if (pass == 0) paid = Math.Min(paid, .25 * Math.Min(budget[seller], projects[buyer]));
                var source = world.Countries[seller];
                accounts[buyer].Link(source.Id, paid, 0, source.EconomyReport?.Funding?.Stress ?? 0);
                accounts[buyer].Inward += paid;
                accounts[seller].Outward += paid;
                available[seller] -= paid;
                outstanding[buyer] -= paid;
            }
    }

    // Match residual trade after subtracting the separately modelled baskets at
    // calibration. A missing cargo must never trigger a replacement invoice.
    private void OtherCommerce(WorldState world, CrossBorder[] accounts, Action<int, int, double> record)
    {
        var month = world.Date.AddMonths(-1);
        var wars = WarCoalition.Hostilities(world.Security);
        var restrictions = (world.Security?.Disputes ?? []).Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
            .Select(r => (r.CountryId, r.Partner)).ToHashSet();
        var output = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            Math.Max(0, c.Development?.Observation.NominalOutputUsd ?? 0)).ToArray();
        var count = output.Length;
        var supply = new double[count];
        var demand = new double[count];
        var components = new double[count];
        var machinery = new double[count];
        var capacity = new double[count];
        var wto = OrganizationPolicy.Roster(_scenario, world, "WTO");
        foreach (var (i, country) in world.Countries.Index())
        {
            if (output[i] <= 0 || EconomicHistory.Commerce(country.Id) is not { } share) continue;
            var prior = country.EconomyReport;
            // Only part of a previous positive inflow is renewable. The portfolio
            // residual cannot be treated as a guaranteed new loan.
            var advanced = EconomicHistory.Advanced(country.Id);
            var rollover = advanced == null || prior == null ? 0 :
                Math.Min(.45 * prior.External.ImportsUsd, Math.Max(0, prior.External.PortfolioUsd)) *
                (.45 + .55 * advanced.ReserveDemand) * prior.External.Credibility * (1 - (prior.Funding?.Stress ?? 0));
            var liquidity = prior?.External is { ImportsUsd: > 0 } bank ?
                Math.Clamp((bank.ReservesUsd / 3 + bank.ExportsUsd + bank.InvestmentInUsd + rollover) / bank.ImportsUsd, .55, 1) : 1;
            var stress = prior?.Funding?.Stress ?? 0;
            var investment = world.Power?.Countries.GetValueOrDefault(country.Id)?.InvestmentUsd ?? 0;
            var surplus = Math.Max(0, (prior?.External.TradeUsd ?? 0) - output[i] * .035);
            var reinvested = Math.Min(.06 * output[i], surplus * .36);
            var funding = liquidity * (1 - .45 * stress);
            // Accession opens markets gradually. Importing components and
            // expanding plant capacity precede delivery of finished goods.
            var accession = country.Id == "CHN" && wto.Contains(country.Id) ?
                Math.Clamp((month.Year - 2002 + (month.Month - 1) / 12d) / 3, 0, 1) : 0;
            // Services have their own bilateral settlement. This expands the remaining
            // goods market as investment and supplier networks mature.
            var emerging = EconomicHistory.Emerging(country.Id);
            var integration = Math.Clamp((month.Year - 2000 + (month.Month - 1) / 12d) / 5, 0, 1) *
                Math.Clamp(.5 + 2.5 * (country.Development?.InvestmentShare ?? 0), .5, 1.15);
            // Indian import liberalisation accelerated late in the opening period.
            var importAccess = country.Id == "IND" ? integration * integration : integration;
            var orders = output[i] * share.Imports * (1 + 1.19 * accession + importAccess * (emerging?.Imports ?? 0));
            var cycle = prior?.ExportCycle;
            if (cycle != null)
                orders *= Math.Clamp(1 - ExportMarkets.Elasticity(country.Id) * (.23 * (cycle.Competitiveness - 1) + .09 * cycle.Risk), .55, 1.24);
            var oil = prior?.Petroleum;
            orders *= 1 - .22 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            components[i] = .32 * orders;
            machinery[i] = Math.Min(output[i] * .06, investment * .55) + reinvested + ProjectImports(country, month);
            machinery[i] *= 1 - .52 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            demand[i] = (orders + machinery[i]) * funding;
            if (country.Access?.FinancialAccess < .6 && prior?.External is { ImportsUsd: > 0 } fx)
            {
                // With capital controls, protect previously contracted imports.
                // Rebuild three months of cover over a year, or draw only a
                // fraction of excess reserves to bridge a temporary shortfall.
                var receipts = fx.ExportsUsd + fx.IncomeUsd + fx.TransfersUsd +
                    accounts[i].Inward - accounts[i].Outward;
                var buffer = fx.ReservesUsd - 3 * (accounts[i].Imports + demand[i]);
                var available = receipts - accounts[i].Imports + buffer / (buffer > 0 ? 4 : 12);
                demand[i] = Math.Min(demand[i], Math.Max(0, available));
            }
            var input = prior?.External.Other?.InputCoverage ?? 1;
            capacity[i] = output[i] * share.Exports * (1 + 1.19 * accession + integration * (emerging?.Exports ?? 0));
            capacity[i] *= 1 - .56 * (oil?.DutchDisease ?? 0);
            if (cycle != null)
                capacity[i] *= Math.Clamp(1 + 1.5 * cycle.Orders + ExportMarkets.Elasticity(country.Id) *
                    (.85 * (cycle.Competitiveness - 1) + cycle.Exposure * cycle.CommodityCycle), .55, 2.2);
            supply[i] = capacity[i] * (1 - .45 * (1 - input));
        }

        // Iterative proportional fitting keeps both margins bounded independent
        // of country order. An excess of offers leaves unsold capacity.
        var total = supply.Sum();
        if (total <= 0) return;
        var weights = new double[count, count];
        var requested = new double[count];
        var sellers = new double[count];
        var buyers = new double[count];
        var fill = Math.Min(1, total / Math.Max(.001, demand.Sum()));
        for (var i = 0; i < count; i++)
        {
            if (demand[i] <= 0) continue;
            var buyer = world.Countries[i];
            for (var j = 0; j < count; j++)
            {
                if (i == j || supply[j] <= 0) continue;
                var seller = world.Countries[j];
                var ties = CivilRelations.Link(buyer, seller.Id)?.Commerce ?? 0;
                var preference = seller.EconomyReport?.ExportCycle is { } exports
                    ? 1 + ExportMarkets.Elasticity(seller.Id) * exports.Exposure * ExportMarkets.DemandWeight(buyer.Id) * exports.CommodityCycle : 1;
                weights[i, j] = supply[j] * preference * (1 + 3 * ties) *
                    TradeAccess.Fraction(seller.Id, buyer.Id, _scenario.Start, TradeSector.Industry);
            }
            if (EconomicHistory.Development(buyer.Id) is { } plan && _countryIndex.TryGetValue(plan.Partner, out var partner)
                && weights[i, partner] > 0)
            {
                double rest = 0;
                for (var j = 0; j < count; j++) if (j != partner) rest += weights[i, j];
                weights[i, partner] = Math.Max(weights[i, partner], rest * plan.ImportShare / (1 - plan.ImportShare));
            }
        }
        for (var step = 0; step < 6; step++)
        {
            Array.Clear(requested);
            for (var i = 0; i < count; i++)
            {
                if (demand[i] <= 0) continue;
                var sum = 0d;
                for (var j = 0; j < count; j++) sum += weights[i, j];
                if (sum <= 0) continue;
                var scale = demand[i] * fill / sum;
                for (var j = 0; j < count; j++) requested[j] += weights[i, j] *= scale;
            }
            for (var j = 0; j < count; j++)
            {
                if (requested[j] <= supply[j]) continue;
                var scale = supply[j] / requested[j];
                for (var i = 0; i < count; i++) weights[i, j] *= scale;
            }
        }
        foreach (var (i, buyer) in world.Countries.Index())
        {
            if (demand[i] <= 0) continue;
            var development = EconomicHistory.Development(buyer.Id);
            var rates = TradeAccess.Rates(buyer.Id, month, world.Currencies[_countryCurrencies[i]].UnitsPerDollar);
            var commercial = rates == null ? 1 : Math.Pow(rates.Statistical / rates.Commercial, .35);
            var priority = rates == null ? 1 : Math.Min(1.25, Math.Pow(rates.Statistical / rates.Official, .2));
            var extra = machinery[i] / (machinery[i] + components[i] / .32);
            double machines = 0, inputs = 0, goods = 0, services = 0;
            foreach (var (j, seller) in world.Countries.Index())
            {
                var value = weights[i, j];
                if (value <= 0 || wars.Count > 0 && wars.Contains(BilateralDiplomacy.Key(buyer.Id, seller.Id))) continue;
                if (restrictions.Contains((buyer.Id, seller.Id)) || restrictions.Contains((seller.Id, buyer.Id)))
                    value *= .45;
                double Access(TradeSector sector) => TradeAccess.Fraction(seller.Id, buyer.Id, month, sector);
                value *= Access(TradeSector.Payments);
                if (development != null)
                {
                    if (seller.Id == development.Partner) value *= CivilRelations.Access(buyer, seller.Id);
                    else if (_inland?.Overseas(seller.Id, buyer.Id) == true)
                        value *= buyer.Development?.Rural?.TransitAvailability ?? 1;
                }
                var industrial = value * Access(TradeSector.Industry);
                var equipment = (.26 + .74 * extra) * industrial * commercial;
                var intermediate = .32 * (1 - extra) * industrial * priority;
                var consumer = .24 * (1 - extra) * industrial * commercial;
                var service = .18 * (1 - extra) * value * Access(TradeSector.Services) * commercial;
                var invoice = equipment + intermediate + consumer + service;
                var scale = Math.Min(1, value / Math.Max(1e-12, invoice));
                machines += equipment * scale;
                inputs += intermediate * scale;
                goods += consumer * scale;
                services += service * scale;
                record(j, i, invoice * scale);
                sellers[j] += invoice * scale;
                buyers[i] += invoice * scale;
            }
            accounts[i].Other = new(machines, inputs, goods, services, 0);
        }
        for (var i = 0; i < count; i++)
        {
            if (capacity[i] <= 0 && components[i] <= 0 && buyers[i] <= 0) continue;
            var other = accounts[i].Other ?? new OtherTrade(0, 0, 0, 0, 0);
            accounts[i].Other = other with
            {
                Sales = sellers[i],
                InputCoverage = components[i] > 0 ? Math.Min(1, other.Inputs / components[i]) : 1,
                ExportDemand = supply[i] > 0 ? Math.Min(1, sellers[i] / supply[i]) : 1
            };
        }
    }
}
