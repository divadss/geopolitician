using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Bolivia's 2025 CAF liquidity programme, in millions of USD. The amount
// drawn is smaller than the approved line. Only part reached the central
// bank's working balance directly, outside the private FX market.
internal static class ReserveFacility
{
    internal const string Lender = "CAF";
    private const double Drawn = 450;
    internal const string Recipient = "BOL";
    internal static readonly ImmutableArray<string> FundingMembers = ["ARG", "BRA", "COL", "PER"];
    internal static readonly DateOnly DisbursementMonth = new(2025, 12, 1);

    internal static double Deposit(double draw) => draw * (387 / Drawn);

    internal static double Request(DateOnly month, CountryState borrower)
    {
        if (month != DisbursementMonth || borrower.Id != Recipient ||
            borrower.EconomyReport?.External is not { ImportsUsd: > 0 } bank) return 0;
        var normal = borrower.Progress?.Review?.Annual is { Months: 12, Imports: > 0 } year
            ? year.Imports / 12 : bank.ImportsUsd;
        return Math.Clamp(3 * normal - bank.ReservesUsd, 0, Drawn);
    }

    internal static DevelopmentProgram? Settle(DateOnly month, DevelopmentProgram? prior, double offer, bool paused)
    {
        if (prior == null)
        {
            if (month != DisbursementMonth || paused || offer <= 0) return null;
            return new(Recipient, month, "Liquidity", offer, offer, 0, 0, 0, 0, 0, Lender);
        }
        if (prior.OutstandingUsd <= 0 || month <= prior.Started) return null;
        // Two years of principal grace, then eight years of amortisation.
        // A suspension carries the principal forward without a new draw.
        var age = prior.Months + (paused ? 0 : 1);
        var principal = paused || age <= 24 ? 0 : prior.OutstandingUsd / Math.Max(1, 121 - age);
        return prior with
        {
            OutstandingUsd = prior.OutstandingUsd - principal,
            DisbursedUsd = 0,
            PrincipalUsd = principal,
            InterestUsd = paused ? 0 : prior.OutstandingUsd * .019 / 12,
            Months = age,
            Arrears = paused ? prior.Arrears + 1 : 0
        };
    }
}
