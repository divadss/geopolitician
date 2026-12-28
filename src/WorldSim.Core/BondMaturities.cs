using System.Collections.Immutable;

namespace WorldSim.Core;

// Slots are outstanding principal due in 1, 2, ... months. This is private ledger state.
public sealed record BondMaturities(ImmutableArray<double> ShortTerm, ImmutableArray<double> MediumTerm,
    ImmutableArray<double> LongTerm)
{
    public double Due => ShortTerm[0] + MediumTerm[0] + LongTerm[0];

    // A transfer does not renew, refinance or move any payment date.
    public BondMaturities Portion(double fraction) => new([.. ShortTerm.Select(x => x * fraction)],
        [.. MediumTerm.Select(x => x * fraction)], [.. LongTerm.Select(x => x * fraction)]);

    // External adjustments and older saves may leave the ledger out of sync with the treasury.
    public static BondMaturities? Reconcile(BondMaturities? ledger, TreasuryReport? report)
    {
        if (report is null) return null;
        static bool Matches(ImmutableArray<double> slots, int term, double balance) =>
            !slots.IsDefault && slots.Length == term &&
            Math.Abs(slots.Sum() - balance) <= 1e-8 * Math.Max(1, balance);
        return ledger != null && Matches(ledger.ShortTerm, 12, report.ShortBonds) &&
            Matches(ledger.MediumTerm, 60, report.MediumBonds) && Matches(ledger.LongTerm, 180, report.LongBonds)
            ? ledger : Close(null, report, 1);
    }

    public static BondMaturities Close(BondMaturities? old, TreasuryReport current, double retained)
    {
        ImmutableArray<double> Advance(ImmutableArray<double> before, int term, double balance)
        {
            if (before.IsDefaultOrEmpty) return [.. Enumerable.Repeat(balance / term, term)];
            if (before.Length != term) throw new InvalidDataException("Invalid bond maturity schedule.");
            var next = new double[term];
            for (var j = 1; j < term; j++) next[j - 1] = before[j] * retained;
            var carried = next.Sum();
            // A restructuring can move principal between terms. Never retire it twice.
            if (carried > balance)
            {
                for (var j = 0; j < term - 1; j++) next[j] *= balance / carried;
            }
            else next[^1] = balance - carried;
            return [.. next];
        }
        return new(Advance(old?.ShortTerm ?? default, 12, current.ShortBonds),
            Advance(old?.MediumTerm ?? default, 60, current.MediumBonds),
            Advance(old?.LongTerm ?? default, 180, current.LongBonds));
    }
}
