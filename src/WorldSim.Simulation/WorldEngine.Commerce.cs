using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static readonly ConditionalWeakTable<Scenario, TradeGeography> TradePairs = new();
    private static readonly ConditionalWeakTable<EconomicLinks, IndustryProfile> IndustryProfiles = new();

    // Only the opening-access factor is time invariant. Actual trade restrictions,
    // contracts and market clearing continue to run on each settlement.
    private sealed class TradeGeography
    {
        public readonly double[] Elasticity, Demand;
        public readonly string[,] Keys;
        public readonly double[,] Access;

        public TradeGeography(Scenario scenario)
        {
            var countries = scenario.Countries;
            int n = countries.Length;
            Elasticity = [.. countries.Select(c => ExportMarkets.Elasticity(c.Id))];
            Demand = [.. countries.Select(c => ExportMarkets.DemandWeight(c.Id))];
            Keys = new string[n, n];
            Access = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    Keys[i, j] = j < i ? Keys[j, i] : BilateralDiplomacy.Key(countries[i].Id, countries[j].Id);
                    Access[i, j] = TradeAccess.Fraction(countries[j].Id, countries[i].Id, scenario.Start, TradeSector.Industry);
                }
        }
    }

    private sealed class IndustryProfile
    {
        public static readonly IndustryProfile Empty = new(null);
        public readonly double[] Need = new double[6], Available = new double[6];

        public IndustryProfile(EconomicLinks? links)
        {
            if (links == null) return;
            var volume = Math.Max(.001, links.Producers.Sum(p => p.Used));
            var invoices = Math.Max(.001, links.Producers.Sum(p => p.Orders));
            foreach (var p in links.Producers)
            {
                var group = SectorNetwork.Group(p.Name);
                Available[group] += p.Operable / volume;
                var share = p.Orders / invoices;
                for (int j = 0; j < Need.Length; j++)
                    Need[j] += share * SectorNetwork.Input(group, j) * (1 - p.Substitution);
            }
        }
    }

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
        var wars = WarCoalition.HostilePairs(world.Security);
        var sanctions = TransitRoutes.Bilateral(world, "sanctions");
        var succession = world.Constitution?.States;
        string Origin(string id)
        {
            while (EconomicHistory.Commerce(id) == null && succession?.FirstOrDefault(s => s.Id == id) is { } split)
                id = split.Parent;
            return id;
        }
        var budget = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            (c.Development?.Observation.NominalOutputUsd ?? 0) * (EconomicHistory.Commerce(Origin(c.Id))?.Outward ?? 0)
            * (1 - .6 * (c.EconomyReport?.Funding?.Stress ?? 0))).ToArray();
        var returns = world.Countries.Select(IndustrialCapital.Return).ToArray();
        var labour = world.Countries.Select(IndustrialCapital.LabourCost).ToArray();
        var keys = TradePairs.GetValue(_scenario, static scenario => new(scenario)).Keys;
        var projects = new double[budget.Length];
        var offers = new List<(int Buyer, int Seller, double Priority)>(budget.Length * budget.Count(b => b > 0));
        static long Residents(CountryState source, string host)
        {
            foreach (var group in source.Progress?.Diaspora ?? [])
                if (group.Host == host) return group.Residents;
            return 0;
        }
        foreach (var (buyer, target) in world.Countries.Index())
        {
            if (target.Development == null || target.Institutions?.UsesMoney == false ||
                EconomicHistory.Commerce(Origin(target.Id)) is not { Investment: > 0 } baseline) continue;
            var standing = target.PublicAffairs is { Reviewed: not null } life ? (life.Prestige - 50) * .006 + .01 * life.Research : 0;
            var risk = target.Banking?.Balance.Equity < 0 ? 1 : target.Banking?.Balance.NonperformingShare ?? 0;
            // Observed flows already include opening restrictions. Apply the
            // subsequent change in financial access, including special zones.
            var access = target.Access is { } control && AccessState.Open(_scenario.Countries[buyer]) is { } initial ?
                Math.Clamp(control.FinancialAccess / Math.Max(.05, initial.FinancialAccess), 0, 1.25) : 1;
            projects[buyer] = target.Development.Observation.NominalOutputUsd * baseline.Investment * access * (1 - (target.Exposure?.PaymentBlock ?? 0)) *
                (1 - .85 * (target.Progress?.FarmDisruption ?? 0)) * (1 - risk) * (.66 + Appeal(target)) * (1 - .55 * recovery(buyer));
            // Opening Bolivian investment includes the construction of
            // export pipelines. Operating fields need less external capital.
            if (_scenario.GlobalCalibration && target.Id == "BOL")
                projects[buyer] *= month.Year switch
                {
                    <= 2002 => 1,
                    <= 2005 => .14,
                    <= 2014 => .42,
                    _ => .12
                };
            projects[buyer] *= target.EconomyReport?.ExportCycle?.InvestmentFactor ?? 1;
            projects[buyer] *= 1 - .78 * (target.EconomyReport?.Petroleum?.InvestorRisk ?? 0);
            projects[buyer] *= 1 + .35 * returns[buyer] + .10 * NationalReviewModel.Policy(target, "Industry");
            if (projects[buyer] <= 0) continue;
            foreach (var (seller, source) in world.Countries.Index())
            {
                if (seller == buyer || budget[seller] <= 0 || sanctioned.Contains(target.Id) && un!.Contains(source.Id)
                    || sanctions?.Contains(keys[buyer, seller]) == true
                    || wars.Count > 0 && wars.Contains(keys[buyer, seller])
                    || TradeAccess.Fraction(source.Id, target.Id, month, TradeSector.Investment) <= 0) continue;
                var ties = CivilRelations.Link(target, source.Id)?.Commerce ?? 0;
                var supplier = accounts[buyer].Investors.ContainsKey(source.Id);
                var network = Residents(source, target.Id);
                var priority = standing + 6 * ties + (supplier ? 3 : 0) + Math.Min(1, network / 100000d);
                // Prefer projects of a similar size when relationships are equal.
                priority += .7 * (returns[buyer] - returns[seller]) + .45 * IndustrialCapital.CostGap(source, target, labour[seller], labour[buyer])
                    + .55 * NationalReviewModel.Influence(target, source.Id);
                priority -= .1 * Math.Abs(Math.Log(budget[seller] / projects[buyer]));
                offers.Add((buyer, seller, priority));
            }
        }
        var available = (double[])budget.Clone();
        var outstanding = (double[])projects.Clone();
        // A pair occurs once. Its two positions reproduce the original
        // buyer-major insertion order on every equal-priority offer.
        offers.Sort(static (a, b) =>
        {
            var priority = b.Priority.CompareTo(a.Priority);
            if (priority != 0) return priority;
            return a.Buyer != b.Buyer ? a.Buyer.CompareTo(b.Buyer) : a.Seller.CompareTo(b.Seller);
        });
        // Diversify first, then place any uncommitted funds with eligible partners.
        for (var pass = 0; pass < 2; pass++)
            foreach (var (buyer, seller, _) in offers)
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

    // Only physical orders can build on industrial supply contracts.
    // The .18 service share of ordinary orders has its own suppliers.
    // Extra machinery and substitute components are all goods.
    internal static double IndustrialOrders(double total, double machinery, double substitutes)
    {
        if (total <= 0) return 0;
        var dedicated = Math.Clamp((machinery + substitutes) / total, 0, 1);
        return dedicated + (1 - .18) * (1 - dedicated);
    }

    // When the book is almost balanced a fixed small number of rounds
    // can strand viable orders with the largest sellers, even when small
    // suppliers have stock. Stop at convergence or on a disconnected market.
    internal static void MatchOrders(double[] weights, double[] demand, double[] supply, double[] requested, double fill)
    {
        var count = demand.Length;
        var target = demand.Sum() * fill;
        var last = 0d;
        for (var step = 0; step < 16; step++)
        {
            Array.Clear(requested);
            for (var i = 0; i < count; i++)
            {
                if (demand[i] <= 0) continue;
                var sum = 0d;
                for (var j = 0; j < count; j++) sum += weights[i * count + j];
                if (sum <= 0) continue;
                var scale = demand[i] * fill / sum;
                NumericBatch.ScaleOrders(weights.AsSpan(i * count, count), scale, requested);
            }
            var delivered = 0d;
            for (var j = 0; j < count; j++)
            {
                delivered += Math.Min(requested[j], supply[j]);
                if (requested[j] <= supply[j]) continue;
                var scale = supply[j] / requested[j];
                for (var i = 0; i < count; i++) weights[i * count + j] *= scale;
            }
            if (step >= 5 && delivered >= target * .98 || delivered - last <= .0001 * target) break;
            last = delivered;
        }
    }

    // Match residual trade after subtracting the separately modelled baskets at
    // calibration. A missing cargo must never trigger a replacement invoice.
    internal static double LandedOrders(double requested, double regular, double levy)
    {
        if (requested <= regular || levy <= 0) return requested;
        return regular + (requested - regular) / (1 + levy);
    }

    // Reserve cover depends on authorised purchases. Solve the credit
    // envelope with that amount included, not the entire unfunded request.
    internal static double ImportWindow(double contracted, double orders, double receipts, double liquid)
    {
        if (orders <= 0) return 0;
        var months = liquid > 3 * receipts ? 4 : 12;
        var allowance = (months * receipts + liquid) / (months + 3);
        return Math.Clamp(allowance - contracted, 0, orders);
    }

    // A rapid recovery in local incomes does not immediately create export
    // processing capacity. The wedge is largest when a small non-farm labour
    // pool services a large gross export industry with many imported inputs.
    internal static double ProcessingCapacity(double exports, double farmEmployment, double smallholders, double expansion) =>
        1 - Math.Clamp(exports + farmEmployment - 1, 0, .6) * Math.Clamp(smallholders, 0, 1) *
        Math.Clamp(expansion, 0, 1) * .55;

    private void OtherCommerce(WorldState world, CrossBorder[] accounts, Action<int, int, double> record)
    {
        var month = world.Date.AddMonths(-1);
        var wars = WarCoalition.HostilePairs(world.Security);
        var restrictions = (world.Security?.Disputes ?? []).Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
            .Select(r => (r.CountryId, r.Partner)).ToHashSet();
        var output = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            Math.Max(0, c.Development?.Observation.NominalOutputUsd ?? 0)).ToArray();
        var count = output.Length;
        var parameters = Parameters(month);
        var supply = new double[count];
        var demand = new double[count];
        var components = new double[count];
        var substitutes = new double[count];
        var requiredParts = new double[count];
        var machinery = new double[count];
        var capacity = new double[count];
        var feeShares = new double[count];
        var priceIndex = new double?[count];
        var wto = OrganizationPolicy.Roster(_scenario, world, "WTO");
        foreach (var (i, country) in world.Countries.Index())
        {
            var source = country.Id;
            while (EconomicHistory.Commerce(source) == null && world.Constitution?.States.FirstOrDefault(s => s.Id == source) is { } split)
                source = split.Parent;
            if (output[i] <= 0 || EconomicHistory.Commerce(source) is not { } share) continue;
            var prior = country.EconomyReport;
            // Only part of a previous positive inflow is renewable. The portfolio
            // residual cannot be treated as a guaranteed new loan.
            var advanced = EconomicHistory.Advanced(country.Id);
            // Exclude the two sides of the previous profit booking from
            // both renewable credit and spendable foreign-currency income.
            var booked = country.Progress?.Finance.BookedProfitUsd ?? 0;
            var rollover = advanced == null || prior == null ? 0 :
                Math.Min(.45 * prior.External.ImportsUsd, Math.Max(0, prior.External.PortfolioUsd + booked)) *
                (.45 + .55 * advanced.ReserveDemand) * prior.External.Credibility * (1 - (prior.Funding?.Stress ?? 0));
            var liquidity = prior?.External is { ImportsUsd: > 0 } bank ?
                Math.Clamp((bank.LiquidUsd / 3 + bank.ExportsUsd + bank.InvestmentInUsd + rollover) / bank.ImportsUsd, .55, 1) : 1;
            var stress = prior?.Funding?.Stress ?? 0;
            var investment = world.Power?.Countries.GetValueOrDefault(country.Id)?.InvestmentUsd ?? 0;
            var surplus = Math.Max(0, (prior?.External.TradeUsd ?? 0) - output[i] * .035);
            var reinvested = Math.Min(.06 * output[i], surplus * .36);
            var funding = liquidity * (1 - .45 * stress) * (1 - .5 * (country.Exposure?.PaymentBlock ?? 0));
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
            var plan = country.Progress?.Course;
            var strain = plan?.ImportStress ?? 0;
            // Expand only the residual basket. Established supply contracts steer matching,
            // but still compete for the same output, liquidity and customs clearance.
            var newExports = 0d;
            var farmInputs = 0d;
            var farmScale = 1d;
            var smallMarket = Math.Clamp(1 - output[i] / 10000, 0, 1);
            // Existing suppliers can expand immediately.
            // New entrants require both access and commissioned capacity.
            var installed = integration * (.60 + .40 * Math.Min(1, integration));
            var network = installed * Math.Clamp(.06 + .18 * (share.Imports + share.Exports) +
                .08 * smallMarket + .035 * NationalPlanning.Weight(plan, "Industry"), 0, .32);
            // Once the first round of integration is over, recurring orders allow firms
            // to enter supply chains. Gross trade can grow faster than value added.
            if (prior is { Suppliers.Length: > 0 } && plan != null)
            {
                var years = month.Year - _scenario.Start.Year + (month.Month - _scenario.Start.Month) / 12d;
                var maturity = 1 - Math.Exp(-Math.Max(0, years - 5) / 10);
                var openness = Math.Clamp(1 - (country.Access?.Isolation ?? 0), 0, 1);
                var scope = Math.Clamp(1.25 - .55 * (share.Imports + share.Exports), .25, 1);
                var participation = Math.Clamp((country.Development?.InvestmentShare ?? 0) / .18, 0, 1);
                // Smaller producers can specialise across borders without financing
                // a complete supply chain. A market already integrated at accession
                // has less scope for this second round of expansion.
                var group = EconomicPeers.Group(country.Id);
                var depth = EconomicFinance.NetworkDepth(group, smallMarket, share.Imports + share.Exports);
                var links = maturity * participation * openness * (1 - .92 * accession) *
                    Math.Clamp(.55 + plan.Exposure, .55, 1);
                network += depth * links * scope;
                if (_scenario.GlobalCalibration && group == "agrarian" &&
                    country.Progress?.Review?.Annual is { Months: 12, Imports: > 0 } annual)
                {
                    // Equipment can be ordered before the full local
                    // processing chain matures. Keep the same ceiling.
                    farmInputs = EconomicFinance.FarmOrders(annual.Exports, annual.Imports,
                        prior.External.LiquidUsd, share.Imports, links * (2 - maturity));
                    // Firms with previously delivered inputs can also process
                    // goods locally for export. Offers still require a buyer.
                    network += 5 * farmInputs * (prior.External.Other?.InputCoverage ?? 0);
                    farmScale = EconomicFinance.FarmImportScale(annual.Exports, annual.Imports,
                        annual.Reserves, Math.Min(1, 2 * links), share.Imports,
                        prior.External.BufferMonths, RuralProfile.For(country.Id)?.FarmOutput, parameters);
                }
                // Producers with little residual trade at opening can develop
                // new products. Only matched orders will generate FX receipts.
                newExports = links * Math.Max(0, .18 - share.Exports) *
                    (group is "resources" or "agrarian" ? .65 : .18);
            }
            funding *= 1 + .025 * NationalReviewModel.Policy(country, "Security") * strain;
            funding *= 1 - .22 * strain - .12 * (plan?.Flight ?? 0);
            var orders = output[i] * (share.Imports * (1 + network) * farmScale + farmInputs) * (1 + 1.19 * accession + importAccess * (emerging?.Imports ?? 0));
            if (country.Id == "ZAF") orders *= 1 + .28 * integration * integration;
            var cycle = prior?.ExportCycle;
            if (cycle != null)
                orders *= Math.Clamp(1 - ExportMarkets.Elasticity(country.Id) * (.23 * (cycle.Competitiveness - 1) + .09 * cycle.Risk), .55, 1.24);
            var oil = prior?.Petroleum;
            orders *= 1 - .22 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            var structure = country.Progress?.Review?.Network;
            var recognition = world.Constitution.MarketAccess(country.Id);
            orders *= (1 + parameters.ImportResponse * (structure?.ImportIntensity ?? 0)) * recognition;
            orders *= prior?.Links?.OrderFactor ?? 1;
            // The opening basket already reflects the local tariff. Extra
            // orders have to fit the landed cost into the buyer's budget.
            var basicOrder = output[i] * share.Imports;
            orders = LandedOrders(orders, basicOrder, country.PublicAccounts?.Law.Taxes.ImportLevy ?? 0);
            components[i] = .32 * orders;
            // Manufacturers look for alternative components when a sustained
            // shortage exhausts their safety stock. These are additional orders,
            // still subject to the same financing, seller and transport limits.
            if (country.Exposure is { TechnologyGap: > .05 } interruption)
            {
                var buffer = Math.Clamp(country.Development?.InputReserve ?? 0, 0, .5);
                var replacement = components[i] * Math.Min(.25, .5 * (interruption.TechnologyGap - .05) * (1 - buffer));
                substitutes[i] = replacement;
                components[i] += replacement;
                orders += replacement;
            }
            // These are orders for interchangeable parts outside the main
            // contracts. They use the normal credit, access and seller limits,
            // and cannot replenish the same stock a second time.
            var (contingency, shifted) = InputSecurity.SpotOrder(country.Development?.Stocks,
                components[i] - substitutes[i], funding);
            orders -= shifted;
            // Keep the 32% input share on the ordinary basket after shifting.
            components[i] -= .32 * shifted;
            // Half of the spot basket is for complementary inputs. Matched
            // parts beyond this requirement can go to the adaptation line.
            requiredParts[i] = components[i] + .5 * contingency;
            substitutes[i] += contingency;
            components[i] += contingency;
            orders += contingency;
            machinery[i] = Math.Min(output[i] * .06, investment * .55) + reinvested + ProjectImports(country, month);
            machinery[i] *= 1 - .52 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            var requestedValue = Math.Max(0, orders + machinery[i]);
            if (prior?.Links is { } ledger)
            {
                var unpaid = Math.Max(0, ledger.Trade.DueUsd - ledger.Trade.InsuredUsd - ledger.Trade.CreditUsd);
                var exposure = unpaid / Math.Max(.001, prior.External.ImportsUsd);
                funding *= 1 - .18 * exposure * ledger.Fx.Shortage - .06 * ledger.Bonds.Crowding;
            }
            var funded = requestedValue * Math.Clamp(funding, 0, 1);
            demand[i] = funded;
            if (country.Access?.FinancialAccess < .6 && prior?.External is { ImportsUsd: > 0 } fx)
            {
                // With capital controls, protect previously contracted imports.
                // Rebuild three months of cover over a year, or draw only a
                // fraction of excess reserves to bridge a temporary shortfall.
                var receipts = fx.ExportsUsd + (fx.IncomeUsd - booked) + fx.TransfersUsd +
                    accounts[i].Inward - accounts[i].Outward;
                demand[i] = ImportWindow(accounts[i].Imports, demand[i], receipts, prior.Links?.Fx.LiquidUsd ?? fx.LiquidUsd);
            }
            accounts[i].Other = new OtherTrade(0, 0, 0, 0, 0)
            {
                Orders = new(requestedValue, funded, demand[i], 0),
                InputCoverage = components[i] > 0 ? 0 : 1
            };
            var input = prior?.External.Other?.InputCoverage ?? 1;
            capacity[i] = output[i] * share.Exports * (1 + 1.19 * accession + integration * (emerging?.Exports ?? 0));
            capacity[i] *= (1 + network) * (1 - .18 * strain);
            if (RuralProfile.For(source) is { Farm: { } farmers } rural)
                capacity[i] *= ProcessingCapacity(share.Exports, farmers, rural.Smallholders, integration);
            capacity[i] += output[i] * newExports * (1 - .18 * strain);
            capacity[i] *= 1 - .56 * (oil?.DutchDisease ?? 0);
            if (cycle != null)
                capacity[i] *= Math.Clamp(1 + 1.5 * cycle.Orders + ExportMarkets.Elasticity(country.Id) *
                    (.85 * (cycle.Competitiveness - 1) + cycle.Exposure * cycle.CommodityCycle), .55, 2.2);
            if (country.Id == "ZAF" && country.Progress is { } mining)
            {
                var gross = mining.Minerals.Sum(m => m.Exported * m.WorldPrice);
                var full = mining.Minerals.Sum(m => m.Capacity * m.UnitCost);
                // Adjust existing export offers, never book a second invoice.
                if (full > 0) capacity[i] *= 1 + .24 * Math.Clamp(gross / full - .68, -.68, .8);
            }
            if (country.Id == "CHE" && prior is { History.Length: > 0 })
            {
                var currency = _countryCurrencies[i];
                var relative = world.Currencies[currency].UnitsPerDollar / _scenario.Currencies[currency].UnitsPerDollar;
                var prices = prior.History[^1].Prices;
                var competitiveness = Math.Clamp(relative * MarketDynamics.DollarPrices((month.Year - _scenario.Start.Year) * 12 + month.Month - _scenario.Start.Month) /
                    Math.Max(.1, prices), .65, 1.45);
                var regions = _scenario.Countries[i].Regions;
                var sensitivity = regions.Sum(r => r.MonthlyOutputMillions * AlpineEconomy.Elasticity(RegionalProfile.Specialization(r.Id))) /
                    Math.Max(.001, regions.Sum(r => r.MonthlyOutputMillions));
                // Contracted volumes adjust gradually. Exporters absorb part of an appreciation in margins.
                var lagged = .8 * (prior.External.Other?.RealExchangeIndex ?? 1) + .2 * competitiveness;
                priceIndex[i] = lagged;
                capacity[i] *= Math.Pow(lagged, sensitivity) * Math.Pow(competitiveness, .18);
            }
            // Asset management is a share of the service invoice. Client principal is never output.
            feeShares[i] = AlpineEconomy.Fees(country.Id) *
                Math.Clamp(1 - stress - 4 * (prior?.Finance.RunShare ?? 0), 0, 1);
            capacity[i] *= prior?.Links?.ExportFactor ?? 1;
            capacity[i] += feeShares[i] * output[i];
            capacity[i] *= (1 + parameters.ExportResponse * (structure?.ExportQuality ?? 0)) * recognition;
            var industrialRisk = country.Progress?.Review?.Affairs?.Production;
            supply[i] = capacity[i] * (1 - .45 * (1 - input)) *
                (1 - .16 * (industrialRisk?.Disruption ?? 0) - .08 * (industrialRisk?.Defaults ?? 0));
        }

        // Iterative proportional fitting keeps both margins bounded independent
        // of country order. An excess of offers leaves unsold capacity.
        var profiles = world.Countries.Select(c => c.EconomyReport?.Links is { } links
            ? IndustryProfiles.GetValue(links, static value => new(value)) : IndustryProfile.Empty).ToArray();
        var geography = TradePairs.GetValue(_scenario, static scenario => new(scenario));
        var total = supply.Sum();
        if (total <= 0) return;
        var weights = new double[checked(count * count)];
        var channels = world.International?.Channels.ToDictionary(c => BilateralDiplomacy.Key(c.A, c.B),
            c => c.Stage switch { "severed" => .5, "talks" => .75, "restored" => 1.08, _ => .88 });
        var requested = new double[count];
        var status = world.Countries.Select(c => world.Constitution?.Order?.Status(c.Id)).ToArray();
        var corridors = TransitRoutes.Bilateral(world, "transit");
        var access = new TransitRoutes.CommercialAccess(world);
        var settlement = TransitRoutes.Bilateral(world, "banking");
        var sellers = new double[count];
        var buyers = new double[count];
        var fill = Math.Min(1, total / Math.Max(.001, demand.Sum()));
        ForCountries(i =>
        {
            if (demand[i] <= 0) return;
            var buyer = world.Countries[i];
            var area = world.International?.Areas.FirstOrDefault(a => a.Members.Contains(buyer.Id));
            var established = buyer.EconomyReport?.Suppliers.ToDictionary(s => s.Supplier, s => s.DeliveredUsd);
            var contracts = established?.Values.Sum() ?? 0;
            var repeatable = IndustrialOrders(accounts[i].Other!.Orders!.RequestedUsd, machinery[i], substitutes[i]);
            for (var j = 0; j < count; j++)
            {
                if (i == j || supply[j] <= 0) continue;
                var seller = world.Countries[j];
                var fraction = access.Fraction(geography.Keys[i, j]);
                if (fraction == 0) continue;
                var ties = CivilRelations.Link(buyer, seller.Id)?.Commerce ?? 0;
                var preference = seller.EconomyReport?.ExportCycle is { } exports
                    ? 1 + geography.Elasticity[j] * exports.Exposure * geography.Demand[i] * exports.CommodityCycle : 1;
                if (channels is { Count: > 0 }) preference *= channels.GetValueOrDefault(geography.Keys[i, j], 1);
                var match = 0d;
                for (int group = 0; group < 6; group++)
                    match += profiles[i].Need[group] * profiles[j].Available[group];
                preference *= 1 + Math.Min(.5, match);
                if (area != null && area.Members.Contains(seller.Id)) preference *= 1 + .35 * area.SettlementShare;
                var repeat = contracts > 0 ? established!.GetValueOrDefault(seller.Id) / contracts : 0;
                if (status[i] is { Claimant: not null } origin && !origin.Recognition.Contains(seller.Id)) preference *= .55;
                if (status[j] is { Claimant: not null } exporter && !exporter.Recognition.Contains(buyer.Id)) preference *= .55;
                if (corridors?.Contains(geography.Keys[i, j]) == true) preference *= 1.3;
                if (settlement?.Contains(geography.Keys[i, j]) == true &&
                    fraction == 1) preference *= 1.12;
                weights[i * count + j] = supply[j] * (1 + 4 * repeatable * repeat) * preference * (1 + 3 * ties) *
                    geography.Access[i, j];
            }
            if (SouthernAfrica.Sacu(buyer.Id) && buyer.Id != "ZAF" && _countryIndex.TryGetValue("ZAF", out var hub) && weights[i * count + hub] > 0)
            {
                double rest = 0;
                for (var j = 0; j < count; j++) if (j != hub) rest += weights[i * count + j];
                weights[i * count + hub] = Math.Max(weights[i * count + hub], rest * 1.6);
            }
            if (EconomicHistory.Development(buyer.Id) is { } plan && _countryIndex.TryGetValue(plan.Partner, out var partner)
                && weights[i * count + partner] > 0)
            {
                double rest = 0;
                for (var j = 0; j < count; j++) if (j != partner) rest += weights[i * count + j];
                weights[i * count + partner] = Math.Max(weights[i * count + partner], rest * plan.ImportShare / (1 - plan.ImportShare));
            }
        });
        MatchOrders(weights, demand, supply, requested, fill);
        foreach (var (i, buyer) in world.Countries.Index())
        {
            if (demand[i] <= 0) continue;
            var development = EconomicHistory.Development(buyer.Id);
            var rates = buyer.EconomyReport?.External.Rates ?? TradeAccess.Rates(_scenario.Mandate(world.Currencies[_countryCurrencies[i]].Id), null, world.Currencies[_countryCurrencies[i]].UnitsPerDollar);
            var commercial = rates == null ? 1 : Math.Pow(rates.Statistical / rates.Commercial, .35);
            var priority = rates == null ? 1 : Math.Min(1.25, Math.Pow(rates.Statistical / rates.Official, .2));
            var orderTotal = machinery[i] + (components[i] - substitutes[i]) / .32 + substitutes[i];
            var extra = machinery[i] / orderTotal;
            var substitute = substitutes[i] / orderTotal;
            var ordinary = Math.Max(0, 1 - extra - substitute);
            // The unavailable share of regular components cannot be invoiced as
            // delivered. A substitute order can still find a different supplier.
            var unavailable = Math.Max(0, (buyer.Exposure?.TechnologyGap ?? 0) - .05);
            double machines = 0, inputs = 0, goods = 0, services = 0, matched = 0;
            foreach (var (j, seller) in world.Countries.Index())
            {
                var value = weights[i * count + j];
                matched += value;
                if (value <= 0 || wars.Count > 0 && wars.Contains(BilateralDiplomacy.Key(buyer.Id, seller.Id))) continue;
                if (restrictions.Contains((buyer.Id, seller.Id)) || restrictions.Contains((seller.Id, buyer.Id)))
                    value *= .45;
                double Access(TradeSector sector) => TradeAccess.Fraction(seller.Id, buyer.Id, month, sector);
                value *= Access(TradeSector.Payments);
                value *= access.Fraction(geography.Keys[i, j]);
                if (development != null)
                {
                    if (seller.Id == development.Partner) value *= CivilRelations.Access(buyer, seller.Id);
                    else if (_inland?.Overseas(seller.Id, buyer.Id) == true)
                        value *= buyer.Development?.Rural?.TransitAvailability ?? 1;
                }
                // Freight needs an open land corridor. Services do not use port capacity.
                var industrial = value * Access(TradeSector.Industry);
                if (_scenario.Successions.Length > 0 && _inland?.CrossesNewBorder(buyer.Id, seller.Id) == true)
                    industrial *= InlandTrade.Factor(buyer, seller);
                var equipment = (.26 + .74 * extra - .26 * substitute) * industrial * commercial;
                var intermediate = (.32 * ordinary * (1 - unavailable) + substitute) * industrial * priority;
                var consumer = .24 * ordinary * industrial * commercial;
                var service = .18 * ordinary * value * Access(TradeSector.Services) * commercial;
                var fees = Math.Min(.28, feeShares[j] * output[j] / Math.Max(.001, capacity[j]));
                equipment *= 1 - fees;
                intermediate *= 1 - fees;
                consumer *= 1 - fees;
                service = service * (1 - fees) + fees * value * Access(TradeSector.Services) * commercial;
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
            accounts[i].Other = new OtherTrade(machines, inputs, goods, services, 0)
            {
                Orders = accounts[i].Other!.Orders! with { MatchedUsd = matched }
            };
        }
        for (var i = 0; i < count; i++)
        {
            if (capacity[i] <= 0 && components[i] <= 0 && buyers[i] <= 0) continue;
            var other = accounts[i].Other ?? new OtherTrade(0, 0, 0, 0, 0);
            accounts[i].AdaptingInputsUsd = InputSecurity.Adapt(world.Countries[i].Development?.Stocks,
                other.Inputs, requiredParts[i], components[i]);
            accounts[i].Other = other with
            {
                Sales = sellers[i],
                RealExchangeIndex = priceIndex[i],
                InputCoverage = requiredParts[i] > 0 ? Math.Min(1, other.Inputs / requiredParts[i]) : 1,
                ExportDemand = supply[i] > 0 ? Math.Min(1, sellers[i] / supply[i]) : 1
            };
        }
    }
}
