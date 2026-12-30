using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("USA")]
    public void CabinetOrdersReserveTheCrewAndPayBeforeDelivery(string id)
    {
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var state = world.PlayerStates!.Find(id)!;
        var seat = state.Seats!.Value.Single(s => s.Role == "executive");
        DefenseState Force(WorldState w) => w.Security!.Defense.Single(f => f.CountryId == id);
        var force = Force(world);
        var offer = EquipmentMarket.Offers.First(e => e.Type == EquipmentType.TrainerAircraft);
        var limit = EquipmentMarket.QualityLimit(Scenario, world, force, offer);
        var site = force.Composition!.Presence.First(p => p.Branch == offer.Branch && p.Personnel > 0 &&
            EquipmentMarket.AvailableCrew(force, CrewSource.Infantry, p.RegionId) >= offer.CrewPerUnit).RegionId;
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), id, state.Office!.Leader.Mandate, "procurement",
            "Infantry", offer.Type.ToString(), 1, Confirm: true, Region: site, Seat: seat.Id, Quality: limit);
        Assert.InRange(limit, 1, 99);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Quality = limit + 1 }));
        world = engine.Govern(world, order).World;
        for (var day = 0; day < 14 && Force(world).EquipmentPurchases is not { Length: > 0 }; day++)
            world = engine.Advance(world, true);
        var queued = Force(world);
        var purchase = Assert.Single(queued.EquipmentPurchases!.Value);
        Assert.True(purchase.Instalments > 1);
        Assert.Equal(EquipmentMarket.AvailableBudget(force) - purchase.MonthlyPayment, EquipmentMarket.AvailableBudget(queued), 6);
        Assert.Equal(EquipmentMarket.AvailableCrew(force, CrewSource.Infantry, site) - offer.CrewPerUnit,
            EquipmentMarket.AvailableCrew(queued, CrewSource.Infantry, site));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = queued;
        var total = 0d;
        for (var period = 1; period <= purchase.Instalments; period++)
        {
            var day = world.Date.AddMonths(period);
            next = EquipmentPurchasing.Settle(next, day, true, _ => true, events);
            total += next.EquipmentSpending;
            var current = Assert.Single(next.EquipmentPurchases!.Value);
            Assert.Equal(period, current.Paid);
            if (period == purchase.Instalments)
            {
                Assert.Equal(ProcurementStatus.Delivered, current.Status);
                Assert.Single(EquipmentRoster.PurchasesAt(next, day, site));
            }
            else
            {
                Assert.Equal(ProcurementStatus.Pending, current.Status);
                Assert.Empty(EquipmentRoster.PurchasesAt(next, day));
                Assert.Equal(queued.Composition, next.Composition);
                var blocked = EquipmentPurchasing.Settle(next, day.AddMonths(1), true, _ => false, events);
                var cancelled = Assert.Single(blocked.EquipmentPurchases!.Value);
                Assert.Equal(ProcurementStatus.Cancelled, cancelled.Status);
                Assert.Equal(period, cancelled.Paid);
                Assert.Equal(0, blocked.EquipmentSpending);
                Assert.Empty(EquipmentRoster.PurchasesAt(blocked, day.AddMonths(1)));
            }
        }
        Assert.Equal(purchase.CostMillions, total, 8);
        Assert.Equal(force.ActivePersonnel, next.ActivePersonnel);
    }

    [Fact]
    public void TechnologyAccessNeedsAnOpenSupplierRelationship()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(f => f.CountryId == "CZE");
        var offer = EquipmentMarket.Offers.First(e => e.Type == EquipmentType.Fighters);
        var deal = new IndustryDeal("USA", force.CountryId, 20, 1);
        int Level(DefenseIndustryMonth? industry) =>
            EquipmentMarket.QualityLimit(Scenario, world, force with { Industry = industry }, offer);
        var opening = Level(null);
        var market = force.Industry! with { Deals = [deal], Restrictions = [] };
        Assert.True(Level(market) > opening);
        Assert.Equal(opening, Level(market with { Restrictions = [new(deal.Seller, deal.Buyer, "Trade controls")] }));
        Assert.Equal(opening, Level(market with { Deals = [] }));
    }
}
