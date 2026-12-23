using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class HarvestWeather
{
    private readonly record struct Area(string Id, string Name, uint Seed, (int Index, string CountryId)[] Regions);
    private readonly Dictionary<int, Area[]> _harvests;
    private readonly HashSet<(string CountryId, DateOnly Month)> _historicalHarvests;

    public HarvestWeather(Scenario scenario, HarvestWeatherDefinition definition, IReadOnlyDictionary<string, int> indexes)
    {
        var owners = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
        var profiles = (scenario.FoodMarket?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        _historicalHarvests = (scenario.SeasonalHarvestShortfalls ?? []).Select(item => (item.CountryId, item.Month))
            .Concat((definition.ObservedHarvests ?? []).Select(item => (item.CountryId, item.Month))).ToHashSet();
        _harvests = definition.Areas.SelectMany(area => area.RegionIds
            .Where(id => indexes.ContainsKey(id) && profiles.GetValueOrDefault(id)?.AnnualHarvest != 0)
            .SelectMany(id => (profiles.GetValueOrDefault(id)?.Harvests() ?? [SeasonalHarvestShortfall.HarvestMonth])
                .Select(m => (Id: id, Month: m)))
            .GroupBy(item => item.Month, item => item.Id)
            .Select(group => (Month: group.Key, Area: new Area(area.Id, area.Name, AreaSeed(scenario.GlobalCalibration && !scenario.ReferenceExperiment ? definition.Seed ^ scenario.EventSeed : definition.Seed, area.Id),
                [.. group.Select(id => (indexes[id], owners[id]))])))).GroupBy(item => item.Month, item => item.Area).ToDictionary(g => g.Key, g => g.ToArray());
    }

    public Dictionary<int, HarvestAdjustment>? Settle(DateOnly month, DateOnly date, Dictionary<int, HarvestAdjustment>? adjustments,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (!_harvests.TryGetValue(month.Month, out var areas)) return adjustments;
        var monthIndex = (month.Year - 1) * 12 + month.Month - 1;
        Span<double> losses = areas.Length <= 256 ? stackalloc double[areas.Length] : new double[areas.Length];
        for (int i = 0; i < areas.Length; i++)
        {
            // Keep the four lagged observations in chronological calculation order.
            var moisture = 0d;
            for (var lag = 0; lag < 4; lag++) moisture += Moisture(areas[i].Seed, monthIndex - lag);
            losses[i] = -moisture;
        }
        NumericBatch.Divide(losses, 4);
        NumericBatch.Scale(losses, .32);
        for (int i = 0; i < areas.Length; i++)
        {
            var area = areas[i];
            var loss = Math.Clamp(losses[i], -.18, .26);
            if (Math.Abs(loss) < 0.03) continue;

            var type = loss > 0 ? "harvest_weather_loss" : "harvest_weather_gain";
            var cause = FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{area.Id}");
            string? country = null;
            var count = 0;
            foreach (var region in area.Regions)
            {
                if (_historicalHarvests.Contains((region.CountryId, month))) continue;
                adjustments ??= [];
                if (!adjustments.TryAdd(region.Index, new(loss, cause))) continue;
                country ??= region.CountryId;
                count++;
            }
            if (country is not null)
                events.Add(new(cause, type, date, country, null, loss > 0 ? "Dry season reduces the harvest" : "Favorable weather lifts the harvest",
                    FormattableString.Invariant($"{area.Name}: weather changed aggregate food production by {-loss:+0.0%;-0.0%} across {count} regions."), null));
        }
        return adjustments;
    }

    private static uint AreaSeed(int seed, string id)
    {
        var hash = unchecked((uint)seed ^ 2166136261u);
        foreach (var character in id) hash = unchecked((hash ^ character) * 16777619u);
        return hash;
    }

    private static double Moisture(uint areaSeed, int monthIndex)
    {
        // A stable integer hash lets any saved revision reproduce the same monthly input.
        unchecked
        {
            var value = areaSeed + (uint)monthIndex * 0x9E3779B9u;
            value = (value ^ (value >> 16)) * 0x21F0AAADu;
            value = (value ^ (value >> 15)) * 0x735A2D97u;
            return (value ^ (value >> 15)) / (double)uint.MaxValue * 2 - 1;
        }
    }
}

internal readonly record struct HarvestAdjustment(double LostShare, string CauseId);
