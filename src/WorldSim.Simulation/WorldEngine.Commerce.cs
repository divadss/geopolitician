using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Diplomacy can replace the Scenario while keeping exactly the same national
    // geography. Reuse its dense, read-only distance and opening-share tables.
    private static readonly ConditionalWeakTable<CountryDefinition[], TradeGeography> TradePairs = new();
    private TradeGeography Geography()
    {
        var key = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsArray(_scenario.Countries)!;
        return TradePairs.GetValue(key, static countries => new(countries));
    }
    private static readonly ConditionalWeakTable<EconomicLinks, IndustryProfile> IndustryProfiles = new();

    // Restrictions depend on the date and sector, so they do not belong in this cache.
    private sealed class TradeGeography
    {
        public readonly double[] Elasticity, NormalFreight;
        public readonly Lane[,] Lanes;
        public readonly string[,] Keys;

        public TradeGeography(CountryDefinition[] countries)
        {
            int n = countries.Length;
            Elasticity = [.. countries.Select(c => ExportMarkets.Elasticity(c.Id))];
            NormalFreight = new double[n];
            Lanes = new Lane[n, n];
            var hubs = countries.Select(c => c.Regions.MaxBy(r => r.MonthlyOutputMillions)!).ToArray();
            Keys = new string[n, n];
            for (int i = 0; i < n; i++)
            {
                double weighted = 0, known = 0, total = 0;
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    Keys[i, j] = j < i ? Keys[j, i] : BilateralDiplomacy.Key(countries[i].Id, countries[j].Id);
                    var lane = Lanes[i, j] = new(countries[j].Id, countries[i].Id, hubs[j], hubs[i]);
                    var cost = BaseFreight(3 + (int)(lane.Km / 680));
                    weighted += lane.Share * cost;
                    known += lane.Share;
                    total += cost;
                }
                // Without a reported supplier mix use the mean distance to
                // trading partners, independent of this month's disruption.
                NormalFreight[i] = known > 0 ? weighted / known : total / Math.Max(1, n - 1);
            }
            var owner = countries.Index().SelectMany(p => p.Item.Regions.Select(r => (r.Id, p.Index))).ToDictionary();
            var index = countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
            foreach (var link in HistoricalInterest.World2000)
                if (owner.TryGetValue(link.Region, out int a) && index.TryGetValue(link.Actor, out int b) && a != b)
                    Lanes[a, b].Language = Lanes[b, a].Language = Math.Max(Lanes[a, b].Language, link.Language);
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
    private static double ProjectImports(CountryState country)
    {
        if (country.Progress?.Finance.ProjectFundingUsd is not > 0) return 0;
        var share = country.Progress.Industry is { Sector: "Hydropower" } ?
            .05 + .62 * Math.Clamp(country.Progress.Industry.Progress, 0, 1) : .42;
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
        // Distribute a bounded share of realised profit to existing owners.
        // Reinvested earnings are both primary income and a matching FDI flow.
        foreach (var (i, host) in world.Countries.Index())
        {
            if (host.Progress?.Finance is not { CapitalUsd: > 0 } finance ||
                host.EconomyReport is not { Links.Cycle: { } cycle } r) continue;
            var profit = Math.Max(0, r.Industries.Sum(b => b.Profit)) / Math.Max(.001, r.Links.Fx.Quote);
            var pool = Math.Min(.003 * finance.CapitalUsd, profit * cycle.ForeignCapital);
            if (pool <= 0) continue;
            foreach (var investor in finance.Investors)
            {
                if (investor.CapitalUsd <= 0 || !_countryIndex.TryGetValue(investor.Partner, out var owner)
                    || owner == i || wars.Contains(Geography().Keys[owner, i])
                    || sanctions?.Contains(Geography().Keys[owner, i]) == true) continue;
                var dividend = pool * investor.CapitalUsd / finance.CapitalUsd *
                    TradeAccess.Fraction(host.Id, investor.Partner, month, TradeSector.Payments, world.Security);
                if (dividend <= 0) continue;
                var retained = sanctioned.Contains(host.Id) && un!.Contains(investor.Partner) ? 0 :
                    dividend * Math.Clamp(.4 + .25 * cycle.Investment - .3 * cycle.CreditScar, 0, .8)
                    * TradeAccess.Fraction(investor.Partner, host.Id, month, TradeSector.Investment, world.Security);
                accounts[i].Income -= dividend;
                accounts[owner].Income += dividend;
                accounts[i].Inward += retained;
                accounts[owner].Outward += retained;
                if (retained > 0) accounts[i].Link(investor.Partner, retained, 0, investor.Stress);
            }
        }
        var budget = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            (c.Development?.Observation.NominalOutputUsd ?? 0) * (EconomicHistory.Commerce(Origin(c.Id))?.Outward ?? 0)
            * (1 - .6 * (c.EconomyReport?.Funding?.Stress ?? 0))).ToArray();
        var returns = world.Countries.Select(IndustrialCapital.Return).ToArray();
        var labour = world.Countries.Select(IndustrialCapital.LabourCost).ToArray();
        var keys = Geography().Keys;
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
            if (_scenario.ReferenceExperiment && _scenario.GlobalCalibration && target.Id == "BOL")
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
            if (target.PublicAffairs?.Production is { } system)
            {
                projects[buyer] *= 1 - system.CapitalFlight;
                if (target.PublicAffairs.EconomicPolicy is { } policy)
                    projects[buyer] *= Math.Clamp((policy.ForeignLimit / 100d - system.Sectors.Average(x => x.Foreign)) * 4, 0, 1);
            }
            if (projects[buyer] <= 0) continue;
            foreach (var (seller, source) in world.Countries.Index())
            {
                if (seller == buyer || budget[seller] <= 0 || sanctioned.Contains(target.Id) && un!.Contains(source.Id)
                    || sanctions?.Contains(keys[buyer, seller]) == true
                    || wars.Count > 0 && wars.Contains(keys[buyer, seller])
                    || TradeAccess.Fraction(source.Id, target.Id, month, TradeSector.Investment, world.Security) <= 0) continue;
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

    private const double ServiceShare = .18;
    // Imported parts constrain goods. Ordinary export services and fees still
    // face country-wide disruption, but cannot consume a crate of spare parts.
    internal static (double Total, double Services) ExportOffer(double ordinary, double fees, double input)
    {
        var services = ordinary * ServiceShare + fees;
        var goods = ordinary * (1 - ServiceShare) * (1 - .45 * (1 - input));
        var total = goods + services;
        return (total, total > 0 ? services / total : 0);
    }

    private static double BaseFreight(int days) => .008 + .0021 * days;

    // The opening trade survey records invoice value, excluding freight and
    // local duties. Allow for normal costs on that basket only. Extra orders,
    // new tariffs, shortages and detours still compete for the same cash.
    internal static double ImportAllowance(double regular, double ordered, double levy, double freight, MerchandiseAccount? previous = null)
    {
        var basket = Math.Max(0, Math.Min(regular, ordered));
        var allowance = basket * (1 - ServiceShare) * (levy + freight);
        if (basket <= 0 || previous == null) return allowance;

        // The last paid rate already includes the actual mix of services and
        // goods, treaty preferences and routes. Limit how far one costly
        // shipment can carry over into the next regular order.
        double imports = 0, charges = 0;
        foreach (var item in previous.Products)
        {
            imports += item.Imports;
            charges += item.Freight + item.Duty;
        }
        if (imports > 0) allowance += .6 * (basket * Math.Min(.35, charges / imports) - allowance);
        return allowance;
    }

    // Compare suppliers on the same basket. Cargo carries duties and freight,
    // services do not. New routes use the buyer's mean delivered cost until
    // an invoice establishes their own rate. FX risk applies to the whole bill.
    internal static double DeliveryFriction(TradeInvoice? previous, double average, double tariff, double goodsShare)
    {
        var surcharge = (previous?.Retaliation ?? 0) + tariff;
        var currency = 1 + (previous?.CurrencyRisk ?? 0);
        if (previous is not { Amount: >= OneCent }) return 1 + surcharge * goodsShare;
        var cargo = MerchandiseData.CargoValue(previous);
        if (cargo < OneCent) return currency * (1 + surcharge * goodsShare);
        var duty = Math.Max(previous.Duty / cargo, surcharge);
        var landed = 1 + goodsShare * (duty + previous.Freight / cargo);
        return landed / (1 + average * goodsShare) * currency;
    }

    private static double AverageDelivery(MerchandiseAccount? book)
    {
        if (book == null) return 0;
        double charges = 0, imports = 0;
        for (int k = 0; k < MerchandiseData.Goods; k++)
        {
            var line = book.Products[k];
            imports += line.Imports;
            charges += line.Freight + line.Duty;
        }
        return imports >= OneCent ? charges / imports : 0;
    }

    // Only physical orders can build on industrial supply contracts.
    // The .18 service share of ordinary orders has its own suppliers.
    // Extra machinery and substitute components are all goods.
    internal static double IndustrialOrders(double total, double machinery, double substitutes)
    {
        if (total <= 0) return 0;
        var dedicated = Math.Clamp((machinery + substitutes) / total, 0, 1);
        return dedicated + (1 - ServiceShare) * (1 - dedicated);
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

    // Opening contracts turn over throughout a year. When production chains
    // are still shallow, some expiring credit and orders cannot be renewed.
    // Use observed trading months so that a new economy starts on equal terms.
    internal static double RenewalCapacity(int tradingMonths, double integration) =>
        1 - .065 * Math.Clamp(tradingMonths / 12d, 0, 1) * Math.Clamp(1 - integration / .32, 0, 1);

    // A rapid recovery in local incomes does not immediately create export
    // processing capacity. The wedge is largest when a small non-farm labour
    // pool services a large gross export industry with many imported inputs.
    internal static double ProcessingCapacity(double exports, double farmEmployment, double smallholders, double expansion) =>
        1 - Math.Clamp(exports + farmEmployment - 1, 0, .6) * Math.Clamp(smallholders, 0, 1) *
        Math.Clamp(expansion, 0, 1) * .55;

    // Founding members already have access in the opening trade survey. Only
    // seats actually acquired after the start can open additional markets.
    internal static Dictionary<string, DateOnly> NewTradeMembers(Scenario scenario, WorldState world)
    {
        var dates = new Dictionary<string, DateOnly>();
        var body = scenario.Security?.VotingBodies?.FirstOrDefault(b => b.Id == "WTO");
        if (body == null) return dates;
        var seats = OrganizationPolicy.OpeningSeats(scenario, body);
        foreach (var seat in seats.EligibleSeats(world.Date, world.Security?.Memberships ?? []))
            if (seat.From is { } joined && joined > scenario.Start && joined <= world.Date &&
                world.Constitution?.Order?.Status(seat.CountryId)?.Lost != true)
                dates[seat.CountryId] = joined;
        return dates;
    }

    // A three-year investment cycle. Already outward-facing economies have
    // less untapped capacity. The result changes bids, never settled invoices.
    internal static double AccessionGain(DateOnly joined, DateOnly month, TradeBaseline share,
        double investmentShare, double isolation)
    {
        if (month <= joined) return 0;
        var elapsed = (month.Year - joined.Year) * 12 + month.Month - joined.Month;
        var installed = Math.Clamp(3 * investmentShare, 0, 1);
        var access = Math.Clamp(1 - isolation, 0, 1);
        return Math.Min(1, elapsed / 36d) * installed * access / (1 + share.Imports + share.Exports);
    }

    internal void OtherCommerce(WorldState world, CrossBorder[] accounts, Action<int, int, double> record, int[][]? moved,
        CustomsMonth? customs, IReadOnlyDictionary<string, long>? presence = null, WaterwayMonth? waterways = null)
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
        var quotedShare = new double[count];
        var components = new double[count];
        var substitutes = new double[count];
        var requiredParts = new double[count];
        var machinery = new double[count];
        var capacity = new double[count];
        var serviceShares = new double[count];
        var priceIndex = new double?[count];
        var admissions = NewTradeMembers(_scenario, world);
        var geography = Geography();
        var years = month.Year - _scenario.Start.Year + (month.Month - _scenario.Start.Month) / 12d;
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
            var investmentShare = country.Development?.InvestmentShare ?? 0;
            var accession = admissions.TryGetValue(country.Id, out var joined)
                ? AccessionGain(joined, month, share, investmentShare, country.Access?.Isolation ?? 0) : 0;
            // Services have their own bilateral settlement. This expands the remaining
            // goods market as investment and supplier networks mature.
            var emerging = EconomicHistory.Emerging(country.Id);
            var integration = Math.Clamp(years / 5, 0, 1) * Math.Clamp(.5 + 2.5 * investmentShare, .5, 1.15);
            // High opening import levies slow the establishment of new suppliers.
            var levy = country.PublicAccounts?.Law.Taxes.ImportLevy ?? 0;
            var importAccess = integration * (1 - Math.Clamp(levy / .2, 0, 1) * Math.Max(0, 1 - integration));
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
            // Only part of installed capacity can serve new cross-border
            // orders. It also needs a connected supplier or customer.
            var installed = integration * (.60 + .40 * Math.Min(1, integration)) * .5;
            var network = installed * Math.Min(1, integration) * Math.Clamp(.06 + .18 * (share.Imports + share.Exports) +
                .08 * smallMarket + .035 * NationalPlanning.Weight(plan, "Industry"), 0, .32);
            // Once the first round of integration is over, recurring orders allow firms
            // to enter supply chains. Gross trade can grow faster than value added.
            if (prior is { Suppliers.Length: > 0 } && plan != null)
            {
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
            var orders = output[i] * (share.Imports * (1 + network) * farmScale + farmInputs) * (1 + accession + importAccess * (emerging?.Imports ?? 0));
            var minerals = MaterialMarket.Mining(country);
            orders *= 1 + .28 * minerals.Exposure * integration * integration;
            var cycle = prior?.ExportCycle;
            if (cycle != null)
                orders *= Math.Clamp(1 - ExportMarkets.Elasticity(country.Id) * (.23 * (cycle.Competitiveness - 1) + .09 * cycle.Risk), .55, 1.24);
            var oil = prior?.Petroleum;
            orders *= 1 - .22 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            var structure = country.Progress?.Review?.Network;
            var recognition = world.Constitution.MarketAccess(country.Id);
            orders *= (1 + parameters.ImportResponse * (structure?.ImportIntensity ?? 0)) * recognition;
            orders *= prior?.Links?.OrderFactor ?? 1;
            // Use the aggregate levy only without product customs. Otherwise
            // each invoice reserves the actual duty, including treaty relief.
            if (customs == null)
                orders = LandedOrders(orders, output[i] * share.Imports, levy);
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
            machinery[i] = Math.Min(output[i] * .06, investment * .55) + reinvested + ProjectImports(country);
            machinery[i] *= 1 - .52 * (oil?.ExchangeControls ?? 0) - (oil?.Leakage ?? 0);
            var quoted = Math.Max(0, orders + machinery[i]);
            var requestedValue = quoted;
            if (customs != null)
                requestedValue += ImportAllowance(output[i] * share.Imports, orders - substitutes[i],
                    Math.Max(levy, customs.Reports[i].Manufactures), geography.NormalFreight[i], prior?.Merchandise);
            // The allowance pays border charges, not additional units.
            quotedShare[i] = quoted > 0 ? quoted / requestedValue : 1;
            if (prior?.Links is { } ledger)
            {
                var unpaid = Math.Max(0, ledger.Trade.DueUsd - ledger.Trade.InsuredUsd - ledger.Trade.CreditUsd);
                var exposure = unpaid / Math.Max(.001, prior.External.ImportsUsd);
                funding *= 1 - .18 * exposure * ledger.Fx.Shortage - .06 * ledger.Bonds.Crowding;
            }
            var traded = prior?.Merchandise?.History.Length ?? 0;
            var renewal = RenewalCapacity(traded, prior?.Links?.Integration ?? 0);
            // Start-up orders overlap with pre-financed contracts. Only
            // replacement orders need fresh credit on both sides at once.
            var contracted = Math.Clamp(1 - traded / 12d, 0, 1);
            var funded = requestedValue * Math.Clamp(funding * (renewal + .5 * contracted * (1 - renewal)), 0, 1);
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
            if (prior?.Links is { Fx.Shortage: > .12 } paymentWindow && prior.External.ImportsUsd > 0)
            {
                var resources = paymentWindow.Fx.LiquidUsd / 3 + prior.External.ExportsUsd +
                    Math.Max(0, prior.External.TransfersUsd + prior.External.IncomeUsd) + accounts[i].Inward;
                var gap = Math.Max(0, demand[i] - Math.Max(0, resources - accounts[i].Imports));
                demand[i] -= gap * Math.Clamp(paymentWindow.Fx.Shortage, 0, .95);
            }
            accounts[i].Other = new OtherTrade(0, 0, 0, 0, 0)
            {
                Orders = new(requestedValue, funded, demand[i], 0),
                InputCoverage = components[i] > 0 ? 0 : 1
            };
            var input = prior?.External.Other?.InputCoverage ?? 1;
            // Parts already in inventory help complete existing commitments.
            // Exclude earmarked reserves, adapting goods and cargo at sea.
            if (contracted > 0 && input < 1 && country.Development?.Stocks is { DemandUsd: > 0 } parts)
                input += Math.Min(1 - input, contracted * Math.Max(0, parts.ClosingUsd - parts.StrategicUsd) / parts.DemandUsd);
            capacity[i] = output[i] * share.Exports * (1 + accession + integration * (emerging?.Exports ?? 0));
            capacity[i] *= renewal + contracted * (1 - renewal);
            capacity[i] *= (1 + network) * (1 - .18 * strain);
            if (RuralProfile.For(source) is { Farm: { } farmers } rural)
                capacity[i] *= ProcessingCapacity(share.Exports, farmers, rural.Smallholders, integration);
            capacity[i] += output[i] * newExports * (1 - .18 * strain);
            capacity[i] *= 1 - .56 * (oil?.DutchDisease ?? 0);
            if (cycle != null)
                capacity[i] *= Math.Clamp(1 + 1.5 * cycle.Orders + ExportMarkets.Elasticity(country.Id) *
                    (.85 * (cycle.Competitiveness - 1) + cycle.Exposure * cycle.CommodityCycle), .55, 2.2);
            capacity[i] *= 1 + .24 * minerals.Margin;
            var feeShare = AlpineEconomy.Fees(country);
            if (feeShare > 0 && prior is { History.Length: > 0 })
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
                var exposure = Math.Min(1, feeShare / .025);
                capacity[i] *= Math.Pow(lagged, exposure * sensitivity) * Math.Pow(competitiveness, exposure * .18);
            }
            // Asset management is a share of the service invoice. Client principal is never output.
            var fees = feeShare * output[i] *
                Math.Clamp(1 - stress - 4 * (prior?.Finance.RunShare ?? 0), 0, 1);
            capacity[i] *= prior?.Links?.ExportFactor ?? 1;
            (capacity[i], serviceShares[i]) = ExportOffer(capacity[i], fees, input);
            capacity[i] *= (1 + parameters.ExportResponse * (structure?.ExportQuality ?? 0)) * recognition;
            var industrialRisk = country.Progress?.Review?.Affairs?.Production;
            supply[i] = capacity[i] *
                (1 - .16 * (industrialRisk?.Disruption ?? 0) - .08 * (industrialRisk?.Defaults ?? 0));
        }

        // Iterative proportional fitting keeps both margins bounded independent
        // of country order. An excess of offers leaves unsold capacity.
        var profiles = world.Countries.Select(c => c.EconomyReport?.Links is { } links
            ? IndustryProfiles.GetValue(links, static value => new(value)) : IndustryProfile.Empty).ToArray();
        var books = BuildMarkets(world, demand, supply, output, machinery, components, substitutes, serviceShares, quotedShare, moved,
            presence ?? DisplacementLedger.PresenceChanges(world.Security, world.Migration));
        var total = supply.Sum();
        // Match seller offers against the invoices buyers can actually request.
        // A larger customs bill cannot buy a larger share of scarce supplies.
        var quotes = books.Select(b => b.Quoted).ToArray();
        var global = Math.Max(.001, quotes.Sum());
        var legacy = Math.Exp(-Math.Max(0, month.DayNumber - _scenario.Start.DayNumber) / 4383d);
        // Existing supply contracts diversify the buyer's sourcing.
        // The size of an exporter alone need not displace a small incumbent.
        // Fade this preference as market participants replace their contracts.
        var incumbency = new double[count];
        for (var j = 0; j < count; j++)
        {
            var history = world.Countries[j].EconomyReport?.Merchandise?.History.Length ?? 0;
            var renewal = Math.Clamp(1 - history / 12d, 0, 1);
            incumbency[j] = 1 + .85 * renewal * Math.Clamp(1 - count * supply[j] / Math.Max(.001, total), 0, 1);
        }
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
        var fill = Math.Min(1, total / global);
        ForCountries(i =>
        {
            if (quotes[i] <= 0) return;
            var buyer = world.Countries[i];
            var area = world.International?.Areas.FirstOrDefault(a => a.Members.Contains(buyer.Id));
            var established = buyer.EconomyReport?.Suppliers.ToDictionary(s => s.Supplier, s => s.DeliveredUsd);
            var contracts = established?.Values.Sum() ?? 0;
            var continuity = buyer.EconomyReport?.Links?.Partners.ToDictionary(p => p.Country);
            var average = AverageDelivery(books[i].Old);
            var repeatable = IndustrialOrders(accounts[i].Other!.Orders!.RequestedUsd * quotedShare[i], machinery[i], substitutes[i]);
            for (var j = 0; j < count; j++)
            {
                if (i == j || supply[j] <= 0) continue;
                var seller = world.Countries[j];
                var fraction = access.Fraction(geography.Keys[i, j]);
                if (fraction == 0 || wars.Contains(geography.Keys[i, j])) continue;
                if (restrictions.Contains((buyer.Id, seller.Id)) || restrictions.Contains((seller.Id, buyer.Id))) fraction *= .45;
                // A goods embargo need not ban licensed services. Both sectors
                // require payment access and are screened individually in Bid.
                fraction *= TradeAccess.Fraction(seller.Id, buyer.Id, month, TradeSector.Payments, world.Security);
                if (fraction <= 0) continue;
                var ties = CivilRelations.Link(buyer, seller.Id)?.Commerce ?? 0;
                var preference = seller.EconomyReport?.ExportCycle is { } exports
                    ? 1 + geography.Elasticity[j] * exports.Exposure * Math.Min(1, 5 * quotes[i] / global) * exports.CommodityCycle : 1;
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
                var lane = geography.Lanes[i, j];
                var history = books[i].Last.GetValueOrDefault(seller.Id);
                var share = (history?.Amount ?? 0) / Math.Max(.001, books[i].Past);
                var friction = DeliveryFriction(history, average, TrialDuty(seller.Id, buyer.Id), books[i].GoodsShare);
                var loyalty = .66 * legacy * lane.Share * incumbency[j] + (.68 - .5 * legacy) * share;
                var incumbent = continuity?.GetValueOrDefault(seller.Id);
                if (incumbent is { ImportsUsd: > 0 })
                {
                    var term = Math.Min(1, incumbent.Months / 18d);
                    loyalty *= 1 + .18 * term * incumbent.Reliability;
                    friction *= 1 + .04 * (1 - term) * (1 - incumbent.Reliability);
                }
                else if (contracts > 0 && history == null)
                    friction *= 1 + .055 * books[i].GoodsShare;
                var gravity = supply[j] / total * (1 + 4 * repeatable * repeat) * (1 + 3 * ties);
                var strategic = books[i].Policy;
                if (strategic?.Partner == seller.Id && ties > 0) preference *= 1.6;
                if (strategic?.Mode == "secure") preference *= (1 - .7 * share) * (1 + ties);
                if (TradeTrial?.Isolated == seller.Id || TradeTrial?.Isolated == buyer.Id) continue;
                weights[i * count + j] = (.45 * gravity / (1 + lane.Km / 3300) + .6 * loyalty) * preference *
                    fraction / (friction * friction);
            }
        });
        ClearMarkets(world, moved, customs, accounts, record, books, weights, demand, quotes, supply, geography, wars,
            requested, fill, sellers, buyers, waterways);
        for (var i = 0; i < count; i++)
        {
            if (capacity[i] <= 0 && components[i] <= 0 && buyers[i] <= 0) continue;
            var other = accounts[i].Other ?? new OtherTrade(0, 0, 0, 0, 0);
            accounts[i].AdaptingInputsUsd = InputSecurity.Adapt(world.Countries[i].Development?.Stocks,
                books[i].LandedInputs, requiredParts[i], components[i], Math.Min(other.Inputs, books[i].NewInputs));
            accounts[i].Other = other with
            {
                Sales = sellers[i],
                RealExchangeIndex = priceIndex[i],
                InputCoverage = requiredParts[i] > 0 ? Math.Min(1, books[i].LandedInputs / requiredParts[i]) : 1,
                ExportDemand = supply[i] > 0 ? Math.Min(1, sellers[i] / supply[i]) : 1
            };
        }
    }
}
