using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
