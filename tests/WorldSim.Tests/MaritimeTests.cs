using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;
using static WorldSim.Simulation.SeaPassages.Basin;

namespace WorldSim.Tests;

public sealed class MaritimeTests
{
    private static readonly DateOnly Month = new(2000, 1, 1);

    [Theory]
    [InlineData(55.28, -20.93, "Indian")] // Réunion
    [InlineData(19.08, 42.08, "Mediterranean")] // Bar
    [InlineData(5.36, 43.30, "Mediterranean")] // Marseille
    [InlineData(32.3, 31.27, "Mediterranean")] // Port Said
    [InlineData(34.95, 29.55, "Red")] // Eilat
    [InlineData(35, 32.82, "Mediterranean")] // Haifa
    [InlineData(36.35, 41.3, "Black")] // Samsun
    [InlineData(10.13, 54.32, "Baltic")] // Kiel
    [InlineData(9.92, 53.54, "NorthSea")] // Hamburg
    [InlineData(11.97, 57.7, "NorthSea")] // Gothenburg
    [InlineData(-79.57, 8.95, "PacificAmerica")] // Balboa
    [InlineData(-79.92, 9.35, "Atlantic")] // Cristóbal
    [InlineData(-99.93, 16.85, "PacificAmerica")] // Acapulco
    [InlineData(-96.13, 19.2, "Atlantic")] // Veracruz
    [InlineData(-87.17, 12.48, "PacificAmerica")] // Corinto
    [InlineData(-71.6, 10.63, "Atlantic")] // Maracaibo
    [InlineData(129.055, 35.106, "JapanSea")] // Busan
    [InlineData(129.4, 35.45, "JapanSea")] // Ulsan
    [InlineData(126.62, 37.47, "EastAsia")] // Incheon
    [InlineData(139.05, 37.92, "JapanSea")] // Niigata
    [InlineData(139.75, 35.67, "EastAsia")] // Tokyo
    [InlineData(-149.58, -17.53, "EastAsia")] // Papeete
    public void PortsKeepTheSameCoastRegardlessOfWhoOperatesThem(double longitude, double latitude, string coast)
    {
        Assert.Equal(coast, SeaPassages.Area(longitude, latitude).ToString());
    }

    [Fact]
    public void CommercialPassagesDivertOnlyTheUnservedShareAndKeepFiniteCapacity()
    {
        var open = new SeaPassages(Month, new Dictionary<string, double>());
        Assert.Empty(open.Book(Caspian, Atlantic, 1));
        Assert.Single(open.Book(Caspian, Caspian, 1));
        var split = open.Book(Atlantic, Indian, 1500).ToArray();
        Assert.Equal(1500, split.Sum(s => s.Slots));
        Assert.Contains(split, s => s.Via.Contains("Suez") && !s.Rerouted);
        Assert.Contains(split, s => s.Via.Contains("Cape of Good Hope") && s.Rerouted);
        var report = open.Report();
        Assert.Equal(19, report.Length);
        Assert.Equal(split.Sum(s => s.Fees), report.Sum(p => p.FeesUsd), 7);
        Assert.All(report, p => Assert.InRange(p.Used, 0, p.Available));
        Assert.Equal(1400, report.Single(p => p.Id == "Suez").Used);
        Assert.DoesNotContain(open.Book(Indian, Atlantic, 10), s => s.Via.Contains("Suez"));
    }

    [Fact]
    public void PassageClosuresDoNotInventRoutesOutOfAnIsolatedBasin()
    {
        var sea = new SeaPassages(Month, new Dictionary<string, double> { ["Suez"] = 1, ["Hormuz"] = 1 });
        Assert.Empty(sea.Book(Gulf, Atlantic, 20));
        var detour = Assert.Single(sea.Book(Atlantic, Indian, 20));
        Assert.True(detour.Rerouted);
        Assert.Equal(20, detour.Slots);
        Assert.Contains("Cape of Good Hope", detour.Via);
        Assert.All(sea.Report(), p => Assert.Equal(0, p.Used));
    }

    [Fact]
    public void OlderFleetsSpendMoreWithinTheSameBudget()
    {
        var service = new ServiceAccounts(new(MilitaryBranch.Navy, 25000, 0, 1), 100, 100, 60, 30, 10);
        var force = new DefenseState("ABC", 25000, 0, 100, 0,
            Composition: new([service], [new("ABC-1", MilitaryBranch.Navy, 25000)], 0, "Test", EvidenceStatus.Estimated));
        var opening = MaritimeAccounts.Account(force, Month, 1, [], true).Navy!;
        Assert.Equal(3, opening.Fleets.Length);
        DefenseState Settle(double age) => MaritimeAccounts.Account(force with
        {
            Navy = opening with { Fleets = [.. opening.Fleets.Select(f => f with { AgeYears = age })] }
        }, Month, 1, [new("ABC-1", 250, 1, .5)], false);
        var old = Settle(30);
        var young = Settle(3);
        Assert.True(old.Navy!.AgeCost > young.Navy!.AgeCost);
        Assert.Equal(.5, old.Navy.LocalOrders);
        var booked = old.Composition!.Services.Single();
        Assert.Equal(100d, booked.Operations + booked.Investment + booked.Payroll);
        Assert.True(booked.Investment < young.Composition!.Services.Single().Investment);
    }

