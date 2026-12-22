using System.Collections.Frozen;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class EquipmentEstimates
{
    private const string Header = "subject_id\tsubject_name\ttanks\tarmored_vehicles\tlarge_calibre_artillery\tcombat_aircraft" +
        "\tattack_helicopters\tmilitary_aircraft\twarships\tsurface_ships\tsubmarines\taircraft_carriers";

    public static SecurityDefinition Apply(Scenario scenario, SecurityDefinition security, string path)
    {
        using var reader = File.OpenText(path);
        if (reader.ReadLine() != Header)
            throw new InvalidDataException("Invalid equipment estimates catalog header.");

        var countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var rates = scenario.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        var nationalCounts = new Dictionary<string, int[]>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            var sourceId = fields[0];
            var territory = scenario.History?.Territories.GetValueOrDefault(sourceId);
            var countryId = territory is { Status: "Constituent territory", Sovereign: { } government } ? government : sourceId;
            if (fields.Length != 12 || !countries.ContainsKey(countryId) || !sourceIds.Add(sourceId))
                throw new InvalidDataException($"Invalid equipment estimates row for {sourceId}.");
            var counts = fields.Skip(2).Select(field =>
                int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1).ToArray();
            if (counts.Any(count => count < 0))
                throw new InvalidDataException($"Invalid equipment count for {sourceId}.");
            if ((long)counts[3] + counts[4] > counts[5] || counts[9] > counts[6] || counts[6] > counts[7])
                throw new InvalidDataException($"Inconsistent equipment totals for {sourceId}.");
            nationalCounts[countryId] = nationalCounts.TryGetValue(countryId, out var prior)
                ? prior.Zip(counts, (left, right) => checked(left + right)).ToArray() : counts;
        }
        if (nationalCounts.Count == 0)
            throw new InvalidDataException("An equipment estimates catalog must contain country estimates.");

        var estimates = nationalCounts.ToFrozenDictionary(row => row.Key, row =>
        {
            var counts = row.Value;
            var country = countries[row.Key];
            return new EquipmentEstimate(scenario.Start, counts[0], counts[1], counts[2], counts[3], counts[4],
                counts[5], counts[6], counts[7], counts[8], counts[9], TechBaseline(country, rates[country.CurrencyId]),
                // Include tactical strike aircraft in this pool as well as long-range bombers.
                country.Id switch
                {
                    "USA" or "RUS" or "CHN" => 5,
                    "PRK" => 10,
                    "AUS" or "GBR" or "DEU" or "ITA" or "IRN" or "UKR" => 7,
                    _ => 0
                });
        }, StringComparer.Ordinal);
        return security with { EquipmentEstimates = estimates };
    }

    private static int TechBaseline(CountryDefinition country, double unitsPerDollar)
    {
        var residents = country.Regions.Sum(region => region.Population);
        var outputPerPerson = country.Regions.Sum(region => region.MonthlyOutputMillions) * 12_000_000 /
            unitsPerDollar / Math.Max(1, residents);
        var baseline = (int)Math.Clamp(Math.Round(20 + 25 * Math.Log10(1 + outputPerPerson / 100)), 20, 85);
        // A broad scenario adjustment for domestic equipment production.
        return Math.Max(baseline, country.Id switch { "RUS" => 65, "CHN" => 55, "IND" => 50, _ => 20 });
    }
}
