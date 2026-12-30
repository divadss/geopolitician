using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal static CountryState DrawTreatyLoan(CountryState borrower, double amount, int months = 12)
    {
        var report = borrower.EconomyReport!;
        var book = report.Treasury;
        var calendar = BondMaturities.Reconcile(borrower.Maturities, book)!;
        // Short notes use the same local-currency calendar as other public debt.
        return TransferCash(borrower, amount) with
        {
            Debt = borrower.Debt + amount,
            Maturities = calendar with
            {
                ShortTerm = calendar.ShortTerm.SetItem(months - 1, calendar.ShortTerm[months - 1] + amount)
            },
            EconomyReport = report with
            {
                Treasury = book with { ShortBonds = book.ShortBonds + amount, ForeignHeld = book.ForeignHeld + amount }
            }
        };
    }

    // Attribute part of the borrower's actual debt service to the contracting
    // treasury. No second charge and no payment funded by a write-down.
    internal static StateCredit ServiceCredit(StateCredit claim, DateOnly close, double principal,
        double interest, double relief, bool due)
    {
        if (claim.Settled >= close || claim.Outstanding <= 0) return claim;
        principal = Math.Clamp(principal, 0, claim.Outstanding);
        var loss = Math.Clamp(relief, 0, claim.Outstanding - principal);
        var balance = claim.Outstanding - principal - loss;
        return claim with
        {
            Outstanding = balance,
            Repaid = claim.Repaid + principal,
            Relief = claim.Relief + loss,
            LatestInterest = interest,
            Interest = claim.Interest + interest,
            Settled = close,
            Overdue = due && balance > 0
        };
    }

    internal WorldState ServiceTreatyLoans(WorldState opening, WorldState closed)
    {
        var date = closed.Date;
        foreach (var state in closed.PlayerStates!.States)
        {
            if (state.Diplomacy is not { } foreign ||
                !foreign.Treaties.Any(t => t.Credit is { Outstanding: > 0 } c && !(c.Settled >= date))) continue;
            var index = _countryIndex[state.Id];
            var prior = opening.Countries[index];
            var debtor = closed.Countries[index];
            if (debtor.Budget is not { } bill) continue;
            var agreements = foreign.Treaties;
            var claims = agreements.Sum(t => t.Credit?.Outstanding ?? 0);
            var denominator = Math.Max(prior.Debt, claims);
            var net = (bill.InterestPaid ?? (bill.PaymentArrears > 0 ? 0 : bill.Interest)) - bill.BilateralInterest;
            var coupon = Math.Max(0, net) / denominator;
            var due = agreements.Where(t => t.Expires <= date).Sum(t => t.Credit?.Outstanding ?? 0);
            var principal = Math.Max(0, bill.PrincipalRepaid - (prior.EconomyReport?.Treasury.FundBalance ?? 0));
            // Share cash among maturing claims. A restructuring or retirement
            // of the entire public debt also reduces any residual balances.
            var cash = Math.Min(due, principal);
            var additional = Math.Clamp(claims - cash - debtor.Debt, 0, principal - cash);
            var surviving = claims - cash - additional;
            var loss = Math.Clamp(Math.Max(surviving - debtor.Debt, bill.DebtRelief * claims / denominator),
                0, Math.Max(0, surviving));
            var paid = 0d;
            foreach (var (i, agreement) in foreign.Treaties.Index())
            {
                if (agreement.Credit is not { Outstanding: > 0 } loan || loan.Settled >= date) continue;
                var mature = agreement.Expires <= date;
                var redemption = mature && due > 0 ? loan.Outstanding * (cash / due) : 0;
                if (additional > 0) redemption += (loan.Outstanding - redemption) * (additional / (claims - cash));
                var haircut = surviving > 0 ? (loan.Outstanding - redemption) * (loss / surviving) : 0;
                var interest = loan.Outstanding * coupon;
                if (agreement.CouponBps is { } bps && bill.PaymentArrears <= 0)
                {
                    // The general close has already charged the floating rate. Settle only the difference.
                    var treasury = closed.Countries[index];
                    var adjustment = Math.Min(loan.Outstanding * bps / 120000d - interest,
                        Math.Max(0, treasury.Budget!.Cash - treasury.Budget.StabilizationFund));
                    treasury = TransferCash(treasury, -adjustment);
                    var adjusted = treasury.Budget! with
                    {
                        Interest = treasury.Budget.Interest + adjustment,
                        InterestPaid = treasury.Budget.InterestPaid + adjustment
                    };
                    closed = closed with
                    {
                        Countries = closed.Countries.SetItem(index, treasury with
                        { Budget = adjusted, BudgetBalance = adjusted.Balance })
                    };
                    interest += adjustment;
                }
                var updated = ServiceCredit(loan, date, redemption, interest, haircut, mature);
                var amount = updated.LatestInterest + updated.Repaid - loan.Repaid;
                var lender = _countryIndex[agreement.Partner];
                if (amount > 0 && closed.Countries[lender] is { Budget: not null } creditor)
                {
                    var quote = opening.Currencies[_countryCurrencies[lender]].UnitsPerDollar /
                        opening.Currencies[_countryCurrencies[index]].UnitsPerDollar;
                    closed = closed with
                    {
                        Countries = closed.Countries.SetItem(lender, TransferCash(creditor, amount * quote))
                    };
                }
                paid += updated.LatestInterest;
                var complete = updated.Outstanding == 0;
                agreements = agreements.SetItem(i, agreement with { Credit = updated, Ended = complete ? date : null });
                if (updated.Overdue && !loan.Overdue || complete)
                {
                    var notice = new WorldEvent($"{state.Id}/debt/{date:yyyyMMdd}/{i}", "state_credit",
                        date, state.Id, state.Region, complete ? "Uzavření úvěru" : "Prodlení se splátkou",
                        complete ? "Závazek vůči věřiteli zanikl." : "Neuhrazená jistina zůstává splatná. Nové státní úvěry byly pozastaveny.",
                        state.PreviousEvent, PartnerCountryId: agreement.Partner);
                    closed = closed with { Events = closed.Events.Add(notice) };
                }
            }
            var latest = closed.Countries[index];
            closed = ReplaceState(closed, state with { Diplomacy = foreign with { Treaties = agreements } }) with
            {
                Countries = closed.Countries.SetItem(index, latest with { Budget = latest.Budget! with { TreatyInterest = paid } })
            };
        }
        return closed;
    }
}
