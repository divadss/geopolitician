using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Simulation.SeaPassages.Basin;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState OrderPassage(WorldState world, string country, string name, string mode,
        string? target = null, int tariff = 0)
    {
        var c = world.Countries.Single(s => s.Id == country);
        var orders = c.Directives ?? new DomesticOrders(c.GovernmentTerm);
        var choice = Assert.Single(SeaPassages.Choices(Scenario, world, c, orders),
            o => o.Passage == name && o.Option == mode && o.Target == target);
        var next = SeaPassages.Issue(orders, choice.Region!, choice.Option, choice.Target, tariff);
        return world with { Countries = world.Countries.Replace(c, c with { Directives = next }) };
    }

    private static SeaPassages Shipping(WorldState world, int month = 2) =>
        new(new(2000, month, 1), null, 2000, null, Scenario, world);

    [Fact]
    public void SeaPassageCabinetOrderUsesTheNormalQueueAndCannotControlAForeignCanal()
    {
        const string id = "DEU";
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var govt = world.PlayerStates!.Find(id)!;
        var seat = govt.Seats!.Value.Single(s => s.Role == "executive");
        WorldState Act(string region) => engine.Govern(world,
            new(Guid.NewGuid(), Guid.NewGuid(), id, govt.Office!.Leader.Mandate, "seaPassage",
                Option: "passageFee", Value: 135, Confirm: true, Region: region, Seat: seat.Id)).World;
        Assert.Throws<InvalidOperationException>(() => Act("PA-8"));
        world = Act("DE-SH");
        var end = world.Date.AddMonths(1);
        while (world.Date < end) world = engine.Advance(world, true);
        Assert.Equal(135, Assert.Single(world.Countries.Single(c => c.Id == id).Directives!.Channels!).Tariff);
        var report = world.CivilTransport!.Maritime!.Passages.Single(p => p.Id == "Kiel");
        Assert.Equal(.045 * 1.35, report.Channel!.Fee, 7);
    }

    [Fact]
    public void SeaPassageDraftAndBeamSeparateTankersFromShortSeaFeeders()
    {
        var world = February.Value;
        var ships = Shipping(world).Report().ToDictionary(p => p.Id);
        var feeder = SeaPassages.Quote(Baltic, NorthSea, "POL", "DEU", ships);
        Assert.True(feeder.Toll > 0);
        var tanker = Assert.Single(Shipping(world).Book(Baltic, NorthSea, 1, new(new(12, 55), new(9, 54), "oil", 17, SmallHullShare: 0)));
        Assert.Contains("Danish straits", tanker.Via);
        Assert.DoesNotContain("Kiel", tanker.Via);
    }

    [Theory]
    [InlineData("oil", 17, 11.63)]
    [InlineData("products", 24, 11.9)]
    [InlineData("coal", 6, 6.7)]
    [InlineData("lng", 11, 13.9)]
    public void SeaPassageFuelTonnesAreIndependentOfInvoicePrice(string traffic, double price, double twh)
    {
        double Load(double rate)
        {
            var sea = Shipping(February.Value);
            var trip = new SeaPassages.Voyage(new(50, 26), new(73, 18), traffic, rate);
            var ship = Assert.Single(sea.Book(Gulf, Indian, twh * rate / 10, trip));
            var used = sea.Report().Single(p => p.Id == "Hormuz").Used;
            Assert.Equal(ship.Tonnes, used * SeaPassages.TonnesPerUnit, 6);
            return ship.Tonnes;
        }
        Assert.Equal(1_000_000, Load(price), 6);
        Assert.Equal(1_000_000, Load(price * 2), 6);
    }

    [Theory]
    [InlineData("coal", .75)]
    [InlineData("oil", .45)]
    public void SeaPassageLargeBulkShipsCannotReusePanamaxAllowance(string traffic, double share)
    {
        var world = February.Value;
        var sea = Shipping(world);
        var trip = new SeaPassages.Voyage(new(-96.14, 19.2), new(-118.22, 33.75), traffic, 12);
        var split = sea.Book(Atlantic, PacificAmerica, 10, trip).ToArray();
        var canal = Assert.Single(split, s => s.Via.Contains("Panama"));
        Assert.Equal(share * 10, canal.Slots, 7);
        Assert.Equal(1d, canal.SmallHullShare);
        Assert.Equal(10, split.Sum(s => s.Slots), 7);
        Assert.Equal(canal.Tonnes, sea.Report().Single(p => p.Id == "Panama").Used * SeaPassages.TonnesPerUnit, 6);
        Assert.Equal(canal.Fees, sea.Report().Single(p => p.Id == "Panama").FeesUsd, 7);
        var deep = Assert.Single(split, s => !s.Via.Contains("Panama"));
        Assert.Equal(0d, deep.SmallHullShare);
        var reroute = trip with { From = new(-80, 10), Origin = trip.From, SmallHullShare = deep.SmallHullShare };
        var resumed = Shipping(world).Book(Atlantic, PacificAmerica, deep.Slots, reroute).ToArray();
        Assert.Equal(deep.Tonnes, resumed.Sum(s => s.Tonnes), 6);
        Assert.DoesNotContain(resumed, s => s.Via.Contains("Panama"));
    }

    [Fact]
    public void SeaPassageOceanTankersNeedDeepWaterButBalticSuppliersKeepAnExit()
    {
        var world = February.Value;
        var oil = new SeaPassages.Voyage(new(50, 26), new(4.1, 51.95), "oil", 17, SmallHullShare: 0);
        var ocean = Assert.Single(Shipping(world).Book(Gulf, NorthSea, 1, oil));
        Assert.DoesNotContain("Suez", ocean.Via);
        Assert.Contains("Cape of Good Hope", ocean.Via);
        var enclosed = oil with { From = new(18.05, 59.33), To = new(-74, 40.7) };
        var route = Assert.Single(Shipping(world).Book(Baltic, Atlantic, 1, enclosed));
        Assert.Contains("Danish straits", route.Via);
        Assert.Equal(ocean.Tonnes, route.Tonnes);
    }

    [Fact]
    public void SeaPassageSecondaryQuaysAndRegionalBulkCarriersShareRealWorldLoads()
    {
        var sea = February.Value.CivilTransport!.Maritime!;
        var korea = sea.Shipments.Where(s => s.Via.Contains("Korea") && s.ValueUsd > 0).ToArray();
        Assert.Contains(korea, s => s.Traffic == "industry");
        Assert.Contains(korea, s => s.Traffic is "oil" or "coal" or "lng");
        Assert.Contains(sea.Shipments, s => s.Via.Contains("Kiel") && s.BookedTonnes > 0 &&
            s.Traffic is "oil" or "coal");
        foreach (var gate in sea.Passages)
        {
            var tonnes = sea.Shipments.Where(s => s.Via.Skip(s.RebookedFrom ?? 0).Contains(gate.Id))
                .Sum(s => s.BookedTonnes);
            Assert.Equal(tonnes, gate.Used * SeaPassages.TonnesPerUnit, 5);
        }
    }

    [Fact]
    public void SeaPassageAtlasAndMonthlyLedgerAgreeWithOpeningGeography()
    {
        var world = February.Value;
        var atlas = ScenarioIndex.For(Scenario);
        var month = world.CivilTransport!.Maritime!;
        Assert.Equal(SeaPassages.Channels.Count, month.Passages.Length);
        Assert.All(month.Passages, p =>
        {
            var def = SeaPassages.Channels[p.Id];
            Assert.All(def.Banks, bank => Assert.True(atlas.Owners.ContainsKey(bank), bank));
            Assert.NotNull(p.Channel);
            Assert.Contains(p.Channel.Operator, p.Channel.Shores);
            Assert.InRange(p.Used, 0, p.Available + 1e-8);
            Assert.All(p.Channel.Exposure, e => Assert.InRange(e.Share, 0, 1 + 1e-8));
            Assert.Equal(p.FeesUsd, p.Channel.History[^1].FeesUsd);
        });
        Assert.Equal(1, world.Security!.NavalGates!["Northern Sea Route"].Loss);
        Assert.True(Shipping(world, 8).Report().Single(p => p.Id == "Northern Sea Route").Available > 0);
    }

    [Theory]
    [InlineData("Suez", "EGY", "EG-IS", "ITA")]
    [InlineData("Panama", "PAN", "PA-8", "COL")]
    public void SeaPassageAuthorityAndTariffFollowActualControl(string name, string owner, string bank, string successor)
    {
        var world = OrderPassage(February.Value, owner, name, "passageFee", tariff: 150);
        var first = Shipping(world).Report().Single(p => p.Id == name).Channel!;
        var security = world.Security!;
        world = world with { Security = security with { Occupations = [new(bank, owner, successor, "test", "war", "fight", world.Date)] } };
        var occupied = Shipping(world).Report().Single(p => p.Id == name).Channel!;
        Assert.Equal(successor, occupied.Operator);
        Assert.Equal(1.5 * occupied.Fee, first.Fee, 7);
        Assert.DoesNotContain(SeaPassages.Choices(Scenario, world, world.Countries.Single(c => c.Id == owner), null),
            c => c.Passage == name);
        world = OrderPassage(world, successor, name, "closePassage");
        Assert.Equal(0, Shipping(world).Report().Single(p => p.Id == name).Available);
    }

    [Fact]
    public void SeaPassageEmbargoDistinguishesWarshipsTradersAndNeutralCustomers()
    {
        var w = OrderPassage(February.Value, "IRN", "Hormuz", "denyFleet", "IND");
        var sea = Shipping(w);
        var report = sea.Report().ToDictionary(p => p.Id);
        var gate = report["Hormuz"].Channel!;
        var orders = ImmutableDictionary<string, NavalGate>.Empty.Add("Hormuz", new("Hormuz", 0, gate.NavalBans));
        Assert.Equal(0, SeaPassages.Quote(Gulf, Indian, "IND", "IND", null, orders).Fraction);
        Assert.True(SeaPassages.Quote(Gulf, Indian, "KWT", "IND", report).Fraction > 0);
        sea = Shipping(OrderPassage(w, "IRN", "Hormuz", "denyPassage", "IND"));
        Assert.Empty(sea.Book(Gulf, Indian, 2, null, "KWT", "IND"));
        Assert.Single(sea.Book(Gulf, Indian, 2, null, "KWT", "JPN"));
        Assert.Equal(0, SeaPassages.Quote(Gulf, Indian, "KWT", "IND", sea.Report().ToDictionary(p => p.Id)).Fraction);
    }

    [Fact]
    public void SeaPassageClosureDetoursBothMarketAndFleetWithoutDoubleBooking()
    {
        var w = OrderPassage(February.Value, "EGY", "Suez", "closePassage");
        var sea = Shipping(w);
        var report = sea.Report().ToDictionary(p => p.Id);
        var cargo = SeaPassages.Quote(Mediterranean, Indian, "ITA", "IND", report);
        var military = SeaPassages.Quote(Mediterranean, Indian, "ITA", "ITA", null,
            new Dictionary<string, NavalGate> { ["Suez"] = new("Suez", 1, []) });
        Assert.True(cargo.Delay > 0 && military.Delay > 0);
        Assert.All(sea.Report(), p => Assert.Equal(0, p.Used));
        var booking = Assert.Single(sea.Book(Mediterranean, Indian, 1));
        Assert.Contains("Cape of Good Hope", booking.Via);
        Assert.True(booking.Rerouted);
        Assert.Equal(0, booking.Fees);
        var diversion = Assert.Single(sea.Report().Single(p => p.Id == "Suez").Channel!.Detours);
        Assert.Equal(10, diversion.CargoUsd);
        Assert.Equal(booking.Via, diversion.Via);
    }
}
