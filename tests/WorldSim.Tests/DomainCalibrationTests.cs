using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class DomainCalibrationTests
{
    [Fact]
    public void ExternalGrantsMustBeFundedWithoutSpendingTheStabilizationFund()
    {
        var budget = new BudgetAccounts(9, 2, 1, 0, 0, 0, 10) { StabilizationFund = 7 };
        var fractional = budget with { Cash = 1, StabilizationFund = .1 };
        Assert.Equal(.1, fractional.PayGrant(fractional.GrantCapacity).Cash);
        Assert.Equal(.1, WorldEngine.TransferBalance(fractional, -fractional.GrantCapacity));
        var paid = budget.PayGrant(2).PayGrant(1);
        Assert.Equal(0, paid.GrantCapacity);
        Assert.Equal(7, paid.Cash);
        Assert.Equal(3, paid.ExternalGrantsPaid);
        Assert.Equal(budget.Balance - 3, paid.Balance);
        Assert.Equal(budget.Transfers, paid.Transfers);
        Assert.Throws<ArgumentOutOfRangeException>(() => paid.PayGrant(.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => paid.PayGrant(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => paid.PayGrant(double.NaN));
    }

    [Fact]
    public void TheJanuaryCheckpointStillUsesDecemberParameters()
    {
        var changed = CalibrationParameters.Default with { CoupRisk = 1.5 };
        var start = new DateOnly(2000, 1, 1);
        CalibrationParameters From2001(DateOnly date) => date.Year >= 2001 ? changed : CalibrationParameters.Default;
        Assert.Same(CalibrationParameters.Default, CalibrationParameters.AtClose(From2001, start.AddYears(1), start));
        Assert.Same(changed, CalibrationParameters.AtClose(From2001, start.AddYears(1).AddDays(1), start));
        Assert.Same(changed, CalibrationParameters.AtClose(_ => changed, start, start));
    }

    [Fact]
    public void SimulationParameterBoundsMatchDefaultsAndRoundTripIndividually()
    {
        var registry = CalibrationParameters.Registry;
        var defaults = JsonSerializer.SerializeToElement(CalibrationParameters.Default);
        Assert.Equal(defaults.EnumerateObject().Count(), registry.Count);
        foreach (var (key, range) in registry)
        {
            Assert.Equal(range.Initial, defaults.GetProperty(key).GetDouble());
            Assert.InRange(range.Initial, range.Minimum, range.Maximum);
            string Input(double value) => JsonSerializer.Serialize(new Dictionary<string, double> { [key] = value });
            foreach (var value in new[] { range.Minimum, range.Maximum })
            {
                var parsed = CalibrationParameters.Read(Input(value));
                Assert.Equal(value, JsonSerializer.SerializeToElement(parsed).GetProperty(key).GetDouble());
            }
            Assert.Throws<InvalidDataException>(() => CalibrationParameters.Read(Input(range.Maximum + 1)));
        }
        Assert.Equal(CalibrationParameters.Default, CalibrationParameters.Read("{}"));
        Assert.Throws<InvalidDataException>(() => CalibrationParameters.Read("""{"CoupRisk":1,"CoupRisk":1}"""));
    }
}
