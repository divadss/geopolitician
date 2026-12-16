using WorldSim.Data;

namespace WorldSim.Tests;

public sealed class HistoricalInfrastructureTests
{
    [Fact]
    public void TheEarthAtlasUsesSourcedSitesFromItsReferenceYear()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var catalog = HistoricalInfrastructure.Load(Path.Combine(data, "catalogs", "transport-2000.json"));
        var earth = ScenarioLoader.Load(Path.Combine(data, "scenarios", "00-world.json"));
        var demo = ScenarioLoader.Load(Path.Combine(data, "fixtures", "laboratory.json"));

        Assert.Equal(earth.Start.Year, catalog.ReferenceYear);
        Assert.Equal(["airport", "canal", "port", "rail"], catalog.Sites.Select(site => site.Kind).Distinct().Order());
        Assert.All(earth.CivilTransport!.Terminals.Where(terminal => !terminal.Estimated), terminal => Assert.Contains(catalog.Sites, site => site.Kind == terminal.Mode &&
            Math.Abs(site.Longitude - terminal.Longitude) < 0.001 && Math.Abs(site.Latitude - terminal.Latitude) < 0.001));
        Assert.Null(demo.CivilTransport);

        var hamburg = Assert.Single(catalog.Sites, site => site.Id == "port-hamburg");
        Assert.Equal("Port of Hamburg", hamburg.Name);
        Assert.Equal(1745, hamburg.ContainerVesselCalls);
        Assert.Equal(3_750_000, hamburg.ContainerThroughput?.ContainerTeu);
        Assert.Equal(73_358_000, hamburg.CargoThroughput?.CargoTonnes);

        var singapore = Assert.Single(catalog.Sites, site => site.Id == "port-singapore");
        Assert.Equal(11286, singapore.ContainerVesselCalls);
        Assert.True(singapore.CargoThroughput is { Year: 1999, CargoTonnes: 325_902_200, Evidence.Source: "mpa1999" });
        var singaporePort = Assert.Single(earth.CivilTransport.Terminals, t => t.RegionId == "SG-01" && t.Mode == "port");
        var centralPopulation = earth.Countries.Single(c => c.Id == "SGP").Regions.Single(r => r.Id == "SG-01").Population;
        Assert.True(singaporePort.MonthlyCapacity.Food >= centralPopulation / 40_000d * 2.5);
        Assert.Contains(catalog.Sites, site => site.Id == "airport-hong-kong-chek-lap-kok");
        Assert.DoesNotContain(catalog.Sites, site => site.Id is "airport-kai-tak" or "port-tuas" or "airport-ber" or "airport-pkx");
        Assert.Equal(501, catalog.Sites.Count(site => site.Kind == "airport"));
        Assert.Equal(501, catalog.Sites.Count(site => site.Kind == "port"));
        Assert.Contains(earth.CivilTransport.Terminals, t => t.Id == "port-kolkata" && t.RegionId == "IN-WB" && t.MonthlyCapacity.Food > 0);
        Assert.Equal(500, catalog.Sites.Count(site => site.Kind == "rail"));
        Assert.True(catalog.Sites.Count(site => site.Kind == "canal") >= 90);
        Assert.Contains(catalog.Sites, site => site.Id == "rail-nairobi");
        Assert.Contains(catalog.Sites, site => site.Id == "rail-buenos-aires-retiro");
        Assert.Contains(catalog.Sites, site => site.Id == "airport-bkk" && site.Name.Contains("Don Mueang", StringComparison.Ordinal));
        var atlanta = Assert.Single(catalog.Sites, site => site.Id == "airport-atl");
        Assert.Equal("Hartsfield Atlanta International Airport", atlanta.Name);
        Assert.True(atlanta.Traffic is { Year: 1999, Passengers: 77_940_000, Movements: 882_000, PassengerBoardings: 38_136_866 });
        Assert.Equal("faa1999", atlanta.Traffic.Evidence?["passengerBoardings"].Source);
        Assert.Contains(catalog.Sites, site => site.Id == "airport-nrt" &&
            site.Traffic is { Passengers: null, InternationalPassengers: 22_503_000 });
        var stansted = Assert.Single(catalog.Sites, site => site.Id == "airport-stn");
        Assert.True(stansted.Traffic is { Passengers: 9_447_258, InternationalPassengers: 7_955_082, CommercialMovements: 135_675 });
        Assert.Contains(catalog.Sites, site => site.Id == "airport-sxf" &&
            site.Name == "Berlin Schönefeld Airport" && site.Traffic!.Evidence!["passengers"].Status == "u");
        Assert.Contains(catalog.Sites, site => site.Id == "port-marseille" && site.CargoThroughput is { CargoTonnes: 88_717_000 });
        Assert.Contains(catalog.Sites, site => site.Name == "Veracruz" && site.ContainerThroughput is { ContainerTeu: 484_523 });
        Assert.Equal(169, catalog.Sites.Count(site => site.Traffic is not null));
        Assert.Equal(28, catalog.Sites.Count(site => site.ContainerThroughput is not null));
    }
}

