using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void LiquidityCreditRequiresAnImportGapAndAnOpenWindow()
    {
        var month = new DateOnly(2025, 12, 1);
        var borrower = PoolMember("BOL", 200, 200, 100);
        Assert.Equal(0, ReserveFacility.Request(month.AddMonths(-1), borrower));
        Assert.Equal(0, ReserveFacility.Request(month.AddMonths(1), borrower));
        Assert.Equal(0, ReserveFacility.Request(month, PoolMember("BOL", 600, 200, 100)));
        Assert.Equal(0, ReserveFacility.Request(month, PoolMember("ZWE", 100, 200, 100)));
        Assert.Equal(400, ReserveFacility.Request(month, borrower));
        Assert.Equal(450, ReserveFacility.Request(month, PoolMember("BOL", 0, 200, 100)));
        Assert.Null(ReserveFacility.Settle(month, null, 400, true));
        Assert.Null(ReserveFacility.Settle(month, null, 0, false));
    }

    [Fact]
    public void CentralBankDepositIsPartOfNetBorrowingAndBypassesPrivateCurrencyDemand()
    {
        var borrower = PoolMember("BOL", 20, 200, 100);
        ExternalAccounts Close(double debt, double deposit) =>
            EconomicFinance.External(borrower, 1000, 100, 200, 0, 0, 0, 0, .02, .02, false, 1,
                developmentFinance: debt, integration: 1, calibratedMonth: new(2025, 12, 1), reserveDeposit: deposit);
        var privateFlows = Close(63, 0);
        var loan = Close(450, ReserveFacility.Deposit(450));
        Assert.Equal(387, loan.ReservesUsd - privateFlows.ReservesUsd, 8);
        Assert.Equal(privateFlows.ExchangePressure, loan.ExchangePressure, 8);
        Assert.Equal(privateFlows.PortfolioUsd, loan.PortfolioUsd, 8);
        Assert.Equal(20, loan.ReservesUsd + loan.InterventionUsd, 8);
        Assert.Equal(0, loan.CurrentUsd + loan.InterventionUsd + loan.PortfolioUsd + 450, 8);
    }

    [Fact]
    public void RegionalLoanIsDrawnOnceAndRepaidEvenAfterInterruption()
    {
        var month = new DateOnly(2025, 12, 1);
        var loan = ReserveFacility.Settle(month, null, 250, false)!;
        Assert.Equal(250, loan.OutstandingUsd);
        Assert.Equal(0, loan.GrantUsd);
        Assert.Equal(0, loan.InterestUsd);
        Assert.Null(ReserveFacility.Settle(month.AddMonths(1), null, 250, false));
        var paid = 0d;
        for (var i = 1; i <= 121; i++)
        {
            var previous = loan;
            loan = ReserveFacility.Settle(month.AddMonths(i), previous, 250, i == 25)!;
            Assert.Equal(0, loan.DisbursedUsd);
            Assert.Equal(i == 25 ? 0 : previous.OutstandingUsd * .019 / 12, loan.InterestUsd, 9);
            if (i <= 25) Assert.Equal(0, loan.PrincipalUsd);
            paid += loan.PrincipalUsd;
            Assert.Equal(250, paid + loan.OutstandingUsd, 8);
        }
        Assert.Equal(250, paid, 8);
        Assert.Null(ReserveFacility.Settle(month.AddMonths(122), loan, 0, false));
    }

    [Fact]
    public void WorldBooksRegionalCreditWithCounterpartiesAndNoConstructionGrant()
    {
        var state = February.Value;
        var borrower = state.Countries.Single(c => c.Id == "BOL");
        var report = borrower.EconomyReport!;
        var start = state with
        {
            Date = new(2025, 12, 31),
            Countries = state.Countries.Replace(borrower, borrower with
            {
                EconomyReport = report with { External = report.External with { ImportsUsd = 500, ReservesUsd = 10 } }
            })
        };
        var world = new WorldEngine(Scenario).Advance(start, true);
        var flows = world.Countries.Select(c => c.Progress!.Finance).ToArray();
        var programs = flows.SelectMany(f => f.Programs).ToArray();
        var loans = programs.Where(p => p.Organization == ReserveFacility.Lender).ToArray();
        Assert.NotEmpty(loans);
        Assert.InRange(loans.Sum(p => p.DisbursedUsd), .01, 450.000001);
        Assert.All(loans, p => Assert.Equal("BOL", p.Recipient));
        var recipient = world.Countries.Single(c => c.Id == "BOL");
        var fx = recipient.EconomyReport!.External;
        var finance = recipient.Progress!.Finance;
        Assert.Equal(10, fx.ReservesUsd + fx.InterventionUsd, 7);
        Assert.True(fx.ReservesUsd >= ReserveFacility.Deposit(loans.Sum(p => p.DisbursedUsd)) - 1e-8);
        Assert.Equal(0, fx.CurrentUsd + fx.InvestmentInUsd - fx.InvestmentOutUsd +
            fx.PortfolioUsd + fx.InterventionUsd + finance.NetBorrowingUsd, 7);
        Assert.Equal(programs.Where(p => p.Recipient == "BOL").Sum(p => p.OutstandingUsd), finance.LoanBalanceUsd, 7);
        Assert.Equal(0, finance.ProjectFundingUsd);
        Assert.Equal(0, flows.Sum(f => f.NetBorrowingUsd), 6);
    }

    [Fact]
    public void TradeFinanceRationsDiscretionaryOrdersAndExpandsOnlyWhenLiquid()
    {
        double Scale(double stock, double exports, double access = 1, double buffer = 6, double? output = null) =>
            EconomicFinance.FarmImportScale(exports, 1200, stock, access, .40, buffer, output);
        Assert.Equal(1, Scale(500, 1200, 0));
        Assert.Equal(1, EconomicFinance.FarmImportScale(10, 0, 100, 1, .40, 6, null));
        Assert.Equal(1, EconomicFinance.FarmImportScale(400, 1200, 50, 1, .20, 6, null));
        Assert.Equal(1, Scale(600, 1200, buffer: 12));
        Assert.True(Scale(600, 1200, output: .28) > Scale(600, 1200, output: .12));
        Assert.True(Scale(600, 1200) > Scale(600, 600));
        Assert.True(Scale(600, 600) > 1);
        Assert.True(Scale(100, 600) < 1);
        Assert.True(Scale(0, 0) > 0);
        Assert.Equal(Scale(600, 1200), Scale(6000, 12000));
    }

    [Fact]
    public void HiringDoesNotReplicateOilWellsAndNewProductionRestoresCapacity()
    {
        var share = ExporterProfile.For("KWT")!.MiningShare;
        double Factor(double production, double workforce) =>
            DevelopmentModel.OilLabourFactor(share, production, workforce);
        Assert.Equal(1, Factor(1, 1));
        Assert.Equal(1, Factor(0, 1));
        Assert.True(Factor(1, 3) < Factor(1, 2));
        Assert.True(Factor(1.5, 3) > Factor(1, 3));
        Assert.Equal(1, Factor(3, 3));
        Assert.Equal(1, DevelopmentModel.OilLabourFactor(0, 1, 3));
        Assert.True(Factor(0, 100) >= .5);
    }
}
