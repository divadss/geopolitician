using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Simulation;

// One accumulator per accounting owner. All inputs are converted at the
// transaction exchange rate, including activity in occupied districts.
internal struct FiscalEntries
{
    private double _localInvestment, _localBalance;
    private double _local, _insuredPensions, _defense, _militaryPay, _civilPay, _reduced, _excise, _company, _property;
    private double _customs, _extraction, _dividends, _resourceDividends, _fees, _relief, _production;
    private TaxClaim _unpaid, _recovered;

    internal void Record(MonthlyAccounts a, DefenseAllocation force, double rate)
    {
        _local += a.Expenditure.LocalServices * rate;
        _localInvestment += a.Expenditure.LocalInvestment * rate;
        _localBalance += a.Expenditure.LocalGrantBalance * rate;
        _insuredPensions += a.InsuredPensions * rate;
        _defense += force.Spending * rate;
        _militaryPay += force.Payroll * rate;
        _civilPay += a.PublicServiceWages * rate;
        _reduced += a.ReducedTax * rate;
        _excise += a.Excise * rate;
        var t = a.BusinessTaxes;
        // Only assessed debts can be enforced. Unreported activity and
        // illicit trade are part of the tax gap until discovered in an audit.
        var unpaid = t == null ? 0 : t.Uncollected * (t.Corporation + t.Property + t.Customs + t.Production)
            / Math.Max(1e-10, t.Total - t.Recovered);
        _unpaid += new TaxClaim(.65 * a.UnpaidTax * rate, .35 * unpaid * rate);
        _recovered += new TaxClaim(a.RecoveredTax * rate, (t?.Recovered ?? 0) * rate);
        _relief += (a.EarningsRelief + (t?.Deductions ?? 0)) * rate;
        if (t == null) return;
        _company += t.Corporation * rate;
        _property += t.Property * rate;
        _customs += t.Customs * rate;
        _extraction += t.Resources * rate;
        _dividends += t.StateDividends * rate;
        _resourceDividends += t.ResourceDividends * rate;
        _fees += t.Fees * rate;
        _production += t.Production * rate;
    }

    private readonly PublicReceipts Income(CountryState c, BudgetAccounts b, TaxSchedule s)
    {
        var insurance = s.Social + s.Health;
        var medical = insurance > 0 ? b.PayrollContributions * s.Health / insurance : 0;
        // Shared import duties are tax revenue. Including them in the aid
        // envelope would turn each settlement into a fresh claim on donors
        // when next year's grant forecast uses the actual receipts. Only
        // domestic collections enter the next pool, via TreasuryReport.
        var customs = _customs + Math.Max(0, b.CustomsSettlement);
        var grants = Math.Max(0, b.DevelopmentAid) + b.EuropeanGrants + b.CompactGrants + b.CompactProjects;
        return new(c.IncomeTaxCollected - _recovered.Households, b.PayrollContributions - medical,
            medical, Math.Max(0, c.SalesTaxCollected - _reduced - _excise), _reduced, _excise,
            _company, _property, customs, _extraction + b.SharedRoyalties, _dividends, _fees, grants, _recovered.Total, _production);
    }

    private readonly ImmutableArray<Ministry> Costs(BudgetAccounts b, FiscalMandate law, double emergency)
    {
        var plan = law.Current;
        var lines = new Ministry[Appropriation.Count];
        var civil = Math.Max(0, b.PublicConsumption - _defense - emergency - b.PublicMaintenance);
        Span<double> services = stackalloc double[(int)BudgetChapter.Economy + 1];
        for (var i = 0; i < services.Length; i++) services[i] = plan.Chapters[i].Total;
        BudgetProcess.Services(lines, services, civil, _civilPay);
        var salary = Math.Clamp(_militaryPay, 0, _defense);
        var investment = Math.Min(_defense - salary, _defense * .20);
        var pensions = b.Pensions?.Payments ?? 0;
        lines[(int)Maintenance] = new(0, b.PublicMaintenance, 0, 0);
        lines[(int)Construction] = new(0, 0, b.PublicInvestment, 0);
        lines[(int)Defence] = new(salary, _defense - salary - investment, investment, 0);
        lines[(int)Pensions] = new(0, 0, 0, pensions);
        lines[(int)Benefits] = new(0, 0, 0, b.Transfers - pensions);
        lines[(int)Emergency] = new(0, emergency, 0, 0);
        lines[(int)Interest] = new(0, 0, 0, b.Interest);
        lines[(int)International] = new(0, 0, 0,
            b.EuropeanContribution + b.CompactContribution + Math.Max(0, -b.CustomsSettlement) + Math.Max(0, -b.DevelopmentAid));
        return [.. lines];
    }

