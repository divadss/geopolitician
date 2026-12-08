using WorldSim.Data;

namespace WorldSim.Tests;

public sealed class ReferenceTests
{
    [Theory]
    [InlineData("tax_response")]
    [InlineData("two_regions_15_days")]
    [InlineData("trust_and_reporting")]
    [InlineData("police_and_courts")]
    [InlineData("old_cases")]
    [InlineData("comparable_rates")]
    [InlineData("peaceful_assembly")]
    [InlineData("strike_balance")]
    [InlineData("independent_incident")]
    [InlineData("conditional_occurrence")]
    [InlineData("late_revision")]
    public void EvaluatesSuppliedReferenceFixture(string id)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "reference-scenarios.cs.json");
        var result = Assert.Single(ReferenceScenarioVerifier.Verify(path, id));
        Assert.Null(result.FirstDifference);
    }
}
