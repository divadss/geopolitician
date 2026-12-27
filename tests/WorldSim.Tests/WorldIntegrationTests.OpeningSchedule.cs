using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CAN", 2002, 5, 27)]
    [InlineData("GBR", 2002, 5, 2)]
    [InlineData("NPL", 2004, 5, 3)]
    [InlineData("FJI", 2004, 5, 8)]
    [InlineData("JPN", 2000, 10, 22)]
    [InlineData("DMA", 2000, 6, 12)]
    [InlineData("RUS", 2003, 12, 21)]
    [InlineData("KOR", 2000, 4, 13)]
    [InlineData("USA", 2000, 11, 7)]
    [InlineData("YEM", 2001, 4, 29)]
    public void AutonomousCalendarUsesTheTermInsteadOfLaterDissolutionsOrDelays(string id, int year, int month, int day)
    {
        var input = Scenario.Countries.Single(d => d.Id == id);
        var law = PoliticalOpening.Prepare(input, Scenario.Start).ElectionLaw!;
        Assert.Equal(new DateOnly(year, month, day), law.FirstElection);
        Assert.False(law.HasObservedFirstPoll);
        Assert.False(law.IsObservedPoll(law.PreviousElection, law.FirstElection));
        Assert.Equal(law.FirstElection, ElectionCalendar.ProjectRegularPoll(law, new(law.PreviousElection, law.TermYears), Scenario.Start));
    }

    [Fact]
    public void AutonomousCalendarNeverReadsTheYearOrMonthOfTheFirstRecordedVote()
    {
        var n = 0;
        var heads = 0;
        foreach (var country in Scenario.Countries)
        {
            var normal = PoliticalOpening.Prepare(country, Scenario.Start);
            var poisoned = PoliticalOpening.Prepare(country with
            {
                ElectionLaw = country.ElectionLaw is { } chamber ? chamber with { FirstElection = new(2077, 8, 16) } : null,
                ExecutiveElectionLaw = country.ExecutiveElectionLaw is { } head
                    ? head with { FirstElection = new(2077, 9, 15), FirstInauguration = head.FirstInauguration.AddYears(12) }
                    : null
            }, Scenario.Start);
            Assert.Equal(normal.ElectionLaw?.FirstElection, poisoned.ElectionLaw?.FirstElection);
            Assert.Equal(normal.ExecutiveElectionLaw?.FirstElection, poisoned.ExecutiveElectionLaw?.FirstElection);
            Assert.Equal(normal.ExecutiveElectionLaw?.FirstInauguration, poisoned.ExecutiveElectionLaw?.FirstInauguration);
            var repeated = PoliticalOpening.Prepare(normal, Scenario.Start);
            Assert.Equal(normal.ElectionLaw?.FirstElection, repeated.ElectionLaw?.FirstElection);
            Assert.Equal(normal.ExecutiveElectionLaw?.FirstElection, repeated.ExecutiveElectionLaw?.FirstElection);
            if (normal.ElectionLaw is { } parliament)
            {
                n++;
                Assert.True(parliament.FirstElection > Scenario.Start);
                Assert.InRange(parliament.FirstElection.Year, 2000, 2012);
            }
            if (normal.ExecutiveElectionLaw is not { } office) continue;
            heads++;
            Assert.True(office.FirstElection > Scenario.Start);
            Assert.InRange(office.FirstInauguration.DayNumber - office.FirstElection.DayNumber, 1, 365);
            var next = ExecutiveCalendar.ProjectElection(office, office.FirstElection, office.TermYears);
            Assert.True(next > office.FirstInauguration, country.Id);
        }
        Assert.True(n > 140);
        Assert.Equal(93, heads);
    }

    [Fact]
    public void AutonomousCalendarPreservesCallsAndSeparatesThemFromConstitutionalDeadlines()
    {
        CountryDefinition Country(string id) => PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        foreach (var (id, date) in new (string, DateOnly)[]
        {
            ("HRV", new(2000, 1, 3)), ("HTI", new(2000, 3, 19)), ("IRN", new(2000, 2, 18)),
            ("KGZ", new(2000, 2, 20)), ("TJK", new(2000, 2, 27)), ("SUR", new(2000, 5, 25))
        })
        {
            var chamber = Country(id).ElectionLaw!;
            Assert.True(chamber.IsObservedPoll(chamber.PreviousElection, date));
            Assert.Equal(date, chamber.FirstElection);
            Assert.True(chamber.Notice?.KnownBy <= Scenario.Start);
        }
        foreach (var id in new[] { "PER", "ECU", "VEN", "MEX", "USA" })
        {
            var country = Country(id);
            Assert.Equal(country.ElectionLaw!.FirstElection, country.ExecutiveElectionLaw!.FirstElection);
        }
        var belarus = Country("BLR");
        Assert.True(belarus.ExecutiveElectionLaw!.Estimated);
        Assert.Equal(2001, belarus.ExecutiveElectionLaw.FirstElection.Year);
        Assert.Equal(2000, belarus.ElectionLaw!.FirstElection.Year);
        var election = Country("GEO").ExecutiveElectionLaw!;
        Assert.Equal(new DateOnly(2000, 4, 9), election.FirstElection);
        Assert.Equal(new DateOnly(2005, 4, 10), ExecutiveCalendar.ProjectElection(election, election.FirstElection, election.TermYears));
        Assert.Equal(new DateOnly(2000, 2, 27), Country("SEN").ExecutiveElectionLaw!.FirstElection);
        Assert.Equal(new DateOnly(2000, 3, 26), Country("RUS").ExecutiveElectionLaw!.FirstElection);
    }

    [Fact]
    public void AutonomousCalendarIgnoresUnpublishedOrExpiredCallsAndBoundsTheLastWindow()
    {
        var input = Scenario.Countries.Single(d => d.Id == "CAN");
        var ordinary = PoliticalOpening.Prepare(input, Scenario.Start).ElectionLaw!;
        var notice = new OpeningPoll(Scenario.Start, Scenario.Start.AddMonths(3), "https://example.org/call");
        ElectionLaw Schedule(OpeningPoll plan) =>
            PoliticalOpening.Prepare(input with { ElectionLaw = input.ElectionLaw! with { Notice = plan } }, Scenario.Start).ElectionLaw!;
        Assert.Equal(notice.Vote, Schedule(notice).FirstElection);
        Assert.Equal(ordinary.FirstElection, Schedule(notice with { KnownBy = Scenario.Start.AddDays(1) }).FirstElection);
        Assert.Equal(ordinary.FirstElection, Schedule(notice with { Vote = Scenario.Start }).FirstElection);
        Assert.Equal(DateOnly.MaxValue, ElectionCalendar.FromExpiry(new(9997, 12, 29), 4, new(DayOfWeek.Sunday, 1)));
        Assert.Equal(new DateOnly(2024, 3, 3), ElectionCalendar.FromExpiry(new(2020, 2, 29), 4, new(DayOfWeek.Sunday, -3)));
    }
}
