using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FaithOpeningConservesNationalSharesAndUsesRealDistricts()
    {
        var world = new WorldEngine(Scenario).Create();
        var regions = world.Regions.ToDictionary(r => r.Id);
        Assert.Equal(3470, regions.Count);
        foreach (var country in Scenario.Countries)
        {
            var national = world.Countries.Single(c => c.Id == country.Id).Faith!;
            Assert.Equal(1, national.Shares.Sum(), 9);
            Assert.Single(national.History);
            var expected = Scenario.History!.Religions[country.Id].Shares;
            // Some published shares add to 100.01% because of rounding. Compare
            // the normalized inputs directly, including values on decimal ties.
            var sum = expected.Values.Sum();
            foreach (var group in new[] { "Christianity", "Islam", "Hinduism", "Buddhism", "Judaism", "Sikhism", "Unaffiliated", "Traditional and other religions" })
            {
                var actual = group == "Traditional and other religions" ? national.Shares[12..21].Sum() :
                    Beliefs.Adherents(national.Shares, group);
                Assert.InRange(Math.Abs(expected.GetValueOrDefault(group) / Math.Max(1, sum) - actual), 0, 1e-7);
            }
            Assert.InRange(Math.Abs(Math.Max(0, 1 - sum) - national.Shares[Beliefs.Unknown]), 0, 1e-7);
            foreach (var region in country.Regions)
            {
                var r = regions[region.Id].Faith!;
                Assert.Equal(1, r.Shares.Sum(), 9);
                Assert.All(r.Shares, x => Assert.InRange(x, 0, 1));
            }
        }
        Assert.True(regions["IN-PB"].Faith!.Shares[24] > regions["IN-UP"].Faith!.Shares[24]);
        Assert.True(regions["CZ-72"].Faith!.Shares[0] > regions["CZ-10"].Faith!.Shares[0]);
        Assert.True(regions["IQ-BA"].Faith!.Shares[6] > regions["IQ-AN"].Faith!.Shares[6]);
        Assert.Equal("Shia", world.Countries.Single(c => c.Id == "IRN").Faith!.Law.Established);
        Assert.Equal("Islam", world.Countries.Single(c => c.Id == "SAU").Faith!.Law.Established);
        Assert.Null(world.Countries.Single(c => c.Id == "CZE").Faith!.Law.Established);
    }

    [Fact]
    public void FaithTransfersConserveEachGroupAndPrioritizePeopleFacingDiscrimination()
    {
        var world = February.Value;
        var a = world.Regions.Single(r => r.Id == "IQ-BA").Faith!;
        var b = world.Regions.Single(r => r.Id == "CZ-10").Faith!;
        var law = new FaithLaw("Shia", 5, 0, 0, 0);
        var mix = new[] { a, b };
        var snapshot = world with
        {
            Migration = new(world.Date, [], [
            new("faith-one","a","b","X","Y",500,100,null),
            new("second","b","a","Y","X",250,50,null)]),
            Security = null
        };
        var forced = new long[2];
        FaithPopulation.Transfer(new() { ["a"] = 0, ["b"] = 1 }, mix, [950, 550], [law, law], [0, 1], snapshot, forced);
        Assert.Equal(100, forced[0]);
        Assert.True(mix[0].Shares[6] > (900 * a.Shares[6] + 50 * b.Shares[6]) / 950);
        for (var k = 0; k < Beliefs.Names.Length; k++)
            Assert.Equal(1000 * a.Shares[k] + 500 * b.Shares[k], 950 * mix[0].Shares[k] + 550 * mix[1].Shares[k], 8);
        Assert.Equal(0, FaithPopulation.Discrimination(6, Beliefs.Official("Islam"), 0, 0));
        Assert.Equal(0, FaithPopulation.Discrimination(5, Beliefs.Official("Islam"), 0, 0));
    }

    [Fact]
    public void PersecutionCanReachTheDiplomaticAgendaAndReliefIsPaidOnlyOnce()
    {
        var world = February.Value;
        var date = world.Date.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "community-rights", "IND/PAK") < .01);
        var calendar = new RegionalConflictCalendar(Scenario with { EventSeed = seed });
        var india = world.Countries.Single(c => c.Id == "IND");
        var pakistan = world.Countries.Single(c => c.Id == "PAK");
        var countries = world.Countries.ToDictionary(c => c.Id);
        countries["PAK"] = pakistan with
        {
            Budget = pakistan.Budget! with { Cash = 10000000 },
            Faith = pakistan.Faith! with { Law = pakistan.Faith.Law with { Protection = 90 } }
        };
        countries["IND"] = india with { Faith = india.Faith! with { Freedom = 5 } };
        var local = world.Regions.ToDictionary(r => r.Id, r => r with
        {
            Satisfaction = 10,
            Faith = r.Faith! with { Exclusion = 55, Tension = 65 }
        });
        GeopoliticalState Review() => calendar.Review(world.Security!.Geopolitics!, world.Security,
            countries, world.Security.Defense.ToDictionary(f => f.CountryId), date, TerritorialOrder.Empty, local,
            [], (_, _) => -5, (_, _) => false, ImmutableArray.CreateBuilder<WorldEvent>());
        var geo = Review();
        var response = Assert.Single(geo.Incidents, i => i.First == "PAK" && i.Second == "IND" && i.On == date);
        Assert.True(response.Cause is "Religious minority rights" or "Access to holy sites");
        countries["IND"] = india with { Faith = india.Faith! with { Freedom = 90 } };
        Assert.DoesNotContain(Review().Incidents, i => i.First == "PAK" && i.Second == "IND" && i.On == date);
        var engine = new WorldEngine(Scenario);
        world = world with
        {
            Date = date,
            Countries = world.Countries.Replace(pakistan, countries["PAK"]),
            Security = world.Security! with
            {
                Geopolitics = geo with { Incidents = [response], ReviewedOn = date, Organizations = [], Protection = [] }
            }
        };
        var paid = engine.CloseRegionalIncidents(world);
        Assert.Single(paid.Events, e => e.Type == "community_relief");
        var cash = paid.Countries.Single(c => c.Id == "PAK").Budget!.Cash;
        Assert.True(cash < 10000000);
        Assert.Equal(cash, engine.CloseRegionalIncidents(paid).Countries.Single(c => c.Id == "PAK").Budget!.Cash);
    }

    [Theory]
    [InlineData("IN-PB", "IND", "PAK")]
    [InlineData("IQ-NA", "IRQ", "IRN")]
    public void FaithSiteAccessNeedsDisputedAdministrationAndLocalTension(string region, string home, string administrator)
    {
        var world = February.Value;
        var date = world.Date.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, date, "pilgrimage", region) < .01);
        var calendar = new RegionalConflictCalendar(Scenario with { EventSeed = seed });
        var local = world.Regions.ToDictionary(r => r.Id);
        var countries = world.Countries.ToDictionary(c => c.Id, c => c with { Faith = c.Faith! with { Freedom = 90 } });
        bool Dispute(string control, double tension)
        {
            var security = world.Security! with
            {
                Administration = [new(region, home, control, control, "case", world.Date, "test")]
            };
            local[region] = local[region] with { Faith = local[region].Faith! with { Tension = tension } };
            var geo = calendar.Review(security.Geopolitics!, security, countries,
                security.Defense.ToDictionary(f => f.CountryId), date, TerritorialOrder.Empty, local,
                [], (_, _) => 0, (_, _) => false, ImmutableArray.CreateBuilder<WorldEvent>());
            return geo.Incidents.Any(i => i.Region == region && i.On == date && i.Cause == "Access to holy sites");
        }
        Assert.True(Dispute(administrator, 70));
        Assert.False(Dispute(administrator, 32));
        Assert.False(Dispute(home, 70));
    }

    [Fact]
    public void AffiliationCanRiseOrFallWithoutChangingResidentsOrUnspecifiedShare()
    {
        var r = February.Value.Regions.Single(x => x.Id == "CZ-10");
        var d = r.Faith! with { Trend = 0 };
        var revival = FaithPopulation.Generation(d, r, null, 100, .25, 90, -1);
        var secular = FaithPopulation.Generation(d, r, null, 0, .25, 90, 1);
        Assert.True(revival.Practice > secular.Practice);
        Assert.True(revival.Shares[Beliefs.None] < d.Shares[Beliefs.None]);
        Assert.True(secular.Shares[Beliefs.None] > d.Shares[Beliefs.None]);
        Assert.Equal(d.Shares[Beliefs.Unknown], revival.Shares[Beliefs.Unknown], 10);
        var layer = JsonSerializer.SerializeToElement(FaithViews.Layer(February.Value, "Islam"));
        Assert.Equal(3470, layer.GetProperty("Local").EnumerateObject().Count());
        Assert.Equal(198, layer.GetProperty("National").EnumerateObject().Count());
    }
}

