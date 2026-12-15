using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class MonetaryOpeningTests
{
    [Fact]
    public void HigherDollarRateWeakensFloatingKorunaAndLeavesRiyalPegIntact()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create() with { Date = new(2000, 1, 31) };
        var dollar = opening.Currencies.Single(c => c.Id == "USD");
        var koruna = opening.Currencies.Single(c => c.Id == "CZK");
        WorldState Close(double spread) => engine.Advance(opening with
        {
            Currencies = opening.Currencies.Replace(dollar, dollar with { PolicyRate = koruna.PolicyRate + spread })
        }, shockEnabled: false);
        var neutral = Close(0);
        var tighter = Close(.04);
        static double Quote(WorldState world, string id) => world.Currencies.Single(c => c.Id == id).UnitsPerDollar;
        Assert.True(Quote(tighter, "CZK") > Quote(neutral, "CZK"));
        Assert.Equal(1, Quote(tighter, "USD"));
        Assert.Equal(3.75, Quote(neutral, "SAR"), 10);
        Assert.Equal(3.75, Quote(tighter, "SAR"), 10);
        static double Reserves(WorldState world) => world.Countries.Single(c => c.Id == "SAU").EconomyReport!.External.ReservesUsd;
        Assert.True(Reserves(tighter) < Reserves(neutral));
    }

    [Fact]
    public void OpeningEvidenceAndPaymentsRemainDistinctThroughTheFirstClose()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var history = scenario.History!;
        var currencies = history.Currencies;
        JsonElement Currency(WorldState world, string id) =>
            JsonSerializer.SerializeToElement(HistoricalViews.Find(scenario, world, id)).GetProperty("Currency");
        static string[] Cash(JsonElement currency) =>
            currency.GetProperty("Cash").EnumerateArray().Select(value => value.GetString()!).ToArray();

        Assert.Equal(180, currencies.Values.Count(c => c.HistoricalRegimeSource == "exchangeArrangements"));
        Assert.Equal(18, currencies.Values.Count(c => c.HistoricalRegimeSource?.StartsWith("money-", StringComparison.Ordinal) == true));
        Assert.All(currencies.Values, c => Assert.True(history.Sources.ContainsKey(c.HistoricalRegimeSource!)));
        Assert.Contains("MAD and DZD", currencies["SAH"].HistoricalRegime);
        Assert.Null(currencies["SAH"].HistoricalAuthority);
        Assert.Null(currencies["AFG"].Peg);
        var taiwan = Currency(opening, "TWN");
        Assert.Equal("Bank of Taiwan", taiwan.GetProperty("OpeningCashIssuer").GetString());
        Assert.Equal("Central Bank of China", taiwan.GetProperty("Authority").GetString());
        Assert.Equal("Managed float", taiwan.GetProperty("HistoricalRegime").GetString());
        Assert.Equal(31.23, taiwan.GetProperty("UnitsPerDollar").GetDouble(), 8);

        var timor = Currency(opening, "TLS");
        Assert.Equal(["IDR", "USD", "AUD"], Cash(timor));
        Assert.Equal(JsonValueKind.Null, timor.GetProperty("OfficialCurrency").ValueKind);
        Assert.Equal(JsonValueKind.Null, timor.GetProperty("PaymentsAuthority").ValueKind);
        var next = opening;
        do next = engine.Advance(next, true); while (next.Date.Day != 1);
        var after = Currency(next, "TLS");
        Assert.Equal("USD", after.GetProperty("OfficialCurrency").GetString());
        Assert.Equal("Central Payments Office of East Timor", after.GetProperty("PaymentsAuthority").GetString());
        Assert.Equal("SIM-TLS", after.GetProperty("Id").GetString());
        Assert.Equal(Cash(timor), Cash(after));
        Assert.Equal("Bank of Taiwan", Currency(next, "TWN").GetProperty("OpeningCashIssuer").GetString());
        Assert.Equal(["CUP", "CUC", "USD"], Cash(Currency(next, "CUB")));

        JsonElement At(string id, int year, int month, int day) =>
            Currency(next with { Date = new DateOnly(year, month, day) }, id);
        Assert.Equal(Cash(timor), Cash(At("TLS", 2001, 7, 19)));
        Assert.Equal(["USD"], Cash(At("TLS", 2001, 7, 20)));
        Assert.Equal("Banking and Payments Authority of East Timor",
            At("TLS", 2001, 11, 30).GetProperty("PaymentsAuthority").GetString());
        Assert.Equal(["CUP", "CUC", "USD"], Cash(At("CUB", 2004, 11, 7)));
        Assert.Equal(["CUP", "CUC"], Cash(At("CUB", 2004, 11, 8)));
        Assert.Equal(["CUP", "CUC"], Cash(At("CUB", 2021, 6, 30)));
        Assert.Equal(["CUP"], Cash(At("CUB", 2021, 7, 1)));
    }
}
