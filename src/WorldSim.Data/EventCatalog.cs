using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

public static class EventCatalog
{
    public static IReadOnlyDictionary<string, EventDefinition> Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 2)
        {
            throw new InvalidDataException("The event catalog requires schema version 2.");
        }

        var definitions = root.GetProperty("events").Deserialize<EventDefinition[]>(ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("The event catalog contains no definitions.");
        var catalog = new Dictionary<string, EventDefinition>(StringComparer.Ordinal);
        foreach (var item in definitions)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !item.Id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')
                || !double.IsFinite(item.BaseProbability) || item.BaseProbability is < 0 or > 1
                || item.CooldownMonths is < 0 or > 1200 || item.OnsetDelayMonths is < 0 or > 1200
                || item.Scope is not ("country" or "region" or "pair" or "regionPair" or "world")
                || item.Period is not ("year" or "quarter" or "season" or "election" or "schoolYear")
                || item.Period == "election" && item.Scope != "country"
                || item.Runtime is { } rule && !ValidRule(item, rule))
                throw new InvalidDataException($"Invalid event definition: {item.Id}.");

            if (!catalog.TryAdd(item.Id, item))
                throw new InvalidDataException($"Duplicate event id: {item.Id}.");
        }

        return catalog;
    }

    private static bool ValidRule(EventDefinition item, RandomEventRule rule) =>
        !string.IsNullOrWhiteSpace(item.Name) && double.IsFinite(rule.Amount) &&
        (rule.Probability is not { } chance || double.IsFinite(chance) && chance is >= 0 and <= 1) &&
        (rule.Effect switch
        {
            "presidentialSuccession" => item.Scope == "country" && rule.Amount == 0,
            "relations" => item.Scope == "pair" && Math.Abs(rule.Amount) is > 0 and <= 25,
            "approval" or "safety" => Math.Abs(rule.Amount) is > 0 and <= 25,
            "harvest" or "production" or "tourism" or "school" or "care" or "credit" =>
                Math.Abs(rule.Amount) is > 0 and <= 0.5,
            _ => false,
        }) && (rule.Conditions ?? []).All(condition => ValidCondition(condition) &&
            (condition.Metric is not ("relation" or "sharedBorder" or "bilateralDispute") || item.Scope == "pair"));

    private static bool ValidCondition(EventCondition condition)
    {
        var range = condition.Metric switch
        {
            "safety" or "approval" or "employment" or "satisfaction" or "education" or "health" or "energy" or
                "food" or "industrialShare" or "badLoans" or "bankCapital" or "tourismOccupancy" or "ruggedness" or "surfaceWater" => (0d, 100d),
            "latitude" => (0d, 90d),
            "relation" => (-100d, 100d),
            "population" or "courtBacklog" or "purchasingPower" => (0d, double.MaxValue),
            "month" or "localSeasonMonth" => (1d, 13d),
            "coalition" or "government" or "state" or "conflict" or "civicIssue" or "coastal" or "volcanicExposure" or "seismicExposure" or "prolongedDrought" or
                "sharedBorder" or "bilateralDispute" or "recentFlood" or "minorityCabinet" => (0d, 1d),
            _ => (double.NaN, double.NaN),
        };
        bool InRange(double value) => value >= range.Item1 && value <= range.Item2;
        return (condition.Below is not null || condition.AtLeast is not null) &&
            (condition.Below is not { } upper || InRange(upper)) &&
            (condition.AtLeast is not { } lower || InRange(lower)) &&
            (condition.Below is not { } max || condition.AtLeast is not { } min || min < max);
    }
}