public sealed partial class FoundingTests
{
    [Fact]
    public void FaithLawsValidateAuthorityAndReactToChangesOfEstablishment()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var child = world.Countries[^1];
        var prior = Assert.IsType<FaithReport>(child.Faith);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("faith", "schools", Amount: 101)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("faith", "establish", Mode: "Unaffiliated")));
        var revised = Direct(engine, world, new("faith", "schools", Amount: 0));
        Assert.Equal(0, revised.Countries[^1].Faith!.Law.Schools);
        Assert.Equal(Office(world).Leader.Capital - 2, Office(revised).Leader.Capital);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, revised, new("faith", "schools", Amount: 0)));
        var adopted = WorldEngine.SettlementLaw(prior, new(Religion: "established", Denomination: "Buddhism"), world.Date);
        Assert.Equal("Buddhism", adopted.Established);
        Assert.True(adopted.Reaction > 0);
        var secular = WorldEngine.SettlementLaw(prior with { Law = adopted }, new(), world.Date);
        Assert.Null(secular.Established);
        Assert.True(secular.Reaction >= adopted.Reaction);
        var copy = JsonSerializer.Deserialize<FaithReport>(JsonSerializer.Serialize(prior))!;
        Assert.Equal(prior.Shares.ToArray(), copy.Shares.ToArray());
        Assert.Equal(prior.Law, copy.Law);
    }
}
