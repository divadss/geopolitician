using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void LocalBallotsUseDistinctLegalTermsAndCountSharedCouncilsOnce()
    {
        var date = new DateOnly(2000, 11, 1);
        var country = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == country.Id);
        var after = ClosePoliticalMonth(country, def, date);
        var life = after.Politics!;
        var capital = life.Regions.Single(r => r.Id == "CZ-10");
        Assert.True(capital.SharedCouncil);
        Assert.Null(capital.RegionalVote);
        Assert.Null(capital.MunicipalVote);
        Assert.All(life.Regions.Where(r => r != capital), r =>
        {
            Assert.NotNull(r.Council);
            Assert.Equal(date, r.RegionalVote?.Elected);
            Assert.Null(r.MunicipalVote);
        });
        Assert.Contains(life.History, h => h.Date == date && h.Kind == "Regional election" &&
            h.Detail == "Results recorded for 13 regions.");
        var renewed = ClosePoliticalMonth(after, def, date.AddYears(2)).Politics!;
        var shared = renewed.Regions.Single(r => r.Id == capital.Id);
        Assert.NotNull(shared.Mayor);
        Assert.Equal(shared.Mayor, shared.Council);
        Assert.Equal(15, LocalElectionCalendar.Presence(shared, shared.Mayor));
        Assert.Equal(29, LocalElectionCalendar.Presence(shared with { SharedCouncil = false }, shared.Mayor));
        Assert.Equal(0, LocalElectionCalendar.Presence(shared, "Opposition"));
        Assert.Null(shared.RegionalVote);
        Assert.Equal(date.AddYears(2), shared.MunicipalVote?.Elected);
        Assert.DoesNotContain(renewed.History, h => h.Date == date.AddYears(2) && h.Kind == "Regional election");
    }

    [Theory]
    [InlineData("DEU", "DE-SH", "DE-NW", 2000, 2)]
    [InlineData("DEU", "DE-NW", "DE-SH", 2000, 5)]
    [InlineData("USA", "US-IN", "US-IL", 2000, 11)]
    [InlineData("USA", "US-NH", "US-IN", 2002, 11)]
    [InlineData("ESP", "ES-SE", "ES-B", 2000, 3)]
    [InlineData("CAN", "CA-BC", "CA-ON", 2001, 5)]
    [InlineData("GBR", "GB-LONDON", "GB-ABD", 2000, 5)]
    public void LocalBallotsCanRenewOnlyPartOfACountry(string id, string renewal, string hold, int year, int month)
    {
        var c = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var date = new DateOnly(year, month, 1);
        var laws = new LocalElectionCalendar(def, c, 90, Scenario.EventSeed);
        Assert.True(laws.Cycle(renewal, true)?.Due(date));
        Assert.False(laws.Cycle(hold, true)?.Due(date));
        var after = ClosePoliticalMonth(c, def, date).Politics!;
        Assert.Equal(date, after.Regions.Single(r => r.Id == renewal).RegionalVote?.Elected);
        Assert.NotEqual(date, after.Regions.Single(r => r.Id == hold).RegionalVote?.Elected);
    }

    [Fact]
    public void LocalBallotsPostponeOnlyAffectedDistrictsWithoutLosingTheExistingMandate()
    {
        var country = RegimeCountry("BRA");
        var def = Scenario.Countries.Single(d => d.Id == country.Id);
        var date = new DateOnly(2000, 10, 1);
        var first = ClosePoliticalMonth(country, def, date);
        var before = first.Politics!.Regions.Single(r => r.Id == "BR-SP");
        Assert.NotNull(before.Mayor);
        Assert.Equal(date, before.MunicipalVote?.Elected);
        Assert.Null(first.Politics.Regions.Single(r => r.Id == "BR-DF").MunicipalVote);
        var next = date.AddYears(4);
        var model = new PoliticalMonth(def, first, next, Scenario.EventSeed, ImmutableArray.CreateBuilder<WorldEvent>())
        {
            OccupiedRegions = new HashSet<string> { before.Id }
        };
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var waiting = model.Close(def.Regions.Select(r => (r, regions[r.Id], r.Population)));
        var blocked = waiting.Politics!.Regions.Single(r => r.Id == before.Id);
        Assert.Equal(before.Mayor, blocked.Mayor);
        Assert.Equal(date, blocked.MunicipalVote?.Elected);
        Assert.Equal(next, blocked.MunicipalVote?.Postponed);
        Assert.Equal(next, waiting.Politics.Regions.Single(r => r.Id == "BR-RJ").MunicipalVote?.Elected);
        var saved = JsonSerializer.Deserialize<LocalMandate>(JsonSerializer.Serialize(blocked.MunicipalVote));
        Assert.Equal(blocked.MunicipalVote, saved);
        var recovered = ClosePoliticalMonth(waiting, def, next.AddMonths(1)).Politics!;
        var resumed = recovered.Regions.Single(r => r.Id == before.Id);
        Assert.Equal(next.AddMonths(1), resumed.MunicipalVote?.Elected);
        Assert.Null(resumed.MunicipalVote?.Postponed);
        Assert.Equal(next, recovered.Regions.Single(r => r.Id == "BR-RJ").MunicipalVote?.Elected);
    }

    [Fact]
    public void LocalBallotsCanBeNonpartisanWithoutOpeningTheNationalFranchise()
    {
        var country = RegimeCountry("QAT");
        var def = Scenario.Countries.Single(d => d.Id == country.Id);
        var date = new DateOnly(2003, 3, 1);
        var result = ClosePoliticalMonth(country, def, date);
        Assert.All(result.Politics!.Regions.Where(r => r.Eligible > 0), r =>
        {
            Assert.Equal("Independent (nonpartisan)", r.Mayor);
            Assert.Equal(date, r.MunicipalVote?.Elected);
            Assert.Null(r.RegionalVote);
        });
        Assert.Equal(country.NextElection, result.NextElection);
        Assert.Equal(country.ElectionCycle, result.ElectionCycle);
        var laws = Scenario.Countries.Single(c => c.Id == "CAN").Charter!.Representation!.Local!;
        Assert.True(laws.Regional!.Independent("CA-NU"));
        Assert.False(laws.Regional.Independent("CA-ON"));
    }

    [Theory]
    [InlineData("FRO")]
    [InlineData("GRL")]
    public void LocalBallotsRecordAnAutonomousElectionOnceAndCanPostponeIt(string id)
    {
        var world = February.Value;
        var region = world.Regions.Single(r => r.Id == id);
        var country = world.Countries.Single(c => c.Id == "DNK");
        var home = region.Community!.Autonomy!;
        var charter = HomeRule.Find(id)!;
        var due = new DateOnly(home.Elected.Year + charter.Term, home.Elected.Month, 1);
        var waiting = HomeRule.Close(charter, region, country, due, home, 20, 10, 30, true);
        Assert.Equal(home.Elected, waiting.Elected);
        Assert.Equal(due, waiting.Postponed);
        Assert.Equal(home.Government, waiting.Government);
        var date = due.AddMonths(1);
        var resumed = HomeRule.Close(charter, region, country, date, waiting, 20, 10, 30, false);
        Assert.Equal(date, resumed.Elected);
        Assert.Null(resumed.Postponed);
        var def = Scenario.Countries.Single(d => d.Id == country.Id);
        var model = new PoliticalMonth(def, country, date, Scenario.EventSeed, ImmutableArray.CreateBuilder<WorldEvent>());
        var regions = world.Regions.ToDictionary(r => r.Id);
        regions[id] = region with { Community = region.Community with { Autonomy = resumed } };
        var closed = model.Close(def.Regions.Select(r => (r, regions[r.Id], r.Population)));
        var local = closed.Politics!.Regions.Single(r => r.Id == id);
        Assert.Equal(resumed.Government, local.Council);
        Assert.Equal(date, local.RegionalVote?.Elected);
        Assert.Null(local.MunicipalVote);
        Assert.Null(local.RegionalVote?.Postponed);
        Assert.Single(closed.Politics.History, h => h.Date == date && h.Kind == "Regional election");
    }

    [Fact]
    public void LocalBallotsRejectInvalidCalendarsAndForeignDistricts()
    {
        var def = Scenario.Countries.Single(c => c.Id == "CZE");
        Assert.Throws<InvalidDataException>(() => new LocalBallots(new(new(1996, 13, 4))).Validate(def.Id));
        Assert.Throws<InvalidDataException>(() => new LocalBallots(new(new(1996, 8, 0))).Validate(def.Id));
        Assert.Throws<InvalidDataException>(() => new LocalBallots(new(new(1996, 8, 4), NoBallot: true)).Validate(def.Id));
        Assert.Throws<InvalidDataException>(() => new LocalBallots(new(new(1996, 8, 4)),
            new(new(1998, 6, 5)), ["CZ-10"]).Validate(def.Id));
        var other = new LocalBallots(new(new(1996, 8, 4), Excluded: ["BR-SP"]));
        Assert.False(other.Matches(def, Scenario.Start));
        var future = new LocalBallots(new(new(2024, 8, 4)));
        Assert.False(future.Matches(def, Scenario.Start));
    }
}
