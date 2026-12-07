using System.Text.Json;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ReferenceTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");

    [Theory]
    [InlineData("tax_response")]
    [InlineData("two_regions_15_days")]
    [InlineData("trust_and_reporting")]
    [InlineData("police_and_courts")]
    [InlineData("old_cases")]
    [InlineData("comparable_rates")]
    [InlineData("peaceful_assembly")]
    [InlineData("strike_balance")]
    [InlineData("independent_incident")]
    [InlineData("conditional_occurrence")]
    [InlineData("late_revision")]
    public void EvaluatesSuppliedReferenceFixture(string id)
    {
        using var scenarios = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Data, "fixtures", "reference-scenarios.cs.json")));
        var fixture = scenarios.RootElement.GetProperty("scenarios").EnumerateArray().Single(item => Text(item, "id") == id);
        var input = fixture.GetProperty("inputs");
        var expected = fixture.GetProperty("expected");

        switch (Text(fixture, "kind"))
        {
            case "taxResponse":
                CheckTax(input, expected);
                break;
            case "battleReplay":
                CheckContest(input, expected);
                break;
            case "reporting":
                CheckReporting(input, expected);
                break;
            case "caseQueues":
                Compare(expected, CivicAccounting.SettleCases(Number(input, "openingPolice"), Number(input, "recorded"),
                    Number(input, "caseFte"), Number(input, "monthlyUnitsPerFte"), Number(input, "availability"),
                    Number(input, "cleared"), Number(input, "referred"), Number(input, "openingCourt"),
                    Number(input, "otherCourtIntake"), Number(input, "courtCapacity")));
                break;
            case "regionalRates":
                var regions = Array(input, "regions");
                var rates = regions.Select(region => CivicAccounting.RatePer100k(Number(region, "recorded"),
                    Number(region, "averagePopulation")));
                Compare(expected, new
                {
                    RatesPer100k = rates,
                    NationalRatePer100k = CivicAccounting.RatePer100k(regions.Sum(region => Number(region, "recorded")),
                        regions.Sum(region => Number(region, "averagePopulation")))
                });
                break;
            case "civicEpisode":
                var actions = Array(input, "days").Select(day => new CivicAction(day.GetProperty("day").GetInt32(),
                    Text(day, "action"), day.TryGetProperty("eventId", out var evt) ? evt.GetString() : null,
                    day.TryGetProperty("interruptedHours", out var hours) ? hours.GetInt32() : 0));
                Compare(expected, CivicAccounting.Summarize(actions));
                break;
            case "strikeHours":
                var (netStrike, worked) = CivicAccounting.SettleStrike(input.GetProperty("plannedHours").GetInt32(),
                    input.GetProperty("otherAbsentHours").GetInt32(), input.GetProperty("strikeHours").GetInt32(),
                    input.GetProperty("overlapHours").GetInt32());
                Compare(expected, new { NetStrikeHours = netStrike, WorkedHours = worked, UnrestDays = 0 });
                break;
            case "eventChance":
                var catalog = EventCatalog.Load(Path.Combine(Data, "catalogs", "events.cs.json"));
                Assert.Equal(60, catalog.Count);
                var rule = catalog[Text(input, "eventId")];
                var probability = Array(input, "eligible").Select(eligible =>
                    CivicAccounting.AdjustedPeriodProbability(rule.BaseProbability, Number(input, "riskMultiplier"),
                        eligible.GetBoolean())).ToArray();
                Compare(expected, new
                {
                    PeriodProbability = probability,
                    EligibleDailyProbability = CivicAccounting.DailyProbability(probability[1], input.GetProperty("periodDays").GetInt32())
                });
                break;
            case "statisticalCorrection":
                var original = input.GetProperty("recordedBefore").GetInt32();
                var revisions = Array(input, "updates").Select(update => (Text(update, "id"), update.GetProperty("delta").GetInt32()));
                Compare(expected, new
                {
                    AsKnownInFebruary = original,
                    RevisedJanuary = CivicAccounting.ReviseRecordedCount(original, revisions),
                    MarchNewIncidents = 0
                });
                break;
            default:
                throw new InvalidDataException("Unsupported reference fixture.");
        }
    }

    private static void CheckTax(JsonElement input, JsonElement expected)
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
        Compare(expected, new
        {
            InitialRevenueMillions = baseMillions * initialRate * collection,
            StaticRevenueMillions = baseMillions * newRate * collection,
            Rows = rows
        });
    }

    private static void CheckReporting(JsonElement input, JsonElement expected)
    {
        var months = Array(input, "months");
        var records = months.Select(month => CivicAccounting.RecordIncidents(Number(month, "incidents"),
            Number(month, "reportingShare"), Number(month, "recordingShare"), Number(month, "additionalRecorded"))).ToArray();
        Compare(expected, new
        {
            Reports = records.Select(item => item.Reports),
            Recorded = records.Select(item => item.Recorded),
            Unreported = records.Select(item => item.Unreported),
            ReportedButUnrecorded = records.Select(item => item.ReportedButUnrecorded),
            IncidentsChangePct = (Number(months[1], "incidents") / Number(months[0], "incidents") - 1) * 100,
            RecordedChangePct = (records[1].Recorded / records[0].Recorded - 1) * 100
        });
    }

    private static void CheckContest(JsonElement input, JsonElement expected)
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
        Compare(expected, new { Regions = regions, RecognizedState = Text(input, "initialRecognizedState"), WarClosed = false });
    }

    private static JsonElement[] Array(JsonElement element, string key) => [.. element.GetProperty(key).EnumerateArray()];
    private static string Text(JsonElement element, string key) => element.GetProperty(key).GetString()!;
    private static double Number(JsonElement element, string key) => element.GetProperty(key).GetDouble();

    private static void Compare<T>(JsonElement expected, T actual) =>
        AssertMatches(expected, JsonSerializer.SerializeToElement(actual, ScenarioLoader.JsonOptions));

    private static void AssertMatches(JsonElement expected, JsonElement actual)
    {
        Assert.Equal(expected.ValueKind, actual.ValueKind);
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var entry in expected.EnumerateObject())
                {
                    AssertMatches(entry.Value, actual.GetProperty(entry.Name));
                }
                break;
            case JsonValueKind.Array:
                Assert.Equal(expected.GetArrayLength(), actual.GetArrayLength());
                foreach (var (left, right) in expected.EnumerateArray().Zip(actual.EnumerateArray()))
                {
                    AssertMatches(left, right);
                }
                break;
            case JsonValueKind.Number:
                Assert.InRange(Math.Abs(expected.GetDouble() - actual.GetDouble()), 0, 1e-10);
                break;
            default:
                Assert.Equal(expected.ToString(), actual.ToString());
                break;
        }
    }
}