    internal readonly PublicAccounts Settle(CountryState before, CountryState c, DateOnly month, double nominal,
        double emergency, RevenuePlan assessment, double unitsPerDollar, out PaymentGaps gaps)
    {
        var accounts = before.PublicAccounts!;
        var b = c.Budget!;
        var revenue = Income(c, b, accounts.Law.Taxes);
        var due = Costs(b, accounts.Law, emergency);
        var claims = accounts.Invoices;
        if (claims == null && before.Budget?.PaymentArrears is > 0 and var legacy)
        {
            // Saves predating the subledger only report an aggregate.
            var inherited = new Ministry[Appropriation.Count];
            inherited[(int)Administration] = new(0, legacy, 0, 0);
            claims = [.. inherited];
        }
        var overdue = PaymentGaps.Allocate(due, claims, b.PaymentArrears);
        gaps = PaymentGaps.Change(claims, overdue, due);
        var current = revenue.Income + revenue.Social + revenue.Health + revenue.Standard + revenue.Reduced +
            revenue.Excise + revenue.Company + revenue.Property + revenue.Customs + revenue.Production;
        var receipts = PublicRevenue.Close(month, before, assessment, current,
            _relief, _unpaid, _recovered);
        var opening = accounts.BeforeTransfer;
        var liquid = before.Budget?.StabilizationFund ?? 0;
        var invested = before.Budget?.ForeignFundUsd ?? accounts.OpeningPortfolioUsd;
        FundStatement? portfolio = null;
        if (liquid > 0 || invested > 0 || b.StabilizationFund > 0 || b.ForeignFundUsd > 0 ||
            opening is { AssetsUsd: > 0 } or { Restricted: > 0 })
        {
            var net = b.ForeignFundPurchase / unitsPerDollar;
            portfolio = new(opening?.Restricted ?? liquid, b.StabilizationFund, opening?.AssetsUsd ?? invested, b.ForeignFundUsd,
                Math.Max(0, b.ForeignFundPurchase), Math.Max(0, -b.ForeignFundPurchase),
                net, b.ForeignFundUsd - invested - net,
                (opening?.Restricted ?? liquid) - liquid, (opening?.AssetsUsd ?? invested) - invested);
        }
        var transferred = opening == null ? null : FiscalPeriod.Difference(opening.Invoices, Total(claims));
        var cash = before.Budget?.Cash ?? 0;
        var period = new FiscalPeriod(month, month.AddMonths(1).AddDays(-1), 1, new(revenue, due),
            opening?.Cash ?? cash, b.Cash, opening?.Debt ?? before.Debt, c.Debt, b.NewBorrowing, b.PrincipalRepaid,
            b.BankEquityPurchase + b.ForeignFundPurchase, 0, 0, nominal,
            opening == null ? Total(claims) : opening.Invoices, Total(overdue))
        {
            CashTransferred = (opening?.Cash ?? cash) - cash,
            DebtTransferred = (opening?.Debt ?? before.Debt) - before.Debt,
            ClaimsTransferred = receipts.Transferred,
            InvoicesTransferred = transferred,
            ArrearsTransferred = transferred?.Sum() ?? 0,
            LocalServices = _local,
            InsuredPensions = _insuredPensions,
            LocalInvestment = _localInvestment,
            LocalGrantBalance = _localBalance,
            ResourceDividends = _resourceDividends,
            FishingFees = b.FishingFees,
            SharedRoyalties = b.SharedRoyalties,
            ResortRent = b.ResortRent,
            BilateralInterest = b.BilateralInterest,
            Fund = portfolio,
            Support = b.CompactSponsor == null && b.CompactContribution == 0 ? null
                : new(b.CompactSponsor, b.CompactGrants, b.CompactProjects, b.CompactMaterials, b.CompactContribution,
                    b.CompactPhase == "Negotiating" ? 1 : 0, b.CompactPhase == "Suspended" ? 1 : 0, b.CompactLocal),
            PensionRoll = b.Pensions is { } p
                ? new(p.Beneficiaries, p.Beneficiaries, Math.Max(0, p.Payments - gaps.PensionsDue) + _insuredPensions)
                : null,
            InsuredHealth = Math.Max(0, _local - b.CompactLocal.Services) * (accounts.Law.Insurance?.HealthShare ?? 0)
        };
        var months = accounts.Months;
        return accounts with
        {
            OpeningPortfolioUsd = 0,
            BeforeTransfer = null,
            Months = months.Length >= 12 ? [.. months.AsSpan(months.Length - 11, 11), period] : months.Add(period),
            Invoices = overdue,
            Taxes = receipts,
            MonthsLate = b.PaymentArrears > 0 ? accounts.MonthsLate + 1 : 0
        };

        static ImmutableArray<double>? Total(ImmutableArray<Ministry>? items)
        {
            if (items == null) return null;
            var amounts = ImmutableArray.CreateBuilder<double>(Appropriation.Count);
            foreach (var m in items.Value) amounts.Add(m.Total);
            return amounts.MoveToImmutable();
        }
    }

