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
    public void AdaptationUsesPurchasedSurplusOnceAndSurvivesTransferAndReload()
    {
        var empty = Close(null, 0, 0, 0, 0);
        Assert.Equal(0, InputSecurity.Adapt(empty, 99, 100, 110, 110));
        Assert.Equal(0, InputSecurity.Adapt(empty, 130, 100, 100, 100));
        Assert.Equal(0, InputSecurity.Adapt(empty with { Days = 90, UsedUsd = 90 }, 120, 100, 120, 120));
        // Old stocks and delayed deliveries may exceed the current order even
        // when this month's invoices were refused or only partly funded.
        Assert.Equal(0, InputSecurity.Adapt(empty, 130, 100, 120, 0));
        Assert.Equal(1, InputSecurity.Adapt(empty, 130, 100, 120, 2));
        var paid = InputSecurity.Adapt(empty, 110, 100, 120, 120);
        Assert.InRange(paid, .01, 10);
        var staged = empty with { AdaptingUsd = paid };
        Assert.Equal(0, staged.ClosingUsd);
        var stored = JsonSerializer.Deserialize<InputStocks>(JsonSerializer.Serialize(staged))!;
        var received = Close(stored, 0, 0, 0);
        var unassisted = Close(empty, 0, 0, 0);
        Assert.Equal(paid, received.AdaptedUsd);
        Assert.Equal(paid, received.UsedUsd);
        Assert.Equal(0, received.ArrivedUsd + received.DispatchedUsd + received.AdaptingUsd);
        Assert.Equal(unassisted.Reliability, received.Reliability);
        Assert.True(received.Pressure < unassisted.Pressure);
        var later = Close(received, 0, 0, 0);
        Assert.Equal(0, later.AdaptedUsd + later.UsedUsd);
        Assert.Equal(paid, stored.Portion(.3).AdaptingUsd + stored.Portion(.7).AdaptingUsd, 8);
        Assert.Equal(paid, received.Portion(.3).AdaptedUsd + received.Portion(.7).AdaptedUsd, 8);
    }

    [Fact]
    public void AStandbyBidKeepsTheEarnedPartOfEachExistingAllocation()
    {
        const double normal = 1d / 3;
        const double widened = 1d / 4;
        double Share(SupplyContract? prior) => InputSecurity.RetainedShare(prior, normal, widened);
        Assert.Equal(widened, Share(null));
        Assert.Equal(widened, Share(Supply("new", 0, 0)));
        Assert.Equal(widened, Share(Supply("missed", 30, 0)));
        Assert.Equal(normal, Share(Supply("old", 30, 30)));
        Assert.Equal((normal + widened) / 2, Share(Supply("late", 30, 15)), 10);
        Assert.Equal(normal, Share(Supply("rebate", 25, 25) with { ExportDiscountUsd = 5 }));
    }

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
    public void BriefDelaysCostHoursAndSustainedDisruptionReducesIndustrialHiringUntilRecovery()
    {
        Assert.Equal(0, InputSecurity.HiringLoss(null));
        var onTime = Close(null, 100, 100, 0);
        var late = Close(onTime, 100, 0, 100);
        Assert.Equal(0, InputSecurity.HiringLoss(late));
        var shortage = Close(late, 0, 0, 100);
        Assert.InRange(InputSecurity.HiringLoss(shortage), .001, .06);
        var clearing = Close(shortage, 100, 200, 0);
        Assert.True(InputSecurity.HiringLoss(clearing) < InputSecurity.HiringLoss(shortage));
        Assert.Equal(0, InputSecurity.HiringLoss(Close(clearing, 100, 100, 0)));
        Assert.Equal(.06, InputSecurity.HiringLoss(shortage with { Pressure = 1 }));
        Assert.Equal(0, InputSecurity.HiringLoss(shortage with { DemandUsd = 0 }));
    }

    [Fact]
    public void CurrencyKeptForEmergencyPurchasesFallsWithArrivalsAndReliableSupply()
    {
        var empty = Close(null, 0, 0, 0, reserve: 0);
        Assert.Equal(0, InputSecurity.ImportBuffer(null, 100, 500));
        Assert.Equal(0, InputSecurity.ImportBuffer(empty, 100, 0));
        Assert.Equal(.25, InputSecurity.ImportBuffer(empty, 100, 10));
        var committed = empty with { InTransitUsd = 30 };
        var reliable = committed with { Reliability = 1 };
        Assert.True(InputSecurity.ImportBuffer(committed, 100, 1500) < InputSecurity.ImportBuffer(empty, 100, 1500));
        Assert.True(InputSecurity.ImportBuffer(reliable, 100, 1500) < InputSecurity.ImportBuffer(committed, 100, 1500));
        var ready = reliable with { Days = reliable.TargetDays, UsedUsd = reliable.DemandUsd };
        Assert.Equal(0, InputSecurity.ImportBuffer(ready, 100, 500));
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
    public void RushOrdersUseAvailableCreditAndExcludePartsAlreadyBeingAdapted()
    {
        var shortages = Close(null, 0, 0, 0, reserve: 0);
        Assert.Equal((0d, 0d), InputSecurity.SpotOrder(null, 1_000, 1));
        Assert.Equal((0d, 0d), InputSecurity.SpotOrder(shortages, 0, 1));
        var (ordered, shifted) = InputSecurity.SpotOrder(shortages, 100, 1);
        Assert.InRange(ordered, 1d, 15d);
        Assert.InRange(shifted, 0, ordered);
        Assert.Equal((ordered, ordered), InputSecurity.SpotOrder(shortages, 100, 0));
        Assert.Equal((ordered, shifted), InputSecurity.SpotOrder(shortages, 100, 2));
        var tight = InputSecurity.SpotOrder(shortages, 100, .25);
        Assert.Equal(ordered, tight.Order);
        Assert.True(tight.Shifted > shifted);

        var recovering = shortages with
        {
            Days = shortages.TargetDays,
            UsedUsd = shortages.DemandUsd - 4,
            AdaptingUsd = 3,
            Pressure = .4
        };
        Assert.Equal(1, InputSecurity.SpotOrder(recovering, 100, 1).Order, 8);
        Assert.Equal((0d, 0d), InputSecurity.SpotOrder(recovering with { AdaptingUsd = 4 }, 100, 1));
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
