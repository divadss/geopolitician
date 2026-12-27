using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("SOM")]
    [InlineData("CZE")]
    public void ProvisionalAssemblyIsConvenedByAgreementAndReplacedOnlyAfterARatifiedCharter(string id)
    {
        var definition = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == "SOM"), Scenario.Start)
            with
        { Id = id };
        Assert.Null(definition.Assembly);
        var source = RegimeCountry("SOM");
        var government = source.Institutions!.Government! with
        {
            Authority = RegimeState.Interim,
            Level = RegimeState.Restricted,
            CalmMonths = 7,
            Cooldown = 0,
            EmergencyMonths = 10,
            RivalControl = 0,
            Organization = 85,
            Resilience = 85,
            Protest = 0
        };
        var current = WithOrder(source, government) with
        {
            Id = id,
            GovernmentSupport = 90,
            Society = source.Society! with { Administration = 65 }
        };
        var date = government.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 200).First(i =>
            RandomEventCalendar.Sample(i, date, "constitution/convention", id) < .20);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        CountryState Month(CountryState state, bool fighting = false) => RegimeCalendar.Review(definition, state,
            new(Army: false, Fighting: fighting), state.Institutions!.Government!.Reviewed.AddMonths(1), seed, events);
        Assert.Null(Month(current, true).Assembly);
        Assert.Null(Month(current with { Society = current.Society with { Administration = 10 } }).Assembly);
        Assert.Null(Month(WithOrder(current, government with { RivalControl = 90 })).Assembly);
        Assert.Null(Month(WithOrder(current, government with { EmergencyMonths = 3 })).Assembly);
        events.Clear();
        var meeting = Month(current);
        var assembly = Assert.IsType<AssemblyState>(meeting.Assembly);
        Assert.True(assembly.Constituent);
        Assert.Equal(date, assembly.Election);
        Assert.Equal(CharterDraft.Delegates(current.Politics!), assembly.Seats["delegates"]);
        Assert.Null(assembly.Cabinet);
        Assert.Null(assembly.Pending);
        Assert.Null(meeting.ElectionCycle);
        Assert.Null(meeting.ExecutiveCycle);
        Assert.Equal(DateOnly.MaxValue, meeting.NextElection);
        Assert.Equal(current.GovernmentTerm, meeting.GovernmentTerm);
        Assert.Same(current.NationalOffice, meeting.NationalOffice);
        Assert.Null(meeting.Institutions!.Government!.LastRatification);
        Assert.Same(meeting, RegimeCalendar.Review(definition, meeting, new(), date, seed, events));
        var stored = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(assembly));
        var drafting = Month(Month(meeting with { Assembly = stored }));
        Assert.True(drafting.Assembly!.Constituent);
        Assert.Null(drafting.Institutions!.Government!.LastRatification);
        var interrupted = Month(drafting, true);
        Assert.True(interrupted.Assembly!.Constituent);
        Assert.Null(interrupted.Institutions!.Government!.LastRatification);
        Assert.Null(Month(interrupted).Institutions!.Government!.LastRatification);
        var decision = Month(drafting);
        var result = decision.Institutions!.Government!;
        var ballot = Assert.IsType<CharterDecision>(result.LastRatification);
        Assert.Equal(date.AddMonths(3), ballot.Date);
        Assert.Equal(assembly.Seats["delegates"], ballot.Delegates);
        Assert.InRange(ballot.Yes, 0, ballot.Delegates);
        Assert.Single(events, e => e.Type == "legislature_convened");
        if (!ballot.Passed)
        {
            Assert.True(decision.Assembly!.Constituent);
            Assert.Equal(DateOnly.MaxValue, decision.NextElection);
            Assert.True(result.Cooldown > 0);
        }
        else
        {
            Assert.Null(decision.Assembly);
            if (result.Level != RegimeState.Closed)
            {
                Assert.Equal(ballot.Date.AddMonths(6), decision.NextElection);
                Assert.NotNull(result.Elections);
            }
        }
    }

    [Fact]
    public void ProvisionalAssemblyRequiresAnElectorateAndCannotSetTheNextParliamentSize()
    {
        var state = RegimeCountry("SOM");
        var life = state.Politics!;
        var institutions = state.Institutions!;
        Assert.Equal(0, CharterDraft.Delegates(life with { Regions = [] }));
        var first = CharterDraft.Elections(state, institutions.Government!.Charter!,
            institutions.Practice.Axes, _ => .5);
        var conference = new AssemblyState(life.AsOf, new Dictionary<string, int> { ["delegates"] = 789 })
        { Constituent = true };
        var later = CharterDraft.Elections(state with { Assembly = conference },
            institutions.Government.Charter!, institutions.Practice.Axes, _ => .5);
        Assert.Equal(first.Ballot.Seats, later.Ballot.Seats);
        Assert.NotEqual(789, later.Ballot.Seats);
    }
}