    [Fact]
    public void CarrierFlightsKeepTheSameShipAcrossSaveAndReturnWithoutDuplicatingFighters()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var opening = world.Security!.Defense.First(f => f.Composition?.CarrierAirGroups is { Length: > 1 }
            && f.Composition.CarrierAirGroups.Value[0].Fighters > 0);
        var roster = opening.Composition!;
        var ships = roster.CarrierAirGroups!.Value;
        var inventory = EquipmentRoster.DetailedAt(scenario.Security!, opening.CountryId, world.Date, opening);
        Assert.Equal(inventory.Where(e => e.Category == EquipmentCategory.AircraftCarriers).Sum(e => e.Count ?? 0), ships.Length);
        Assert.All(ships, g => Assert.Null(g.Flight));
        var shore = roster.Presence.Select(p => p.RegionId).Distinct()
            .Sum(id => EquipmentRoster.ForRegion(inventory, roster, id).Sum(EquipmentRoster.Fighters));
        Assert.Equal(inventory.Sum(EquipmentRoster.Fighters), shore + ships.Sum(g => g.Fighters));

        CarrierAirGroup FirstShip() => world.Security!.Defense.Single(d => d.CountryId == opening.CountryId)
            .Composition!.CarrierAirGroups!.Value.Single(g => g.Ship == 1);
        world = engine.Advance(world, true);
        var launched = FirstShip();
        Assert.NotNull(launched.Flight);
        Assert.InRange(launched.Flight.Count, 1, launched.Fighters);
        Assert.False(launched.Flight.Returning);
        var force = world.Security!.Defense.Single(f => f.CountryId == opening.CountryId);
        var parent = ArmyFormations.For(force.Composition!).Single(f => f.Id == launched.FormationId);
        Assert.NotEqual(parent.RegionId, launched.Flight.RegionId);
        var restored = JsonSerializer.Deserialize<DefenseState>(JsonSerializer.Serialize(force))!;
        world = engine.RestoreSecurity(world with { Security = world.Security with { Defense = world.Security.Defense.Replace(force, restored) } });
        Assert.Equal(launched, FirstShip());

