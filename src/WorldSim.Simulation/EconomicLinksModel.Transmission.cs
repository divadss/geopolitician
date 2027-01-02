using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class EconomicLinksModel
{
    // Only the partner's opening report is visible. One pass over settled
    // trade edges, no additional country-by-country search.
    internal static Transmission Update(CountryState c, EconomicReport r, EconomicLinks links,
        WorldState opening, Dictionary<int, (double Sold, double Bought)> flows)
    {
        var old = c.EconomyReport;
        var last = old?.Links?.Cycle;
        var point = r.History[^1];
        var x = r.External;
        var fx = links.Fx;
        var nominal = Math.Max(.001, point.Nominal);
        double loss = 0, exposure = 0, exposureRisk = 0, bankLoss = 0, shock = 0;
        foreach (var (index, pair) in flows)
        {
            if (opening.Countries[index].EconomyReport is not { } foreign) continue;
            var share = Unit(Ratio(pair.Sold, x.ExportsUsd));
            exposure = Math.Max(exposure, share);
            var recession = Math.Clamp(-(foreign.QuarterGrowth ?? 0), -.04, .18);
            var cuts = Math.Max(0, -(foreign.Links?.Bonds.FiscalImpulse ?? 0));
            var risk = foreign.Funding?.Stress ?? 0;
            loss += share * (recession + 2 * cuts);
            exposureRisk += share * share * risk;
            bankLoss += Unit(Ratio(pair.Bought, x.ImportsUsd)) * (foreign.Crisis?.BankingStress ?? 0);
            shock += Unit(Ratio(pair.Bought, x.ImportsUsd)) * Math.Clamp(foreign.Crisis?.MonthlyInflation ?? 0, 0, .12);
        }
        var tradable = Unit(Ratio(x.ExportsUsd * fx.Quote, nominal));
        var gap = Ease(last?.PartnerGap ?? 0, tradable * (loss + .12 * exposureRisk), .3);
        var inventory = Ratio(r.Industries.Sum(i => i.Stock), nominal);
        var previousStock = old == null ? inventory : Ratio(old.Industries.Sum(i => i.Stock), old.History[^1].Nominal);
        var excess = Unit((inventory - previousStock) * 2 + Math.Max(0, inventory - .6));
        var sales = Ease(last?.SalesPressure ?? 0, Unit(excess + 3 * gap + .8 * (1 - r.DemandFactor)
            - 2 * (r.QuarterGrowth ?? 0)), .18);
        var slack = Ease(last?.Slack ?? 0, Unit(2.5 * (1 - r.DemandFactor) + 1.8 * sales +
            2 * Math.Max(0, .90 - point.Employment)), .22);
        var skillLoss = Ease(last?.SkillLoss ?? 0, Unit(Ratio(r.Labour.LongTerm, r.Labour.Workforce)
            + .35 * sales), .025);
        var previousRate = old?.Links?.Credit.MortgageRate ?? links.Credit.MortgageRate;
        var reset = links.Credit.MortgageRate - previousRate;
        var lag = .85 * (last?.RateLag ?? 0) + reset;
        var bust = old?.Housing.Price > 0 ? Unit(1 - r.Housing.Price / old.Housing.Price) : 0;
        var squeeze = Unit(2 * (r.Housing.MortgageBurden - .38) + 3 * Math.Max(0, lag));
        var householdStress = Ease(last?.HouseholdStress ?? 0, Unit(links.LivingPressure * .5 +
            .45 * squeeze + .35 * r.Households.Vulnerable + .25 * sales), .2);
        var foreclosure = Ratio(links.Baskets.Sum(b => b.Defaults), r.Finance.Mortgages + r.Finance.ConsumerLoans);
        var forced = Ease(last?.ForcedSales ?? 0, Unit((squeeze + 4 * bust) *
            (.3 * householdStress + .3 * sales + .4 * (r.Crisis?.BankingStress ?? 0))
            + foreclosure * 8 * Unit(Ratio(r.Finance.Mortgages, r.Finance.ConsumerLoans + r.Finance.Mortgages))), .18);
        var acute = Unit((r.Crisis?.BankingStress ?? 0) + .3 * bankLoss * Unit(links.Fx.Dollarization + x.Openness) + forced
            + .3 * Unit(Ratio(r.Crisis?.DebtRelief ?? 0, nominal)));
        var scar = Math.Max(.963 * (last?.CreditScar ?? 0), acute);
        var standards = Ease(last?.Standards ?? 0, Math.Clamp(.35 * links.Credit.Speculation +
            (r.Finance.CreditBoom ? .55 : 0) - 1.4 * scar - sales, -1, 1), .16);
        var invest = Ease(last?.Investment ?? 0, Math.Clamp(standards - 2 * lag - .65 * sales
            - .25 * scar - .6 * excess - .3 * slack, -.9, .8), .12);
        var inflation = PriceChange(r);
        var expected = Math.Clamp(Ease(last?.ExpectedPrices ?? inflation,
            Math.Clamp(inflation, -.04, .25), .2), -.04, .25);
        var wage = Ease(last?.ExpectedWages ?? 0, Math.Max(-.006, expected *
            (.42 + .33 * Unit(point.Employment) - .22 * slack)), .15);
        var distrust = Ease(last?.Distrust ?? 0, Unit(4 * Math.Max(0, expected - .008)
            + .55 * fx.ParallelPremium + .3 * (r.Crisis?.CurrencyStress ?? 0)
            + Math.Max(0, .55 - x.Credibility)), .12);
        var velocity = Ease(last?.Velocity ?? 1, Math.Clamp(1 + .55 * distrust * (1 - fx.Dollarization)
            - .15 * sales + 2 * Math.Min(0, expected), .7, 1.55), .22);
        var contractLoss = Ease(last?.ContractLoss ?? 0, Unit(.6 * exposureRisk +
            links.Partners.Sum(p => Ratio(p.ImportsUsd, x.ImportsUsd) * (1 - p.Reliability) *
                (p.Months < 6 ? .7 : .2)) + .5 * links.Bottleneck), .15);
        var markup = Math.Clamp(.04 * contractLoss + .15 * shock +
            .025 * (r.Industries.Average(i => i.Concentration) - .35) - .02 * sales, -.015, .034);
        var capital = Ease(last?.ForeignCapital ?? 0,
            Unit(5 * Ratio(x.InvestmentInUsd * fx.Quote, nominal)), .025);
        var insurance = Math.Min(links.Credit.Insured * links.Credit.Run,
            Math.Max(0, c.Banking?.Flows?.UnpaidWithdrawals ?? 0));
        return new(expected, wage, velocity, distrust, scar, lag, standards, sales, gap, slack,
            skillLoss, invest, forced, capital, contractLoss, markup, exposure, insurance, householdStress);
    }
}
