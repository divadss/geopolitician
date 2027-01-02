using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct LicenceIncome(double InwardUsd, double OutwardUsd)
{
    internal static double ResortRent(CountryState country, double receiptsUsd)
    {
        if (country.PublicAccounts?.Law.Taxes.Concession is not { Fleets.Length: 0 } contract) return 0;
        // A resort's operating lease is paid from the already settled
        // service invoice, ahead of the operator's profit distribution.
        return Math.Min(contract.MonthlyUsd, .20 * Math.Max(0, receiptsUsd));
    }

    // Fees on exclusive fishing rights are cross-border property income.
    // The operator, not its government, pays the issuing treasury.
    internal static LicenceIncome[]? Settle(WorldState world, IReadOnlyDictionary<string, int> countries,
        ReadOnlySpan<double> openingOutput = default, ReadOnlySpan<int> currencies = default)
    {
        LicenceIncome[]? result = null;
        IReadOnlySet<string>? wars = null;
        string[]? operators = null;
        for (var i = 0; i < world.Countries.Length; i++)
        {
            var coast = world.Countries[i];
            if (coast.Institutions is { HasState: false } or { UsesMoney: false } || coast.PublicAccounts == null) continue;
            var contract = coast.PublicAccounts.Law.Taxes.Concession;
            // Keep historical concessions and resort leases exclusive. Once a full season has
            // been observed, hosts may license a small part of their marine catch to larger operators.
            if (contract is { Fleets.Length: 0 } || (contract == null && coast.Primary?.CanLicense != true)) continue;
            var fleets = contract?.Fleets.ToArray() ?? (operators ??= world.Countries
                .Where(c => c.Primary is { MarineCatch: > 0 } && c.Institutions is not ({ HasState: false } or { UsesMoney: false }))
                .OrderByDescending(c => c.Primary!.MarineCatch).ThenBy(c => c.Id, StringComparer.Ordinal)
                .Take(4).Select(c => c.Id).ToArray());
            if (fleets.Length == 0) continue;
            wars ??= WarCoalition.HostilePairs(world.Security);
            var ceiling = contract?.MonthlyUsd ?? coast.Primary!.MarineCatch * .00084 * .012;
            var share = ceiling / fleets.Length * (coast.LandPolicy?.Licences ?? 100) / 100d;
            foreach (var id in fleets)
            {
                if (!countries.TryGetValue(id, out var j) || i == j ||
                    wars.Contains(BilateralDiplomacy.Key(coast.Id, id))) continue;
                var fleet = world.Countries[j];
                if (contract == null && fleet.Primary!.MarineCatch <= coast.Primary!.MarineCatch) continue;
                if (fleet.Institutions is { HasState: false } or { UsesMoney: false }) continue;
                var blocked = Math.Max(coast.Exposure?.PaymentBlock ?? 0, fleet.Exposure?.PaymentBlock ?? 0);
                var funding = 1 - (fleet.EconomyReport?.Funding?.Stress ?? 0);
                var access = TradeAccess.Fraction(id, coast.Id, world.Date, TradeSector.Payments, world.Security);
                // The first payment is due before a month's production has been observed.
                var output = fleet.Development?.Observation.NominalOutputUsd ??
                    (j < openingOutput.Length && j < currencies.Length
                        ? openingOutput[j] / world.Currencies[currencies[j]].UnitsPerDollar : 0);
                var capacity = .001 * output;
                var rent = Math.Min(share, capacity) * Math.Clamp(funding * access * (1 - blocked), 0, 1);
                if (rent <= 0) continue;
                result ??= new LicenceIncome[world.Countries.Length];
                result[i] = result[i] with { InwardUsd = result[i].InwardUsd + rent };
                result[j] = result[j] with { OutwardUsd = result[j].OutwardUsd + rent };
            }
        }
        return result;
    }
}
