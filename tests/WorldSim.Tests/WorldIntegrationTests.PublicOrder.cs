using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void PublicOrderCabinetCanDelegateOverrideAndReleaseThroughTheNormalQueue()
    {
        const string id = "CZE";
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        static CountryState Country(WorldState w) => w.Countries.Single(c => c.Id == id);
        var original = Country(world);
        Assert.Throws<InvalidOperationException>(() => Decide(engine, world, id, "unrestOnce", "invalid"));
        world = Decide(engine, world, id, "unrestStrategy", "dialogue");
        world = Decide(engine, world, id, "curfew", "noCurfew");
        world = Decide(engine, world, id, "unrestOnce", "concessions");
        Assert.Equal(original, Country(world));
        var end = world.Date.AddMonths(1);
        while (world.Date < end) world = engine.Advance(world, true);
        var state = Country(world);
        Assert.Equal("dialogue", state.Directives!.UnrestStrategy);
        Assert.Equal("noCurfew", state.Directives.Curfew);
        Assert.Null(state.Directives.UnrestOnce);
        Assert.Null(state.PublicOrder?.Last);
        Assert.Throws<InvalidOperationException>(() => Decide(engine, world, id, "unrestStrategy", "dialogue"));
        world = Decide(engine, world, id, "unrestStrategy", "automatic");
        world = Decide(engine, world, id, "curfew", "automatic");
        while (world.Date < end.AddMonths(1)) world = engine.Advance(world, true);
        Assert.Null(Country(world).Directives?.UnrestStrategy);
        Assert.Null(Country(world).Directives?.Curfew);
    }

    private static CountryState UnrestCase(string id, string strategy)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government!;
        return WithOrder(c, g with
        {
            Protest = 98,
            MobilizedMonths = 4,
            Organization = 95,
            Cooldown = 0,
            ArmyLoyalty = 92,
            Emergency = new(EmergencyCause.PublicOrder, g.Reviewed, g.Reviewed.AddMonths(3))
        }) with
        { Directives = new DomesticOrders(c.GovernmentTerm) { UnrestStrategy = strategy, Curfew = "allowCurfew" } };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("EGY")]
    public void PublicOrderOverridesExpireAndPeacefulResponsesCannotCauseCasualties(string id)
    {
        var c = UnrestCase(id, "militaryAid");
        var once = c with { Directives = c.Directives! with { UnrestOnce = "concessions" } };
        var chosen = ReviewOrder(once, new());
        Assert.Null(chosen.Directives!.UnrestOnce);
        Assert.Equal("militaryAid", chosen.Directives.UnrestStrategy);
        Assert.Equal("concessions", chosen.PublicOrder!.Last!.Response);
        Assert.All(chosen.PublicOrder.Last.Impacts, x =>
        {
            Assert.False(x.Curfew);
            Assert.Equal(0, x.Arrests + x.Injuries + x.Deaths);
        });
        var expired = c with { GovernmentTerm = c.GovernmentTerm + 1 };
        Assert.Equal(ReviewOrder(expired with { Directives = null }, new()).PublicOrder?.Last?.Response,
            ReviewOrder(expired, new()).PublicOrder?.Last?.Response);
        var unavailable = ReviewOrder(c, new(Army: false)).PublicOrder!.Last!;
        Assert.Equal("noArmy", unavailable.Constraint);
        Assert.Equal("policing", unavailable.Response);
    }

    [Fact]
    public void PublicOrderCivilianMandateAndLocalLimitsAreEnforced()
    {
        var c = UnrestCase("CZE", "militaryAid");
        var g = c.Institutions!.Government!;
        var denied = ReviewOrder(WithOrder(c, g with { Emergency = null }), new());
        Assert.Equal("noMandate", denied.PublicOrder!.Last!.Constraint);
        Assert.DoesNotContain(denied.PublicOrder.Last.Impacts, x => x.Curfew);
        var local = WithOrder(c, g with { Protest = 0, MobilizedMonths = 0 });
        PoliticalSignals signals = new(Districts: [new("quiet", 800000, .01, .1, 0), new("affected", 9000000, .99, 1, 4)]);
        var current = Enumerable.Range(1, 80).Select(i => ReviewOrder(local, signals, i))
            .First(x => x.PublicOrder?.Last is { Response: "militaryAid", Sanctions: true });
        var order = current.PublicOrder!;
        var incident = Assert.Single(order.Last!.Impacts);
        Assert.True(order.Last.Local);
        Assert.Equal("affected", incident.Region);
        Assert.True(incident.Curfew && incident.Arrests > 0 && incident.Injuries > 0 && incident.Deaths > 0);
        Assert.Equal(order.Reviewed.AddMonths(6), order.SanctionsUntil);
        Assert.True(RegimeCalendar.WorkCapacity(current, "affected") < RegimeCalendar.WorkCapacity(current, "quiet"));
        var ban = local with { Directives = local.Directives! with { Curfew = "noCurfew" } };
        Assert.False(Assert.Single(ReviewOrder(ban, signals).PublicOrder!.Last!.Impacts).Curfew);
        var restored = JsonSerializer.Deserialize<PublicOrderState>(JsonSerializer.Serialize(order))!;
        var quiet = ReviewOrder(current with { PublicOrder = restored, GovernmentTerm = current.GovernmentTerm + 1 }, new(Districts: []));
        var after = quiet.PublicOrder!;
        Assert.True(after.Memory > 0 && after.Memory < order.Memory);
        Assert.True(after.Radicalization > 0 && after.Radicalization < order.Radicalization);
        var district = Assert.Single(after.Districts);
        Assert.Equal(incident.Arrests / 2, district.Detained);
        Assert.Null(district.CurfewUntil);
        Assert.Equal(0, district.CurfewLoss);
        Assert.Equal(order.Last.On, after.Last!.On);
        var definition = Scenario.Countries.Single(x => x.Id == c.Id);
        Assert.Same(quiet, RegimeCalendar.Review(definition, quiet, signals, after.Reviewed, 0, ImmutableArray.CreateBuilder<WorldEvent>()));
        for (var i = 0; i < 5; i++) quiet = ReviewOrder(quiet, new(Districts: []));
        Assert.Null(quiet.PublicOrder!.SanctionsUntil);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("EGY")]
    public void PublicOrderRegionalDisputesRequireExposureAndDoNotManufactureNationalMobilization(string id)
    {
        var c = UnrestCase(id, "dialogue");
        var g = c.Institutions!.Government!;
        var quiet = WithOrder(c, g with { Protest = 0, MobilizedMonths = 0, Emergency = null });
        var tense = new UnrestSignal("district", 2000000, .1, .95, 1);
        var one = new PoliticalSignals(Districts: [tense]);
        var split = new PoliticalSignals(Districts:
        [
            tense with { Region = "first", Residents = 1000000 },
            tense with { Region = "second", Residents = 1000000 }
        ]);
        var observed = 0;
        for (var seed = 1; seed <= 80; seed++)
        {
            var a = ReviewOrder(quiet, one, seed);
            var b = ReviewOrder(quiet, split, seed);
            Assert.Equal(a.PublicOrder?.Last?.On, b.PublicOrder?.Last?.On);
            Assert.Null(ReviewOrder(quiet, new(Districts: [tense with { Residents = 0 }]), seed).PublicOrder);
            if (a.PublicOrder?.Last == null) continue;
            observed++;
            Assert.True(a.PublicOrder.Last.Local);
            Assert.Equal("dialogue", a.PublicOrder.Last.Response);
            Assert.Equal(0, a.Institutions!.Government!.MobilizedMonths);
            Assert.Single(b.PublicOrder!.Last!.Impacts);
        }
        Assert.InRange(observed, 1, 79);
    }

    [Fact]
    public void PublicOrderCaseloadDoesNotScaleLinearlyWithNationalPopulation()
    {
        var c = UnrestCase("EGY", "militaryAid");
        var site = new UnrestSignal("district", 500000, .92, .91, 4);
        var losses = 0L;
        for (var seed = 1; seed <= 60; seed++)
        {
            UnrestImpact Impact(long n) => Assert.Single(ReviewOrder(c,
                new(Districts: [site with { Residents = n }]), seed).PublicOrder!.Last!.Impacts);
            var small = Impact(site.Residents);
            var large = Impact(200000000);
            Assert.Equal(small, large);
            var tiny = Impact(5);
            Assert.InRange(tiny.Arrests + tiny.Injuries + tiny.Deaths, 0, 4);
            losses += large.Deaths;
        }
        Assert.True(losses > 0);
    }

    [Fact]
    public void PublicOrderLossesShareThePopulationAndTreatmentLedgerWithExistingCrises()
    {
        var state = new SecurityState([], [], CivilianImpacts: [new("one", 4, ["battle"])],
            CivilianCasualties: [new("one", 2, 9, 6, 1, 3)]);
        var next = WorldEngine.ApplyUnrestLosses(state, [new("one", 1, 80, 5, 3, true), new("two", .8, 7, 2, 0, false)]);
        var row = next.CivilianCasualties!.Value.Single(x => x.RegionId == "one");
        Assert.Equal(new CivilianCasualtyLedger("one", 5, 14, 11, 4, 8), row);
        Assert.Equal(-5, DisplacementLedger.PresenceChanges(next)["one"]);
        Assert.Equal(2, next.CivilianImpacts!.Value.Length);
        Assert.Equal(4, next.CivilianImpacts.Value.Single(x => x.RegionId == "one").WeightedDays);
        Assert.Equal(2, next.CivilianCasualties.Value.Single(x => x.RegionId == "two").AwaitingCare);
    }
}
