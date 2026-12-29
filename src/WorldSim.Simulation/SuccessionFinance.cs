using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class SuccessionFinance
{
    internal static DebtHandover? Open(CountryState parent, CountryState child, OpeningIssues? issues, double share)
    {
        if (child.Debt <= 0) return null;
        var claims = ImmutableArray.CreateBuilder<DebtAssignment>();
        var rate = child.ForeignPrincipal?.ExchangeRate ?? 1;
        var fx = Math.Clamp((child.ForeignPrincipal?.Principal ?? 0) * rate, 0, child.Debt);
        var fund = Math.Min(fx, (child.ForeignPrincipal?.FundPrincipal ?? 0) * rate);
        var official = Math.Min(child.Maturities?.Official?.Total ?? 0, child.Debt - fund);
        var abroad = Math.Clamp(Math.Max(fx, (parent.EconomyReport?.Treasury.ForeignHeld ?? 0) * share),
            Math.Min(child.Debt, official + fund), child.Debt);
        var fraction = abroad > fund ? (fx - fund) / (abroad - fund) : 0;
        var available = official;
        var lenders = issues?.Creditors ?? [];
        var coupons = lenders.Sum(c => c.Share * c.Rate);
        foreach (var lender in lenders)
        {
            var amount = Math.Min(available, official * lender.Share);
            if (amount <= 0) continue;
            claims.Add(new("official", lender.Id, amount, amount, fraction, coupons > 0 ? lender.Share * lender.Rate / coupons : 0));
            available -= amount;
        }
        if (available > 1e-8) claims.Add(new("agencies", null, available, available, fraction, 0));
        if (fund > 0) claims.Add(new("fund", null, fund, fund, 1, 0));
        var external = abroad - official - fund;
        if (external > 1e-8) claims.Add(new("external", null, external, external, fraction, 0));
        var domestic = child.Debt - abroad;
        if (domestic > 0) claims.Add(new("domestic", null, domestic, domestic, 0, 0));
        return new(claims.ToImmutable());
    }

    // Allocate payments that already appear in the sovereign accounts. New
    // issues never enlarge the inherited book. In particular a rolled bond
    // is not a cash payment and a write-off never earns the lender interest.
    internal static DebtHandover Close(DebtHandover book, CountryState before, CountryState after, DateOnly close,
        double available, double treatyOpen, double treatyBalance, double treatyPaid)
    {
        if (book.Settled >= close || after.Budget is not { } bill) return book;
        var face = book.Claims.Sum(x => x.Balance);
        var baseDebt = Math.Max(face, before.Debt - treatyOpen);
        var share = baseDebt > 0 ? face / baseDebt : 0;
        var principal = Math.Min(face, Math.Max(0, bill.PrincipalRepaid - treatyPaid) * share);
        var relief = Math.Min(face - principal, Math.Max(0, bill.DebtRelief) * share);
        var redemption = face > 0 ? principal / face : 0;
        var writeDown = face > 0 ? relief / face : 0;
        var fx = before.ForeignPrincipal;
        var adjustment = fx is { Principal: > 0, ExchangeRate: > 0 } ?
            (after.ForeignPrincipal?.ExchangeRate ?? fx.ExchangeRate) / fx.ExchangeRate - 1 : 0;
        var scheduled = book.Claims.Sum(c => c.Balance * (1 - redemption - writeDown) * (1 + c.DollarFraction * adjustment));
        var ceiling = Math.Max(0, after.Debt - treatyBalance);
        var scale = scheduled > ceiling ? ceiling / scheduled : 1;
        var paid = Math.Max(0, (bill.InterestPaid ?? (bill.PaymentArrears > 0 ? 0 : bill.Interest)) - bill.TreatyInterest);
        var named = Math.Min(paid, bill.BilateralInterest);
        var general = (paid - named) * share;
        var unpaid = Math.Max(0, bill.Interest - bill.TreatyInterest - paid) * share;
        // A bridge advance is a change of payee on an unpaid invoice. Its
        // reimbursement can only come from actual clearance of arrears.
        var oldInvoices = book.Overdue + book.Advances;
        var recovered = Math.Min(oldInvoices, Math.Max(0, (before.Budget?.PaymentArrears ?? 0) - bill.PaymentArrears));
        var clearance = oldInvoices > 0 ? recovered / oldInvoices : 0;
        var claims = book.Claims.ToBuilder();
        double advanced = 0, reimbursed = 0;
        foreach (var (i, c) in book.Claims.Index())
        {
            var weight = face > 0 ? c.Balance / face : 0;
            var redeemed = c.Balance * redemption;
            var surviving = Math.Max(0, c.Balance - redeemed - c.Balance * writeDown);
            var revalued = surviving * c.DollarFraction * adjustment;
            var outstanding = (surviving + revalued) * scale;
            var writtenOff = c.Balance + revalued - redeemed - outstanding;
            var agency = c.Consent != true;
            var recoveredAdvance = c.Advances * clearance;
            reimbursed += recoveredAdvance;
            var due = c.Overdue * (1 - clearance) + unpaid * weight;
            var advance = agency ? Math.Min(Math.Max(0, available - advanced), due) : 0;
            advanced += advance;
            var interest = c.CouponWeight * named + general * weight + c.Overdue * clearance + advance;
            claims[i] = c with
            {
                Balance = outstanding,
                PrincipalPaid = c.PrincipalPaid + redeemed,
                InterestPaid = c.InterestPaid + interest,
                Revaluation = c.Revaluation + revalued,
                WrittenOff = c.WrittenOff + Math.Max(0, writtenOff),
                Advances = c.Advances - recoveredAdvance + advance,
                Overdue = due - advance,
                ViaPredecessor = c.ViaPredecessor + (agency ? interest + redeemed : 0)
            };
        }
        return new(claims.ToImmutable(), close) { Advanced = advanced, Reimbursed = reimbursed };
    }
}
