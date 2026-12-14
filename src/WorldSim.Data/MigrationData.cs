using WorldSim.Core;

namespace WorldSim.Data;

internal static class MigrationData
{
    public static void Validate(MigrationDefinition migration, IEnumerable<string> regions, IEnumerable<string> countries)
    {
        if (migration.Regions.IsDefaultOrEmpty || migration.Routes.IsDefaultOrEmpty)
            throw new InvalidDataException("A migration definition requires regional policies and routes.");
        var known = regions.ToHashSet(StringComparer.Ordinal);
        var policies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in migration.Regions)
            if (!known.Contains(item.RegionId) || !policies.Add(item.RegionId) || item.HousingCapacity < 0 ||
                !double.IsFinite(item.MonthlyDepartureShare) || item.MonthlyDepartureShare is < 0 or > 1 ||
                !double.IsFinite(item.AnnualHousingGrowth) || item.AnnualHousingGrowth is < 0 or > 0.1)
                throw new InvalidDataException($"Invalid migration policy for {item.RegionId}.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var pairs = new HashSet<(string, string)>();
        foreach (var item in migration.Routes)
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || !policies.Contains(item.FromRegionId) ||
                !policies.Contains(item.ToRegionId) || item.FromRegionId == item.ToRegionId || item.MonthlyCapacity <= 0 ||
                item.BaseMonthlyDemand < 0 || item.BaseMonthlyDemand > item.MonthlyCapacity ||
                !pairs.Add((item.FromRegionId, item.ToRegionId)))
                throw new InvalidDataException($"Invalid migration route {item.Id}.");

        var governments = countries.ToHashSet(StringComparer.Ordinal);
        var communities = new HashSet<(string, string)>();
        foreach (var stock in migration.OpeningCommunities ?? [])
            if (stock is null || !governments.Contains(stock.Home) || !governments.Contains(stock.Host) ||
                stock.Home == stock.Host || stock.Residents <= 0 || !communities.Add((stock.Home, stock.Host)))
                throw new InvalidDataException("Invalid opening migrant community.");

        foreach (var group in (migration.EntryRules ?? []).GroupBy(item => item.CountryId))
        {
            DateOnly? end = DateOnly.MinValue;
            foreach (var entry in group.OrderBy(item => item.From))
            {
                if (!governments.Contains(entry.CountryId) || entry.From.Day != 1 || entry.Until?.Day is not (null or 1) ||
                    entry.Until <= entry.From || entry.From < end || end is null || entry.MonthlyAdmissions < 0)
                    throw new InvalidDataException($"Invalid migration admission rule for {entry.CountryId}.");
                end = entry.Until;
            }
        }
    }
}