    // Diplomacy can pay a cash grant after the domestic books close. Revaluation
    // and debt forgiveness are also known only at the end of settlement.
    internal static PublicAccounts Confirm(PublicAccounts book, CountryState c)
    {
        var b = c.Budget!;
        var last = book.Months[^1];
        var rows = last.Charges.Chapters;
        // The project review can release a cash-funded construction payment
        // after invoice allocation. The budget already includes this payment.
        var construction = (int)Construction;
        if (rows[construction].Capital != b.PublicInvestment)
            rows = rows.SetItem(construction, rows[construction] with { Capital = b.PublicInvestment });
        var i = (int)International;
        if (b.ExternalGrantsPaid > 0)
            rows = rows.SetItem(i, rows[i] with { Other = rows[i].Other + b.ExternalGrantsPaid });
        var complete = last with
        {
            Charges = last.Charges with { Chapters = rows },
            Borrowing = b.NewBorrowing,
            CashTransferred = last.CashTransferred + (c.PublicAffairs?.Production is { } production &&
                production.Month == last.First ? production.EquityPurchases : 0),
            Debt = c.Debt,
            Cash = b.Cash,
            Relief = b.DebtRelief,
            OfficialRelief = b.OfficialRelief,
            Revaluation = c.ForeignPrincipal?.Revaluation ?? 0
        };
        return book with
        {
            Months = book.Months.SetItem(book.Months.Length - 1, complete),
            ToDate = book.ToDate?.Append(complete) ?? complete
        };
    }
}

