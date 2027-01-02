using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class EconomicLinksModel
{
    private static ImmutableArray<HouseholdBasket> Families(CountryState c, EconomicReport r, DefenceEconomy war)
    {
        var old = c.EconomyReport;
        var inflation = PriceChange(r);
        var rent = old?.Housing.Rent > 0 ? r.Housing.Rent / old.Housing.Rent - 1 : 0;
        var loan = c.Banking?.NewLoanRate ?? .05;
        var fixedRate = old?.Links?.Credit.MortgageRate ?? loan;
        var energy = old?.External.Electricity > 0 ? r.External.Electricity / old.External.Electricity - 1 : 0;
        var priceGap = Math.Clamp(.22 * rent + .14 * energy + .09 * (war.Rationing -
            (old?.Links?.Defence.Rationing ?? 0)), -.08, .12);
        var result = ImmutableArray.CreateBuilder<HouseholdBasket>(5);
        foreach (var g in r.Households.Groups)
        {
            var previous = old?.Links?.Baskets[g.Fifth - 1];
            var essential = Unit(.17 + .53 * g.EssentialShare + .045 * (5 - g.Fifth));
            var owner = Unit(.18 + .122 * g.Fifth + .16 * r.Housing.Vacancy);
            var change = Math.Clamp(inflation + (essential - .55) * priceGap + (1 - owner) * .1 * rent, -.8, 5);
            var prices = (previous?.PriceIndex ?? 1) * (1 + change);
            var tenant = Unit(r.Housing.RentBurden * 3 / g.Fifth);
            var mortgage = Unit(r.Housing.MortgageBurden * (1 + 6 * (fixedRate - loan)) * 3 / g.Fifth);
            var service = g.DebtService;
            var defaults = g.Debt * .04 * Unit(Ratio(service, g.Income + g.Savings) - .25 + .16 * war.Rationing);
            var confidence = Ease(previous?.Confidence ?? .8, Unit(.95 - .4 * g.EssentialShare
                - 2 * Math.Max(0, change) - (r.Funding?.Stress ?? 0)
                - .16 * (old?.Links?.Cycle?.SalesPressure ?? 0) - .18 * Unit(Ratio(service, g.Income)) - .3 * war.Rationing), .3);
            var deferral = (1 - essential) * .28 * (1 - confidence) * g.Expenses;
            var deferred = (previous?.Deferred ?? 0) * (1 - .25 * confidence) + deferral;
            var liquid = g.Savings * (.98 - .07 * g.Fifth);
            var luxury = (1 - essential) * g.Fifth * .09;
            result.Add(new(g.Fifth, essential, 1 - essential - luxury, luxury, prices, change, g.Income / prices,
                owner * 48 * g.Income * r.Housing.Price, liquid, g.Savings - liquid, owner, tenant, mortgage,
                defaults, confidence, deferred, g.Expenses));
        }
        return result.MoveToImmutable();
    }

    private static (ImmutableArray<BankGroup>, CreditCycle) Banking(CountryState c, EconomicReport r,
        ImmutableArray<HouseholdBasket> groups, ImmutableArray<Producer> plants, ImmutableArray<TradePartner> partners)
    {
        var last = c.EconomyReport?.Links;
        var f = r.Finance;
        var rate = c.Banking?.NewLoanRate ?? .05;
        // Floating contracts reset now. Only maturing fixed loans reprice.
        var floating = Math.Clamp(.15 + .45 * (1 - r.External.Credibility) + .25 * f.ForeignRisk, .1, .9);
        var fixedLoan = Ease(last?.Credit.FixedCoupon ?? last?.Credit.MortgageRate ?? rate, rate, 1d / 60);
        var repriced = floating * rate + (1 - floating) * fixedLoan;
        var bubble = Ease(last?.Credit.Speculation ?? 0, Unit((.06 - rate) * 8 + .3 * (f.CreditBoom ? 1 : 0)
            - 2 * r.Housing.Vacancy + .18 * Math.Max(0, r.Housing.Price - 1)), .08);
        var fireSale = last?.Cycle?.ForcedSales ?? 0;
        var collateral = groups.Sum(b => b.Property) * (1 - .24 * bubble - .25 * fireSale);
        var underwater = Unit(Ratio(f.Mortgages - collateral, f.Mortgages));
        var customers = Unit(Ratio(groups.Sum(b => b.Defaults), f.ConsumerLoans + f.Mortgages) * 12);
        var producers = Unit(Ratio(plants.Sum(p => p.Risk * p.Loans), f.BusinessLoans));
        var foreign = Unit(f.ForeignRisk + Ratio(partners.Sum(p => p.Stress * p.ImportsUsd), r.External.ImportsUsd));
        var funds = Math.Min(f.BusinessLoans + f.Mortgages, f.ConsumerLoans + f.Mortgages) * .06;
        BankGroup Group(string name, double business, double consumer, double housing, double claims,
            double funded, double parent, int counterparty)
        {
            var b = business * f.BusinessLoans;
            var u = consumer * f.ConsumerLoans;
            var h = housing * f.Mortgages;
            var loss = (last?.Banks[counterparty].Stress ?? 0) * claims;
            var stress = Unit(Ratio(b * producers + u * customers + h * underwater + loss, b + u + h + claims)
                + .25 * parent + .4 * (r.Crisis?.BankingStress ?? 0)
                + .12 * (last?.Cycle?.CreditScar ?? 0) + .18 * fireSale * housing
                + .22 * Unit(Ratio(r.Crisis?.DebtRelief ?? 0, c.Banking?.Balance.Equity ?? 0))
                  * (1 - parent) * (1 - Unit(Ratio(r.Treasury.ForeignHeld, c.Debt))));
            return new(name, b, u, h, claims, funded, parent, stress);
        }
        ImmutableArray<BankGroup> banks = [
            Group("retail", .16, .64, .72, funds, .35 * funds, 0, 1),
            Group("business", .63, .18, .16, .55 * funds, funds, 0, 2),
            Group("international", .21, .18, .12, .35 * funds, .55 * funds, foreign, 0)];
        var insured = Math.Min(f.InsuredDeposits, c.Banking?.Balance.Deposits ?? 0);
        var run = Unit(banks.Max(g => g.Stress) + .2 * (last?.Cycle?.Distrust ?? 0) - .33) * .12 * (1 - Unit(Ratio(insured, c.Banking?.Balance.Deposits ?? 0)));
        var equity = Ratio(plants.Sum(p => p.EquityIndex * p.Used), plants.Sum(p => p.Used));
        var assets = Ratio(groups.Sum(g => g.Securities), r.Households.Groups.Sum(g => g.Income));
        var wealth = Math.Clamp(.007 * assets * (Ratio(equity, last?.Credit.EquityIndex ?? 100) - 1), -.018, .018);
        return (banks, new(repriced, bubble, collateral, run, insured,
            c.Banking?.Flows?.Intervention?.PublicEquityPurchase ?? 0, equity, wealth) { FixedCoupon = fixedLoan });
    }

    private static PublicMarket Treasury(CountryState c, EconomicReport r, ImmutableArray<BankGroup> banks,
        DefenceEconomy military)
    {
        var b = c.Budget;
        var t = r.Treasury;
        var nominal = r.History[^1].Nominal;
        var stress = Unit(.45 * (r.Funding?.Stress ?? 0) + .25 * banks.Average(g => g.Stress) +
            .45 * Unit(t.DebtRatio - .85) + .12 * t.DistressMonths);
        var previous = c.EconomyReport?.Links?.Bonds;
        var scar = Unit((r.Crisis?.ReliefCooldown ?? 0) / 120d);
        var access = Ease(previous?.Access ?? 1, (1 - stress) * (1 - .7 * scar), .13);
        var shortRate = b?.NewBorrowingRate ?? .03;
        var medium = Math.Max(0, shortRate + .004 + .014 * stress - .08 * Math.Max(0, shortRate - .12));
        var refinancing = Unit(Ratio(t.Refinanced, nominal));
        var longRate = Math.Max(0, medium + .008 + .015 * (1 - r.External.Credibility)
            + .022 * scar + .012 * refinancing - .07 * Unit(shortRate - .10));
        var domestic = Unit(.69 + .18 * military.Conversion - stress + .3 * (medium - shortRate));
        var foreign = Unit((.23 + medium) * r.External.Openness * access * (1 - r.External.ExchangePressure));
        var evasion = Unit(t.InformalShare * (.9 - .007 * (c.Society?.Administration ?? 50)));
        var conflict = Unit((1 - access) * (1.2 - c.GovernmentSupport / 100) + .14 * military.Conversion);
        var crowding = Unit(Ratio((b?.NewBorrowing ?? 0) - (b?.PrincipalRepaid ?? 0), nominal)) * domestic;
        var pension = b?.Pensions?.Payments ?? 0;
        var transfers = b?.Transfers ?? 0;
        var stabilizer = Ratio(transfers - (previous?.Transfers ?? transfers), nominal);
        var impulse = Math.Clamp(.1 * stabilizer + .04 * Ratio(b?.PublicInvestment ?? 0, nominal) - .015 * crowding, -.02, .02);
        var due = BondMaturities.Reconcile(c.Maturities, c.EconomyReport?.Treasury)?.Due ?? t.Refinanced;
        return new(shortRate, medium, longRate, due, domestic,
            foreign, access, evasion, pension, transfers, impulse, crowding, conflict);
    }

    private static DefenceEconomy WarEconomy(CountryState c, EconomicReport r, SecurityState? security, double damage)
    {
        var old = c.EconomyReport?.Links?.Defence;
        var force = security?.Defense.FirstOrDefault(f => f.CountryId == c.Id);
        var active = security?.Disputes.Where(w => w.Involves(c.Id)).ToArray() ?? [];
        var conversion = Ease(old?.Conversion ?? 0, active.Length == 0 ? 0 :
            Unit(.12 + .65 * (force?.Sustainment?.Conversion ?? 0) + damage), active.Length == 0 ? .08 : .22);
        var mobilized = force?.MobilizedPersonnel ?? 0;
        var released = Math.Max(0, (old?.Mobilized ?? 0) - mobilized);
        var lost = force?.Sustainment?.RecordedDeaths ?? 0;
        var flight = active.Length > 0 ? Math.Max(0, -(double)(c.Development?.Observation.NetMigration ?? 0)) : 0;
        var skills = Math.Min(.15, (old?.SkillLoss ?? 0) * .995 + Math.Max(0, Ratio(lost - (old?.Deaths ?? 0)
            + flight * .45 - .12 * released, r.Labour.Workforce)));
        var rationing = Unit(conversion * (.22 + damage + .4 * (1 - (r.External.Other?.InputCoverage ?? 1))));
        var hidden = rationing * r.Treasury.InformalShare;
        var shipping = Math.Min(.18, conversion * .14 + .08 * (r.Funding?.PartnerStress ?? 0));
        var relocated = Ease(old?.Relocated ?? 0, Unit(conversion * damage * 3), .16);
        // Operational strain and cumulative cost identify the main theatres.
        // Retain a small share for new operations without a mandate ledger.
        double Effort(DisputeState w)
        {
            var member = w.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == c.Id);
            return member == null ? 1 : 1 + Unit(member.MilitaryStrain) + Unit(member.EconomicStrain)
                + Math.Log(1 + Math.Max(0, member.CostUsd) / Math.Max(1, c.Development?.Observation.NominalOutputUsd ?? 1));
        }
        var effort = active.Sum(Effort);
        double Share(DisputeState w) => Ratio(Effort(w), effort);
        var spending = force?.LastMonthlySpending ?? 0;
        var lostOutput = r.History[^1].Nominal * Math.Max(0, .1 * conversion - .03 * relocated);
        var tax = r.Treasury.Receipts.Corporation * Ratio(.2 * (old?.Conversion ?? 0), 1 + .2 * (old?.Conversion ?? 0));
        return new(conversion, mobilized, released, (c.Budget?.NewBorrowing ?? 0) * conversion, tax,
            rationing, hidden, shipping, relocated, skills, lost,
            [.. active.Select(w => new WarCost(w.ActiveWarId ?? w.Id, spending * Share(w), mobilized * Share(w), lostOutput * Share(w)))]);
    }
}
