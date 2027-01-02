using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class EconomicLinksModel
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);
    private static double Ratio(double x, double y) => y > 1e-10 ? x / y : 0;
    private static double Ease(double old, double target, double speed) => old + speed * (target - old);

    // A structural adjustment requires two full years. Compare output per
    // resident in constant opening USD, smoothing harvests and business cycles.
    private sealed record Statistics((double CatchUp, double Established, double Weight) Value);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CountryState, Statistics> Structures = new();
    internal static (double CatchUp, double Established, double Weight) Structure(CountryState country) =>
        Structures.GetValue(country, static c => new(ComputeStructure(c))).Value;

    private static (double CatchUp, double Established, double Weight) ComputeStructure(CountryState country)
    {
        if (country.EconomyReport?.Links is not { Series.Count: >= 24 } links ||
            country.Development?.Observation.Population is not > 0) return default;
        var start = links.Series.Count - 24;
        double first = 0, second = 0;
        for (int i = 0; i < 12; i++)
        {
            first += links.Series[start + i].Output;
            second += links.Series[start + 12 + i].Output;
        }
        var perHead = Math.Max(0, .5 * (first + second) * 1e6 / country.Development.Observation.Population);
        var stability = Unit(1 - Math.Abs(Ratio(second - first, first)));
        return (1 / (1 + perHead / 2600), Unit((perHead - 4500) / 15500),
            stability * Unit((links.Series.Count - 23) / 60d));
    }

    internal static int Suppliers(double value, double openness, double funding, double cost) =>
        Math.Clamp(1 + (int)(Math.Log(1 + value) * .78 + openness / 50 + funding - cost), 1, 12);

    // Prior close only. Do not let the order of parallel settlements change currency weights.
    internal static ImmutableArray<CurrencyWeight> Weights(WorldState world, int[] currencies, double[] openingOutput)
    {
        var volumes = new double[world.Currencies.Length];
        for (int i = 0; i < world.Countries.Length; i++)
        {
            var c = world.Countries[i];
            var e = c.EconomyReport?.External;
            var gdp = c.Development?.Observation.NominalOutputUsd ?? 0;
            if (e == null && gdp <= 0) gdp = openingOutput[i] / world.Currencies[currencies[i]].UnitsPerDollar;
            volumes[currencies[i]] += Math.Max(0, (gdp
                + (e?.ExportsUsd ?? 0) + (e?.ImportsUsd ?? 0)) * (.3 + .7 * (e?.Credibility ?? .5)));
        }
        var issuers = Enumerable.Range(0, volumes.Length).Where(i => volumes[i] > 0)
            .OrderByDescending(i => volumes[i]).Take(8).ToArray();
        var trade = issuers.Sum(i => volumes[i]);
        var assets = issuers.Sum(i => volumes[i] * volumes[i]);
        return [.. issuers.Select(i => new CurrencyWeight(world.Currencies[i].Id,
            Ratio(volumes[i], trade), Ratio(volumes[i] * volumes[i], assets)))];
    }

    private static CurrencyLedger Currency(CountryState country, EconomicReport r, double quote,
        ImmutableArray<CurrencyWeight> weights, double borrowing)
    {
        var old = country.EconomyReport?.Links?.Fx;
        var x = r.External;
        var real = Math.Clamp(Math.Log(quote / (old?.Quote ?? quote)) - PriceChange(r), -.5, .5);
        var lag = Ease(old?.LaggedChange ?? 0, real * 12, .09);
        var shortage = Unit(.6 * (1 - (x.Other?.InputCoverage ?? 1)) + Math.Max(0, x.ExchangePressure)
            + .35 * (1 - x.Openness) * Unit(1 - Ratio(x.LiquidUsd, 3 * x.ImportsUsd)));
        var premium = Math.Max(r.Crisis?.ParallelPremium ?? 0, shortage * (1 - x.Openness) * .8);
        var dollar = Ease(old?.Dollarization ?? .05, Unit(.03 + premium + Math.Max(0, real) * 2
            + .22 * (1 - x.Credibility) + .36 * (country.EconomyReport?.Links?.Cycle?.Distrust ?? 0)), .06);
        var pledged = Math.Min(x.LiquidUsd, (x.TradeCredit?.OutstandingUsd ?? 0) * (.04 + .22 * shortage));
        var deposits = Math.Max(0, country.Banking?.Balance.Deposits ?? 0) / quote;
        var families = Math.Min(deposits, r.Households.Groups.Sum(g => Math.Max(0, g.Savings)) / quote);
        var banks = Math.Max(0, country.Banking?.Balance.LiquidAssets ?? 0) / quote;
        var receipts = Math.Max(0, borrowing) + x.ExportsUsd + x.InvestmentInUsd + Math.Max(0, x.IncomeUsd)
            + Math.Max(0, x.TransfersUsd) + Math.Max(0, x.PortfolioUsd);
        var payments = Math.Max(0, -borrowing) + x.ImportsUsd + x.InvestmentOutUsd + Math.Max(0, -x.IncomeUsd)
            + Math.Max(0, -x.TransfersUsd) + Math.Max(0, -x.PortfolioUsd);
        return new(quote, receipts, payments, x.ReservesUsd + x.InterventionUsd, x.LiquidUsd - pledged,
            pledged, x.FrozenUsd ?? 0, banks * dollar, (deposits - families) * dollar, families * dollar,
            dollar, real, lag, shortage, premium, x.InterventionUsd switch
            {
                > 0 when x.TradeUsd < 0 => "imports",
                > 0 => "outflows",
                < 0 when x.TradeUsd > 0 => "surplus",
                < 0 => "inflows",
                _ => "none"
            }, weights);
    }

    private static double PriceChange(EconomicReport r) => r.History.Length < 2 ? 0 :
        Math.Clamp(Ratio(r.History[^1].Prices, r.History[^2].Prices) - 1, -.8, 5);

    private static TradeSettlement Trade(EconomicReport r, CurrencyLedger fx, DefenceEconomy defence,
        ImmutableArray<TradePartner> partners)
    {
        var x = r.External;
        if (r.Merchandise is { } account)
        {
            var paid = account.Invoices.Sum(v => v.Amount - v.Deferred);
            var products = account.Products;
            return new(account.Reexports, products[15].Imports, products[16].Imports, products[17].Imports,
                products[18].Imports, products[19].Imports, paid, account.Invoices.Sum(v => v.Deferred),
                account.Invoices.Sum(v => v.Insured), x.TradeCredit?.OutstandingUsd ?? 0);
        }
        var services = x.Other?.Services ?? 0;
        var digital = Unit(r.Labour.SkilledShare);
        var insurance = services * (.06 + defence.ShippingPremium);
        var licences = services * (.05 + .10 * digital);
        var it = services * (.12 + .22 * digital);
        var finance = services * (.1 + .1 * x.Openness);
        var advance = x.ImportsUsd * (.08 + .32 * fx.Shortage);
        var due = x.ImportsUsd - advance;
        var reExport = Math.Min(x.ImportsUsd, x.ExportsUsd) * Unit(Ratio(r.Livelihoods?.TransitCargoUsd ?? 0,
            x.ImportsUsd) + .12 * x.Openness * Unit((partners.Length - 1) / 8d));
        return new(reExport, it, finance, services - it - finance - licences - insurance, insurance, licences,
            advance, due, due * x.Credibility, x.TradeCredit?.OutstandingUsd ?? 0);
    }

    internal static EconomicReport Close(CountryState country, EconomicReport r, double quote,
        ImmutableArray<CurrencyWeight> weights, Dictionary<int, (double Sold, double Bought)> flows,
        WorldState opening, SecurityState? security, double damage, double borrowing)
    {
        var old = country.EconomyReport?.Links;
        var point = r.History[^1];
        var fx = Currency(country, r, quote, weights, borrowing);
        var partners = ImmutableArray.CreateBuilder<TradePartner>();
        foreach (var (index, pair) in flows.OrderByDescending(p => p.Value.Sold + p.Value.Bought).Take(12))
        {
            var partner = opening.Countries[index];
            var last = old?.Partners.FirstOrDefault(p => p.Country == partner.Id);
            var order = r.Suppliers.FirstOrDefault(p => p.Supplier == partner.Id);
            var filled = order is { OrderedUsd: > 0 } ? Unit(order.DeliveredUsd / order.OrderedUsd)
                : 1 - (partner.EconomyReport?.Links?.Bottleneck ?? 0);
            partners.Add(new(partner.Id, pair.Sold, pair.Bought, Ease(last?.Reliability ?? .75, filled, .2),
                (last?.Months ?? 0) + 1, partner.EconomyReport?.Funding?.Stress ?? 0));
        }
        var relationships = partners.ToImmutable();
        var military = WarEconomy(country, r, security, damage);
        var trade = Trade(r, fx, military, relationships);
        var plants = Production(country, r, fx, military, trade);
        var value = plants.Sum(p => p.Installed);
        var used = plants.Sum(p => p.Used);
        var shortage = Unit(Ratio(plants.Sum(p => p.Orders - p.Delivered), plants.Sum(p => p.Orders)));
        var capacity = Unit(Ratio(used, value));
        var efficiency = Ratio(plants.Sum(p => p.Efficiency * p.Used), used);
        var baskets = Families(country, r, military);
        var pressure = Unit(baskets.Take(2).Average(b => b.TenantBurden * (1 - b.OwnerShare)
            + b.OwnerBurden * b.OwnerShare + b.MonthlyInflation * 3) - .32);
        var (banks, credit) = Banking(country, r, baskets, plants, relationships);
        var bonds = Treasury(country, r, banks, military);
        var integration = Ease(old?.Integration ?? 0, Unit(.36 + .42 * r.External.Openness +
            .22 * r.Labour.SkilledShare - shortage - .5 * fx.Shortage), .012);
        var exposure = Unit(Ratio(r.External.ImportsUsd * quote, point.Nominal));
        var processing = Ratio(trade.ReExportUsd, r.External.ImportsUsd);
        var structure = Structure(country);
        // Existing chains need fewer additional crossings than newly linked producers.
        var room = structure.Weight * (1.9 * structure.CatchUp - .53 * structure.Established);
        var specialization = .8 * (integration * (1 + Math.Min(0, room)) + Math.Max(0, room) *
            (.3 + .7 * r.External.Openness) * (1 - fx.Shortage)) * (1 - .7 * exposure);
        var substitution = Ratio(plants.Sum(p => p.Substitution * p.Orders), plants.Sum(p => p.Orders));
        var elasticity = Ratio(plants.Sum(p => p.ImportShare * p.Orders), plants.Sum(p => p.Orders));
        var import = (1 + specialization * (.68 + .48 * elasticity + processing)) *
            Math.Clamp(1 + .12 * shortage - .28 * substitution - fx.LaggedChange * elasticity
                - .24 * fx.Shortage - .25 * military.ShippingPremium, .62, 1.24);
        var export = (1 + specialization * (1 + processing)) * Math.Clamp(1 + .22 * fx.LaggedChange
            - .34 * shortage + .14 * (.8 - capacity) - military.ShippingPremium, .52, 1.18);
        var stock = Ratio(r.Industries.Sum(i => i.Stock), point.Nominal);
        var offer = Math.Clamp(.6 + .25 * (.8 - capacity) + .05 * Math.Min(1, stock) - .25 * shortage, .18, .86);
        var sample = new EconomicSample(r.Month, point.Real, point.Prices, r.External.ExportsUsd,
            r.External.ImportsUsd, r.External.ReservesUsd, baskets.Sum(b => b.RealIncome));
        var series = (old?.Series ?? []).Add(sample);
        var shocks = old?.Shocks ?? [];
        var trigger = r.Crisis?.Hyperinflation == true ? "prices" : credit.Run > .03 ? "banks" :
            fx.Shortage > .3 ? "currency" : shortage > .32 ? "inputs" : military.Wars.Length > 0 ? "war" : "";
        if (trigger.Length > 0 && (shocks.Length == 0 || shocks[^1].Cause != trigger ||
            shocks[^1].Month.AddMonths(6) <= r.Month))
            shocks = shocks.Add(new(r.Month, trigger, series.Count > 1 ?
                Ratio(point.Real - series[^2].Output, series[^2].Output) : 0, PriceChange(r), -r.External.InterventionUsd));
        var links = new EconomicLinks(plants, relationships, trade, fx, baskets, banks, credit, bonds, military,
            Growth(country.EconomyReport, r, plants), series, shocks, shortage, offer, import, export, integration, pressure);
        var transmission = Update(country, r, links, opening, flows);
        links = links with { Cycle = transmission };
        var deferral = Ratio((old?.Baskets.Sum(b => b.Deferred) ?? 0) - baskets.Sum(b => b.Deferred),
            baskets.Sum(b => b.Consumption));
        var demand = Math.Clamp(deferral, -.03, .03) + credit.WealthEffect + bonds.FiscalImpulse - .035 * pressure - .05 * military.Rationing
            - .02 * baskets.Average(b => 1 - b.Confidence)
            - .028 * transmission.HouseholdStress - .018 * transmission.SalesPressure
            - .035 * transmission.PartnerGap - .04 * transmission.CreditScar
            + .024 * transmission.Investment - Math.Clamp(.22 * transmission.RateLag, -.012, .04)
            + Math.Min(0, .9 * transmission.ExpectedPrices);
        return r with
        {
            // The general auction is the whole order book where no
            // separate investor estimate is available. The next review
            // sees the latest closed auction, including a zero bid.
            Treasury = r.Treasury.ForeignBidShare > 0 ? r.Treasury :
                r.Treasury with { ForeignBidShare = bonds.ForeignDemand },
            Links = links,
            CapacityFactor = r.CapacityFactor * Math.Clamp(1 + (.12 - .095 * structure.Weight) * (efficiency - 1)
                - (.05 - .025 * structure.Weight) * shortage -
                .10 * military.Conversion - military.SkillLoss + .03 * military.Relocated
                - .035 * transmission.SkillLoss - .015 * transmission.ContractLoss, .8, 1.09),
            DemandFactor = r.DemandFactor * Math.Clamp(1 + demand, .9, 1.06),
            Finance = r.Finance with
            {
                RunShare = Math.Max(r.Finance.RunShare, credit.Run),
                DefaultPremium = Math.Max(r.Finance.DefaultPremium, .008 * banks.Average(b => b.Stress)
                    + .012 * transmission.ForcedSales + .004 * transmission.CreditScar)
            }
        };
    }
}
