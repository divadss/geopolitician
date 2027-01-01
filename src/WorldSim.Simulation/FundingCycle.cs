using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FundingCycle
{
    // A common funding shock needs a build-up of credit. Its timing uses a separate
    // seed stream. Neither the draw nor the trigger depends on a historical crisis date.
    internal static bool Squeeze(WorldState opening, double draw)
    {
        double exposed = 0, output = 0;
        foreach (var country in opening.Countries)
        {
            if (country.EconomyReport is not { Funding: { } state } report) continue;
            var weight = report.History[^1].Real;
            output += weight;
            exposed += weight * state.Vulnerability;
        }
        var risk = output > 0 ? exposed / output : 0;
        return draw < .018 * Math.Clamp((risk - .40) / .32, 0, 1);
    }

    // The treasury and bank order book are in the issuer's currency here.
    // Only the foreign, privately held part of the next year's maturities
    // needs refinancing on international markets. Official instalments
    // have a separate, fixed repayment schedule.
    internal static double ExternalRollover(CountryState country)
    {
        if (country.EconomyReport?.Treasury is not { ForeignHeld: > 0 } book ||
            book.ForeignHeld <= book.FundBalance) return 0;
        var schedule = BondMaturities.Reconcile(country.Maturities, book)!;
        var official = schedule.Official?.Total ?? 0;
        var debt = book.ShortBonds + book.MediumBonds + book.LongBonds - official;
        var foreign = book.ForeignHeld - official - book.FundBalance;
        if (debt <= 0 || foreign <= 0) return 0;
        var due = book.ShortBonds;
        for (var i = 0; i < 12; i++)
            due += schedule.MediumTerm[i] + schedule.LongTerm[i];
        if (schedule.Official is { } loan)
            due -= loan.Medium * Math.Min(1, 12d / Math.Max(1, 60 - loan.Elapsed)) +
                loan.LongTerm * Math.Min(1, 12d / Math.Max(1, 180 - loan.Elapsed));
        // No maturity-by-holder matrix is available. Attribute the outstanding
        // share to the residual slots, including the Fund in the denominator.
        return Math.Clamp(due / debt, 0, 1) * Math.Min(debt, foreign);
    }

    private static double WholesaleExposure(CountryState country, double annual, double interbank,
        double leverage, double vulnerability, double openness)
    {
        var access = Math.Clamp(country.Access?.FinancialAccess ?? 1, 0, 1);
        var credit = Math.Clamp((.6 * leverage + .4 * vulnerability) * openness * access, 0, 1);
        // Renewing more than one month's output abroad exhausts the direct
        // channel. Credit conditions can also tighten through market access.
        var refinancing = Math.Clamp(12 * (Math.Max(0, interbank) + ExternalRollover(country)) / annual, 0, 1);
        return credit + (1 - credit) * refinancing;
    }

    internal static FundingConditions Close(CountryState country, double output, double partnerStress,
        bool squeeze, double localDraw, double openingDebtRatio = .60, double? annualNominal = null, double interbank = 0)
    {
        output = Math.Max(.001, output);
        var old = country.EconomyReport?.Funding;
        var stress = old?.Stress ?? 0;
        var balance = country.Banking?.Balance;
        // Compare stocks with trailing annual GDP even in harvest months.
        // Current credit flows and the monthly budget still use monthly output.
        var annual = Math.Max(.001, annualNominal ?? 12 * output);
        var loans = (balance?.Loans ?? 0) / annual;
        var creditFlow = (country.Banking?.Flows?.NewLoans ?? 0) / output;
        var leverage = Math.Clamp(.70 * loans + 9 * creditFlow, 0, 1);
        var openness = (country.Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100;
        var vulnerability = Math.Clamp((old?.Vulnerability ?? 0) * .984 + .019 * leverage - .09 * stress, 0, 1);
        var external = Math.Clamp(partnerStress, 0, 1);
        var bankRisk = Math.Clamp(((balance?.NonperformingShare ?? 0) - .12) * 2, 0, 1);
        var debt = country.Debt / annual;
        var fragility = Math.Clamp(bankRisk + .45 * (debt - .45) +
            (country.Budget?.PaymentArrears > 0 ? .12 : 0), 0, 1);
        var reversal = localDraw < .012 * fragility * (.3 + vulnerability);
        // A common shock reaches borrowers through foreign exposure and leverage.
        // Countries with strong balance sheets need not share the full reversal.
        var exposure = squeeze ? WholesaleExposure(country, annual, interbank, leverage, vulnerability, openness) : 0;
        var impulse = exposure * (.15 + .35 * leverage + .35 * openness) * (.65 + .35 * fragility);
        if (reversal) impulse = Math.Max(impulse, .55 + .35 * fragility);
        // Existing stress decays. A trading partner can transmit only a fraction of its loss.
        var next = Math.Max(impulse, .895 * stress + .055 * openness * external);
        if (impulse > 0) vulnerability *= reversal ? .2 : 1 - .8 * exposure;

        // Budget the overall deficit relative to nominal growth, with gradual
        // consolidation if debt rises above the country's medium-term anchor.
        var support = old?.TransferShare ?? 0;
        if (country.Budget is { } budget && country.Institutions?.HasState != false)
        {
            var target = TargetBalance(openingDebtRatio, debt, stress);
            // Harvests, export rents and tourism receipts can be highly seasonal.
            // Keep the conservative rule for economies exposed to these cycles.
            if (country.Progress?.Review?.Annual != null && country.EconomyReport is { } report &&
                EconomicPeers.Group(country.Id) is not ("agrarian" or "resources" or "islands"))
                target = FundedBalance(target, debt, stress, report, budget, output);
            else if (debt < .60 && budget.PaymentArrears == 0)
                target = Math.Max(target, -.02 * debt * (1 - stress));
            var gap = SupportRoom(country, budget.Balance, output, target);
            if (budget.PaymentArrears > 0 || country.EconomyReport?.Treasury.Rating == "D")
                gap = Math.Min(gap, -.02);
            // A temporary fall in revenue should not cancel commitments in one month.
            var ceiling = Math.Clamp(.70 * FiscalPolicy.OwnReceipts(budget) / output, 0, .17);
            support = Math.Clamp(support + .12 * Math.Clamp(gap, -.10, .05), 0,
                Math.Max(ceiling, support - .005));
        }
        return new(vulnerability, Math.Clamp(next, 0, 1), external, support);
    }

    // A single harvest or tax receipt cannot sustain a higher monthly income
    // floor. Confirm increases against the latest quarter, weighted by output.
    // FiscalEntries has already appended this month's provisional entry.
    // Use the current settlement once, alongside the two preceding months.
    internal static double SupportRoom(CountryState country, double balance, double output, double target)
    {
        var current = balance / output - target;
        if (country.PublicAccounts is not { } accounts) return current;
        if (accounts.Months.Length < 3 || accounts.Law.ProvisionalMonths > 0 ||
            accounts.Law.Status == "Shutdown" || country.Assembly?.Caretaker == true) return Math.Min(0, current);
        var last = accounts.Months[^2];
        var prior = accounts.Months[^3];
        if (last.NominalOutput <= 0 || prior.NominalOutput <= 0) return Math.Min(0, current);
        var quarter = (balance + last.Balance + prior.Balance) /
            (output + last.NominalOutput + prior.NominalOutput);
        // A seasonal deficit in a funded programme should no more trigger
        // a lasting cut than a single tax windfall justifies a new benefit.
        // Arrears and default still trigger immediate consolidation in Close.
        return Math.Clamp(quarter - target, Math.Min(0, current), Math.Max(0, current));
    }

    // The discretionary part of fiscal policy narrows as debt rises.
    internal static double Headroom(double debtRatio) => Math.Clamp((.95 - debtRatio) / .55, 0, 1);

    internal static double FundedBalance(double target, double debt, double stress, EconomicReport report,
        BudgetAccounts budget, double output)
    {
        if (budget.PaymentArrears > 0 || report.Treasury.Rating == "D") return Math.Max(0, target);
        // Debt dilution from sustained nominal growth allows a measured
        // deficit. Don't finance permanent commitments with an inflation spike.
        var growth = Math.Clamp(report.AnnualGrowth ?? .02, -.03, .065);
        var prices = Math.Clamp(report.Inflation ?? .02, 0, .04);
        var nominal = Math.Max(0, (1 + growth) * (1 + prices) - 1);
        var capacity = Math.Clamp(FiscalPolicy.OwnReceipts(budget) / output, 0, .35) * .14;
        var headroom = Headroom(debt);
        var sustainable = -Math.Min(.60, debt) * nominal / (1 + nominal);
        var speed = headroom * (1 - stress);
        var goal = target + speed * .45 * (sustainable - target);
        return Math.Max(goal, -capacity * (1 - stress));
    }

    internal static double TargetBalance(double openingDebtRatio, double debtRatio, double stress)
    {
        var anchor = Math.Clamp(openingDebtRatio, .12, .80);
        const double nominalGrowth = .045;
        var sustainableDeficit = anchor * nominalGrowth / (1 + nominalGrowth);
        return Math.Clamp(.065 * (debtRatio - anchor) - sustainableDeficit * (1 - stress), -.035, .025);
    }
}
