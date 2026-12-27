using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(false, RegimeState.Collapse)]
    [InlineData(true, RegimeState.Interim)]
    public void RestoringAdministrationKeepsAConferenceUnderTheSameTransitionalCharter(bool consent, string authority)
    {
        var state = RegimeCountry("SOM");
        var definition = Scenario.Countries.Single(d => d.Id == state.Id);
        var date = definition.Assembly!.ConvenesOn!.Value;
        var government = state.Institutions!.Government!;
        var on = government.Reviewed.AddMonths(1);
        var quiet = WithOrder(state, government with { CalmMonths = 5, Protest = 0, RivalControl = 0 }) with
        {
            Society = state.Society! with { Administration = 50 }
        };
        // Select the councils' recorded vote independently of the resulting
        // authority. The archived delegate conference is a separate mandate.
        var reviewed = Enumerable.Range(1, 10000)
            .Where(s => RandomEventCalendar.Sample(s, on, "constitution/regional conference", state.Id) < .04)
            .Select(s => ReviewOrder(quiet, new(Army: false), s))
            .First(c => c.Institutions!.Government!.History.Any(e => e.Date == on && e.CouncilVote?.Passed == consent));
        Assert.Equal(authority, reviewed.Institutions!.Government!.Authority);
        Assert.Equal(government.Charter, reviewed.Institutions.Government.Charter);
        Assert.True(ElectionCalendar.IsDue(reviewed, definition, date));
        var delegates = ElectionCalendar.Advance(reviewed, definition, date);
        Assert.Equal(245, delegates.Assembly!.Seats.Values.Sum());
        Assert.True(delegates.Assembly.Constituent);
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
            // ImmutableArray compares storage identity. Verify every serialized
            // field and the ordering of regional and community lists after reload.
            var stored = JsonSerializer.Serialize(charter);
            var reloaded = Assert.IsType<ConstitutionalRules>(JsonSerializer.Deserialize<ConstitutionalRules>(stored));
            reloaded.Validate(c.Id);
            Assert.Equal(stored, JsonSerializer.Serialize(reloaded));
            Assert.Equal(charter.Procedure, reloaded.Procedure);
            Assert.Equal(charter.Form, reloaded.Form);
            Assert.Equal(charter.Succession, reloaded.Succession);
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
        Assert.Equal(9, missing.Length);
        Assert.Contains(missing, c => c.Id == "CIV" && c.Institutions!.Government!.Suspended);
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
            var occupied = PoliticalBallots.Occupied(assembly);
            Assert.True(occupied > 0);
            Assert.All(assembly.Ballots!, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
            Assert.True(assembly.Ballots!.Sum(b => b.Turnout) > 0);
            if (assembly.Caretaker)
            {
                Assert.Empty(assembly.Cabinet!);
                Assert.Equal(date, assembly.ConfidenceLostOn);
                Assert.True(assembly.Pending!.Caretaker);
                Assert.True(assembly.Pending.Date > date && assembly.Pending.Date < result.NextElection);
            }
            else
            {
                Assert.NotEmpty(assembly.Cabinet!);
                Assert.All(assembly.Cabinet!, p => Assert.True(assembly.Seats[p] > 0));
                var supporters = assembly.Cabinet!.Concat(assembly.Confidence?.Parties ?? []).Distinct(StringComparer.Ordinal);
                Assert.True(supporters.Sum(p => assembly.Seats[p]) > occupied / 2);
            }
            Assert.True(result.NextElection > date);
            Assert.Same(result, ElectionCalendar.Restore(result, def, date, null));
        }
    }
}
