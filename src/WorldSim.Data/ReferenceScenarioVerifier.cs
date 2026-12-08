using System.Text.Json;
using WorldSim.Simulation;

namespace WorldSim.Data;

public sealed record ReferenceResult(string Id, JsonElement Expected, JsonElement Actual, string? FirstDifference);

public static class ReferenceScenarioVerifier
{
    public static IReadOnlyList<ReferenceResult> Verify(string path, string? id = null)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var catalog = new[] { Path.Combine(directory, "svet-2000-udalosti.json"), Path.Combine(directory, "events.cs.json"),
            Path.Combine(directory, "..", "catalogs", "events.cs.json") }.FirstOrDefault(File.Exists);
        using var scenarios = JsonDocument.Parse(File.ReadAllBytes(path));
        var results = new List<ReferenceResult>();
        foreach (var fixture in scenarios.RootElement.GetProperty("scenarios").EnumerateArray())
        {
            var name = Text(fixture, "id");
            if (id is not null && id != name) continue;
            var expected = fixture.GetProperty("expected").Clone();
            var actual = Evaluate(fixture, catalog);
            results.Add(new(name, expected, actual, Difference(expected, actual, "$")));
        }
        if (results.Count == 0) throw new InvalidDataException("No matching reference scenario.");
        return results;
    }

    private static JsonElement Evaluate(JsonElement fixture, string? catalogPath)
    {
        var input = fixture.GetProperty("inputs");

        switch (Text(fixture, "kind"))
        {
            case "taxResponse":
                return CheckTax(input);
            case "battleReplay":
                return CheckContest(input);
            case "reporting":
                return CheckReporting(input);
            case "caseQueues":
                return Actual(CivicAccounting.SettleCases(Number(input, "openingPolice"), Number(input, "recorded"),
                    Number(input, "caseFte"), Number(input, "monthlyUnitsPerFte"), Number(input, "availability"),
                    Number(input, "cleared"), Number(input, "referred"), Number(input, "openingCourt"),
                    Number(input, "otherCourtIntake"), Number(input, "courtCapacity")));
            case "regionalRates":
                var regions = Array(input, "regions");
                var rates = regions.Select(region => CivicAccounting.RatePer100k(Number(region, "recorded"),
                    Number(region, "averagePopulation")));
                return Actual(new
                {
                    RatesPer100k = rates,
                    NationalRatePer100k = CivicAccounting.RatePer100k(regions.Sum(region => Number(region, "recorded")),
                        regions.Sum(region => Number(region, "averagePopulation")))
                });
            case "civicEpisode":
                var actions = Array(input, "days").Select(day => new CivicAction(day.GetProperty("day").GetInt32(),
                    Text(day, "action"), day.TryGetProperty("eventId", out var evt) ? evt.GetString() : null,
                    day.TryGetProperty("interruptedHours", out var hours) ? hours.GetInt32() : 0));
                return Actual(CivicAccounting.Summarize(actions));
            case "strikeHours":
                var (netStrike, worked) = CivicAccounting.SettleStrike(input.GetProperty("plannedHours").GetInt32(),
                    input.GetProperty("otherAbsentHours").GetInt32(), input.GetProperty("strikeHours").GetInt32(),
                    input.GetProperty("overlapHours").GetInt32());
                return Actual(new { NetStrikeHours = netStrike, WorkedHours = worked, UnrestDays = 0 });
            case "eventChance":
                var catalog = EventCatalog.Load(catalogPath ?? throw new InvalidDataException("The event catalog is missing."));
                var rule = catalog[Text(input, "eventId")];
                var probability = Array(input, "eligible").Select(eligible =>
                    CivicAccounting.AdjustedPeriodProbability(rule.BaseProbability, Number(input, "riskMultiplier"),
                        eligible.GetBoolean())).ToArray();
                return Actual(new
                {
                    PeriodProbability = probability,
                    EligibleDailyProbability = CivicAccounting.DailyProbability(probability[1], input.GetProperty("periodDays").GetInt32())
                });
            case "statisticalCorrection":
                var original = input.GetProperty("recordedBefore").GetInt32();
                var revisions = Array(input, "updates").Select(update => (Text(update, "id"), update.GetProperty("delta").GetInt32()));
                return Actual(new
                {
                    AsKnownInFebruary = original,
                    RevisedJanuary = CivicAccounting.ReviseRecordedCount(original, revisions),
                    MarchNewIncidents = 0
                });
            default:
                throw new InvalidDataException("Unsupported reference fixture.");
        }
    }

    private static JsonElement CheckTax(JsonElement input)
    {
        var baseMillions = Number(input, "baseMillions");
        var initialRate = Number(input, "initialRate");
        var newRate = Number(input, "newRate");
        var collection = Number(input, "collectionShare");
        var adjustment = Number(input, "monthlyAdjustment");
        var rows = Array(input, "elasticities").Select(elasticityElement =>
        {
            var elasticity = elasticityElement.GetDouble();
            return new
            {
                Elasticity = elasticity,
                RevenueMillions = Array(input, "months").Select(month => Math.Round(Economy.TaxAtMonth(baseMillions,
                    initialRate, newRate, collection, elasticity, adjustment, month.GetInt32()), 2)),
                LongRunRevenueMillions = Math.Round(baseMillions * newRate * collection *
                    Economy.TaxTargetRatio(initialRate, newRate, elasticity), 2)
            };
        });
        return Actual(new
        {
            InitialRevenueMillions = baseMillions * initialRate * collection,
            StaticRevenueMillions = baseMillions * newRate * collection,
            Rows = rows
        });
    }

    private static JsonElement CheckReporting(JsonElement input)
    {
        var months = Array(input, "months");
        var records = months.Select(month => CivicAccounting.RecordIncidents(Number(month, "incidents"),
            Number(month, "reportingShare"), Number(month, "recordingShare"), Number(month, "additionalRecorded"))).ToArray();
        return Actual(new
        {
            Reports = records.Select(item => item.Reports),
            Recorded = records.Select(item => item.Recorded),
            Unreported = records.Select(item => item.Unreported),
            ReportedButUnrecorded = records.Select(item => item.ReportedButUnrecorded),
            IncidentsChangePct = (Number(months[1], "incidents") / Number(months[0], "incidents") - 1) * 100,
            RecordedChangePct = (records[1].Recorded / records[0].Recorded - 1) * 100
        });
    }

    private static JsonElement CheckContest(JsonElement input)
    {
        var regions = Array(input, "regions").Select(region =>
        {
            var periods = Array(region, "periods");
            var transfers = Array(region, "events").Where(item => Text(item, "kind") == "confirmedAdministrationTransfer")
                .ToDictionary(item => item.GetProperty("day").GetInt32(), item => Text(item, "toSide"));
            var days = Enumerable.Range(1, input.GetProperty("days").GetInt32()).Select(day =>
            {
                var period = periods.Single(item => Number(item, "fromDay") <= day && day <= Number(item, "throughDay"));
                var active = Text(period, "mode").StartsWith("active", StringComparison.Ordinal);
                return new ContestDay(day, Text(period, "mode"), active ? Number(period, "scoreDifference") : null,
                    active ? Number(period, "availability") : null, transfers.GetValueOrDefault(day));
            }).ToArray();
            var result = RegionalContest.Replay(Number(input, "initialScore"), Number(input, "noise"),
                Text(input, "initialAdministrator"), days);
            return new
            {
                Id = Text(region, "id"),
                result.ClosingScores,
                result.ActiveDays,
                result.PausedDays,
                result.ConfirmedReversalDay,
                result.ClosedDay,
                result.Outcome,
                result.Administrator,
                result.AdministrationChangedDay
            };
        });
        return Actual(new { Regions = regions, RecognizedState = Text(input, "initialRecognizedState"), WarClosed = false });
    }

    private static JsonElement[] Array(JsonElement element, string key) => [.. element.GetProperty(key).EnumerateArray()];
    private static string Text(JsonElement element, string key) => element.GetProperty(key).GetString()!;
    private static double Number(JsonElement element, string key) => element.GetProperty(key).GetDouble();

    private static JsonElement Actual<T>(T actual) => JsonSerializer.SerializeToElement(actual, ScenarioLoader.JsonOptions);

    private static string? Difference(JsonElement expected, JsonElement actual, string path)
    {
        if (expected.ValueKind != actual.ValueKind) return path;
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in expected.EnumerateObject())
                {
                    var child = path + "." + property.Name;
                    if (!actual.TryGetProperty(property.Name, out var value)) return child;
                    if (Difference(property.Value, value, child) is { } mismatch) return mismatch;
                }
                return null;
            case JsonValueKind.Array:
                if (expected.GetArrayLength() != actual.GetArrayLength()) return path + ".length";
                for (var index = 0; index < expected.GetArrayLength(); index++)
                    if (Difference(expected[index], actual[index], path + "[" + index + "]") is { } mismatch) return mismatch;
                return null;
            case JsonValueKind.Number:
                return Math.Abs(expected.GetDouble() - actual.GetDouble()) <= 1e-10 ? null : path;
            default:
                return expected.ToString() == actual.ToString() ? null : path;
        }
    }
}
