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
        Assert.Null(earth.CivilTransport);
        Assert.Null(demo.CivilTransport);

        var hamburg = Assert.Single(catalog.Sites, site => site.Id == "port-hamburg");
        Assert.Equal("Port of Hamburg", hamburg.Name);
        Assert.Equal(1745, hamburg.ContainerVesselCalls);

        var singapore = Assert.Single(catalog.Sites, site => site.Id == "port-singapore");
        Assert.Equal(11286, singapore.ContainerVesselCalls);
        Assert.Contains(catalog.Sites, site => site.Id == "airport-hong-kong-chek-lap-kok");
        Assert.DoesNotContain(catalog.Sites, site => site.Id is "airport-kai-tak" or "port-tuas" or "airport-ber" or "airport-pkx");
        Assert.Equal(500, catalog.Sites.Count(site => site.Kind == "airport"));
        Assert.Equal(500, catalog.Sites.Count(site => site.Kind == "port"));
        Assert.Equal(500, catalog.Sites.Count(site => site.Kind == "rail"));
        Assert.True(catalog.Sites.Count(site => site.Kind == "canal") >= 90);
        Assert.Contains(catalog.Sites, site => site.Id == "rail-nairobi");
        Assert.Contains(catalog.Sites, site => site.Id == "rail-buenos-aires-retiro");
        Assert.Contains(catalog.Sites, site => site.Id == "airport-bkk" && site.Name.Contains("Don Mueang", StringComparison.Ordinal));
    }
}

