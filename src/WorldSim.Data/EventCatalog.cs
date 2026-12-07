using System.Text.Json;

namespace WorldSim.Data;

public sealed record EventDefinition(string Id, string Scope, string Period, double BaseProbability,
    int CooldownMonths, int OnsetDelayMonths);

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
        if (definitions.Any(item => string.IsNullOrWhiteSpace(item.Id) || item.BaseProbability is < 0 or > 1
            || item.CooldownMonths < 0 || item.OnsetDelayMonths < 0
            || item.Scope is not ("country" or "region" or "pair" or "regionPair" or "world")
            || item.Period is not ("year" or "quarter" or "season" or "election" or "schoolYear")))
        {
            throw new InvalidDataException("An event definition has an unsupported value.");
        }

        return definitions.ToDictionary(item => item.Id, StringComparer.Ordinal);
    }
}
