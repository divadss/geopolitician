using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class EconomicLinksModel
{
    internal static long Acquisitions(IndustryBranch? firm, Producer? plant) => firm == null || plant == null ? 0 :
        (long)Math.Floor(firm.Small * Math.Min(.004, .008 * plant.Risk * (1 - firm.Concentration)));

    private static double DraftWeight(string branch) => branch switch
    {
        "Metals" or "Electronics" or "Energy" or "Machinery" => .45,
        "Agriculture" or "Transport" => .75,
        _ => 1
    };

    // The six input groups clear against last month's available supplies. Allocate
    // supplier invoices by output within each group. Every payable has one creditor.
    private static ImmutableArray<Producer> Production(CountryState c, EconomicReport r, CurrencyLedger fx,
        DefenceEconomy war, TradeSettlement trade)
    {
        var old = c.EconomyReport?.Links;
        var point = r.History[^1];
        var output = Math.Max(1e-8, point.Nominal);
        var industry = r.Industries;
        var total = industry.Sum(i => Math.Max(0, i.ValueAdded));
        var workforce = industry.Sum(i => i.Workers * DraftWeight(i.Name));
        var administration = (c.Society?.Administration ?? 55) / 100;
        var training = Unit(r.Labour.SkilledShare + 6 * Ratio(r.Labour.Retrained, r.Labour.Workforce));
        var research = Unit(30 * Ratio(r.Treasury.Research, output));
        var transfer = Unit((r.External.InvestmentInUsd * 10 + (r.External.Other?.Equipment ?? 0)
            + trade.LicencesUsd) * fx.Quote / output);
        var previousPlants = old?.Producers.ToDictionary(p => p.Name);
        var previousBranches = c.EconomyReport?.Industries.ToDictionary(f => f.Name);
        var priceFactor = 1 + PriceChange(r);
        var infrastructure = Unit((c.Development?.Observation.EnergyCoverage ?? 1) * (1 - war.SkillLoss));
        var absorption = Unit((training + administration + infrastructure) / 3);
        var frontier = Unit(.17 + .53 * absorption + .25 * research + .24 * transfer);
        var results = ImmutableArray.CreateBuilder<Producer>(industry.Length);
        Span<double> production = stackalloc double[6];
        Span<double> disruptions = stackalloc double[6];
        Span<double> claims = stackalloc double[6];
        Span<double> writeoffs = stackalloc double[6];
        foreach (var b in industry)
        {
            var group = SectorNetwork.Group(b.Name);
            var prior = previousPlants?.GetValueOrDefault(b.Name);
            var weight = Math.Max(0, b.ValueAdded);
            production[group] += weight;
            if (prior != null) disruptions[group] += weight * Unit(.4 * prior.Risk +
                .5 * Ratio(prior.Backlog, prior.Orders + prior.Backlog) + prior.Priority);
        }
        foreach (var b in industry)
        {
            var group = SectorNetwork.Group(b.Name);
            var prior = previousPlants?.GetValueOrDefault(b.Name);
            var last = previousBranches?.GetValueOrDefault(b.Name);
            var value = Math.Max(0, b.ValueAdded);
            var foreign = Unit(Ratio(r.Livelihoods?.ForeignValueAddedUsd ?? 0, output / fx.Quote));
            var management = 1 + b.PublicShare * (.2 * administration - .14)
                + (1 - b.PublicShare) * (.04 * (1 - b.Concentration) + .08 * foreign * training);
            var wear = group == 4 ? .012 : group == 2 ? .003 : .005;
            var deflator = Math.Max(.001, point.Prices);
            var renewal = Math.Min(Math.Max(0, b.Investment), b.Capital * wear * deflator);
            var expansion = Math.Max(0, b.Investment - renewal);
            var age = Math.Clamp(((prior?.AgeYears ?? 1 / (24 * wear)) + 1d / 12)
                * (1 - Unit(Ratio(b.Investment, b.Capital * deflator))), 0, 60);
            var scar = Unit((prior?.Scarring ?? 0) * .985 + .008 * Unit(1 - Ratio(renewal, b.Capital * wear * deflator))
                - .08 * Ratio(expansion, b.Capital * deflator));
            var technology = prior?.Technology ?? .4;
            // Imitation loses effectiveness near the frontier. Further gains depend on research adoption.
            technology = Ease(technology, frontier, .015 * absorption * (1 - technology + research * management));
            var scale = Math.Sqrt(Unit(Ratio(expansion, b.Capital * deflator)));
            var fatigue = Unit((Ratio(b.WorkedHours, b.Workers) - 176) / 80);
            var small = .84 + .18 * training;
            var medium = .97 + .09 * technology;
            var large = 1 + .21 * technology - .1 * b.Concentration;
            var size = Ratio(b.Small * small + 10 * b.Medium * medium + 80 * b.Large * large,
                b.Small + 10d * b.Medium + 80d * b.Large);
            var efficiency = management * (size > 0 ? size : 1) * Math.Clamp(1 + .5 * (technology - .4)
                + .23 * scale - .1 * fatigue - .16 * scar - .003 * (age - 8), .65, 1.55);
            var drafted = war.Mobilized * Ratio(b.Workers * DraftWeight(b.Name), workforce);
            var priority = war.Conversion * (1 - DraftWeight(b.Name)) * .45;
            var critical = b.Name switch { "Vehicles" => 7, "Electronics" => 10, "Machinery" => 5, "Chemicals" => 0, "Textiles" => 4, _ => -1 };
            var factor = 1d;
            if (r.Merchandise is { } account && critical >= 0)
            {
                var material = account.Products[critical];
                factor = 1 - .6 * Unit(Ratio(material.Unmet, material.Demand)) - .08 * material.Substitution;
            }
            var import = Unit((group is 1 or 4 ? .42 : .16) * (.4 + r.External.Openness));
            var cost = group is 0 or 2 ? .22 : group == 4 ? .65 : .44;
            var substitute = Unit((prior?.Substitution ?? 0) * .9 + .1 * absorption *
                Unit(fx.Shortage + Math.Max(0, fx.LaggedChange) * cost + war.BlackMarket));
            import *= 1 - substitute;
            var buffer = c.Development?.Stocks;
            var strain = buffer?.Pressure ?? 0;
            var lead = 1 + import * (1 + 4 * fx.Shortage + 3 * war.ShippingPremium +
                (buffer == null ? 0 : .8 * (1 - buffer.Reliability) + .4 * buffer.Concentration * strain));
            var stock = (prior?.Inputs ?? 0) * priceFactor;
            double orders = 0, delivered = 0, required = 0, payable = 0, foreignInputs = 0;
            for (int j = 0; j < production.Length; j++) required += SectorNetwork.Input(group, j) * value;
            var request = Math.Max(0, required * (1 + .35 * lead) - stock + .5 * (prior?.Backlog ?? 0));
            for (int j = 0; j < production.Length; j++)
            {
                var order = request * Ratio(SectorNetwork.Input(group, j) * value, required);
                var domestic = production[j] > 0 ? order * (1 - import) * (1 - Unit(Ratio(disruptions[j], production[j]))) : 0;
                var imported = order * import * factor * Unit((r.External.Other?.InputCoverage ?? 1) *
                    (1 - cost * fx.Shortage - .25 * war.ShippingPremium - cost * strain));
                orders += order;
                delivered += domestic + imported;
                claims[j] += domestic * .5;
                payable += domestic * .5;
                foreignInputs += imported;
                writeoffs[j] += domestic * .5 * (prior?.Risk ?? 0) * .15;
            }
            var inventory = Math.Max(0, stock + delivered - required);
            var coverage = required > 0 ? Unit((stock + delivered) / required) : 1;
            var installed = Math.Max(value, (prior?.Installed ?? value / .8) * priceFactor
                * (1 - wear + Math.Min(.04, Ratio(b.Investment, b.Capital * deflator))));
            var operable = Math.Max(value, installed * (1 - .18 * scar - priority - .3 * (1 - coverage)
                - Unit(Ratio(drafted, b.Workers))));
            var loans = r.Finance.BusinessLoans * Ratio(value, total);
            var risk = Unit(.25 * (1 - coverage) + .12 * scar + .35 * Unit(Ratio(-b.Profit, value)) +
                .25 * Unit(Ratio(loans * (c.Banking?.NewLoanRate ?? 0) / 12, value)) + .15 * fx.Shortage * import);
            var equity = Math.Clamp((prior?.EquityIndex ?? 100) * (1 + Math.Clamp(.008 * Ratio(b.Profit, value)
                + .01 * (efficiency - 1) - .04 * risk - .008 * (old?.Bonds.Crowding ?? 0), -.12, .08)), .01, 1e7);
            results.Add(new(b.Name, installed, operable, value, inventory, orders, delivered, Math.Max(0, orders - delivered),
                delivered > 0 ? Unit(foreignInputs / delivered) : 0, substitute, lead, prior?.Cash ?? value * .5,
                0, payable, loans, 0, risk,
                Math.Min(b.Closed, Acquisitions(last, prior)), small, medium, large, management, age, renewal,
                expansion, technology, scar, efficiency, equity, drafted, priority));
        }
        for (int i = 0; i < results.Count; i++)
        {
            var p = results[i];
            var prior = previousPlants?.GetValueOrDefault(p.Name);
            var j = SectorNetwork.Group(p.Name);
            var share = Ratio(p.Used, production[j]);
            var loss = writeoffs[j] * share;
            var receivable = claims[j] * share;
            var due = p.Payable;
            var cash = p.Cash + industry[i].Profit - loss + (prior?.Receivable ?? 0) - receivable +
                due - (prior?.Payable ?? 0) + p.Loans - (prior?.Loans ?? p.Loans);
            results[i] = p with
            {
                Receivable = receivable,
                Payable = due,
                Loss = loss,
                Cash = Math.Clamp(cash, 0, p.Used * 3),
                Risk = Unit(p.Risk + .5 * Unit(Ratio(-cash, p.Used)))
            };
        }
        return results.MoveToImmutable();
    }

    private static ImmutableArray<GrowthContribution> Growth(EconomicReport? previous, EconomicReport r,
        ImmutableArray<Producer> plants)
    {
        if (previous?.Links == null || previous.History[^1].Real <= 0) return [];
        var growth = r.History[^1].Real / previous.History[^1].Real - 1;
        static double Change(double a, double b) => b > 0 ? a / b - 1 : 0;
        var labour = .62 * Change(r.Industries.Sum(b => b.WorkedHours), previous.Industries.Sum(b => b.WorkedHours));
        var capital = .38 * Change(r.Industries.Sum(b => b.Capital), previous.Industries.Sum(b => b.Capital));
        var tech = Change(plants.Average(p => p.Efficiency), previous.Links.Producers.Average(p => p.Efficiency));
        return [new("labour", labour), new("capital", capital), new("technology", tech),
            new("utilizationResidual", growth - labour - capital - tech)];
    }
}
