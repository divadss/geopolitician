using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NuclearOpeningCoversAllProducersAndStations()
    {
        var world = February.Value;
        var ore = world.Countries.ToDictionary(c => c.Id, c => c.Progress!.Minerals.Single(m => m.Mineral == "Uranium"));
        Assert.Equal(21, ore.Values.Count(m => m.Deposit?.AnnualTonnes > 0));
        Assert.Equal(24, ore.Values.Count(m => m.Deposit is { AnnualTonnes: 0, InitialTonnes: > 0 }));
        Assert.Equal(61600, ore["MNG"].Reserves);
        Assert.Equal(0, ore["MNG"].Extracted);
        Assert.Equal(36112, ore.Values.Sum(m => m.Deposit?.AnnualTonnes ?? 0), 6);
        Assert.Equal(507, ore["CZE"].Deposit!.AnnualTonnes, 6);
        Assert.Equal(2877, ore["CZE"].Deposit!.InitialTonnes, 6);
        Assert.Contains(ore["CZE"].Sites, s => s.Region == "CZ-63");
        Assert.Contains(ore["ROU"].Sites, s => s.Region == "RO-SV");
        Assert.Contains(ore["CAN"].Sites, s => s.Region == "CA-SK");
        var grids = world.Power!.Countries;
        Assert.Equal(100000, grids.Values.Sum(b => b.Nuclear!.LegacyTonnes + b.Nuclear.ReleasedTonnes), 6);
        Assert.Equal(31, grids.Values.Count(b => b.Nuclear!.Stations.Length > 0));
        Assert.Equal(195, grids.Values.Sum(b => b.Nuclear!.Stations.Length));
        foreach (var b in grids.Values)
        {
            var n = b.Nuclear!;
            Assert.All(n.Stations, s =>
            {
                Assert.NotEmpty(s.Name);
                Assert.Contains(b.Regions, r => r.Region == s.Region);
            });
            Assert.Equal(n.Stations.Sum(s => s.Capacity), b.Plants[3].Capacity, 8);
            Assert.Equal(n.Stations.Sum(s => s.Output), n.Fuel.Used, 8);
        }
    }

    [Fact]
    public void NuclearSurveyedDepositsNeedARatedProjectBeforeConstruction()
    {
        var world = February.Value;
        var dormant = world.Countries.Index()
            .Where(x => x.Item.Progress!.Minerals[4].Deposit is { AnnualTonnes: 0, InitialTonnes: > 0 })
            .Select(x => x.Index).ToArray();
        Assert.NotEmpty(dormant);
        foreach (var i in dormant)
            Assert.All(world.Countries[i].Progress!.Minerals[4].Sites, s => Assert.Equal(0, s.BuildMonths));

        var index = world.Countries.Index().First(x => x.Item.Progress!.Minerals[4].Demand > 0).Index;
        var buyer = world.Countries[index];
        var progress = buyer.Progress!;
        var demand = progress.Minerals[4] with { Demand = 1000000 };
        var shortage = world with
        {
            Date = world.Date.AddMonths(1),
            Countries = world.Countries.SetItem(index, buyer with
            { Progress = progress with { Minerals = progress.Minerals.SetItem(4, demand) } })
        };
        var next = MaterialMarket.Clear(shortage, Scenario);
        var deposits = dormant.SelectMany(i => next[i][4].Sites).ToArray();
        Assert.Contains(deposits, s => s.BuildMonths == 42 && s.Project > 0);
        Assert.All(deposits, s =>
        {
            Assert.Equal(0, s.Output);
            Assert.Equal(0, s.Capacity);
            Assert.Equal(s.Project > 0, s.BuildMonths > 0);
        });
    }

    [Fact]
    public void NuclearFuelReturnsToCustomerAndCannotBeConsumedOnArrival()
    {
        var world = February.Value;
        var market = new PowerMarket(Scenario);
        var flows = Scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var books = world.Power!.Countries.ToDictionary();
        foreach (var id in new[] { "CZE", "SVK" })
        {
            var grid = books[id];
            var n = grid.Nuclear!;
            books[id] = grid with { Nuclear = n with { Fuel = n.Fuel with { Closing = 0 } } };
        }
        var snapshot = world with { Power = world.Power with { Countries = books } };
        var first = market.Close(snapshot, world.Date, flows, null, events);
        var fuel = first.Countries.Values.Select(b => b.Nuclear!.Fuel).ToArray();
        Assert.True(fuel.Sum(f => f.Exports) > 0);
        Assert.Equal(fuel.Sum(f => f.Exports), fuel.Sum(f => f.Imports), 8);
        Assert.Equal(fuel.Sum(f => f.SalesUsd), fuel.Sum(f => (f.Contract?.Price ?? 0) * f.Imports), 8);
        foreach (var f in fuel)
        {
            Assert.Equal(f.Opening + f.Processed + f.Imports, f.Closing + f.Used + f.Exports, 8);
            Assert.Equal(f.Feed, f.Pending + f.Processed + f.Imports - f.Exports, 8);
        }
        var saved = JsonSerializer.Deserialize<PowerSystem>(JsonSerializer.Serialize(first))!;
        var second = market.Close(snapshot with { Power = saved }, world.Date.AddMonths(1), flows, null, events);
        foreach (var id in new[] { "CZE", "SVK" })
        {
            var f = first.Countries[id].Nuclear!.Fuel;
            Assert.Equal(0, first.Countries[id].Plants[3].Output);
            Assert.True(f.Closing > 0);
            Assert.Equal(60, f.Contract!.Remaining);
            var next = second.Countries[id].Nuclear!.Fuel;
            Assert.Equal(f.Closing, next.Opening);
            var prior = first.Countries[id].Nuclear!;
            var current = second.Countries[id].Nuclear!;
            Assert.True(current.ReleasedTonnes > 0);
            Assert.Equal(prior.LegacyTonnes, current.LegacyTonnes + current.ReleasedTonnes, 8);
            Assert.True(next.Used > 0);
            Assert.Equal(f.Contract.Supplier, next.Contract!.Supplier);
            Assert.Equal(59, next.Contract.Remaining);
        }
    }

    [Fact]
    public void NuclearFacilitiesFollowTerritoryAndFuelIsConserved()
    {
        var origin = February.Value.Power!.Countries["CAN"];
        var child = PowerMarket.Partition(origin, ["CA-ON"], true, .4);
        var parent = PowerMarket.Partition(origin, ["CA-ON"], false, .6);
        Assert.All(child.Nuclear!.Stations, s => Assert.Equal("CA-ON", s.Region));
        Assert.DoesNotContain(parent.Nuclear!.Stations, s => s.Region == "CA-ON");
        Assert.Equal(origin.Nuclear!.Stations.Length, child.Nuclear.Stations.Length + parent.Nuclear.Stations.Length);
        Assert.Equal(origin.Plants[3].Capacity, child.Plants[3].Capacity + parent.Plants[3].Capacity, 8);
        Assert.Equal(origin.Nuclear.LegacyTonnes, child.Nuclear.LegacyTonnes + parent.Nuclear.LegacyTonnes, 8);
        Assert.Equal(origin.Nuclear.Fuel.Closing, child.Nuclear.Fuel.Closing + parent.Nuclear.Fuel.Closing, 8);
        foreach (var b in new[] { child, parent })
        {
            var f = b.Nuclear!.Fuel;
            Assert.Equal(b.Plants[3].Output, f.Used, 8);
            Assert.Equal(f.Opening + f.Processed + f.Imports, f.Closing + f.Used + f.Exports, 8);
        }
    }

    [Theory]
    [InlineData("POL")]
    [InlineData("TUR")]
    public void NuclearNewcomersRequireStaffAndFundingBeforeCommissioning(string id)
    {
        var power = February.Value.Power!;
        var account = power.Countries[id];
        Assert.Empty(account.Nuclear!.Stations);
        var qualified = account.Nuclear with { Expertise = .7, Staffing = .7 };
        Assert.True(PowerMarket.CanBuildNuclear(qualified, 7, .8, 12000));
        Assert.False(PowerMarket.CanBuildNuclear(qualified with { Staffing = .1 }, 7, .8, 12000));
        Assert.False(PowerMarket.CanBuildNuclear(qualified, 7, .3, 12000));
        var fleet = account.Plants.ToArray();
        fleet[3] = fleet[3] with { Building = .6, Progress = 83 };
        var grid = power with
        {
            Countries = new()
            {
                [id] = account with
                { Plants = fleet, Nuclear = qualified, InvestmentUsd = 30 }
            }
        };
        var tender = new PowerConstruction();
        tender.SchedulePlant(id, 3, 84, 83, 30, 1);
        tender.Settle(grid, _ => 0);
        Assert.Empty(grid.Countries[id].Nuclear!.Stations);
        Assert.Equal(0, fleet[3].Capacity);
        grid.Countries[id] = grid.Countries[id] with { InvestmentUsd = 30 };
        tender.Settle(grid);
        var site = Assert.Single(grid.Countries[id].Nuclear!.Stations);
        Assert.Equal(.6, site.Capacity);
        Assert.Equal(0, site.Output);
        Assert.Equal(site.Capacity, fleet[3].Offline);
        Assert.Equal(0, fleet[3].Building);
        Assert.Equal(0, account.Plants[3].Capacity);
    }

    [Theory]
    [InlineData("FRA")]
    [InlineData("USA")]
    public void NuclearProgrammeUsesAvailableMaterialsStaffAndIndustry(string id)
    {
        var world = February.Value;
        var state = world.Security!;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var government = world.Countries.Single(c => c.Id == id);
        var force = state.Defense.Single(f => f.CountryId == id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var sector = world.Power!.Countries[id].Nuclear!;
        var position = state.NuclearAffairs!.Countries[id] with
        {
            Doctrine = null,
            Treaties = [],
            Programme = new("strategic", "Programme", 9, 0, 0, 0, 0, 0, world.Date)
        };
        StrategicProgramme Review(CountryState country, double skill) => model.Programme(position, country, force, state,
            world.Date.AddMonths(1), 1, events, sector with { Expertise = skill, Staffing = skill }).Programme!;
        var progress = government.Progress!;
        var ore = progress.Minerals.Single(x => x.Mineral == "Uranium");
        var embargo = government with
        {
            Progress = progress with
            {
                Minerals = progress.Minerals.Replace(ore, ore with
                {
                    Used = 0,
                    Inventory = 0,
                    Processing = ore.Processing! with { DefenceDelivered = 0 }
                })
            }
        };
        var capable = Review(government, .95);
        var ordinary = Review(government, .55);
        Assert.True(capable.RequiredMonths < ordinary.RequiredMonths);
        Assert.True(capable.Spending < ordinary.Spending);
        Assert.True(capable.Scrutiny > 0);
        Assert.Equal(10, capable.FundedMonths);
        Assert.Equal("Inputs", Review(government, .1).Status);
        Assert.Equal("Inputs", Review(embargo, .95).Status);
        Assert.Equal(9, Review(embargo, .95).FundedMonths);
    }

    [Theory]
    [InlineData("POL")]
    [InlineData("TUR")]
    public void NuclearInvestmentChoiceCanStartAnUnseededFleet(string id)
    {
        var world = February.Value;
        var book = world.Power!.Countries[id];
        var seed = Enumerable.Range(1, 200000).First(s =>
            RandomEventCalendar.Sample(s, world.Date, "civil-power", id) < .0001);
        var market = new PowerMarket(Scenario with { EventSeed = seed });
        double Investment(double staffing)
        {
            var grid = world.Power.Countries.ToDictionary();
            grid[id] = book with
            {
                Nuclear = book.Nuclear! with { Staffing = staffing, Expertise = .85 },
                History = [.. Enumerable.Repeat(book.History[0] with { Demand = 3 * book.Demand }, 12)],
                Unserved = book.Demand * .15
            };
            var opened = world with { Power = world.Power with { Countries = grid } };
            var result = market.Close(opened, world.Date, Scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
                null, ImmutableArray.CreateBuilder<WorldEvent>());
            return result.Countries[id].Plants[3].Building;
        }
        Assert.Equal(0, book.Plants[3].Capacity);
        Assert.True(Investment(.8) > 0);
        Assert.Equal(0, Investment(.1));
    }

    [Fact]
    public void NuclearShutdownEvacuationRecoveryAndAgeAreBounded()
    {
        var site = new NuclearStation("Test", "district", .5, 25, 54);
        var normal = PowerMarket.ReviewStation(site, .9, .9, 0, false, 1, 200000);
        var outage = PowerMarket.ReviewStation(site, .9, .9, 0, true, 1, 200000);
        Assert.InRange(outage.Output, 0, normal.Output * .6);
        var accident = PowerMarket.ReviewStation(site, .9, .9, 0, false, 0, 200000);
        Assert.Equal(0, accident.Output);
        Assert.InRange(accident.Evacuated, 1, 8000);
        for (var month = 0; month < 36; month++)
            accident = PowerMarket.ReviewStation(accident, .9, .9, 0, false, 1, 200000);
        Assert.True(accident.Output > 0);
        Assert.Equal(0, accident.Evacuated);
        var old = site with { Age = 53.99 };
        var extended = PowerMarket.ReviewStation(old, .9, .9, 0, false, 1, 200000);
        Assert.Equal(66, extended.Life);
        Assert.Equal(0, PowerMarket.ReviewStation(old, .9, .2, 0, false, 1, 200000).Capacity);
        Assert.Equal(0, PowerMarket.ReviewStation(extended with { Age = 66 }, .9, .9, 0, false, 1, 200000).Capacity);
    }
}
