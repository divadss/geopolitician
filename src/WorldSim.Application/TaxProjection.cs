using WorldSim.Simulation;

namespace WorldSim.Application;

public sealed record TaxEstimate(int Month, double Revenue, double Lower, double Upper, double RateEffect, double BaseEffect);

public static class TaxProjection
{
    public static IEnumerable<TaxEstimate> Calculate(double rate, double referenceRate)
    {
        const double referenceBase = 1000;
        var staticRevenue = referenceBase * rate * Economy.TaxCollection;
        var controlRevenue = referenceBase * referenceRate * Economy.TaxCollection;
        foreach (var month in new[] { 0, 1, 12, 36 })
        {
            var central = Estimate(Economy.IncomeElasticity, month);
            var lowElasticity = Estimate(1, month);
            var highElasticity = Estimate(2, month);
            yield return new(month, central, Math.Min(lowElasticity, highElasticity), Math.Max(lowElasticity, highElasticity),
                staticRevenue - controlRevenue, central - staticRevenue);
        }

        double Estimate(double elasticity, int month) => Economy.TaxAtMonth(referenceBase, referenceRate, rate,
            Economy.TaxCollection, elasticity, Economy.BaseAdjustment, month);
    }
}
