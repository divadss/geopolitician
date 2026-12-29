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
    public void AnotherClosureAndAReloadKeepTheLastOffshoreTurnAndPreviousTolls()
    {
        var changed = Load with
        {
            Via = ["Gibraltar", "Cape of Good Hope", "Malacca"],
            Rerouted = true,
            Passed = 1,
            Days = 44,
            Sailed = 9,
            Turn = new(-18, 30, 1, 9)
        };
        var manifest = new FreightManifest(January);
        manifest.Keep(changed);
        manifest.Keep(changed with { Turn = new(-19, 30, 1, 9) });
        manifest.Keep(changed with { Turn = new(-18, 30, 1, 9) });
        var batches = JsonSerializer.Deserialize<CargoBatch[]>(JsonSerializer.Serialize(manifest.Close()))!;
        Assert.Equal(2, batches.Length);
        var saved = Assert.Single(batches, b => b.Quantity == 40);
        var start = new FreightCourse.Point(4.1, 51.95);
        var end = new FreightCourse.Point(121.55, 31.32);
        var (at, passed) = FreightCourse.Locate(start, end, saved);
        Assert.Equal(1, passed);
        Assert.InRange(FreightCourse.Distance(new(-18, 30), at), 0, .001);
        var midway = saved with { Sailed = 26 };
        Assert.Equal(.5, midway.SailingProgress(), 8);
        var sailing = FreightCourse.Locate(start, end, midway);
        Assert.Equal(sailing, FreightCourse.Locate(new(-74, 40), end, midway));
        Assert.True(sailing.Position.Latitude < 0);
        Assert.InRange(sailing.Passed, 1, 2);
        Assert.Equal((end, 3), FreightCourse.Locate(start, end, saved with { Sailed = 44 }));
        Assert.DoesNotContain("Turn", JsonSerializer.Serialize(Load));
    }

    [Fact]
    public void CounterfactualReusesBalancesWithoutPublishingAnotherCargoManifest()
    {
        var ledger = new FreightManifest(January);
        ledger.Open(Load);
        ledger.Keep(Load with { Quantity = 6, ValueUsd = 6 });
        var copy = new FreightManifest(ledger, January);
        var order = Load.Order;
        Assert.Equal(14, copy.For(order.Traffic, order.Buyer).Landed(0));
        copy.Keep(Load with { Quantity = 4, ValueUsd = 4 });
        Assert.Equal(10, copy.For(order.Traffic, order.Buyer).Landed(0));
        Assert.Empty(copy.Close());
        Assert.Equal(14, ledger.For(order.Traffic, order.Buyer).Landed(0));
        Assert.Equal(6, Assert.Single(ledger.Close()).Quantity);
    }

    [Fact]
    public void InterleavedBookingsKeepFirstEncounterOrderAndSeparateNewReservationsFromReceipts()
    {
        var first = new SeaFreight("industry", "a", "b", 20, 2, ["Suez"], 8, .24, false, 0, .03);
        var other = first with { Buyer = "other", ValueUsd = 5, Slots = .5, ArrivedUsd = 0 };
        var rerouted = first with { ValueUsd = 0, Slots = 0, Rerouted = true, RebookedFrom = 0, DivertedUsd = 20 };
        var receipt = rerouted with { RebookedFrom = null, DivertedUsd = 0, ArrivedUsd = 20, FeesUsd = 0, InsuranceUsd = 0 };
        var rows = FreightManifest.Report([first, other, rerouted, first with { Via = ["Suez"] },
            other, receipt, first, rerouted, receipt]);
        Assert.Equal(4, rows.Length);
        Assert.Equal(60, rows[0].ValueUsd);
        Assert.Null(rows[0].ArrivedUsd);
        Assert.Equal("other", rows[1].Buyer);
        Assert.Equal(10, rows[1].ValueUsd);
        Assert.Equal(0, rows[1].ArrivedUsd);
        Assert.Equal(0, rows[2].RebookedFrom);
        Assert.Equal(40, rows[2].DivertedUsd);
        Assert.Null(rows[3].RebookedFrom);
        Assert.Equal(40, rows[3].ArrivedUsd);
        Assert.Equal(0, rows[3].DivertedUsd + rows[3].Slots + rows[3].FeesUsd);
    }

    [Fact]
    public void PortReportCombinesRepeatedBookingsAndRetainsArrivalsQueuesAndFees()
    {
        var load = new SeaFreight("industry", "a", "b", 20, 2, ["Suez"], 8, .24, false, 0, .03);
        var second = load with { Via = ["Suez"], Days = 10, ArrivedUsd = 5 };
        var landed = load with { ValueUsd = 0, Slots = 0, FeesUsd = 0, InsuranceUsd = 0, ArrivedUsd = 3 };
        var held = landed with { ArrivedUsd = null, HeldUsd = 6 };
        var rows = FreightManifest.Report([load, second, landed, held, held, load with { Buyer = "inland" },
            load with { Via = ["Gibraltar"] }, load with { Rerouted = true }]);
        Assert.Equal(5, rows.Length);
        Assert.Equal(40, rows[0].ValueUsd);
        Assert.Equal(28, rows[0].ArrivedUsd);
        Assert.Equal(9, rows[0].Days);
        Assert.Equal(4, rows[0].Slots);
        Assert.Equal(.48, rows[0].FeesUsd);
        Assert.Equal(.06, rows[0].InsuranceUsd);
        Assert.Equal(12, rows[1].HeldUsd);
        Assert.Equal(0, rows[1].ValueUsd);
        Assert.Equal("inland", rows[2].Buyer);
        Assert.Equal("Gibraltar", rows[3].Via[0]);
        Assert.True(rows[4].Rerouted);
    }

    [Fact]
    public void SuccessionPreservesCargoAndSeparatesNationalContractsFromRegionalSupplies()
    {
        CivilTransportState state = new([], [], new(January, [], [], [])
        {
            Afloat = [
                Load,
                Load with { Order = Load.Order with { Traffic = "lng" } },
                Load with { Order = Load.Order with { Traffic = "food", Region = "coast" } },
                Load with { Order = Load.Order with { Traffic = "food", Region = "interior" } }]
        });
        var result = WorldEngine.DivideFreight(state, "inland", "new", ["coast"], .25, .75);
        var all = result!.Maritime!.Afloat!.Value;
        Assert.Equal(80, all.Sum(b => b.ValueUsd));
        var successor = all.Where(b => b.Order.Buyer == "new").ToDictionary(b => b.Order.Traffic);
        Assert.Equal(5, successor["industry"].Quantity);
        Assert.Equal(15, successor["lng"].Quantity);
        Assert.Equal(20, successor["food"].Quantity);
        Assert.Equal("coast", successor["food"].Order.Region);
        Assert.Equal(4, state.Maritime!.Afloat!.Value.Length);
    }

    [Fact]
    public void AShortPacificCrossingFollowsTheDateLineAndPriorPassagesAreNeverReversed()
    {
        var east = new FreightCourse.Point(179, 11);
        var west = new FreightCourse.Point(-179, 11);
        var arc = FreightCourse.Locate(east, west, Load with { Via = [] });
        Assert.InRange(Math.Abs(arc.Position.Longitude), 179.99, 180);
        var past = FreightCourse.Locate(new(-60, 25), new(70, 17), Load with { Passed = 2 });
        Assert.Equal(2, past.Passed);
        Assert.Equal(new FreightCourse.Point(32.35, 30.6), past.Position);
        Assert.True(FreightCourse.Days(east, west, 2, null, "industry") <
            FreightCourse.Days(east, west, 2, null, "coal"));
    }

    [Fact]
    public void ClosureMattersOnlyAheadOfTheCargo()
    {
        var passages = new SeaPassages(January.AddMonths(1), new Dictionary<string, double> { ["Suez"] = 1 });
        var origin = new FreightCourse.Point(-60, 25);
        var destination = new FreightCourse.Point(70, 17);
        Assert.False(new SeaPassages(January, new Dictionary<string, double>()).Affected(Load));
        Assert.True(passages.Affected(Load));
        var leg = FreightCourse.Locate(origin, destination, Load);
        Assert.Equal(1, leg.Passed);
        Assert.InRange(leg.Position.Longitude, -5.6, 32.35);
        var before = passages.Locate(SeaPassages.Basin.Atlantic, Load.Via, leg.Passed);
        Assert.True(before.Blocked);
        Assert.Equal(SeaPassages.Basin.Mediterranean, before.Area);
        var later = FreightCourse.Locate(origin, destination, Load with { Sailed = 8 });
        Assert.Equal(2, later.Passed);
        var after = passages.Locate(SeaPassages.Basin.Atlantic, Load.Via, later.Passed);
        Assert.False(after.Blocked);
        Assert.Equal(SeaPassages.Basin.Red, after.Area);
        Assert.Contains(passages.Book(before.Area, SeaPassages.Basin.Indian, 1), b => b.Via.Contains("Cape of Good Hope"));
    }
}
