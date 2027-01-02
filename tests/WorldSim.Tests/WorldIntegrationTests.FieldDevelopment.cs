using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CaspianAppraisalIsFiniteAndPrecedesOffshoreProduction()
    {
        FieldDevelopment Field(int year, double effort = 1) =>
            FieldDevelopment.For("KAZ", 0, new(year, 1, 1), 35, effort);
        Assert.Equal(default, Field(2004));
        Assert.Equal(0, Field(2007, 0).Deposit);
        Assert.InRange(Field(2007, .4).Deposit, 1, Field(2007).Deposit - 1);
        Assert.Equal(49000, Enumerable.Range(2000, 40).Sum(y => 12 * Field(y).Deposit), 7);
        Assert.Equal(0, Field(2016).Capacity);
        Assert.True(Field(2017).Capacity > 0);
        Assert.Equal(0, Field(2017, 0).Capacity);
        Assert.Equal(0, Field(2018).Deposit);
        Assert.Equal(0, Field(2020).Capacity);
        Assert.True(Field(2020).Decline > 0);
        Assert.Equal(default, FieldDevelopment.For("KAZ", 1, new(2017, 1, 1), 35, 1));
    }

    [Fact]
    public void BolivianGasReconcilesUndergroundAndSurfaceAccountsInTheWorld()
    {
        var world = new WorldEngine(Scenario).Create();
        PowerSystem Settle(bool reference, DateOnly month)
        {
            var scenario = Scenario with { ReferenceExperiment = reference };
            var market = new PowerMarket(scenario);
            return market.Close(world, month, scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
                null, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
        }

        var free = Settle(false, Scenario.Start);
        var historical = Settle(true, Scenario.Start);
        var fuel = historical.Countries["BOL"].Fuels[1];
        var start = Scenario.EnergyOrigins["BOL"].GasReserves!.Value;
        Assert.True(fuel.Discovery > free.Countries["BOL"].Fuels[1].Discovery);
        foreach (var book in new[] { fuel, free.Countries["BOL"].Fuels[1], February.Value.Power!.Countries["BOL"].Fuels[1] })
        {
            Assert.Equal(start + book.Discovery, book.Deposit + book.Production, 8);
            Assert.Equal(book.Opening + book.Production + book.Imports, book.Used + book.Closing + book.Exports, 8);
        }

        // Two independent basins, with identical funding and prices between modes.
        var month = new DateOnly(2017, 1, 1);
        var active = Settle(false, month);
        var recorded = Settle(true, month);
        Assert.True(recorded.Countries["KAZ"].Fuels[0].Discovery > active.Countries["KAZ"].Fuels[0].Discovery);
        Assert.True(recorded.Countries["KWT"].Fuels[0].Capacity < active.Countries["KWT"].Fuels[0].Capacity);
        Assert.True(recorded.Countries["BRA"].Fuels[1].Demand > active.Countries["BRA"].Fuels[1].Demand);
        Assert.Equal(active.Countries["KAZ"].Fuels[1].Discovery, recorded.Countries["KAZ"].Fuels[1].Discovery);

        var mature = FieldDevelopment.For("BOL", 1, new(2016, 1, 1), 2.6, 1);
        Assert.Equal(0, mature.Deposit);
        Assert.Equal(0, mature.Capacity);
        Assert.True(mature.Decline > 0);
    }

    [Fact]
    public void FarmOrdersRequireBothExportReceiptsAndLiquidity()
    {
        double Orders(double exports = 1100, double imports = 1200, double stock = 400, double links = 1) =>
            EconomicFinance.FarmOrders(exports, imports, stock, .2, links);
        Assert.Equal(0, Orders(0));
        Assert.Equal(0, Orders(imports: 0));
        Assert.Equal(0, Orders(stock: 100));
        Assert.Equal(0, Orders(links: 0));
        Assert.True(Orders(800) > 0);
        Assert.True(Orders() > Orders(800));
        Assert.True(Orders() > Orders(stock: 200));
        Assert.Equal(Orders(), Orders(5000, stock: 5000));
    }

    [Fact]
    public void RepeatedContractIntakesCannotBypassJobAndEnergyLimits()
    {
        var host = ExporterProfile.For("KWT")!;
        int Demand(double rounds, double vacancies = .02, double power = 1) =>
            MigrationMarket.ContractDemand(0, host, 100000, .98, vacancies, power, 0, rounds);
        Assert.True(Demand(4) > Demand(1));
        Assert.Equal(0, Demand(4, 0));
        Assert.Equal(0, Demand(4, power: .5));
        Assert.Equal(Demand(4, .04), Demand(4, 1));
    }

    [Theory]
    [InlineData("KWT")]
    [InlineData("BHR")]
    public void ContractPayChangesOnlyForAdditionalPositionsAndReversesOnReturn(string id)
    {
        var host = February.Value.Countries.Single(c => c.Id == id);
        var profile = ExporterProfile.For(id)!;
        (long WorkforceChange, long PensionBase, long ContractJobs) Basis(long arrivals, long departures)
        {
            var migration = new MigrationState(new(2014, 1, 1),
                [new RegionalMigration("test", arrivals, departures, 0, 0)], []);
            return WorldEngine.LabourBases(host.Development, 100000, 12000, 0, migration, "test");
        }

        var opening = Basis(0, 0);
        Assert.Equal(0, opening.ContractJobs);
        var hired = Basis(12000, 2000);
        var additional = hired.WorkforceChange - opening.WorkforceChange;
        Assert.Equal((long)Math.Round(10000 * profile.ContractShare), additional);
        Assert.Equal(additional, hired.ContractJobs);
        Assert.Equal(opening.PensionBase, hired.PensionBase);
        Assert.Equal(hired, Basis(10000, 0));
        Assert.Equal(opening, Basis(12000, 12000));
        Assert.Equal(opening, Basis(0, 12000));
        Assert.Equal(Basis(100000, 0), Basis(200000, 0));
        Assert.Equal(0, WorldEngine.LabourBases(null, 100000, 10000, 0, null, null).ContractJobs);

        var prior = host with { EconomyReport = null };
        Assert.Equal(1, ResidentWorkforce.ContractPay(prior, 0, 5000));
        Assert.Equal(1, ResidentWorkforce.ContractPay(prior, additional, 0));
        Assert.Equal(profile.ContractWage, ResidentWorkforce.ContractPay(prior, additional, 5000), 10);
        Assert.Equal(50000 - additional + additional * profile.ContractWage,
            50000 * ResidentWorkforce.ContractPay(prior, additional, 50000), 7);
        var report = host.EconomyReport!;
        var residents = new ResidentLabour(100, 100, 0, 90, 100, 5, 15, 50, 120, 1, 1);
        var labour = report.Labour with { Residents = residents };
        var jobless = host with { EconomyReport = report with { Labour = labour } };
        Assert.Equal(115 + 85 * profile.ContractWage, 200 * ResidentWorkforce.ContractPay(jobless, 100, 200), 8);
    }

    [Fact]
    public void ReturningWorkersReverseParticipationWithoutChangingResidentsOrPensions()
    {
        var development = February.Value.Countries.Single(c => c.Id == "KWT").Development!;
        (long WorkforceChange, long PensionBase) Basis(long arrivals, long departures)
        {
            var migration = new MigrationState(new(2014, 1, 1),
                [new RegionalMigration("KW-KU", arrivals, departures, 0, 0)], []);
            return WorldEngine.PopulationBases(development, 100000, 12000, 0, migration, "KW-KU");
        }
        var original = Basis(0, 0);
        var withPermits = Basis(10000, 0);
        Assert.Equal(original.WorkforceChange + (long)Math.Round(10000 * ExporterProfile.For("KWT")!.ContractShare), withPermits.WorkforceChange);
        Assert.Equal(withPermits, Basis(18000, 8000));
        Assert.Equal(original.PensionBase, withPermits.PensionBase);
        Assert.Equal(original, Basis(10000, 10000));
        Assert.Equal(original, Basis(0, 10000));
        Assert.Equal(Basis(100000, 0), Basis(200000, 0));
    }

    [Theory]
    [InlineData(2009, 261.98 * 1.56)]
    [InlineData(2021, 677.44 * 1.42)]
    public void ExceptionalDrawingRightsSettleOnceAndRemainInsideTheReserveStock(int year, double credit)
    {
        var country = PoolMember("ZWE", 100, 100, 100);
        var old = country.EconomyReport!;
        // Past price growth alone does not close the official window after stabilisation.
        var stable = new FinancialCrisis(0, 0, 0, 1, 0, false, 0, 0, 0, 10000, 0);
        var crisis = stable with { Hyperinflation = true, MonthlyInflation = .6 };
        Assert.Equal(1, EconomicFinance.OfficialWindow(stable, .8, false));
        Assert.True(EconomicFinance.OfficialWindow(crisis, .8, false) < 1);
        ExternalAccounts Close(int month, ExternalAccounts? previous = null, bool collapse = true, bool reference = true) =>
            EconomicFinance.External(country with
            {
                EconomyReport = old with { Crisis = collapse ? crisis : null, External = previous ?? old.External }
            }, 500, 100, 100, 0, 0, 0, 0, .02, .02, false, 1, integration: 1,
                calibratedMonth: reference ? new(year, month, 1) : null, settlementMonth: new(year, month, 1));
        var regular = Close(7);
        Assert.Equal(0, regular.DrawingRightsUsd);
        Assert.Equal(0, Close(8, collapse: false).DrawingRightsUsd);
        Assert.Equal(0, Close(8, reference: false).DrawingRightsUsd);
        var allocation = Close(8);
        Assert.Equal(credit, allocation.DrawingRightsUsd, 8);
        Assert.Equal(regular.ReservesUsd + credit, allocation.ReservesUsd, 8);
        Assert.Equal(regular.PortfolioUsd + credit, allocation.PortfolioUsd, 8);
        Assert.Equal(regular.ExchangePressure, allocation.ExchangePressure);
        var next = Close(9, allocation);
        Assert.InRange(Close(9, allocation, reference: false).DrawingRightsUsd, 0, credit - 1);
        Assert.InRange(next.DrawingRightsUsd, 0, credit - 1);
        Assert.True(next.DrawingRightsUsd <= next.ReservesUsd);
        Assert.Equal(allocation.ReservesUsd, next.ReservesUsd + next.InterventionUsd, 8);
        Assert.Equal(0, next.PortfolioUsd + next.InterventionUsd, 8);
    }

    [Fact]
    public void PrivateDollarsRemainOutsideOfficialReservesAfterCurrencyCollapse()
    {
        var country = PoolMember("ZWE", 100, 100, 140);
        var old = country.EconomyReport!;
        var crisis = new FinancialCrisis(0, .8, .6, 2, .5, true, 0, 0, 0, 10000, 0);
        ExternalAccounts Close(FinancialCrisis? shock) => EconomicFinance.External(country with
        {
            EconomyReport = old with { Crisis = shock }
        }, 500, 140, 100, 0, 0, 0, 0, .02, .02, false, 1, integration: 1);
        var before = Close(null);
        var after = Close(crisis);
        Assert.InRange(EconomicFinance.OfficialWindow(crisis, .8, false), .03, .04);
        Assert.True(after.BufferMonths < before.BufferMonths);
        Assert.True(after.ReservesUsd < before.ReservesUsd);
        Assert.True(after.PortfolioUsd < before.PortfolioUsd);
        Assert.Equal(100, after.ReservesUsd + after.InterventionUsd, 9);
        Assert.Equal(0, 40 + after.PortfolioUsd + after.InterventionUsd, 9);
    }

    [Fact]
    public void SalesAgainstGasExportShortfallsRequireADeficitAndCannotOverdrawReserves()
    {
        var country = PoolMember("BOL", 100, 100, 10);
        ExternalAccounts Close(int year, double exports = 10, bool shared = false) =>
            EconomicFinance.External(country, 500, exports, 100, 0, 0, 0, 0, .02, .02, false, 1,
                integration: 1, commonCurrency: shared, calibratedMonth: new(year, 1, 1));
        var sale = Close(2020);
        Assert.True(sale.InterventionUsd > Close(2012).InterventionUsd);
        Assert.InRange(sale.ReservesUsd, 0, 99.99);
        Assert.Equal(100, sale.ReservesUsd + sale.InterventionUsd, 9);
        Assert.Equal(90, sale.PortfolioUsd + sale.InterventionUsd, 9);
        Assert.True(Close(2020, 150).InterventionUsd <= 0);
        Assert.Equal(0, Close(2020, shared: true).InterventionUsd);
    }
}
