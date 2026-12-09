using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class TourismTests : IDisposable
{
    private static readonly DateOnly RestrictedSettlement = new(2000, 8, 1);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-tourism-");

    [Fact]
    public void PassengerFaresArePaidToTheOperatorEvenWhenItIsInAThirdCountry()
    {
        var fixture = BedFixture();
        var inputs = fixture.Tourism!;
        var links = inputs.Links.SetItem(0, inputs.Links[0] with { FareUsd = 50, OperatorRegionId = "VES-01" })
            .SetItem(1, inputs.Links[1] with { FareUsd = 10, OperatorRegionId = "LYD-01" });
        var engine = new WorldEngine(fixture with { Tourism = inputs with { Links = links } });
        var previous = Advance(engine, new DateOnly(2000, 6, 30));
        var observed = engine.Advance(previous, false);
        var foreign = Air(observed);
        var domestic = observed.Tourism!.Flows.Single(item => item.Mode == "road");
        var quotes = previous.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar);
        Assert.Equal("VES-01", foreign.OperatorRegionId);
        Assert.True(foreign.FareCrossBorder);
        Assert.False(domestic.FareCrossBorder);
        Assert.True(foreign.OvernightTrips > 0);
        CloseEnough(foreign.OvernightTrips * 50 / 1_000_000d, foreign.FareRevenueUsd);
        CloseEnough(foreign.FareRevenueUsd, Accounts(observed, "ARV-01").PassengerFaresPaid / quotes["SOL"]);
        CloseEnough(foreign.FareRevenueUsd, Accounts(observed, "VES-01").PassengerFareRevenue / quotes["CROWN"]);
        CloseEnough(foreign.FareRevenueUsd, Accounts(observed, "VES-01").PassengerFareExports / quotes["CROWN"]);
        Assert.Equal(0, Accounts(observed, "LYD-02").PassengerFareRevenue);
        CloseEnough(domestic.FareRevenueUsd, Accounts(observed, "LYD-01").PassengerFareRevenue / quotes["CROWN"]);
        Assert.Equal(0, Accounts(observed, "LYD-01").PassengerFareExports);
        Assert.All(observed.Regions, item => CloseEnough(0, item.Accounts!.StatisticalDiscrepancy));
    }

    [Fact]
    public void ThirtyDayAccommodationFixtureSplitsThreeThousandBedNights()
    {
        var scenario = BedFixture();
        var state = Advance(new WorldEngine(scenario), new DateOnly(2000, 7, 1));
        var visitorFlows = state.Tourism!.Flows;
        var foreign = visitorFlows.Single(flow => flow.CrossBorder);
        var domestic = visitorFlows.Single(flow => !flow.CrossBorder);
        var capital = Accounts(state, "LYD-02");
        Assert.Equal(3000, capital.AvailableBedNights);
        Assert.Equal(3000, capital.BedNights);
        Assert.Equal(600, foreign.OvernightTrips);
        Assert.Equal(400, domestic.OvernightTrips);
        CloseEnough(0.18, foreign.SpendingUsd);
        CloseEnough(0.12, domestic.SpendingUsd);
        CloseEnough(0.18 * 1.3, capital.ForeignReceipts);
        CloseEnough(0.30 * 1.3, capital.VisitorValueAdded);
        CloseEnough(0.12 * 1.3, Accounts(state, "LYD-01").TravelSpending);
        Assert.Equal(0, Accounts(state, "LYD-01").ForeignSpending);
    }

    [Fact]
    public void DayTripsCanArriveWithoutAccommodation()
    {
        var scenario = BedFixture();
        var tourism = scenario.Tourism!;
        var changes = tourism with
        {
            Destinations = [tourism.Destinations[0] with { Beds = 0 }],
            Links = [tourism.Links[0] with { AnnualDayDemand = 300 }]
        };
        var world = Advance(new WorldEngine(scenario with { Tourism = changes }), new DateOnly(2000, 7, 1));
        var capital = Accounts(world, "LYD-02");
        Assert.Equal(300, capital.DayTrips);
        Assert.Equal(0, capital.OvernightTrips);
        Assert.Equal(0, capital.BedNights);
        Assert.Null(capital.Occupancy);
    }

    [Fact]
    public void ServiceCapacityCanLimitBookingsBeforeBedsOrSeatsFill()
    {
        var scenario = BedFixture();
        var tourism = scenario.Tourism!;
        var limits = tourism with { Destinations = [tourism.Destinations[0] with { VisitorServiceShare = 0.00005 }] };
        var state = Advance(new WorldEngine(scenario with { Tourism = limits }), new DateOnly(2000, 7, 1));
        var capital = Accounts(state, "LYD-02");
        Assert.InRange(capital.BedNights, 1, 2999);
        Assert.All(state.Tourism!.Flows, flow => Assert.True(flow.OvernightTrips < flow.PassengerCapacity));
        var baseline = Advance(new WorldEngine(scenario), new DateOnly(2000, 7, 1));
        Assert.True(capital.VisitorValueAdded < Accounts(baseline, "LYD-02").VisitorValueAdded);
    }

    [Fact]
    public void RestrictionLowersArrivalsAndKeepsCausalityInSavedHistory()
    {
        var scenario = Scenario();
        var database = Path.Combine(_directory.FullName, "tourism.db");
        string causeId;
        using (var store = new SqliteRunStore(database))
        {
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var (observed, baseline) = runner.CompareTourism().Single(row => row.Observed.Date == RestrictedSettlement);
            var actual = Air(observed);
            var normal = Air(baseline);
            Assert.Equal(200, actual.PassengerCapacity);
            Assert.Equal(800, normal.PassengerCapacity);
            Assert.Equal(200, actual.OvernightTrips);
            Assert.True(normal.OvernightTrips > actual.OvernightTrips);
            Assert.True(Accounts(observed, "LYD-02").ForeignReceipts < Accounts(baseline, "LYD-02").ForeignReceipts);

            while (runner.Current.World.Date < RestrictedSettlement)
            {
                runner.Execute(new(Guid.NewGuid(), "month", null));
            }
            causeId = Accounts(runner.Current.World, "LYD-02").CauseId!;
        }

        using var reopened = new SqliteRunStore(database);
        var restored = new WorldRunner(scenario, reopened, TimeProvider.System);
        Assert.Equal(RestrictedSettlement, restored.Current.World.Date);
        Assert.Equal(200, Air(restored.Current.World).OvernightTrips);
        var arrivalEvent = restored.Event(causeId)!;
        Assert.Equal("LYD-02", arrivalEvent.RegionId);
        Assert.Equal("ARV-01", restored.Event(arrivalEvent.CauseId!)!.RegionId);
        restored.Execute(new(Guid.NewGuid(), "month", null));
        Assert.Equal(800, Air(restored.Current.World).PassengerCapacity);
    }

    [Fact]
    public void VisitorsReconcileWithHouseholdConsumptionExportsAndTaxesOverTwoYears()
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var currencyByRegion = scenario.Countries.SelectMany(country => country.Regions.Select(region =>
            (region.Id, country.CurrencyId))).ToDictionary(item => item.Id, item => item.CurrencyId, StringComparer.Ordinal);
        for (var month = 0; month < 24; month++)
        {
            var next = state;
            do next = engine.Advance(next, true);
            while (next.Date.Day != 1);
            var flows = next.Tourism!.Flows;
            double exports = 0, imports = 0;
            foreach (var region in next.Regions.Where(region => region.Accounts?.Tourism is not null))
            {
                var old = state.Regions.Single(item => item.Id == region.Id);
                var account = region.Accounts!;
                var visitors = account.Tourism!;
                var fx = state.Currencies.Single(currency => currency.Id == currencyByRegion[region.Id]).UnitsPerDollar;
                var inbound = flows.Where(flow => flow.ToRegionId == region.Id);
                var outbound = flows.Where(flow => flow.FromRegionId == region.Id);
                CloseEnough(inbound.Sum(flow => flow.SpendingUsd) * fx, visitors.VisitorValueAdded + visitors.VisitorTaxes);
                CloseEnough(inbound.Sum(flow => flow.DestinationTaxUsd) * fx, visitors.VisitorTaxes);
                CloseEnough(outbound.Sum(flow => flow.SpendingUsd) * fx, visitors.TravelSpending);
                CloseEnough(region.NominalOutput, region.OutputExpenditure);
                if (old.Accounts is { } past)
                {
                    CloseEnough(past.HouseholdSavings + account.HouseholdIncome - account.Expenditure.HouseholdConsumption,
                        account.HouseholdSavings);
                }
                Assert.InRange(visitors.BedNights, 0, visitors.AvailableBedNights);
                Assert.InRange(visitors.VisitorValueAdded, 0, account.Production.Services.ValueAdded);
                Assert.InRange(visitors.VisitorTaxes, 0, account.Production.ProductTaxes);
                exports += visitors.ForeignReceipts / fx;
                imports += visitors.ForeignSpending / fx;
            }
            CloseEnough(exports, imports);
            CloseEnough(flows.Where(flow => flow.CrossBorder).Sum(flow => flow.SpendingUsd), imports);
            Assert.All(flows, flow => Assert.InRange(flow.OvernightTrips + flow.DayTrips, 0, flow.PassengerCapacity));
            state = next;
        }
    }

    [Fact]
    public void ScenarioImportRejectsSeasonWeightsThatDoNotTotalOne()
    {
        var scenario = Scenario();
        var tourism = scenario.Tourism!;
        var broken = tourism.Destinations[0] with { SeasonWeights = tourism.Destinations[0].SeasonWeights.SetItem(0, 0.5) };
        var path = Path.Combine(_directory.FullName, "invalid.json");
        using (var stream = File.Create(path))
        {
            JsonSerializer.Serialize(stream, scenario with { Tourism = tourism with { Destinations = [broken] } },
                ScenarioLoader.JsonOptions);
        }
        Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
    }

    private static Scenario BedFixture()
    {
        var scenario = Scenario();
        var destination = new TourismDestination("LYD-02", 100, 100, 40, 0.18,
            [0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0]);
        return scenario with
        {
            Start = new(2000, 6, 1),
            Shock = null,
            FoodMarket = null,
            CivilTransport = null,
            Countries = [.. scenario.Countries.Select(country => country with { SalesTaxRate = 0 })],
            Tourism = new TourismDefinition([destination],
                [new PassengerLink("ARV-01", "LYD-02", "air", 2000, 720, 0, 3),
                 new PassengerLink("LYD-01", "LYD-02", "road", 2000, 480, 0, 3)], null)
        };
    }

    private static Scenario Scenario() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private static VisitorFlow Air(WorldState state) => state.Tourism!.Flows.Single(flow => flow.Mode == "air");
    private static TourismAccounts Accounts(WorldState state, string id) =>
        state.Regions.Single(region => region.Id == id).Accounts!.Tourism!;

    private static WorldState Advance(WorldEngine engine, DateOnly end)
    {
        var state = engine.Create();
        while (state.Date < end) state = engine.Advance(state, true);
        return state;
    }

    private static void CloseEnough(double expected, double actual) =>
        Assert.InRange(Math.Abs(expected - actual), 0, Math.Max(1, Math.Abs(expected)) * 1e-10);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
