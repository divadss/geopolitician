using WorldSim.Core;

namespace WorldSim.Data;

internal static class BankingData
{
    public static void Validate(Scenario scenario, IReadOnlyDictionary<string, CountryDefinition> countries)
    {
        if (scenario.Banking is not { } rows) return;
        if (rows.IsDefaultOrEmpty) throw new InvalidDataException("The banking catalog requires at least one sector.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in rows)
        {
            if (!countries.ContainsKey(item.CountryId) || !ids.Add(item.CountryId) ||
                item.ObservedOn == default || item.ObservedOn > scenario.Start || item.Opening is not { } balance ||
                !Nonnegative(balance.Loans) || !Nonnegative(balance.NonperformingLoans) || balance.NonperformingLoans > balance.Loans ||
                !Nonnegative(balance.LiquidAssets) || !Nonnegative(balance.OtherAssets) || !Nonnegative(balance.Deposits) ||
                !Nonnegative(balance.OtherFunding) || !double.IsFinite(balance.Equity) ||
                !Nonnegative(balance.Assets) || balance.Assets <= 0 ||
                Math.Abs(balance.Assets - balance.LiabilitiesAndEquity) > 1e-10 * balance.Assets ||
                !Share(item.ReferenceLoanRate) || !Share(item.OpeningPortfolioRate) || !Share(item.ReferenceDepositRate) ||
                !Share(item.InvestmentCreditShare) || item.InvestmentCreditShare <= 0 ||
                !Share(item.MinimumCapitalRatio) || item.MinimumCapitalRatio <= 0 ||
                !Share(item.MinimumLiquidityRatio) || item.MinimumLiquidityRatio <= 0 ||
                !Share(item.MonthlyPrincipalShare) || !Share(item.MonthlyDefaultShare) || !Share(item.MonthlyWriteOffShare) ||
                scenario.Map == "earth" && (!Uri.TryCreate(item.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Invalid opening banking sector for {item.CountryId}.");

            var months = new HashSet<DateOnly>();
            foreach (var shock in item.Shocks ?? [])
                if (!months.Add(shock.Month) || shock.Month < scenario.Start || shock.Month.Day != 1 || shock.Month.Year >= 9999 ||
                    !Share(shock.DepositWithdrawalShare) || !Share(shock.ExtraDefaultShare))
                    throw new InvalidDataException($"Invalid banking stress schedule for {item.CountryId}.");

            months.Clear();
            foreach (var sale in item.AssetSales ?? [])
                if (!months.Add(sale.Month) || sale.Month < scenario.Start || sale.Month.Day != 1 || sale.Month.Year >= 9999 ||
                    !Share(sale.ShareOfOtherAssets) || sale.ShareOfOtherAssets <= 0 || !Share(sale.Discount))
                    throw new InvalidDataException($"Invalid banking asset sale schedule for {item.CountryId}.");
        }

        static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;
        static bool Share(double value) => value is >= 0 and <= 1;
    }
}
