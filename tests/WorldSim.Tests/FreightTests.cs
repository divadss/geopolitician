using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FreightTests
{
    private static readonly DateOnly January = new(2000, 1, 1);
    private static readonly CargoBatch Load = new(new("industry", "seller", "inland"), January, "supplier", "gateway",
        ["Gibraltar", "Suez", "Bab-el-Mandeb"], 20, 20, 12, 6, 0, false);

    [Fact]
    public void LoadingWindowSeparatesDispatchFromReceiptAndRespectsCalendar()
    {
        var ledger = new FreightManifest(January);
        Assert.Equal(0, ledger.Outstanding("oil", 17, 0).Share);
        Assert.Equal(.5, ledger.Outstanding("oil", 24, 0).Share, 10);
        Assert.Equal(20.5, ledger.Outstanding("oil", 24, 0).Elapsed, 10);
        Assert.Equal(1, ledger.Outstanding("oil", 32, 0).Share);
        Assert.Equal(1, ledger.Outstanding("lng", 8, 0).Share);
        Assert.Equal(0, ledger.Outstanding("food", 19, 0).Share);
        Assert.True(ledger.Outstanding("industry", 19, 2).Share > ledger.Outstanding("industry", 19, 0).Share);
        var leap = new FreightManifest(January.AddMonths(1));
        var ordinary = new FreightManifest(January.AddMonths(13));
        Assert.Equal(29, leap.Days);
        Assert.True(leap.Outstanding("coal", 17, 0).Share < ordinary.Outstanding("coal", 17, 0).Share);
    }

    [Fact]
    public void CarryOverMergesOnlyMatchingLoadsAndSurvivesSavingAndPartialDischarge()
    {
        var ledger = new FreightManifest(January);
        ledger.Keep(Load);
        ledger.Keep(Load with { Sailed = 9, Quantity = 10, ValueUsd = 15 });
        ledger.Keep(Load with { Via = ["Cape of Good Hope"] });
        ledger.Keep(Load with { Order = Load.Order with { Buyer = "other" } });
        var report = new MaritimeMonth(January, [], [], []) { Afloat = ledger.Close() };
        var copy = JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(report))!;
        Assert.Equal(3, copy.Afloat!.Value.Length);
        var merged = copy.Afloat.Value[0];
        Assert.Equal(30, merged.Quantity);
        Assert.Equal(35, merged.ValueUsd);
        Assert.Equal(7, merged.Sailed);
        Assert.Equal(10, ledger.For("industry", "inland").Landed(60));
        Assert.Equal(default, ledger.For("industry", "gateway"));
        var next = new FreightManifest(January.AddMonths(1));
        foreach (var batch in copy.Afloat.Value) next.Open(batch);
        next.Keep(merged with { Quantity = 5, ValueUsd = 35d / 6, Sailed = 12, WaitDays = 1 });
        Assert.Equal(45, next.For("industry", "inland").Landed(0));
        Assert.Equal(20, next.For("industry", "other").Landed(0));
        Assert.Equal(5, next.For("industry", "inland").Closing);
        Assert.Null(JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(report with { Afloat = null }))!.Afloat);
    }

    [Fact]
    public void ClosureMattersOnlyAheadOfTheCargo()
    {
        var passages = new SeaPassages(January.AddMonths(1), new Dictionary<string, double> { ["Suez"] = 1 });
        var before = passages.Locate(SeaPassages.Basin.Atlantic, Load);
        Assert.True(before.Blocked);
        Assert.Equal(SeaPassages.Basin.Mediterranean, before.Area);
        Assert.Equal(1, before.Passed);
        var after = passages.Locate(SeaPassages.Basin.Atlantic, Load with { Sailed = 9 });
        Assert.False(after.Blocked);
        Assert.Equal(SeaPassages.Basin.Red, after.Area);
        Assert.Equal(2, after.Passed);
        Assert.Contains(passages.Book(before.Area, SeaPassages.Basin.Indian, 1), b => b.Via.Contains("Cape of Good Hope"));
    }
}
