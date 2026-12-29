using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class InputSecurityTests
{
    private static SupplyContract Supply(string id, double order, double sent) =>
        new(id, order, sent, .02, 0, 1, false, new DateOnly(2000, 7, 1));

    private static InputStocks Close(InputStocks? old, double dispatched, double arrived, double transit,
        double reserve = .5, bool publicStore = true) => InputSecurity.Close(old, reserve, 30, 100, arrived, transit, 4000,
            [Supply("supplier", 100, dispatched)], publicStore, 0);

    [Fact]
    public void AlternativeSourcesMustActuallyImproveFulfilmentAndDiscountsDoNotRemoveParts()
    {
        var discounted = Supply("discount", 90, 40) with { ExportDiscountUsd = 10 };
        var equivalent = Supply("fullPrice", 100, 50);
        Assert.Equal(.5, InputSecurity.Fulfilment(discounted));
        var fulfilled = InputSecurity.Fulfilment(equivalent);
        Assert.Equal(0, InputSecurity.Reassign(100, 1, 1, fulfilled, InputSecurity.Fulfilment(discounted), 40, 0, 0));
        Assert.True(InputSecurity.Reassign(100, 1, 1, fulfilled, InputSecurity.Fulfilment(null), 40, 0, 0) > 0);
    }

    [Fact]
    public void PaidGoodsAtSeaDoNotRefillTheStrategicStockUntilDischarge()
    {
        var before = Close(null, 100, 100, 0);
        Assert.True(before.StrategicUsd > 0);
        var delayed = Close(before, 100, 0, 100);
        Assert.Equal(before.ClosingUsd, delayed.OpeningUsd);
        Assert.Equal(before.ClosingUsd, delayed.UsedUsd);
        Assert.Equal(0, delayed.ClosingUsd);
        Assert.Equal(before.StrategicUsd, delayed.ReleasedUsd, 8);
        Assert.Equal(0, delayed.StrategicUsd);
        Assert.True(delayed.Pressure > 0);
        var recovered = Close(JsonSerializer.Deserialize<InputStocks>(JsonSerializer.Serialize(delayed)), 100, 200, 0);
        Assert.True(recovered.Pressure < delayed.Pressure);
        Assert.Equal(0, recovered.ShortMonths);
        Assert.True(recovered.ClosingUsd > 0);
        Assert.True(recovered.StrategicUsd > 0);
        Assert.Equal(300 + before.OpeningUsd,
            before.UsedUsd + delayed.UsedUsd + recovered.UsedUsd + recovered.ClosingUsd, 8);
        Assert.Equal(recovered.ClosingUsd, recovered.Portion(.7).ClosingUsd + recovered.Portion(.3).ClosingUsd, 8);
    }

    [Fact]
    public void LiquidityBufferReflectsActualReplenishmentAndPaidCargo()
    {
        Assert.Equal(0, InputSecurity.LiquidityMonths(null, 100));
        var empty = Close(null, 0, 0, 0, reserve: 0);
        Assert.Equal(0, InputSecurity.LiquidityMonths(empty, 0));
        Assert.Equal(.25, InputSecurity.LiquidityMonths(empty, 20));
        var filled = empty with { Days = empty.TargetDays };
        Assert.Equal(0, InputSecurity.LiquidityMonths(filled, 200));
        var paid = filled with { InTransitUsd = 20 };
        Assert.InRange(InputSecurity.LiquidityMonths(paid, 200), .025, .10);
        Assert.True(InputSecurity.LiquidityMonths(paid with { Reliability = 0 }, 200) >
            InputSecurity.LiquidityMonths(paid, 200));
    }

    [Fact]
    public void SpotOrdersShrinkWhenReplenishmentIsAlreadyOnTheWay()
    {
        Assert.Equal(0, InputSecurity.Contingency(null));
        var empty = Close(null, 0, 0, 0, reserve: 0);
        var paid = empty with { InTransitUsd = empty.DemandUsd };
        Assert.InRange(InputSecurity.Contingency(empty), .01, .15);
        Assert.True(InputSecurity.Contingency(empty) > InputSecurity.Contingency(paid));
        Assert.Equal(0, InputSecurity.Contingency(empty with { Days = empty.TargetDays, Pressure = 0 }));
    }

    [Fact]
    public void AlternativePurchasesRequireSpareStockAnOpenRouteAndAffordableTerms()
    {
        Assert.Equal(0, InputSecurity.Reassign(100, 1, 0, 0, 0, 80, 0, 0));
        Assert.Equal(0, InputSecurity.Reassign(100, 1, 0, 0, 1, 0, 0, 0));
        Assert.Equal(0, InputSecurity.Reassign(100, 1, 1, 1, 1, 80, 0, 0));
        Assert.Equal(0, InputSecurity.Reassign(100, 1, 0, 0, 1, 80, .2, 1));
        Assert.Equal(15, InputSecurity.Reassign(100, 1, 0, 0, 1, 15, 0, 0));
        var resilient = Close(null, 100, 100, 0);
        Assert.True(InputSecurity.Search(Close(resilient, 0, 0, 0)) > InputSecurity.Search(resilient));
    }

    [Fact]
    public void RiskAndSupplierConcentrationSetTheTargetAndNeverCreateInventory()
    {
        var dependent = Close(null, 100, 100, 0);
        var diverse = InputSecurity.Close(null, .5, 30, 100, 100, 0, 4000,
            [Supply("one", 50, 50), Supply("two", 50, 50)], true, 0);
        Assert.True(dependent.TargetDays > diverse.TargetDays);
        Assert.Equal(.5, diverse.Concentration);
        Assert.Equal(.5, diverse.MainShare);
        var squeezed = Close(dependent, 0, 0, 0);
        var prolonged = Close(squeezed, 0, 0, 0);
        Assert.True(prolonged.Reliability < squeezed.Reliability);
        Assert.True(prolonged.Pressure > squeezed.Pressure);
        Assert.True(prolonged.TargetDays > dependent.TargetDays);
        Assert.Equal(0, prolonged.OpeningUsd + prolonged.UsedUsd + prolonged.ClosingUsd);
        var privateOnly = Close(null, 100, 100, 0, publicStore: false);
        Assert.Equal(0, privateOnly.StrategicUsd);
        Assert.Equal(dependent.ClosingUsd, privateOnly.ClosingUsd);
        Assert.Equal(0, Close(null, 0, 0, 0, reserve: 0).ClosingUsd);
    }
}
