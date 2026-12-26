using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("SOM")]
    [InlineData("ALT")]
    public void AppointedDelegatesCanConveneDuringFragmentationWithoutRestoringElections(string id)
    {
        var state = RegimeCountry("SOM") with { Id = id };
        var definition = Scenario.Countries.Single(d => d.Id == "SOM") with { Id = id };
        var date = definition.Assembly!.ConvenesOn!.Value;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var order = state.Institutions!.Government!;
        Assert.True(order.Suspended);
        Assert.False(ElectionCalendar.IsDue(state, definition, date.AddDays(-1)));
        Assert.Null(ElectionCalendar.Restore(state, definition, date.AddDays(-1), null).Assembly);
        Assert.True(ElectionCalendar.IsDue(state, definition, date));
        var convened = ElectionCalendar.Advance(state, definition, date, events);
        Assert.Equal(245, convened.Assembly!.Seats.Values.Sum());
        Assert.Null(convened.Assembly.Cabinet);
        Assert.Null(convened.ExecutiveCycle);
        Assert.Null(convened.ElectionCycle);
        Assert.Equal(DateOnly.MaxValue, convened.NextElection);
        Assert.Same(order, convened.Institutions!.Government);
        Assert.False(ElectionCalendar.IsDue(convened, definition, date));
        Assert.Same(convened, ElectionCalendar.Advance(convened, definition, date, events));
        Assert.Equal($"{date:yyyy-MM-dd}/legislature_convened/{id}", Assert.Single(events).Id);
        Assert.Equal(convened.Assembly, ElectionCalendar.Restore(state, definition, date, null).Assembly);

        foreach (var changed in new[]
        {
            order with { Authority = RegimeState.Junta },
            order with { Authority = RegimeState.Interim, LastRevolt = date.AddDays(-1) },
            order with { Authority = RegimeState.Interim, LastCoup = date.AddDays(-1) },
            order with { Charter = order.Charter! with { Fragmented = false } },
            order with { History = [new(date.AddDays(-1), "Intervention", order.Level, order.Form, RegimeState.Occupation)] }
        })
        {
            var replaced = state with { Institutions = state.Institutions with { Government = changed } };
            Assert.False(ElectionCalendar.IsDue(replaced, definition, date));
            Assert.Same(replaced, ElectionCalendar.Advance(replaced, definition, date));
            Assert.Null(ElectionCalendar.Restore(replaced, definition, date, null).Assembly);
        }
    }

    [Fact]
    public void RestoringAdministrationKeepsAConferenceUnderTheSameTransitionalCharter()
    {
        var state = RegimeCountry("SOM");
        var definition = Scenario.Countries.Single(d => d.Id == state.Id);
        var date = definition.Assembly!.ConvenesOn!.Value;
        var government = state.Institutions!.Government!;
        var quiet = WithOrder(state, government with { CalmMonths = 5, Protest = 0, RivalControl = 0 });
        var restored = ReviewOrder(quiet with { Society = state.Society! with { Administration = 50 } }, new());
        Assert.Equal(RegimeState.Interim, restored.Institutions!.Government!.Authority);
        Assert.True(ElectionCalendar.IsDue(restored, definition, date));
        var delegates = ElectionCalendar.Advance(restored, definition, date);
        Assert.Equal(245, delegates.Assembly!.Seats.Values.Sum());
        Assert.Null(delegates.Assembly.Cabinet);
        Assert.Null(delegates.ElectionCycle);
        Assert.Null(delegates.ExecutiveCycle);
    }

    [Fact]
    public void ConstitutionalProfilesSeparateTitlesVotingAndPower()
    {
        const string monarchies = "GBR ATG AUS BHS BRB BLZ CAN GRD JAM NZL PNG KNA LCA VCT SLB TUV " +
            "AND BEL DNK LIE LUX MCO NLD NOR ESP SWE VAT LSO SWZ MAR BHR BTN BRN KHM JPN JOR KWT MYS NPL OMN QAT SAU THA ARE TON";
        var world = February.Value;
        var crowns = world.Countries.Where(c => c.Institutions!.Government!.Monarchy).Select(c => c.Id);
        Assert.Equal((monarchies + " COK NIU").Split(' ').Order(StringComparer.Ordinal), crowns.Order(StringComparer.Ordinal));
        foreach (var c in world.Countries)
        {
            var order = c.Institutions!.Government!;
            var charter = Assert.IsType<ConstitutionalRules>(order.Charter);
            Assert.Equal(charter.System, order.System);
            Assert.Equal(charter.Crown != null, order.Monarchy);
            Assert.NotEqual("Constitutional monarchy", order.Level);
            // ImmutableArray equality compares backing arrays. Check every
            // persisted value, including the order of regions and lists.
            var json = JsonSerializer.Serialize(charter);
            var restored = Assert.IsType<ConstitutionalRules>(JsonSerializer.Deserialize<ConstitutionalRules>(json));
            Assert.Equal(json, JsonSerializer.Serialize(restored));
            Assert.Equal(charter.Procedure, restored.Procedure);
        }
        Assert.Equal(RegimeState.Collapse, RegimeCountry("SOM").Institutions!.Government!.Authority);
        var france = RegimeCountry("FRA");
        Assert.Equal(RegimeState.Dual, france.Institutions!.Government!.System);
        Assert.DoesNotContain(france.ExecutiveCycle!.Officeholder.PartyId!, france.Assembly!.Cabinet!);
        Assert.Equal(RegimeState.Parliamentary, RegimeCountry("AUT").Institutions!.Government!.System);
        Assert.Equal(RegimeState.Presidential, RegimeCountry("USA").Institutions!.Government!.System);
        Assert.Equal(ExecutiveModel.AssemblyPresident, RegimeCountry("ZAF").Institutions!.Government!.Charter!.Executive);
        Assert.Equal(ExecutiveModel.Directory, RegimeCountry("CHE").Institutions!.Government!.Charter!.Executive);
    }

    [Fact]
    public void ConstitutionalElectionsCanEstablishAPreviouslyAbsentLegislature()
    {
        var missing = February.Value.Countries.Where(c => c.Assembly == null).ToArray();
        Assert.Equal(8, missing.Length);
        foreach (var c in missing)
        {
            var order = c.Institutions!.Government! with
            {
                NewConstitution = true,
                Level = RegimeState.Electoral,
                Authority = RegimeState.Civil,
                System = RegimeState.Parliamentary,
                Form = "Republic",
                Charter = new(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 10)
            };
            var date = order.Reviewed.AddMonths(3);
            var active = c.Politics! with { Parties = [.. c.Politics.Parties.Select(p => p with { Admitted = true })] };
            var state = WithOrder(c, order) with { NextElection = date, Politics = active };
            var def = Scenario.Countries.Single(d => d.Id == c.Id);
            var result = ElectionCalendar.Advance(state, def, date);
            var assembly = Assert.IsType<AssemblyState>(result.Assembly);
            Assert.NotEmpty(assembly.Cabinet!);
            Assert.All(assembly.Cabinet!, p => Assert.True(assembly.Seats[p] > 0));
            Assert.True(PoliticalBallots.Occupied(assembly) > 0);
            Assert.True(result.NextElection > date);
            Assert.Same(result, ElectionCalendar.Restore(result, def, date, null));
        }
    }
}
