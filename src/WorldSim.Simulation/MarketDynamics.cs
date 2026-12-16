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

    // A positive domestic minus reference spread lowers local units per reference unit.
    // Model partial monthly pass-through of the annual spread. Cap the spread
    // before scaling by access so extreme crisis rates cannot bypass controls.
    internal static double InterestRateEffect(double policySpread, double openness) =>
        -.30 * Math.Clamp(policySpread, -.12, .12) / 12 * Math.Clamp(openness, 0, 1);

    // Pressure is a flow. Without a level response, even modest persistent
    // outflows compound into an unbounded real depreciation. Use the prior
    // domestic basket and the same dollar deflator as imported goods.
    internal static double ExchangeCorrection(double relativeQuote, double domesticPrices, int months)
    {
        if (relativeQuote <= 0 || domesticPrices <= 0) return 0;
        var foreignPrices = Math.Pow(1.02, Math.Clamp(months, 0, 360) / 12d);
        var gap = Math.Log(relativeQuote * foreignPrices / domesticPrices);
        var band = Math.Log(1.20);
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
        Quote("Timber", .9 + .1 * supply, 1 + .6 * investment);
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
        double location = 1, double visitorLoad = 0, double? initialRent = null, double incomeLevel = 1, double construction = 1)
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
        var homes = Math.Max(1, openingHomes * .9995 + built);
        var usable = Math.Max(1, homes * (1 - damage) * (1 - Math.Min(.07, .16 * visitorLoad)));
        var vacancy = Math.Max(0, 1 - required / usable);
        var tightness = Math.Clamp(required / usable - .94, -.25, .25);
        var momentum = Math.Clamp(.09 * tightness + .003 * creditShare - .035 * (rate - .05)
            - .014 * (.9 - employment) - .006 * (oldPrice - location), -.04, .035);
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
            cost > .32 || required > usable ? "Shortage" : vacancy > .17 ? "Excess supply" : "Balanced");
    }

    public static double Informality(CountryState country) =>
        Math.Clamp(.38 - .003 * (country.Institutions?.Practice.Axes.Economic.Contracts ?? 60)
            + .12 * (1 - (country.Development?.Observation.Employment ?? .9))
            + .35 * (country.Access?.InformalShare ?? 0)
            - (country.Society?.Civic?.Formalization ?? 0), .04, .5);

    public static TaxReceipts Collect(double earnings, double capital, double energy, double customs, CountryState government) =>
        Collect(earnings, capital, energy, customs, government, out _);

    public static TaxReceipts Collect(double earnings, double capital, double energy, double customs,
        CountryState government, out double profitTransferTax, double? extractionLevy = null)
    {
        var practice = government.Institutions?.Practice;
        var share = practice?.Ownership.Industry;
        var publicRatio = share is null ? .2 : share.Public / Math.Max(.001, share.Total);
        var avoidance = Informality(government);
        var corporate = earnings * (.023 + .025 * (practice?.Axes.Redistribution ?? 50) / 100);
        corporate *= 1 + .08 * government.Effect("Tax reform");
        var domesticCorporate = corporate;
        if (government.Progress?.Finance is { } finance)
        {
            var output = Math.Max(.001, government.Development?.Observation.NominalOutputUsd ?? 0);
            var net = (finance.HostedUsd - finance.ShiftedUsd) / output;
            corporate *= Math.Clamp(1 + 4 * net, .75, 1.25);
        }
        var property = capital * .000045;
        var resource = extractionLevy ?? energy * .018;
        var dividends = earnings * publicRatio * .04;
        if (extractionLevy.HasValue && ExporterProfile.For(government.Id) is { PublicTake: > .1 })
        {
            // State producers distribute part of the assessed share as dividends.
            // These are two components of one claim against the same operating surplus.
            dividends += resource * .35;
            resource *= .65;
        }
        var assessed = corporate + property + resource + dividends;
        var administration = government.Society?.Administration ?? 55;
        var corruption = government.Politics?.Power.Corruption ?? 35;
        var collected = customs * Math.Clamp(.72 + .003 * administration - .003 * corruption, .35, 1);
        var collectible = assessed * (1 - avoidance) + collected;
        var paid = collectible > 0 ? Math.Min(1, earnings / collectible) : 0;
        var fraction = paid * (1 - avoidance);
        profitTransferTax = (corporate - domesticCorporate) * fraction;
        return new(corporate * fraction, property * fraction, resource * fraction, collected * paid,
            dividends * fraction, Math.Max(0, assessed + customs - collectible * paid));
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
