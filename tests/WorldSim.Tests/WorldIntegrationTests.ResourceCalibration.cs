using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState PoolMember(string id, double stock, double imports, double exports)
    {
        var member = February.Value.Countries.Single(c => c.Id == id);
        var report = member.EconomyReport!;
        var external = report.External with
        {
            ReservesUsd = stock,
            ImportsUsd = imports,
            ExportsUsd = exports,
            InvestmentInUsd = 0,
            InvestmentOutUsd = 0,
            IncomeUsd = 0,
            TransfersUsd = 0,
            InterventionUsd = 0,
            PortfolioUsd = imports - exports
        };
        return member with { EconomyReport = report with { External = external }, Progress = null };
    }

    [Fact]
    public void FirstCentralAfricanCloseChangesReservesOnlyByTheAttributedIntervention()
    {
        var members = Scenario.Countries.Where(c => c.CurrencyId == "XAF").Select(c => c.Id).ToHashSet();
        var area = February.Value.Countries.Where(c => members.Contains(c.Id)).ToList();
        Assert.Contains(area, c => c.EconomyReport!.External.InterventionUsd < 0);
        foreach (var member in area)
        {
            var a = member.EconomyReport!.External;
            Assert.Equal(EconomicHistory.Commerce(member.Id)!.Reserves!.Value, a.ReservesUsd + a.InterventionUsd, 8);
            Assert.False(a.FloatingAfterCrisis);
            Assert.Equal(0, a.BufferMonths);
        }
    }

    [Fact]
    public void SeasonalLiquidityDoesNotGenerateReceiptsOrPreventEmergencySales()
    {
        var country = PoolMember("UGA", 110, 100, 0);
        ExternalAccounts Settle(bool crisis, double integration) => EconomicFinance.External(country with
        {
            Budget = crisis ? new BudgetAccounts(0, 0, 0, 0, 0, 0, 0) { PaymentArrears = 1 } : null,
            Banking = null
        }, 1000, 0, 100, 0, 0, 0, 0, .02, .02, false, 1, integration: integration);
        var ordinary = Settle(false, 1);
        Assert.True(ordinary.BufferMonths > Settle(false, 0).BufferMonths);
        Assert.InRange(ordinary.ReservesUsd, 0, 110);
        Assert.True(Settle(true, 1).ReservesUsd < ordinary.ReservesUsd);
    }

    [Fact]
    public void SeasonalReserveTargetsUseAnnualExportCoverRatherThanTheHarvestMonth()
    {
        var c = February.Value.Countries.Single(x => x.Id == "UGA");
        var progress = c.Progress!;
        var review = progress.Review!;
        double Target(double exports, double integration = 1) =>
            EconomicFinance.External(c with
            {
                Progress = progress with
                {
                    Review = review with
                    {
                        Annual = review.Period with { Months = 12, Imports = 1200, Exports = exports }
                    }
                }
            }, 1000, 100, 100, 0, 0, 0, 0, .02, .02, false, 1, integration: integration).BufferMonths;
        Assert.Equal(Target(0), Target(600));
        Assert.True(Target(900) > Target(600));
        Assert.True(Target(1200) > Target(900));
        Assert.Equal(Target(1200), Target(2400));
        Assert.Equal(Target(0, 0), Target(1200, 0));
    }

    [Fact]
    public void TheCommonReservePoolSettlesOnceWithoutRepricingMemberCurrencies()
    {
        CountryState[] members = [PoolMember("CMR", 5, 60, 110), PoolMember("GAB", 25, 40, 0), PoolMember("SEN", 15, 70, 30)];
        var before = members.Select(c => c.EconomyReport!.External).ToArray();
        EconomicFinance.SettleReservePool(members, [0, 1]);
        var after = members.Select(c => c.EconomyReport!.External).ToArray();
        Assert.Equal(before[2], after[2]);
        var purchased = after.Sum(a => a.ReservesUsd) - before.Sum(a => a.ReservesUsd);
        Assert.InRange(purchased, .01, 110 * .05);
        Assert.Equal(.6 * purchased, after[0].ReservesUsd - before[0].ReservesUsd, 9);
        for (var i = 0; i < members.Length; i++)
        {
            Assert.Equal(before[i].ReservesUsd, after[i].ReservesUsd + after[i].InterventionUsd, 9);
            Assert.Equal(before[i].ExchangePressure, after[i].ExchangePressure);
            Assert.Equal(0, after[i].PortfolioUsd + after[i].CurrentUsd + after[i].InterventionUsd, 9);
        }
    }

    [Fact]
    public void CommonSalesUseAvailableClaimsAndCannotTurnAnImportShortfallIntoNewReserves()
    {
        CountryState[] members = [PoolMember("GAB", 360, 60, 0), PoolMember("CAF", 0, 40, 0)];
        EconomicFinance.SettleReservePool(members, [0, 1]);
        Assert.InRange(members[0].EconomyReport!.External.ReservesUsd, 200, 359.999);
        Assert.Equal(0, members[1].EconomyReport!.External.ReservesUsd);
        members[0] = PoolMember("GAB", 100, 60, 0);
        EconomicFinance.SettleReservePool(members, [0, 1]);
        Assert.Equal(100, members.Sum(m => m.EconomyReport!.External.ReservesUsd));
        members[0] = PoolMember("GAB", 0, 60, 120);
        EconomicFinance.SettleReservePool(members, [0]);
        Assert.Equal(0, members[0].EconomyReport!.External.ReservesUsd);
    }

    [Fact]
    public void ExporterSuppliersNeedCapitalAndInputsAndJobsCannotReplicateWells()
    {
        var emerging = ExporterProfile.For("KAZ")!;
        var mature = ExporterProfile.For("KWT")!;
        double Supplier(double investment = .22, double inputs = 1, double skills = 1, double output = 3200) =>
            DevelopmentModel.ExporterProductivity(emerging, 3000, output, investment, skills, inputs, 0);
        Assert.True(Supplier() > Supplier(.16));
        Assert.Equal(0, Supplier(.10));
        Assert.Equal(0, Supplier(inputs: 0));
        Assert.Equal(0, Supplier(skills: 0));
        Assert.Equal(0, Supplier(output: 9000));
        double Service(double growth, double output = 40000) =>
            DevelopmentModel.ExporterProductivity(mature, 40000, output, .3, 1, 1, growth);
        Assert.Equal(0, Service(-.03));
        Assert.Equal(0, Service(.01, 20000));
        Assert.True(Service(.03) < Service(.01));
        Assert.Equal(Service(.05), Service(1));
    }

    [Fact]
    public void ContractRecruitmentRespondsToRealJobsAndPowerBeforeBorderControls()
    {
        var exporter = ExporterProfile.For("QAT")!;
        int Demand(double employment = .97, double vacancies = .04, double power = 1, double stress = 0, int forecast = 100) =>
            MigrationMarket.ContractDemand(forecast, exporter, 100000, employment, vacancies, power, stress);
        Assert.True(Demand() > 100);
        Assert.Equal(Demand(vacancies: .05), Demand(vacancies: .50));
        Assert.Equal(100, Demand(vacancies: 0));
        Assert.Equal(100, Demand(employment: .80));
        Assert.Equal(0, Demand(power: .50));
        Assert.Equal(0, Demand(stress: 1));
        Assert.Equal(-100, Demand(forecast: -100));
        Assert.Equal(100, MigrationMarket.ContractDemand(100, ExporterProfile.For("KAZ")!, 100000, .97, .04, 1, 0));
    }
}