        // Move the parent while the flight is away. The flight keeps its own location.
        var sea = new NavalGeography(scenario.Security!.FormationNetwork);
        var destination = sea.Exits(parent.Home)[0].Id;
        var moved = ArmyFormations.Apply(restored.Composition!, ArmyFormations.For(restored.Composition!)
            .Select(f => f.Id == parent.Id ? f with { RegionId = destination, HomeRegionId = parent.Home } : f), world.Date);
        var security = world.Security!;
        world = world with { Security = security with { Defense = security.Defense.Replace(restored, restored with { Composition = moved }) } };
        world = engine.Advance(world, true);
        Assert.True(FirstShip().Flight!.Returning);
        Assert.Equal(launched.Flight.RegionId, FirstShip().Flight!.RegionId);
        world = engine.Advance(world, true);
        Assert.Equal(launched with { Flight = null, CompletedFlights = 1, LastReturn = world.Date }, FirstShip());
    }

    [Fact]
    public void InlandFleetsUseSeparateBasinsAndKeepTheirCrewsOnRestore()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var network = scenario.Security!.FormationNetwork!;
        var inland = network.InlandPorts!.Value.ToHashSet();
        var caspian = network.SeaRegions!.Value.Where(r => r.Basin == "Caspian Sea").Select(r => r.Id).ToHashSet();
        var lakes = network.SeaRegions.Value.Where(r => r.Outline != null).Select(r => r.Id).ToHashSet();
        Assert.Equal(8, caspian.Count);
        Assert.Equal(10, inland.Count);
        Assert.Empty(network.OceanPorts().Intersect(inland));
        var routes = new FormationRoutes(scenario, network);
        var sea = new NavalGeography(network);
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var owners = ArmyFormations.RegionOwners(scenario);
        foreach (var home in inland)
        {
            var force = world.Security!.Defense.Single(d => d.CountryId == owners[home]);
            var group = Assert.Single(ArmyFormations.For(force.Composition!).Where(g =>
                g.Home == home && g.Branch == MilitaryBranch.Navy));
            Assert.Contains(force.Navy!.Fleets, f => f.Home == home);
            Assert.Equal(force.ActivePersonnel, force.Composition!.Services.Sum(s => s.Plan.Personnel ?? 0));
            var basin = caspian.Contains(Assert.Single(sea.Exits(home)).Id) ? caspian : lakes;
            foreach (var destination in basin)
            {
                var route = Assert.IsType<FormationRoute>(routes.Find(group, destination, inland));
                Assert.All(route.Regions.Skip(1), id => Assert.Contains(id, basin));
            }
            Assert.Null(routes.Find(group, basin == caspian ? lakes.First() : caspian.First(), inland));
            Assert.Null(routes.Find(group, "sea-30-45", inland));
        }
        Assert.True(sea.IsWater("sea-30-45"));
        var saved = world.Security!;
        var iran = saved.Defense.Single(d => d.CountryId == "IRN");
        var groups = ArmyFormations.For(iran.Composition!);
        var crew = groups.Single(g => g.Home == "IR-19" && g.Branch == MilitaryBranch.Navy);
        var origin = groups.Where(g => g.Branch == MilitaryBranch.Navy && g != crew).MaxBy(g => g.Personnel)!;
        var legacy = iran with
        {
            Composition = ArmyFormations.Apply(iran.Composition!, groups.Remove(crew)
            .Replace(origin, origin with { Personnel = origin.Personnel + crew.Personnel }), world.Date)
        };
        var restored = engine.RestoreSecurity(world with
        {
            Security = saved with
            { Defense = saved.Defense.Replace(iran, legacy), Stations = saved.Stations! with { InlandPortsAssigned = false } }
        });
        Assert.True(restored.Security!.Stations!.InlandPortsAssigned);
        var reloaded = engine.RestoreSecurity(restored);
        foreach (var country in inland.Select(id => owners[id]).Distinct())
        {
            var before = saved.Defense.Single(d => d.CountryId == country);
            var after = reloaded.Security!.Defense.Single(d => d.CountryId == country);
            Assert.Equal(ArmyFormations.For(before.Composition!).OrderBy(g => g.Id),
                ArmyFormations.For(after.Composition!).OrderBy(g => g.Id));
            Assert.Equal(before.Navy!.Fleets.Sum(f => f.Personnel), after.Navy!.Fleets.Sum(f => f.Personnel));
        }
        var visited = false;
        for (var day = 0; day < 80; day++)
        {
            world = engine.Advance(world, true);
            var group = ArmyFormations.For(world.Security!.Defense.Single(f => f.CountryId == "KAZ").Composition!)
                .Single(g => g.Branch == MilitaryBranch.Navy);
            if (caspian.Contains(group.RegionId)) visited = true;
            if (visited && group.RegionId == "KZ-MAN" && group.Movement == null) return;
        }
        Assert.Fail("No completed Caspian voyage.");
    }

    [Fact]
    public void VoyagesUseSeaLinksAndResumeWithTheSameHomeAndPersonnel()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var sea = new NavalGeography(scenario.Security!.FormationNetwork);
        foreach (var force in world.Security!.Defense.Where(f => f.Navy != null))
        {
            var groups = ArmyFormations.For(force.Composition!).Where(g => g.Branch == MilitaryBranch.Navy).ToArray();
            Assert.NotEmpty(groups);
            var owner = scenario.Countries.Single(c => c.Id == force.CountryId);
            if (owner.Regions.Any(r => sea.Connected(r.Id)))
                Assert.All(groups, g => Assert.NotEmpty(sea.Exits(g.Home)));
            else
            {
                // Local river and lake craft outside the sailing graph keep crews but have no sea routes.
                var stock = scenario.Security.EquipmentEstimates![owner.Id];
                Assert.Equal(0, stock.Warships + stock.Submarines);
                Assert.Equal(stock.SurfaceFleet, stock.Fleet!.Patrol + stock.Fleet.Auxiliary);
                Assert.All(groups, g =>
                {
                    Assert.Empty(sea.Exits(g.Home));
                    Assert.Null(g.Movement);
                });
            }
            var inventory = EquipmentRoster.DetailedAt(scenario.Security, force.CountryId, world.Date, force);
            var expected = inventory.Where(e => e.Category == EquipmentCategory.AircraftCarriers).Sum(e => e.Count ?? 0);
            var regional = groups.Select(g => g.RegionId).Distinct().Where(sea.Connected).Sum(id =>
                EquipmentRoster.ForRegion(inventory, force.Composition!, id)
                    .Where(e => e.Category == EquipmentCategory.AircraftCarriers).Sum(e => e.Count ?? 0));
            Assert.Equal(expected, regional);
        }

        string? country = null;
        ArmyFormation? departing = null;
        var reachedSea = false;
        for (int day = 0; day < 75; day++)
        {
            world = engine.Advance(world, true);
            var forces = world.Security!.Defense;
            if (departing == null)
            {
                var force = forces.FirstOrDefault(f => f.Composition?.Formations?.Any(g =>
                    g.Movement?.Purpose == MarchPurpose.Cruise) == true);
                if (force == null) continue;
                country = force.CountryId;
                departing = ArmyFormations.For(force.Composition!).Single(g => g.Movement?.Purpose == MarchPurpose.Cruise);
                Assert.Contains(sea.Exits(departing.Home), s => s.Id == departing.Movement!.DestinationRegionId);
                var restored = JsonSerializer.Deserialize<DefenseState>(JsonSerializer.Serialize(force))!;
                world = world with { Security = world.Security with { Defense = forces.Replace(force, restored) } };
                continue;
            }
            var current = forces.Single(f => f.CountryId == country);
            var group = ArmyFormations.For(current.Composition!).Single(g => g.Id == departing.Id);
            Assert.Equal(departing.Home, group.Home);
            Assert.Equal(departing.Personnel, group.Personnel);
            if (sea.IsWater(group.RegionId)) reachedSea = true;
            if (reachedSea && group.RegionId == group.Home && group.Movement == null) return;
        }
        Assert.Fail("No automatic round trip completed after restoring the departing service.");
    }

    [Fact]
    public void WorldClosesSharedShippingAndNavyBooksAndPersistsIndependentHistories()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Contains(world.Security!.Defense, d => d.Navy?.Fleets.Length > 1);
        var available = MaritimeAccounts.Yards(scenario, world);
        var closed = new MaritimeTrade(scenario, world, Month, available, _ => 1,
            new Dictionary<string, double> { ["Suez"] = 1, ["Panama"] = 1, ["Malacca"] = 1 });
        var result = closed.Industry("GBR", "CHN", 1);
        Assert.Equal(1, result.Delivered, 8);
        var redirected = closed.Finish();
        Assert.Contains(redirected.Shipments, s => s.Rerouted);
        Assert.Equal(.8, redirected.Shipments.Sum(s => s.ValueUsd), 8);
        var blocked = new MaritimeTrade(scenario, world, Month, available, _ => 0);
        Assert.Equal(.2, blocked.Industry("GBR", "CHN", 1).Delivered, 8);
        Assert.Equal(.8, blocked.Finish().Shipments.Sum(s => s.HeldUsd), 8);
        while (world.Date < Month.AddMonths(2)) world = engine.Advance(world, true);
        var report = Assert.IsType<MaritimeMonth>(world.CivilTransport!.Maritime);
        Assert.Equal(Month.AddMonths(1), report.Month);
        Assert.Contains(report.Shipments, s => s.Traffic == "industry" && s.ValueUsd > 0);
        Assert.Contains(report.Shipments, s => s.Traffic == "oil" && s.ValueUsd > 0);
        Assert.Contains(report.Ports, p => p.Yard?.Jobs > 0);
        Assert.Contains(report.Passages, p => p.Used > 0);
        Assert.Equal(report.Shipments.Sum(s => s.Slots + (s.ArrivedUsd ?? s.ValueUsd) / 10),
            report.Ports.Sum(p => p.Handled), 6);
        Assert.Equal(report.Shipments.Sum(s => s.FeesUsd), report.Passages.Sum(p => p.FeesUsd), 6);
        Assert.All(report.Ports, p => Assert.InRange(p.Handled, 0, p.Capacity + 1e-8));
        Assert.All(report.Shipments, s => Assert.True(s.HeldUsd == 0 || s.ValueUsd == 0));
        Assert.Equal(report.Shipments.Length, JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(report))!.Shipments.Length);
        foreach (var state in world.Security!.Defense.Where(d => d.Navy != null))
        {
            var service = state.Composition!.Services.Single(s => s.Plan.Branch == MilitaryBranch.Navy);
            var ledger = JsonSerializer.Deserialize<NavyLedger>(JsonSerializer.Serialize(state.Navy))!;
            Assert.Equal(service.Plan.Personnel, ledger.Fleets.Sum(f => f.Personnel));
            Assert.Equal(ledger.Fleets.Length, ledger.Fleets.Select(f => f.Id).Distinct().Count());
            Assert.All(ledger.Fleets, f => Assert.Equal(2, f.History.Length));
            if (service.Spent is not { } spent) continue;
            Assert.Equal(spent, (service.Payroll + service.Operations + service.Investment)!.Value, 7);
            Assert.Equal(spent, ledger.Fleets.Sum(f => f.History[^1].Spending ?? 0), 7);
            Assert.InRange(ledger.LocalOrders!.Value, 0, service.Investment!.Value);
        }
    }
}
