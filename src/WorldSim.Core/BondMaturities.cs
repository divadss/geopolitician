using System.Collections.Immutable;

namespace WorldSim.Core;

// The official and market loan books share the same maturity slots. Keep
// only the surviving instalments of the original official commitments.
// The cover may shrink through redemption or relief, never through issuance.
public sealed record OfficialInstalments(int Elapsed, double Medium,
    [property: System.Text.Json.Serialization.JsonPropertyName("Long")] double LongTerm)
{
    public double Total => Medium + LongTerm;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? DollarShare { get; init; }

    public OfficialInstalments Portion(double fraction) =>
        this with { Medium = Medium * fraction, LongTerm = LongTerm * fraction };

    public OfficialInstalments? Roll(double retained, double medium, double longer, double relief = 0)
    {
        double Remaining(double stock, int term, double cap) => term <= Elapsed + 1 ? 0 :
            Math.Min(cap, stock * retained * (term - Elapsed - 1) / (term - Elapsed));
        var m = Remaining(Medium, 60, medium);
        var l = Remaining(LongTerm, 180, longer);
        if (m + l <= 0) return null;
        // The schedule already includes the cancellation. An official
        // workout retires dollars first, so only the composition changes.
        var share = DollarShare;
        if (relief > 0 && share is { } fraction)
            share = Math.Clamp(fraction - relief * (1 - fraction) / (m + l), 0, 1);
        return new(Elapsed + 1, m, l) { DollarShare = share };
    }
}

// Slots are outstanding principal due in 1, 2, ... months. This is private ledger state.
public sealed record BondMaturities(ImmutableArray<double> ShortTerm, ImmutableArray<double> MediumTerm,
    ImmutableArray<double> LongTerm)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OfficialInstalments? Official { get; init; }

    public double Due => ShortTerm[0] + MediumTerm[0] + LongTerm[0];

    // A transfer does not renew, refinance or move any payment date.
    public BondMaturities Portion(double fraction) => new([.. ShortTerm.Select(x => x * fraction)],
        [.. MediumTerm.Select(x => x * fraction)], [.. LongTerm.Select(x => x * fraction)])
    { Official = Official?.Portion(fraction) };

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

    public static BondMaturities Close(BondMaturities? old, TreasuryReport current, double retained,
        OfficialInstalments? opening = null, double? officialCarry = null, double disputed = 0, double officialRelief = 0)
    {
        ImmutableArray<double> Advance(ImmutableArray<double> before, int term, double balance)
        {
            if (before.IsDefaultOrEmpty)
            {
                if (term != 180 || disputed <= 0) return [.. Enumerable.Repeat(balance / term, term)];
                // Unresolved creditor claims count towards debt immediately,
                // but cannot be auctioned as current market instalments.
                // Keep one medium term free for negotiation. Spread the
                // deferred stock over the remaining ten years, not one cliff.
                const int grace = 60;
                var deferred = Math.Min(disputed, balance);
                var regular = (balance - deferred) / term;
                var later = regular + deferred / (term - grace);
                return [.. Enumerable.Repeat(regular, grace), .. Enumerable.Repeat(later, term - grace)];
            }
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
            Advance(old?.LongTerm ?? default, 180, current.LongBonds))
        {
            Official = old is null ? opening : old.Official?.Roll(officialCarry ?? retained,
                current.MediumBonds, current.LongBonds, officialRelief)
        };
    }
}
