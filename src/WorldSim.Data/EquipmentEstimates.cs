using System.Collections.Frozen;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class EquipmentEstimates
{
    private const string Header = "subject_id\tsubject_name\ttanks\tarmored_vehicles\tlarge_calibre_artillery\tcombat_aircraft" +
        "\tattack_helicopters\tmilitary_aircraft\twarships\tsurface_ships\tsubmarines\taircraft_carriers";

    private const string AirHeader = Header + "\tbombers\tlight_transport\ttactical_transport\theavy_transport" +
        "\toutsized_transport\ttankers\ttrainers\treconnaissance\tearly_warning\tutility_aircraft\tsupport_helicopters";

    private const string HardwareHeader = AirHeader + "\tmain_tanks\tlight_tanks\tinfantry_fighting\tpersonnel_carriers\tarmored_recon" +
        "\ttowed\tself_propelled\trocket_artillery\tcorvettes\tfrigates\tdestroyers\tcruisers" +
        "\tpatrol\treplenishment\tmine_warfare\tlanding_ships\tauxiliary\tdiesel_subs" +
        "\tnuclear_attack\tstrategic_subs\tcoastal_subs\tdeck_slots\tnuclear_carriers";

    public static SecurityDefinition Apply(Scenario scenario, SecurityDefinition security, string path)
    {
        using var reader = File.OpenText(path);
        var header = reader.ReadLine();
        if (header is not (Header or AirHeader or HardwareHeader))
            throw new InvalidDataException("Invalid equipment estimates catalog header.");

        var columns = header.Split('\t').Length;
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
            if (fields.Length != columns || !countries.ContainsKey(countryId) || !sourceIds.Add(sourceId))
                throw new InvalidDataException($"Invalid equipment estimates row for {sourceId}.");
            var counts = fields.Skip(2).Select(field =>
                int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1).ToArray();
            if (counts.Any(count => count < 0))
                throw new InvalidDataException($"Invalid equipment count for {sourceId}.");
            if ((long)counts[3] + counts[4] > counts[5] || counts[9] > counts[6] || counts[6] > counts[7])
                throw new InvalidDataException($"Inconsistent equipment totals for {sourceId}.");
            if (header != Header && (counts[10] > counts[3] ||
                counts.Skip(11).Take(10).Sum(n => (long)n) + counts[3] + counts[4] != counts[5]))
                throw new InvalidDataException($"Inconsistent aircraft roles for {sourceId}.");
            if (header == HardwareHeader)
            {
                long Sum(int first, int length) => counts.Skip(first).Take(length).Sum(n => (long)n);
                if (Sum(21, 2) != counts[0] || Sum(23, 3) != counts[1] || Sum(26, 3) != counts[2])
                    throw new InvalidDataException($"Inconsistent ground roles for {sourceId}.");
                if (Sum(29, 4) + counts[9] != counts[6] || Sum(33, 5) + counts[6] != counts[7] ||
                    Sum(38, 4) != counts[8] || counts[43] > counts[9] ||
                    counts[42] < counts[9] || counts[42] > 100L * counts[9])
                    throw new InvalidDataException($"Inconsistent fleet roles for {sourceId}.");
            }
            nationalCounts[countryId] = nationalCounts.TryGetValue(countryId, out var prior)
                ? prior.Zip(counts, (left, right) => checked(left + right)).ToArray() : counts;
        }
        if (nationalCounts.Count == 0)
            throw new InvalidDataException("An equipment estimates catalog must contain country estimates.");

        if (security.OpeningMissiles?.Any(m => !nationalCounts.ContainsKey(m.Key) ||
            m.Value is null or { Ballistic: < 0 } or { Cruise: < 0 }) == true)
            throw new InvalidDataException("Invalid opening missile register.");

        var estimates = nationalCounts.ToFrozenDictionary(row => row.Key, row =>
        {
            var counts = row.Value;
            var country = countries[row.Key];
            var mix = header != Header
                ? new AircraftMix([counts[3] - counts[10], counts[4], .. counts.Skip(10).Take(11)]) : null;
            return new EquipmentEstimate(scenario.Start, counts[0], counts[1], counts[2], counts[3], counts[4],
                counts[5], counts[6], counts[7], counts[8], counts[9], TechBaseline(country, rates[country.CurrencyId]),
                mix == null ? 0 : (int)Math.Round(100d * counts[10] / Math.Max(1, counts[3])), mix,
                header == HardwareHeader ? new GroundMix(counts[21], counts[22], counts[23], counts[24], counts[25],
                    counts[26], counts[27], counts[28]) : null,
                header == HardwareHeader ? new FleetMix(counts[29], counts[30], counts[31], counts[32], counts[33],
                    counts[34], counts[35], counts[36], counts[37], counts[38], counts[39], counts[40], counts[41],
                    counts[42], counts[43]) : null,
                security.OpeningMissiles?.GetValueOrDefault(row.Key, new OpeningMissiles()));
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
