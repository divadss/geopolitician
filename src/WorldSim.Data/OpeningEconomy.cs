using System.Text.Json;

namespace WorldSim.Data;

internal sealed record EconomicObservation(string Country, string Field, string Source, int Year, double[] Values,
    string[]? Peers = null)
{
    // A single year's expenditure ratio is a noisy proxy for a permanent
    // demand target. Apply the same partial adjustment to all supplementary
    // ratios. Keep the unadjusted observation in the catalogue.
    private static double StructuralShare(double prior, double observed) => prior + (observed - prior) / 3;

    internal static OpeningCalibration Apply(OpeningCalibration opening, string directory)
    {
        EconomicObservation[] Read(string file)
        {
            using var stream = File.OpenRead(Path.Combine(directory, file));
            var rows = JsonSerializer.Deserialize<EconomicObservation[]>(stream, ScenarioLoader.JsonOptions);
            return rows is { Length: > 0 } ? rows : throw new InvalidDataException("Missing economic observations.");
        }

        var countries = new Dictionary<string, CountryCalibration>(opening.Countries);
        // Neither administration has a primary national accounts record.
        countries.TryAdd("VAT", new());
        countries.TryAdd("SAH", new());
        foreach (var row in Read("opening-economy-2000.json").Concat(Read("opening-economy-completion-2000.json")))
        {
            if (row is null || string.IsNullOrEmpty(row.Country) || !countries.TryGetValue(row.Country, out var country) ||
                string.IsNullOrWhiteSpace(row.Source) || row.Year < opening.Opening.Year - 5 || row.Year > opening.Opening.Year ||
                row.Values is null || row.Values.Length != (row.Field == "incomeShares" ? 5 : 1) ||
                !row.Values.All(double.IsFinite))
                throw new InvalidDataException("Invalid economic observation.");
            var estimated = row.Source == "peers";
            if (estimated != (row.Peers != null) || row.Peers is { } peers &&
                (peers.Length != 7 || peers.Distinct().Count() != 7 ||
                    peers.Any(k => string.IsNullOrEmpty(k) || k == row.Country || !countries.ContainsKey(k))))
                throw new InvalidDataException("Invalid country comparison group.");
            // Merge before the standard range checks. A collision with a refreshed
            // primary catalogue requires regenerating the supplement.
            var value = row.Values[0];
            countries[row.Country] = row.Field switch
            {
                "consumptionShare" when country.ConsumptionShare == null && value is >= .01 and <= 2 =>
                    country with { ConsumptionShare = StructuralShare(.60, value), SupplementalDemand = true },
                "investmentShare" when country.InvestmentShare == null && value is >= .01 and <= 2 =>
                    country with { InvestmentShare = StructuralShare(.24, value) },
                "grossSavingShare" when country.GrossSavingShare == null && value is >= -1 and <= 1 =>
                    country with { GrossSavingShare = StructuralShare(.20, Math.Max(0, value)), SupplementalDemand = true },
                "preOpeningGrowth" when country.PreOpeningGrowth == null && row.Year < opening.Opening.Year =>
                    country with { PreOpeningGrowth = value },
                "openingGrowth" when country.OpeningGrowth == null => country with { OpeningGrowth = value },
                "monthlyHours" when country.MonthlyHours == null => country with { MonthlyHours = value },
                // Bridge the new PWT vintage to the existing technology scale.
                "productivity" when country.Productivity == null && value is >= .01 and <= 20 =>
                    country with { Productivity = estimated ? value : 1 + .5 * (value - 1), EstimatedProductivity = estimated },
                "researchOutputShare" when country.ResearchOutputShare == null => country with { ResearchOutputShare = value },
                "privateCreditShare" when country.PrivateCreditShare == null =>
                    country with { PrivateCreditShare = value, EstimatedCredit = estimated },
                "bankCapitalShare" when country.BankCapitalShare == null =>
                    country with { BankCapitalShare = value, CapitalMethod = row.Source },
                "nonperformingShare" when country.NonperformingShare == null =>
                    country with { NonperformingShare = value, EstimatedImpairment = estimated },
                "incomeShares" when country.IncomeShares == null => country with { IncomeShares = row.Values },
                _ => throw new InvalidDataException($"Unknown or duplicate observation for {row.Country} {row.Field}.")
            };
        }
        return opening with { Countries = countries };
    }
}
