using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static PowerSystem NetworkClose(WorldState world, DateOnly month, PowerConstruction? pending = null,
        bool reference = false)
    {
        var scenario = reference ? WorldTestData.Reference : Scenario;
        return new PowerMarket(scenario).Close(world, month, scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
            null, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>(), pending: pending);
    }

    [Theory]
    [InlineData("CZE", "POL")]
    [InlineData("CHN", "RUS")]
    public void CorridorBuildNeedsTwoWillingNeighboursAndTwelveMonthsOfActivity(string a, string b)
    {
        var world = February.Value;
        var power = world.Power!;
        var month = Scenario.Start.AddYears(1);
        var books = new Dictionary<string, PowerAccount>(power.Countries);
        foreach (var id in new[] { a, b })
        {
            var book = books[id];
            var fuels = (FuelBook[])book.Fuels.Clone();
            fuels[1] = fuels[1] with
            {
                Production = id == a ? 12 : 0,
                Exports = 0,
                Capacity = id == a ? 12 : 0,
                Deposit = id == a ? 1600 : 0,
                Demand = 5,
                Used = id == a ? 5 : 1
            };
            books[id] = book with
            {
                Fuels = fuels,
                Purchases = [],
                History = [.. Enumerable.Range(0, 12).Select(i => book.History[0] with
                {
                    Month = Scenario.Start.AddMonths(i), Demand = 1, Generation = 1
                })]
            };
        }
        var relations = System.Collections.Immutable.ImmutableDictionary<string, BilateralScore>.Empty;
        WorldState State(double attitude) => world with
        {
            Power = power with { Countries = books },
            Security = world.Security! with
            {
                Disputes = [.. world.Security.Disputes.Select(d =>
                    BilateralDiplomacy.Key(d.SideA, d.SideB) == BilateralDiplomacy.Key(a, b)
                        ? d with { AttitudeA = 30, AttitudeB = attitude } : d)],
                DiplomaticRelations = relations.Add(BilateralDiplomacy.Key(a, b), new(30, attitude))
            }
        };
        bool Proposed(EnergyLine l) => l.Carrier == 1 && l.A == a && l.B == b;
        var positive = State(30);
        Assert.DoesNotContain(NetworkClose(positive, Scenario.Start).Countries[a].Lines!, Proposed);
        Assert.DoesNotContain(NetworkClose(State(-80), month).Countries[a].Lines!, Proposed);
        var drop = books[b];
        var reduced = (FuelBook[])drop.Fuels.Clone();
        reduced[1] = reduced[1] with { Used = 5 };
        books[b] = drop with { Fuels = reduced };
        Assert.DoesNotContain(NetworkClose(positive, month).Countries[a].Lines!, Proposed);
        books[b] = drop;
        var pending = new PowerConstruction();
        var result = NetworkClose(positive, month, pending);
        var line = Assert.Single(result.Countries[a].Lines!, Proposed);
        Assert.Equal(0, line.Capacity);
        Assert.Equal(36, line.ConstructionMonths);
        Assert.True(line.PendingCapacity > 0);
        Assert.Equal(line, Assert.Single(result.Countries[b].Lines!, Proposed));
        var blocked = books[b].Regions.Select(g => g.Region).ToHashSet();
        pending.Settle(result, grid => blocked.Contains(grid.Region) ? 0 : 1e8);
        Assert.Equal(line, Assert.Single(result.Countries[a].Lines!, Proposed));
        var renewed = NetworkClose(positive with { Power = result }, month.AddMonths(1));
        var started = Assert.Single(renewed.Countries[a].Lines!, Proposed);
        Assert.Equal(35, started.ConstructionMonths);
        Assert.Equal(started, Assert.Single(renewed.Countries[b].Lines!, Proposed));
        var frozen = NetworkClose(State(-80) with { Power = renewed }, month.AddMonths(2));
        Assert.Equal(started, Assert.Single(frozen.Countries[a].Lines!, Proposed));
    }

    [Fact]
    public void CorridorCompletionAndLegacyWorksPersistAcrossClosures()
    {
        var world = February.Value;
        var power = world.Power!;
        var date = new DateOnly(2020, 1, 1);
        var original = NetworkClose(world with { Power = null }, date);
        var historical = NetworkClose(world with { Power = null }, date, reference: true);
        static bool Match(EnergyLine line) => line.A == "RUS" && line.B == "DEU" && line.Carrier == 1;
        Assert.DoesNotContain(original.Countries["DEU"].Lines!, Match);
        var installment = Assert.Single(historical.Countries["DEU"].Lines!, Match);
        Assert.True(installment.Capacity > 0);
        PowerSystem Resume(EnergyLine line)
        {
            var books = new Dictionary<string, PowerAccount>(power.Countries);
            foreach (var id in new[] { line.A, line.B })
            {
                var old = books[id];
                books[id] = old with { Lines = [.. old.Lines!, line] };
            }
            return NetworkClose(world with { Power = power with { Countries = books } }, date);
        }

        // Old saves only have the remaining work. An already paid link
        // survives the change of model, even before its calendar entry.
        var old = Resume(installment with { Capacity = 0, ConstructionMonths = .5 });
        var complete = Assert.Single(old.Countries["RUS"].Lines!, Match);
        Assert.Equal(installment.Capacity, complete.Capacity, 8);
        Assert.Equal(0, complete.Used);
        Assert.Equal(0, complete.ConstructionMonths);
        Assert.Equal(complete, Assert.Single(old.Countries["DEU"].Lines!, Match));
        var target = installment with { Capacity = 0, ConstructionMonths = 1, PendingCapacity = .5 };
        var persisted = JsonSerializer.Deserialize<EnergyLine>(JsonSerializer.Serialize(target))!;
        var commissioned = Resume(persisted);
        var paid = Assert.Single(commissioned.Countries["RUS"].Lines!, Match);
        Assert.Equal(.5, paid.Capacity);
        Assert.Equal(0, paid.PendingCapacity);
        Assert.Equal(0, paid.Used);
        var next = NetworkClose(world with { Power = commissioned }, Scenario.Start.AddMonths(2));
        var active = Assert.Single(next.Countries["DEU"].Lines!, Match);
        Assert.Equal(.5, active.Capacity);
        Assert.Equal(active, Assert.Single(next.Countries["RUS"].Lines!, Match));
    }

    [Theory]
    [InlineData("JP-01", "JP-02", 600)]
    [InlineData("JP-20", "JP-19", 900)]
    [InlineData("DK-83", "DK-85", 0)]
    public void DomesticIntertieChangesOnlyWithCongestionAndPayment(string site, string peer, double rating)
    {
        var world = February.Value;
        var date = new DateOnly(2024, 1, 1);
        var country = world.Power!.Countries.Single(c => c.Value.Regions.Any(r => r.Region == site));
        var old = new DomesticTie(peer, rating);
        // Advancing the calendar by itself does not connect the two zones.
        var late = NetworkClose(world with { Power = null }, date);
        var grid = late.Countries[country.Key].Regions.Single(r => r.Region == site);
        var tie = grid.Tie;
        Assert.NotNull(tie);
        Assert.Equal(rating, tie.CapacityMw);
        Assert.Equal(peer, tie.Peer);
        var tension = old;
        for (var i = 0; i < 5; i++)
            tension = PowerMarket.AssessTie(tension, 1, 1, 20000, date.AddMonths(i));
        Assert.Equal(0, tension.BuildingMw);
        Assert.Equal(0, PowerMarket.AssessTie(tension, 0, 1, 20000, date).BuildingMw);
        Assert.Equal(0, PowerMarket.AssessTie(tension, 1, .2, 20000, date).BuildingMw);
        Assert.Equal(0, PowerMarket.AssessTie(tension, 1, 1, 0, date).BuildingMw);
        var project = PowerMarket.AssessTie(tension, 1, 1, 20000, date);
        Assert.Equal(500, project.BuildingMw);
        var paid = 0d;
        void Pay(double share)
        {
            var work = new PowerConstruction();
            var order = work.ScheduleTie(country.Key, 0, project);
            var account = country.Value with
            {
                Regions = [grid with { Demand = 1, Tie = project }],
                Demand = 1,
                InvestmentUsd = order
            };
            var system = late with { Countries = new() { [country.Key] = account } };
            work.Settle(system, _ => share * order / PowerConstruction.InvestmentLimit);
            paid += system.Countries[country.Key].InvestmentUsd;
            project = system.Countries[country.Key].Regions[0].Tie!;
        }
        Pay(0);
        Pay(.5);
        Assert.Equal(.5, project.FundedMonths, 8);
        for (var i = 1; i < DomesticTie.Duration; i++) Pay(1);
        Assert.Equal(rating, project.CapacityMw);
        Pay(1);
        Assert.Equal(0, project.BuildingMw);
        Assert.Equal(rating + 500, project.CapacityMw);
        Assert.Equal(750, paid, 7);
    }

    [Theory]
    [InlineData("DNK", "DK-81", "DK-83", "DK-85")]
    [InlineData("JPN", "JP-47", "JP-20", "JP-19")]
    public void DomesticIntertieRetainsPaidCapacityWhenAnotherRegionSecedes(string id, string leaving, string site, string peer)
    {
        var world = February.Value;
        var source = world.Power!;
        var book = source.Countries[id];
        var tie = new DomesticTie(peer, 1575, BuildingMw: 150, FundedMonths: 9);
        var books = source.Countries.ToDictionary();
        books[id] = book with { Regions = book.Regions.Select(g => g.Region == site ? g with { Tie = tie } : g).ToArray() };
        var state = new Independence("TMP", "Test", "tmp", id, [leaving], world.Date);
        var split = PowerMarket.Partition(source with { Countries = books }, Scenario, state, [leaving], .05);
        var revised = world with
        {
            Constitution = new([], [state], []),
            Power = split,
            Regions = [.. world.Regions.Where(r => r.Id != leaving), world.Regions.Single(r => r.Id == leaving)],
            Countries = world.Countries.Add(world.Countries.Single(c => c.Id == id) with { Id = "TMP" })
        };
        var scenario = Scenario.At(revised);
        var closed = new PowerMarket(scenario).Close(revised, world.Date, scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
            null, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>(), pending: new PowerConstruction());
        Assert.Equal(tie, closed.Countries[id].Regions.Single(g => g.Region == site).Tie);
        Assert.DoesNotContain(closed.Countries["TMP"].Regions, r => r.Tie != null);
        Assert.Null(PowerMarket.Partition(books[id], [peer], false, .95).Regions.Single(g => g.Region == site).Tie);
    }
}
