using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EconomicAuditTests
{
    private static readonly DateOnly Date = new(2000, 2, 1);
    private static readonly CountryState Country = new("A", 60, .2, 1, 0, 0, 0, 100, Date, 1,
        Budget: new(1, 1, 0, 0, 0, 0, 0));

    [Fact]
    public void PurchasingPowerTracksRealIncomePerResident()
    {
        Assert.Equal(1, RegionalEconomy.RealIncomeRatio(200, 100, 1, 1000, 2000), 10);
        Assert.Equal(1.05 / 1.10, RegionalEconomy.RealIncomeRatio(105, 100, 1.10, 1000, 1000), 10);
        Assert.True(RegionalEconomy.RealIncomeRatio(105, 100, 1, 1000, 1100) < 1);
        Assert.Equal(0, RegionalEconomy.RealIncomeRatio(105, 100, 1, 1000, 0));
    }

    [Fact]
    public void RelationsAreNotAnEmbargoAndASettlementReopensTalks()
    {
        var key = BilateralDiplomacy.Key("A", "B");
        var pair = new DisputeState("relations-A-B", "Regional relations", "A", "B", "", "", 10, 15, null, null, null, "", []);
        var state = new SecurityState([], [pair]);
        var rule = new EnergySanction("ban", "A", "B", Date, Date, Date.AddDays(1), Date.AddMonths(1), .5, "");
        var laws = new SecurityDefinition([], [], Sanctions: [rule]);
        bool Blocked(SecurityState value) => new CooperationClimate(laws, value, Date).Contains(key);
        Assert.False(Blocked(state with { Disputes = [] }));
        Assert.False(Blocked(state));
        Assert.True(Blocked(state with { Disputes = [pair with { Politics = new("tension", 60, 2, "", "", [], []) }] }));
        Assert.True(Blocked(state with { Disputes = [pair with { WarSince = Date }] }));
        Assert.False(Blocked(state with { Disputes = [pair with { WarSince = Date.AddDays(-1), PeaceOn = Date }] }));
        Assert.True(Blocked(state with { Sanctions = [new("ban", Date, Date)] }));
        Assert.False(Blocked(state with { Sanctions = [new("ban", Date, Date, EndedOn: Date)] }));
        var climate = new CooperationClimate(laws, state, Date);
        climate.Update("B", "A", climate.Score("B", "A", null).Shift(2));
        var after = climate.Apply(state)!;
        Assert.Equal(12, after.Disputes[0].AttitudeA);
        Assert.Equal(new BilateralScore(12, 17), after.DiplomaticRelations![key]);
    }

    [Theory]
    [InlineData(1.2, 106)]
    [InlineData(.8, 94)]
    public void ForeignPrincipalMovesWithTheQuoteWithoutBorrowing(double quote, double expected)
    {
        var country = Country with { ForeignPrincipal = new("USD", 30, 2, 1, 0) };
        var closed = EconomicFinance.Revalue(country, country, new("LOC", .02, 1), new("LOC", .02, quote), 0);
        Assert.Equal(expected, closed.Debt, 9);
        Assert.Equal(30, closed.ForeignPrincipal!.Principal, 9);
        Assert.Equal(expected - 100, closed.ForeignPrincipal.Revaluation, 9);
        Assert.Equal(country.Budget, closed.Budget);
        var treasury = EconomicFinance.Treasury(closed, new(0, 0, 0, 0, 0, 0), 100, 100, .5, .5, 0, 0);
        Assert.Equal(30 * quote, treasury.ForeignCurrency, 9);
        Assert.True(treasury.ForeignHeld >= treasury.ForeignCurrency);
        Assert.Equal(2 * quote, treasury.FundBalance, 9);
        Assert.Equal(expected, treasury.ShortBonds + treasury.MediumBonds + treasury.LongBonds, 9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void AnnualDebtBasisCountsOnlyOneSeasonalPeak(int months)
    {
        EconomicPoint Point(double output) => new(Date, 0, 0, 0, output, 0, 0, 0, 0, 0);
        var history = Enumerable.Repeat(Point(10), months - 1).ToImmutableArray();
        var annual = EconomicFinance.AnnualNominal(history, 10, 40);
        var t = EconomicFinance.Treasury(Country, new(0, 0, 0, 0, 0, 0), 40, 10, .5, .5, 0, 0, annual);
        Assert.Equal(150, t.AnnualNominal!.Value);
        Assert.Equal(100d / 150, t.DebtRatio, 9);
    }

    [Theory]
    [InlineData("BHR")]
    [InlineData("SAU")]
    public void SharedFieldIncomeChangesSurplusSavingWithoutASyntheticExport(string id)
    {
        var host = Country with { Id = id };
        ExternalAccounts Close(double receipts, double rights, double energy, bool union = false) =>
            EconomicFinance.External(host, 200, energy, 10, receipts, 0, 0, 0,
                null, .02, true, 1, commonCurrency: union, fieldIncomeUsd: rights);
        var ordinary = Close(12, 0, 10);
        var holder = Close(12, 12, 10);
        Assert.True(holder.ReservesUsd < ordinary.ReservesUsd);
        Assert.Equal(ordinary.ExportsUsd, holder.ExportsUsd);
        Assert.Equal(ordinary.ImportsUsd, holder.ImportsUsd);
        Assert.Equal(ordinary.InterventionUsd + ordinary.PortfolioUsd,
            holder.InterventionUsd + holder.PortfolioUsd, 9);
        var producerWithoutClaim = Close(-5, 0, 25);
        var producer = Close(-5, -5, 25);
        Assert.True(producer.ReservesUsd >= producerWithoutClaim.ReservesUsd);
        Assert.Equal(producerWithoutClaim.InterventionUsd + producerWithoutClaim.PortfolioUsd,
            producer.InterventionUsd + producer.PortfolioUsd, 9);
        Assert.Equal(Close(12, 0, 10, true), Close(12, 12, 10, true));
    }

    [Fact]
    public void PeggedRateGapIsSettledOnceThroughReservesAndPortfolioFlows()
    {
        ExternalAccounts Close(double spread, bool peg = true) => EconomicFinance.External(Country, 50, 0, 0, 0, 0, 0, 0,
            null, .01, peg, 1, pegPolicySpread: spread);
        var neutral = Close(0);
        var outflow = Close(-.04);
        var inflow = Close(.04);
        Assert.True(outflow.ReservesUsd < neutral.ReservesUsd && neutral.ReservesUsd < inflow.ReservesUsd);
        Assert.Equal(outflow.InterventionUsd, -inflow.InterventionUsd, 10);
        Assert.Equal(0, outflow.InterventionUsd + outflow.PortfolioUsd, 10);
        Assert.Equal(neutral.ReservesUsd, Close(-.04, false).ReservesUsd);
    }

    [Fact]
    public void FloatingAndFixedExchangeUseTheSameDecisionForReservesAndQuote()
    {
        ExternalAccounts Close(ExternalAccounts? prior) => EconomicFinance.External(Country, 50, 5, 0, 0, 0, 0, 0,
            null, .01, WorldEngine.PegApplies(0, prior), 1);
        var fixedRate = Close(null);
        var floating = Close(fixedRate with { FloatingAfterCrisis = true });
        Assert.Equal(fixedRate.InterventionUsd * .35 / .95, floating.InterventionUsd, 9);
        Assert.False(WorldEngine.PegApplies(-1, fixedRate));
    }

    [Fact]
    public void FirstCloseIncludesIndependentProductionAndTheSameLocalDebtBasis()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < Date) world = engine.Advance(world, true);
        var independent = 0;
        foreach (var (i, c) in world.Countries.Index())
        {
            if (c.EconomyReport is not { } report) continue;
            var basis = 11 * scenario.Countries[i].Regions.Sum(r => r.MonthlyOutputMillions) + report.History[^1].Nominal;
            Assert.Equal(1, report.Treasury.ObservedMonths);
            Assert.Equal(c.Debt / basis, report.Treasury.DebtRatio, 7);
            foreach (var branch in report.Industries)
            {
                Assert.InRange(branch.EntryRemainder, 0, 1);
                Assert.InRange(branch.ExitRemainder, 0, 1);
                if (branch.Small + branch.Medium + branch.Large > 0 || branch.ValueAdded <= 0) continue;
                Assert.Equal(branch.ValueAdded, branch.IndependentOutput);
                Assert.Equal(branch.Workers, branch.IndependentWorkers);
                independent++;
            }
        }
        Assert.True(independent > 0);
    }
}
