using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("SOM")]
    [InlineData("CZE")]
    public void ConstituentConferenceCanMeetWithoutGivingTheDelegatesExecutivePower(string id)
    {
        var source = Scenario.Countries.Single(d => d.Id == "SOM");
        var definition = source with { Id = id };
        var convention = definition.Assembly!;
        var date = convention.ConvenesOn!.Value;
        var state = RegimeCountry(source.Id) with { Id = id };
        var order = state.Institutions!.Government!;
        Assert.True(order.Suspended);
        Assert.True(convention.CanConstitute(state));
        Assert.False(ElectionCalendar.IsDue(state, definition, date.AddDays(-1)));
        Assert.True(ElectionCalendar.IsDue(state, definition, date));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ElectionCalendar.Advance(state, definition, date, events);
        Assert.Equal(245, next.Assembly!.Seats["delegates"]);
        Assert.True(next.Assembly.Constituent);
        Assert.Null(next.Assembly.Cabinet);
        Assert.Null(next.Assembly.Confidence);
        Assert.Null(next.Assembly.Pending);
        Assert.Same(state.NationalOffice, next.NationalOffice);
        Assert.Equal(state.GovernmentTerm, next.GovernmentTerm);
        Assert.Equal(DateOnly.MaxValue, next.NextElection);
        Assert.False(ElectionCalendar.IsDue(next, definition, date));
        Assert.Same(next, ElectionCalendar.Advance(next, definition, date, events));
        Assert.Single(events);
        foreach (var alternative in new[] { order with { RivalControl = 75 }, order with { Authority = RegimeState.Junta },
            order with { Authority = RegimeState.Occupation }, order with { LastConvention = date.AddDays(-1) } })
        {
            var blocked = WithOrder(state, alternative);
            Assert.False(convention.CanConstitute(blocked));
            Assert.False(ElectionCalendar.IsDue(blocked, definition, date));
            Assert.Same(blocked, ElectionCalendar.Advance(blocked, definition, date, events));
        }
    }
}
