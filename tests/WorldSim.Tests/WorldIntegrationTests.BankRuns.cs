using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("POL")]
    public void OrdinaryDepositTurnoverDoesNotSignalARunUntilMaterialOrConstrained(string id)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        var bank = c.Banking!;
        var balance = bank.Balance with { Equity = 100, Loans = 10000, NonperformingLoans = 2205 };
        var normal = bank with { CapitalConstrained = false, LiquidityConstrained = false, Balance = balance };
        double Run(BankingState b) => EconomicFinance.Finance(c with { Banking = b }, c.EconomyReport!.Housing, 0, 0, 0, 1000).RunShare;
        Assert.Equal(0, Run(normal));
        Assert.True(Run(normal with { CapitalConstrained = true }) > 0);
        Assert.True(Run(normal with { Balance = balance with { NonperformingLoans = 2700 } }) > 0);
    }
}