// Fund interest, pensions, wages and urgent aid before ordinary bills and
// new construction. An old invoice competes with the same class of new work.
// Allocate only the shortfall, starting at the bottom of the payment queue.
internal readonly record struct PaymentGaps(double Wages, double PensionsDue, double Welfare, double Suppliers,
    double WageBase, double PensionBase, double WelfareBase, double SupplyBase)
{
    internal static ImmutableArray<Ministry>? Allocate(ImmutableArray<Ministry> charges,
        ImmutableArray<Ministry>? opening, double shortfall)
    {
        if (shortfall <= 0) return null;
        // Cross-border transfers have cleared in the common ledger
        // already. Defer domestic claims before reopening a settled wire.
        ReadOnlySpan<BudgetChapter> order = [Construction, BudgetChapter.Economy, Research,
            Administration, Maintenance, Education, Defence, PublicOrder, Healthcare, Benefits, Emergency, Pensions, Interest];
        var debt = new Ministry[Appropriation.Count];
        foreach (var chapter in order)
        {
            var i = (int)chapter;
            var claim = charges[i] + (opening?[i] ?? default);
            debt[i] = new(0, Defer(claim.Operations), Defer(claim.Capital), chapter is Interest or Pensions ? 0 : Defer(claim.Other));
            if (shortfall <= 0) break;
        }
        if (shortfall > 0)
            foreach (var chapter in order)
            {
                var i = (int)chapter;
                debt[i] = debt[i] with { Wages = Defer(charges[i].Wages + (opening?[i].Wages ?? 0)) };
                if (shortfall <= 0) break;
            }
        if (shortfall > 0)
        {
            debt[(int)Pensions] = new(0, 0, 0, Defer(charges[(int)Pensions].Other + (opening?[(int)Pensions].Other ?? 0)));
            debt[(int)Interest] = new(0, 0, 0, Defer(charges[(int)Interest].Other + (opening?[(int)Interest].Other ?? 0)));
            if (shortfall > 0) debt[(int)International] = new(0, 0, 0, shortfall);
        }
        return [.. debt];

        double Defer(double claim)
        {
            var unpaid = Math.Clamp(claim, 0, shortfall);
            shortfall -= unpaid;
            return unpaid;
        }
    }

    internal static PaymentGaps Change(ImmutableArray<Ministry>? opening, ImmutableArray<Ministry>? closing,
        ImmutableArray<Ministry> due)
    {
        if (opening == null && closing == null) return default;
        double salaries = 0, suppliers = 0, wages = 0, orders = 0;
        for (var i = 0; i < due.Length; i++)
        {
            var m = (closing?[i] ?? default) + (opening?[i] ?? default).Scale(-1);
            salaries += m.Wages;
            suppliers += m.Operations + m.Capital;
            wages += due[i].Wages;
            orders += due[i].Operations + due[i].Capital;
        }
        return new(salaries, ChangeIn(Pensions), ChangeIn(Benefits), suppliers, wages, due[(int)Pensions].Other,
            due[(int)Benefits].Other, orders);

        double ChangeIn(BudgetChapter chapter) =>
            (closing?[(int)chapter].Other ?? 0) - (opening?[(int)chapter].Other ?? 0);
    }

    internal RegionState Pay(RegionState region, double salary, double rest, double weight)
    {
        var a = region.Accounts!;
        var pensionGap = PensionsDue * Part(a.PensionPayments, PensionBase, weight);
        var families = Wages * Part(a.PublicServiceWages + salary, WageBase, weight) + pensionGap +
            Welfare * Part(a.Transfers - a.PensionPayments, WelfareBase, weight);
        var firms = Suppliers * Part(rest, SupplyBase, weight);
        var liquid = a.HouseholdSavings - families;
        var working = (a.BusinessCash ?? 0) - firms - a.SupplierCredit;
        var income = a.HouseholdIncome - families;
        var distress = Math.Clamp(families / Math.Max(1e-10, a.HouseholdIncome), -.1, 1);
        // Keep production on accrual. An already-delivered purchase that a
        // household can no longer cover becomes a bill, repaid from later cash.
        return region with
        {
            Satisfaction = Math.Clamp(region.Satisfaction - 9 * distress, 0, 100),
            PurchasingPower = region.PurchasingPower * (1 - distress),
            Accounts = a with
            {
                HouseholdIncome = income,
                HouseholdSavings = Math.Max(0, liquid),
                UnpaidPurchases = a.UnpaidPurchases + Math.Max(0, -liquid),
                BusinessCash = Math.Max(0, working),
                SupplierCredit = Math.Max(0, -working),
                HouseholdArrearsChange = families,
                SupplierArrearsChange = firms,
                PensionArrearsChange = pensionGap
            }
        };

        static double Part(double part, double basis, double fallback) => basis > 0 ? Math.Max(0, part) / basis : fallback;
    }
}
