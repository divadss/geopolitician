using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MarketDynamics
{
    // The policy instrument and the inflation gap are annual rates. Close only
    // part of the gap to the desired rate each month. Adding the annual signal
    // repeatedly would preserve a crisis rate even after inflation returned to target.
    internal static double PolicyRate(double current, double target, double inflation, double independence,
        double quarterGrowth)
    {
        const double realNeutral = .0125;
        var inflationResponse = 1.10 + .40 * independence;
        var activity = .20 * Math.Clamp(quarterGrowth, -.05, .05);
        var desired = Math.Max(0, target + realNeutral + inflationResponse * (inflation - target) + activity);
        return current + .08 * (desired - current);
    }

    internal static (double Rate, double? Lending) MonetaryPolicy(CurrencyState currency, double target,
        double inflation, double independence, double activity, double unemploymentGap)
    {
        var current = currency.PolicyRate;
        var response = currency.Id switch
        {
            "USD" => (.009, .24, 1.65, .20),
            "EUR" => (.013, .105, .28, .14),
            "JPY" => (.002, .09, .55, .10),
            "GBP" => (.021, .16, .55, .25),
            "CAD" or "AUD" or "CHF" or "KRW" => (.016, .13, .50, .22),
            _ => (0d, 0d, 0d, 0d)
        };
        var (neutral, speed, jobs, lag) = response;
        if (speed == 0) return (PolicyRate(current, target, inflation, independence, activity), null);
        var desired = Math.Clamp(target + neutral + (1.1 + .4 * independence) * (inflation - target)
            + .35 * Math.Clamp(activity, -.05, .05) - jobs * unemploymentGap, 0, .18);
        var prior = currency.TransmittedRate ?? current;
        return (current + speed * (desired - current), prior + lag * (current - prior));
    }

    internal const double ExchangePressureResponse = .085;
    internal static double LimitExchangePressure(double pressure) => Math.Clamp(pressure, -.25, .25);

    // After a peg breaks, a liquidity premium can overshoot the equilibrium
    // price. As the real exchange rate falls, the premium must dissipate:
    // an empty reserve account alone cannot trigger a fresh collapse each month.
    internal static double CurrencyRun(double pressure, double reserves, double imports, double correction)
    {
        if (imports <= 0) return 0;
        var shortage = Math.Clamp(1 - reserves / imports, 0, 1);
        var remaining = Math.Clamp(1 + correction / .02, 0, 1);
        return .08 * Math.Clamp((pressure - .04) * 4, 0, 1) * shortage * remaining;
    }

    // A positive domestic minus reference spread lowers local units per reference unit.
    // Model partial monthly pass-through of the annual spread. Cap the spread
    // before scaling by access so extreme crisis rates cannot bypass controls.
    internal static double InterestRateEffect(double policySpread, double openness) =>
        -.30 * Math.Clamp(policySpread, -.12, .12) / 12 * Math.Clamp(openness, 0, 1);

    // Do not infer productivity from hiring alone or from layoffs in a contraction.
    internal static double? ProductivityGrowth(ImmutableArray<EconomicPoint> history)
    {
        if (history.Length < 13) return null;
        var current = history[^1];
        var previous = history[^13];
        if (previous.Real <= 0 || current.EmployedPeople <= 0 || previous.EmployedPeople <= 0) return null;
        return current.Real / previous.Real * Math.Min(1, previous.EmployedPeople / current.EmployedPeople) - 1;
    }

    // Part of inflation in a growing economy reflects the higher relative
    // price of local services. Only the remainder weakens external purchasing power.
    internal static double DomesticAppreciation(double? growth, double? inflation, double stress, int growthMonths = 12)
    {
        if (growth == null || inflation == null) return 0;
        var gain = Math.Clamp(.40 * (growth.Value - .01), 0, .015);
        return Math.Min(gain, Math.Max(0, inflation.Value)) * (1 - Math.Clamp(stress, 0, 1)) *
            Math.Clamp(growthMonths / 12d, 0, 1) / 12;
    }

    internal static double RealSpread(double nominal, double? inflation, double? reference, int months)
    {
        if (inflation == null || reference == null) return nominal;
        // Investors partly discount persistent differences in expected inflation.
        // Do not turn a single crisis print into an unlimited currency shock.
        var weight = .6 * Math.Clamp((months - 60) / 96d, 0, 1);
        return nominal - weight * Math.Clamp(inflation.Value - reference.Value, -.08, .08);
    }

    internal static double SpendingFromSavings(double savings, double income, double employment, double stress)
    {
        if (income <= 0) return 0;
        var precaution = 3 + 6 * Math.Clamp((.95 - employment) / .25, 0, 1);
        var available = Math.Max(0, savings - precaution * income);
        return (1 - stress) * Math.Min(.06 * income, .0025 * available);
    }

    // Use the area basket already published at the start of the month.
    // Avoid a sudden change in FX expectations for a single crisis print.
    internal static double ReferenceInflation(double weighted, double output) => output <= 0
        ? .02 / 12 : Math.Pow(1 + Math.Clamp(weighted / output, -.06, .10), 1d / 12) - 1;

    // The trade, foreign exchange and production models use one dollar basket.
    internal static double DollarPrices(int months) => Math.Pow(1.02, Math.Max(0, months) / 12d);

    internal static double Indexation(double trend, int months)
    {
        // Stagger contract renewal after the opening window. Integrate the
        // linear transition in log rates rather than repricing past months.
        var years = months / 12d;
        var renewal = Math.Min(9, years);
        var domestic = renewal * renewal / 18 + (years - renewal);
        // Do not extrapolate the opening inflation premium forever. After
        // 25 indexed years its contribution decays with a ten-year time scale.
        if (years > 25) domestic += 10 * (1 - Math.Exp(-(years - 25) / 10)) - (years - 25);
        return Math.Pow(1.02, years - domestic) * Math.Pow(1 + trend, domestic);
    }

    internal static double PriceTrend(CountryDefinition country, int openingYear, bool anchored)
    {
        // Use the median of the opening window so a single devaluation
        // cannot turn into permanently compounding wage indexation.
        var rates = (country.Historical ?? []).Where(y => y.Year >= openingYear && y.Year < openingYear + 5 &&
            y.Inflation.HasValue).Select(y => y.Inflation!.Value).Order().ToArray();
        var group = EconomicPeers.Group(country.Id);
        var normal = group switch
        {
            "advanced" => .022,
            "industrializing" => .046,
            "agrarian" => .053,
            "resources" => .043,
            _ => .033
        };
        var typical = rates.Length >= 3 ? (rates[(rates.Length - 1) / 2] + rates[rates.Length / 2]) / 2 :
            country.Regions.FirstOrDefault()?.OpeningInflation ?? normal;
        var trend = .02 + .90 * (normal - .02) + .25 * (Math.Clamp(typical, -.01, .12) - normal);
        if (anchored) trend = .022 + .25 * (trend - .022);
        return Math.Clamp(trend, .01, .085);
    }

    // Pressure is a flow. Without a level response, even modest persistent
    // outflows compound into an unbounded real depreciation. Use the prior
    // domestic basket and the same dollar deflator as imported goods.
    internal static double ExchangeCorrection(double relativeQuote, double domesticPrices, int months, double dollarIndex = 0)
    {
        if (relativeQuote <= 0 || domesticPrices <= 0) return 0;
        var foreignPrices = dollarIndex > 0 ? dollarIndex : DollarPrices(months);
        var gap = Math.Log(relativeQuote * foreignPrices / domesticPrices);
        var band = Math.Log(1.16);
        return Math.Clamp(.04 * (Math.Clamp(gap, -band, band) - gap), -.04, .04);
    }

    // One world basket in opening-price units. Supply and demand for the non-food
    // indices are relative to one normal month, so stocks are measured in months.
    public static CommodityExchange Commodities(WorldState world, CommodityExchange? previous, double foodBase)
    {
        var countries = world.Countries.Where(c => c.Development is not null).ToArray();
        var output = Math.Max(.001, countries.Sum(c => c.Development!.Observation.RealOutputUsd));
        double Average(Func<Development, double> read) =>
            countries.Sum(c => read(c.Development!) * c.Development!.Observation.RealOutputUsd) / output;
        var energy = Average(d => d.Observation.EnergyCoverage);
        var supply = Average(d => d.InputCoverage);
        var investment = Math.Clamp(Average(d => d.InvestmentShare) - .2, -.15, .2);
        var travel = world.Tourism?.Flows.Sum(flow => flow.OvernightTrips + (double)flow.DayTrips) ?? 0;
        var trips = Math.Clamp(travel / Math.Max(1, countries.Sum(c => (double)c.Development!.Observation.Population)), 0, .1);
        var markets = ImmutableArray.CreateBuilder<ResourceIndex>();
        void Quote(string name, double produced, double consumed)
        {
            if (world.Power is { } power && markets.Count < 3)
            {
                var k = markets.Count;
                var fuels = power.Countries.Values.Select(p => p.Fuels[k]).ToArray();
                var demand = Math.Max(.001, fuels.Sum(f => f.Demand));
                markets.Add(new(name, power.Prices[k], fuels.Sum(f => f.Production) / demand, 1, fuels.Sum(f => f.Closing) / demand));
                return;
            }
            var old = previous?.Markets.FirstOrDefault(m => m.Name == name);
            var price = old?.Price ?? 1;
            var available = Math.Max(.1, produced + .22 * (price - 1));
            var orders = Math.Max(.1, consumed - .14 * (price - 1));
            var stock = Math.Clamp((old?.Stock ?? 1) + available - orders, 0, 3);
            var target = 1 + .6 * (orders - available) + .12 * (1 - stock);
            markets.Add(new(name, Math.Clamp(.77 * price + .23 * target, .45, 2.8), available, orders, stock));
        }
        Quote("Oil", energy, 1 + trips + .2 * investment);
        Quote("Natural gas", .65 * energy + .35 * supply, 1 + .35 * investment);
        Quote("Coal", .8 * energy + .2, 1 + .5 * investment);
        Quote("Iron ore", .8 * supply + .2 * energy, 1 + investment);
        Quote("Copper", .6 * supply + .4 * energy, 1 + .7 * investment + trips);
        var timber = countries.Where(c => c.Primary != null).Select(c => c.Primary!.Timber).ToArray();
        if (timber.Length == 0) Quote("Timber", .9 + .1 * supply, 1 + .6 * investment);
        else markets.Add(new("Timber", timber[0].Price, timber.Sum(t => t.Produced),
            timber.Sum(t => t.Demand), timber.Sum(t => t.Closing)));
        Quote("Industrial materials", supply, 1 + .85 * investment);
        if (world.FoodMarket is { } food && foodBase > 0)
        {
            var accounts = world.Regions.Select(r => r.Accounts!.Food).OfType<FoodAccounts>().ToArray();
            markets.Add(new("Food", food.UnitPriceUsd / foodBase, accounts.Sum(f => f.Harvest),
                accounts.Sum(f => f.Demand), accounts.Sum(f => f.ClosingStock)));
        }
        return new(markets.ToImmutable(), .45 * markets[0].Price + .35 * markets[1].Price + .2 * markets[2].Price,
            markets.Skip(3).Take(4).Average(item => item.Price));
    }

    public static HousingMarket Housing(HousingMarket? old, long population, long openingCapacity, double investment,
        double reference, double rate, double employment, double creditShare, double householdSize = 2.55, double damage = 0, double annualPressure = 0,
        double location = 1, double visitorLoad = 0, double? initialRent = null, double incomeLevel = 1, double construction = 1, Transmission? cycle = null)
    {
        var required = Math.Max(1, population / householdSize);
        var openingHomes = old?.Homes ?? Math.Max(required, openingCapacity / householdSize);
        var oldPrice = old?.Price ?? location;
        var intensity = Math.Clamp(investment / Math.Max(.001, reference) * 5, 0, 2);
        var built = openingHomes * .0014 * intensity * Math.Clamp(oldPrice - .8 * rate, .3, 2.4);
        // Under sustained inflows a larger share of fixed investment goes to dwellings.
        // Only respond when existing vacancies cannot absorb the next few months.
        var tight = Math.Clamp((required / openingHomes - .95) / .04, 0, 1);
        var financed = Math.Clamp(1.8 * intensity / (1 + 3 * Math.Max(0, rate)), 0, 1);
        var overcrowding = Math.Max(0, required / openingHomes - 1);
        built += openingHomes * Math.Clamp(annualPressure + overcrowding - .01, 0, .09) / 12 * tight * financed;
        built *= construction;
        var distress = cycle?.ForcedSales ?? 0;
        var delays = Math.Clamp(.5 * (cycle?.CreditScar ?? 0) + .3 * distress, 0, .85);
        var unfinished = old?.Unfinished ?? 0;
        var completed = unfinished * .18 * (1 - delays);
        unfinished = unfinished * .995 - completed + built * delays;
        built = built * (1 - delays) + completed;
        var sales = Math.Min(openingHomes * .015, openingHomes * distress * .008 *
            Math.Clamp(old?.MortgageBurden ?? 0, 0, 1));
        var homes = Math.Max(1, openingHomes * .9995 + built);
        var usable = Math.Max(1, homes * (1 - damage) * (1 - Math.Min(.07, .16 * visitorLoad)));
        var vacancy = Math.Max(0, 1 - required / usable);
        var tightness = Math.Clamp(required / usable - .94, -.25, .25);
        var momentum = Math.Clamp(.09 * tightness + .003 * creditShare - .035 * (rate - .05)
            - .014 * (.9 - employment) - .006 * (oldPrice - location) - 3 * sales / openingHomes
            - .014 * Math.Max(0, (old?.MortgageBurden ?? 0) - .45) * Math.Min(1, creditShare), -.04, .035);
        var price = Math.Clamp(oldPrice * (1 + momentum), .35, 4);
        var baseRent = old?.Rent ?? initialRent ?? location;
        var rent = Math.Clamp(baseRent * (1 + .04 * tightness) + .015 * (price - baseRent), .45, 3.5);
        var income = Math.Max(.5, employment / .9 * incomeLevel);
        var cost = .23 * rent / income;
        var mortgage = .22 * price * (1 + 6 * (rate - .05)) / income;
        // An expensive state is not automatically in a bubble on the first day.
        var normalPrice = initialRent.HasValue ? location : 1;
        var normalRent = initialRent ?? 1;
        return new(homes, built, vacancy, price, rent, cost, mortgage,
            oldPrice > 1.25 * normalPrice && momentum < -.005 ? "Correction" :
            price > 1.45 * normalPrice && price / rent > 1.1 * normalPrice / normalRent ? "Bubble risk" :
            cost > .32 || required > usable ? "Shortage" : vacancy > .17 ? "Excess supply" : "Balanced")
        { Unfinished = unfinished, ForcedSales = sales };
    }

    public static double Informality(CountryState country) =>
        Math.Clamp(.38 - .003 * (country.Institutions?.Practice.Axes.Economic.Contracts ?? 60)
            + .12 * (1 - (country.Development?.Observation.Employment ?? .9))
            + .35 * (country.Access?.InformalShare ?? 0)
            + .035 * (country.Progress?.Review?.Affairs?.Production.Hidden ?? 0)
            + (country.Progress?.Review?.Network?.InformalPressure ?? 0)
            - (country.Society?.Civic?.Formalization ?? 0), .04, .5);

    // Only the producer-only turnover levy falls due on wholesale
    // goods at release. Service receipts, government, consumer taxes
    // and the retailer's margin are outside that base.
    internal static double WholesaleOutput(ProductionAccounts? p, double opening) =>
        p == null ? .80 * opening : Math.Max(0, p.Industry.GrossOutput + p.Agriculture + p.Energy);

    public static TaxReceipts Collect(double earnings, double capital, double energy, double customs, CountryState government) =>
        Collect(earnings, capital, energy, customs, government, out _);

    public static TaxReceipts Collect(double earnings, double capital, double energy, double customs,
        CountryState government, out double profitTransferTax, double? extractionLevy = null, double activity = 0, double cash = 0, double? operatingProfit = null,
        double? wholesaleOutput = null)
    {
        var practice = government.Institutions?.Practice;
        var share = practice?.Ownership.Industry;
        var publicRatio = share is null ? .2 : share.Public / Math.Max(.001, share.Total);
        var links = government.EconomyReport?.Links;
        var avoidance = Math.Clamp(Informality(government) + .12 * (links?.Bonds.Evasion ?? 0)
            + .25 * (links?.Defence.BlackMarket ?? 0), 0, .8);
        var schedule = government.PublicAccounts?.Law.Taxes;
        if (schedule != null)
            avoidance = Math.Clamp(avoidance + .2 * (.7 - PublicRevenue.Capacity(government, schedule)), .01, .85);
        // A producer levy is due on turnover before determining the
        // operating result. The establishment never earns that amount.
        // Principal reduces cash, whereas interest reduces the tax base too.
        var basis = schedule is { Standard: 0, Reduced: 0 } ? wholesaleOutput ?? activity : activity;
        var production = Math.Max(0, basis) * (schedule?.ProductionRate ?? 0);
        var profit = Math.Max(0, (operatingProfit ?? earnings) - production);
        var corporate = profit * (schedule?.TaxableProfit ?? 1) * (schedule?.Company ?? .023 + .025 * (practice?.Axes.Redistribution ?? 50) / 100);
        var deductions = corporate * (schedule?.Deductions ?? 0);
        corporate -= deductions;
        corporate *= 1 + .08 * government.Effect("Tax reform");
        var domesticCorporate = corporate;
        if (government.Progress?.Finance is { } finance)
        {
            var output = Math.Max(.001, government.Development?.Observation.NominalOutputUsd ?? 0);
            var net = (finance.HostedUsd - finance.ShiftedUsd) / output;
            corporate *= Math.Clamp(1 + 4 * net, .75, 1.25);
        }
        var property = capital * (schedule?.Property ?? .000045);
        var fees = Math.Max(0, activity) * (schedule?.Fees ?? 0);
        var resource = extractionLevy ?? energy * .018;
        var resourceDividends = 0d;
        var dividends = Math.Max(0, earnings - production) * publicRatio * (schedule?.DividendRate ?? .04);
        if (extractionLevy.HasValue && ExporterProfile.For(government.Id) is { PublicTake: > .1 })
        {
            // State producers distribute part of the assessed share as dividends.
            // These are two components of one claim against the same operating surplus.
            resourceDividends = resource * .35;
            dividends += resourceDividends;
            resource *= .65;
        }
        var levy = 1 + .2 * (links?.Defence.Conversion ?? 0);
        corporate *= levy;
        domesticCorporate *= levy;
        var assessed = corporate + property + resource + dividends + fees + production;
        var administration = government.Society?.Administration ?? 55;
        var corruption = government.Politics?.Power.Corruption ?? 35;
        var collected = customs * Math.Clamp(.72 + .003 * administration - .003 * corruption, .35, 1);
        var collectible = assessed * (1 - avoidance) + collected;
        // Customs and recurrent property bills remain payable in a loss
        // month. Limit recourse to the enterprise's own liquid reserves.
        var liquidity = Math.Min(Math.Max(0, .35 * cash), collected + property + fees + production +
            (operatingProfit.HasValue ? corporate : 0));
        var paid = collectible > 0 ? Math.Min(1, (earnings + liquidity) / collectible) : 0;
        var fraction = paid * (1 - avoidance);
        profitTransferTax = (corporate - domesticCorporate) * fraction;
        return new(corporate * fraction, property * fraction, resource * fraction, collected * paid,
            dividends * fraction, Math.Max(0, assessed + customs - collectible * paid))
        {
            Fees = fees * fraction,
            Deductions = deductions,
            Production = production * fraction,
            ResourceDividends = resourceDividends * fraction
        };
    }

    public static double? Growth(double value, double basis) => basis > 0 ? value / basis - 1 : null;

    public static (string Phase, double? Annual, double? Quarter) Activity(ImmutableArray<EconomicPoint> history,
        double jobs, double? inflation, bool bubble)
    {
        var n = history.Length;
        var annual = n >= 13 ? Growth(history[^1].Real, history[^13].Real) : null;
        if (n < 6) return ("Establishing baseline", annual, null);
        double Quarter(int lag) => history.Skip(n - lag - 3).Take(3).Sum(p => p.Real);
        var q = Growth(Quarter(0), Quarter(3));
        var last = n >= 9 ? Growth(Quarter(3), Quarter(6)) : null;
        var phase = annual < -.1 && q < 0 && last < 0 ? "Depression"
            : q < 0 && last < 0 ? "Recession" : q < 0 ? "Slowdown" : last < 0 ? "Recovery"
            : jobs > .94 && (inflation > .06 || bubble) ? "Overheating"
            : jobs > .94 && q > .01 ? "Boom" : "Expansion";
        return (phase, annual, q);
    }
}
