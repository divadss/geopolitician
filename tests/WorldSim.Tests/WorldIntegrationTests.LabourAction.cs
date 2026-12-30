using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("FRA")]
    public void LabourActionCountsInflationOnlyThroughRealWageGrowth(string id)
    {
        var country = RegimeCountry(id);
        var report = country.EconomyReport!;
        double Pressure(double inflation, double? realGrowth)
        {
            var state = country with
            {
                PublicAffairs = null,
                EconomyReport = report with { Inflation = inflation, AnnualWageGrowth = realGrowth }
            };
            return IndustrialRelations.Close(state, February.Value.Date, 0, true, 0, 42)
                .Single(b => b.Sector == "industry").Pressure;
        }

        var baseline = Pressure(0, 0);
        Assert.Equal(baseline, Pressure(.10, 0));
        Assert.Equal(baseline, Pressure(.10, null));
        Assert.True(Pressure(.10, -.05) > baseline);
        Assert.True(Pressure(.10, .05) < baseline);
    }

    [Fact]
    public void LabourActionScalesWithOrganizationAndReachAcrossTheWorkplace()
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government! with { StrikeMonths = 3, Organization = 85, Protest = 72 };
        var economy = c.EconomyReport!;
        var wage = WithOrder(c, g) with
        {
            EconomyReport = economy with { Livelihoods = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0) }
        };
        var informal = wage with
        {
            EconomyReport = wage.EconomyReport! with
            { Livelihoods = wage.EconomyReport.Livelihoods! with { InformalWorkers = economy.Labour.Workforce } }
        };
        var life = wage.Politics!;
        var unions = life.Power.Interests ?? new(0, 0, 0, 0, .6, .5, 0, 0);
        CountryState Organized(double fraction) => wage with
        {
            Politics = life with { Power = life.Power with { Interests = unions with { Labour = fraction } } }
        };
        Assert.True(LabourAction.LostHours(wage, g) > LabourAction.LostHours(informal, g));
        Assert.True(LabourAction.LostHours(Organized(.8), g) > LabourAction.LostHours(Organized(.1), g));
        Assert.True(RegimeCalendar.WorkCapacity(wage) < RegimeCalendar.WorkCapacity(informal));
        Assert.True(RegimeCalendar.WorkCapacity(informal) < 1);
        Assert.True(RegimeCalendar.WorkCapacity(WithOrder(wage, g with { StrikeMonths = 12 })) > RegimeCalendar.WorkCapacity(wage));
        Assert.InRange(RegimeCalendar.WorkCapacity(wage), .915, .999);
        Assert.Equal(1, RegimeCalendar.WorkCapacity(WithOrder(wage, g with { StrikeMonths = 0 })));
    }

    [Fact]
    public void LabourActionCannotRemainInForceJustBecauseProtestsContinue()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var duration = g with { StrikeMonths = 12 };
        var first = LabourAction.Probability(c, g with { StrikeMonths = 1 }, 95, 90, g.Reviewed);
        var prolonged = LabourAction.Probability(c, duration, 95, 90, g.Reviewed);
        Assert.InRange(first, .5, .96);
        Assert.InRange(prolonged, 0, .10);
        var calm = duration with { StrikeMonths = 0, LastStrikeEnd = g.Reviewed };
        var saved = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(calm))!;
        Assert.Equal(0, LabourAction.Probability(c, saved, 95, 90, g.Reviewed.AddMonths(1)));
        Assert.True(LabourAction.Probability(c, saved, 95, 90, g.Reviewed.AddMonths(2)) > 0);
    }
}
