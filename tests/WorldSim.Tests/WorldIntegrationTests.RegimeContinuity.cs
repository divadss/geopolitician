using System.Numerics;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BRA", 2000)]
    [InlineData("GHA", 2251)]
    public void RegimeContinuityRollsAnnualChangesAndDoesNotRecycleIncumbency(string id, int year)
    {
        var date = new DateOnly(year, 12, 1);
        var order = RegimeCountry(id).Institutions!.Government! with
        {
            Reviewed = date,
            Since = date.AddMonths(-10),
            PriorYears = 16,
            PriorChanges = 1,
            Level = Restricted,
            Window = new(1u << 19, Restricted),
            Authority = Civil,
            Candidate = Electoral,
            CandidateMonths = 3,
            Offset = 0
        };
        var free = RegimeCountry("CZE").Institutions!.Practice.Axes;
        Assert.True(RegimeContinuity.Maturity(order, date) > .8);
        var changed = RegimeCalendar.Classify(order, free, date);
        Assert.Equal(Electoral, changed.Level);
        Assert.Equal(0, changed.PriorYears);
        Assert.Equal(0, RegimeContinuity.Maturity(changed, date));
        var review = date.AddMonths(1);
        Assert.Same(changed, RegimeContinuity.Advance(changed, id, date));
        var opening = RegimeContinuity.Advance(changed, id, review) with { Reviewed = review };
        Assert.Equal(new RegimeWindow(1u, Electoral), opening.Window);
        Assert.Equal(1, opening.PriorChanges);
        var reversal = RegimeContinuity.Advance(opening with { Level = Restricted }, id, review.AddYears(1));
        Assert.Equal(new RegimeWindow(3u, Restricted), reversal.Window);
        Assert.Equal(2, reversal.PriorChanges);
        var quiet = RegimeContinuity.Advance(opening, id, review.AddYears(1));
        Assert.Equal(new RegimeWindow(2u, Electoral), quiet.Window);
        Assert.True(RegimeContinuity.Contested(reversal, review) > RegimeContinuity.Contested(quiet, review));
        var aged = RegimeContinuity.Advance(opening, id, review.AddYears(19));
        Assert.Equal(new RegimeWindow(1u << 19, Electoral), aged.Window);
        var outlived = RegimeContinuity.Advance(opening, id, review.AddYears(20));
        Assert.Equal(new RegimeWindow(0u, Electoral), outlived.Window);
        Assert.Equal(0, outlived.PriorChanges);
        Assert.Equal(1, RegimeContinuity.Maturity(outlived, review.AddYears(30)));
        Assert.True(RegimeContinuity.Contested(quiet, review) > RegimeContinuity.Contested(outlived, review));
    }

    [Fact]
    public void RegimeContinuityNeverConvertsMissingYearsOrRenewedOfficesIntoPoliticalShocks()
    {
        var original = RegimeCountry("CZE").Institutions!.Government!;
        var dec = new DateOnly(2250, 12, 1);
        var order = original with
        {
            Reviewed = dec,
            Since = dec,
            PriorYears = 0,
            PriorChanges = 0,
            Level = Electoral,
            Window = new(0, Electoral)
        };
        var january = dec.AddMonths(1);
        var continued = RegimeContinuity.Advance(order, "CZE", january);
        Assert.Equal(0, continued.PriorChanges);
        var special = order with { Level = "International administration" };
        Assert.Equal(0, RegimeContinuity.Advance(special, "CZE", january).PriorChanges);
        var unknown = order with { Level = Restricted };
        Assert.Equal(0, RegimeContinuity.Advance(unknown, "CZE", january.AddYears(6)).PriorChanges);
        Assert.Equal(0, RegimeContinuity.Advance(unknown, "CZE", january.AddYears(1024)).PriorChanges);
        var old = order with { Window = null, PriorChanges = 3, PriorYears = 15 };
        var migrated = RegimeContinuity.Advance(old, "CZE", january);
        Assert.Equal(new RegimeWindow(0, Electoral), migrated.Window);
        Assert.Equal(0, migrated.PriorYears);
        Assert.Equal(0, migrated.PriorChanges);
        var (_, shifts, _) = RegimeLegacy.Before2000("CZE");
        Assert.NotEqual(0u, shifts);
        var historical = old with
        {
            Reviewed = Scenario.Start,
            Since = Scenario.Start,
            PriorChanges = BitOperations.PopCount(shifts),
            NewConstitution = false
        };
        Assert.Equal(shifts, RegimeContinuity.Advance(historical, "CZE", Scenario.Start.AddMonths(1)).Window?.Shifts);
        Assert.Equal(0u, RegimeContinuity.Advance(historical with { PriorChanges = 0 }, "CZE", Scenario.Start.AddMonths(1)).Window?.Shifts);
    }

    [Fact]
    public void RegimeContinuityPreservesCivilianControlAcrossReclassificationButNotMilitaryRule()
    {
        var date = new DateOnly(2114, 8, 1);
        var civilian = RegimeCountry("BRA").Institutions!.Government! with
        {
            Authority = Civil,
            LastCoup = date.AddYears(-4),
            CivilianSince = date.AddYears(-3),
            Since = date,
            Resilience = 52,
            SecurityLoyalty = 72,
            ArmyLoyalty = 72
        };
        var restored = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(civilian))!;
        Assert.Equal(civilian.Window, restored.Window);
        Assert.Equal(civilian.CivilianSince, RegimeContinuity.CivilianControl(restored, date));
        Assert.Null(RegimeContinuity.CivilianControl(civilian with { LastCoup = date }, date));
        Assert.Null(RegimeContinuity.CivilianControl(civilian with { Authority = Junta }, date));
        Assert.Null(RegimeContinuity.CivilianControl(civilian with { Authority = Interim }, date));
        Assert.Null(RegimeContinuity.CivilianControl(civilian with { Authority = Occupation }, date));
        Assert.True(MilitaryIntervention.Legacy(restored, date, 10) <
            MilitaryIntervention.Legacy(restored with { CivilianSince = null }, date, 10));
    }
}
