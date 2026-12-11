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
                balance.CentralBankBorrowing != 0 || balance.CentralBankInterestPayable != 0 ||
                !Nonnegative(balance.Assets) || balance.Assets <= 0 ||
                Math.Abs(balance.Assets - balance.LiabilitiesAndEquity) > 1e-10 * balance.Assets ||
                !Share(item.ReferenceLoanRate) || !Share(item.OpeningPortfolioRate) || !Share(item.ReferenceDepositRate) ||
                !Share(item.InvestmentCreditShare) || item.InvestmentCreditShare <= 0 ||
                item.InterestBearingDepositShare is { } bearing && !Share(bearing) ||
                !Share(item.MinimumCapitalRatio) || item.MinimumCapitalRatio <= 0 ||
                !Share(item.MinimumLiquidityRatio) || item.MinimumLiquidityRatio <= 0 ||
                !Share(item.MonthlyPrincipalShare) || !Share(item.MonthlyDefaultShare) || !Share(item.MonthlyWriteOffShare) ||
                scenario.Map == "earth" && (!Uri.TryCreate(item.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Invalid opening banking sector for {item.CountryId}.");

            if (item.Evidence?.Any(entry => entry.On == default || entry.On.Year >= 9999 ||
                string.IsNullOrWhiteSpace(entry.Title) || string.IsNullOrWhiteSpace(entry.Detail) ||
                !Uri.TryCreate(entry.Source, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps) == true)
                throw new InvalidDataException($"Invalid banking evidence for {item.CountryId}.");

            if (item.LiquidityFacility is { } facility &&
                (!Month(facility.From) || !Month(facility.Until) || facility.From >= facility.Until ||
                    !Nonnegative(facility.MaximumOutstanding) || facility.MaximumOutstanding <= 0 ||
                    !Share(facility.CollateralShare) || facility.CollateralShare <= 0 || !Share(facility.RateSpread) ||
                    !Share(facility.MonthlyRepaymentShare) || facility.MonthlyRepaymentShare <= 0))
                throw new InvalidDataException($"Invalid central bank facility for {item.CountryId}.");

            var months = new HashSet<DateOnly>();
            foreach (var shock in item.Shocks ?? [])
                if (!months.Add(shock.Month) || !Month(shock.Month) ||
                    !Share(shock.DepositWithdrawalShare) || !Share(shock.ExtraDefaultShare) ||
                    !Nonnegative(shock.DepositWithdrawalAmount) || shock.DepositWithdrawalAmount > 0 && shock.DepositWithdrawalShare > 0)
                    throw new InvalidDataException($"Invalid banking stress schedule for {item.CountryId}.");

            months.Clear();
            foreach (var sale in item.AssetSales ?? [])
                if (!months.Add(sale.Month) || !Month(sale.Month) ||
                    !Share(sale.ShareOfOtherAssets) || sale.ShareOfOtherAssets <= 0 || !Share(sale.Discount))
                    throw new InvalidDataException($"Invalid banking asset sale schedule for {item.CountryId}.");

            months.Clear();
            foreach (var transfer in item.LoanTransfers ?? [])
                if (!months.Add(transfer.Month) || !Month(transfer.Month) || !Nonnegative(transfer.CarryingAmount) || transfer.CarryingAmount <= 0)
                    throw new InvalidDataException($"Invalid bank loan transfer schedule for {item.CountryId}.");

            months.Clear();
            foreach (var recapitalization in item.Recapitalizations ?? [])
                if (!months.Add(recapitalization.Month) || !Month(recapitalization.Month) ||
                    !(recapitalization.TargetCapitalRatio >= item.MinimumCapitalRatio && recapitalization.TargetCapitalRatio < 1) ||
                    !Nonnegative(recapitalization.CashLimit) || !Nonnegative(recapitalization.DebtLimit) ||
                    !double.IsFinite(recapitalization.CashLimit + recapitalization.DebtLimit) ||
                    recapitalization.CashLimit + recapitalization.DebtLimit <= 0)
                    throw new InvalidDataException($"Invalid bank recapitalization authorization for {item.CountryId}.");
        }

        bool Month(DateOnly date) => date >= scenario.Start && date.Day == 1 && date.Year < 9999;
        static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;
        static bool Share(double value) => value is >= 0 and <= 1;
    }
}
