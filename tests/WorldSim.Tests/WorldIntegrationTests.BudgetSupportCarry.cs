using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("UGA")]
    [InlineData("POL")]
    public void BudgetSupportOffsetsRegularBenefitsOnlyOnceAndProtectsServiceContracts(string id)
    {
        var c = RegimeCountry(id);
        var prior = c.PublicAccounts!.Law with { BenefitShare = .05 };
        var current = prior with { Status = "Enacted", ProvisionalMonths = 0, BenefitShare = .08 };
        var support = new BudgetAccounts(250, 160, 90, 0, 0, 0, 0)
        {
            SupplementaryShare = .05,
            SupplementaryBenefitsShare = .025
        };
        var state = c with
        {
            Budget = JsonSerializer.Deserialize<BudgetAccounts>(JsonSerializer.Serialize(support)),
            EconomyReport = c.EconomyReport! with { Funding = new(0, 0, 0, .02) }
        };
        var rolled = BudgetProcess.AbsorbBenefits(state, prior, current);
        Assert.Equal(0, rolled.EconomyReport!.Funding!.TransferShare, 10);
        Assert.Equal(.04, rolled.Budget!.SupplementaryShare, 10);
        Assert.Equal(.015, rolled.Budget.SupplementaryBenefitsShare, 10);
        Assert.Equal(support.Transfers, rolled.Budget.Transfers);
        Assert.Equal(support.Balance, rolled.Budget.Balance);
        Assert.Same(rolled, BudgetProcess.AbsorbBenefits(rolled, current, current));
        var exhausted = BudgetProcess.AbsorbBenefits(state, prior, current with { BenefitShare = .14 });
        Assert.Equal(.025, exhausted.Budget!.SupplementaryShare, 10);
        Assert.Equal(0, exhausted.Budget.SupplementaryBenefitsShare, 10);
        var partial = BudgetProcess.AbsorbBenefits(state, prior, current with { BenefitShare = .06 });
        Assert.Equal(.01, partial.EconomyReport!.Funding!.TransferShare, 10);
        Assert.Same(state.Budget, partial.Budget);
        Assert.Same(state, BudgetProcess.AbsorbBenefits(state, prior, current with { ProvisionalMonths = 2 }));
        Assert.Same(state, BudgetProcess.AbsorbBenefits(state, prior, current with { Status = "Shutdown" }));
        Assert.Same(state, BudgetProcess.AbsorbBenefits(state, prior, current with { BenefitShare = .04 }));
        var noFloor = state with { EconomyReport = state.EconomyReport! with { Funding = null } };
        Assert.Equal(.025, BudgetProcess.AbsorbBenefits(noFloor, prior, current).Budget!.SupplementaryShare, 10);
        var legacy = noFloor with { Budget = support with { SupplementaryBenefitsShare = 0 } };
        Assert.Same(legacy, BudgetProcess.AbsorbBenefits(legacy, prior, current));
    }
}
