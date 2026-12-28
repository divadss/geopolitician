using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RussianRegionsDistinguishTheCapitalOblastAndPacificPort()
    {
        var regions = Scenario.Countries.Single(c => c.Id == "RUS").Regions.ToDictionary(r => r.Id);
        var city = regions["RU-MOS"];
        var oblast = regions["RU-MOW"];
        Assert.Equal("Moscow", city.Name);
        Assert.Equal("Moscow Oblast", oblast.Name);
        Assert.True(city.AreaKm2 < oblast.AreaKm2);
        Assert.Equal("Finance", RegionalProfile.Specialization(city.Id));
        Assert.True(city.MonthlyOutputMillions / city.Population > oblast.MonthlyOutputMillions / oblast.Population);
        Assert.True(city.Opening!.LaborForceShare > oblast.Opening!.LaborForceShare);
        Assert.Equal("RU-SAK", Scenario.CivilTransport!.Terminals.Single(t => t.Id == "korsakov-energy-terminal").RegionId);
        Assert.Contains(Scenario.EnergyLinks, l => l.FromRegionId == "RU-SAK");
        Assert.DoesNotContain(Scenario.EnergyLinks, l => l.FromRegionId == "RU-SA");
    }

    [Fact]
    public void RussianHarvestPowerAndServicesVaryByRegionAndCloseNationally()
    {
        var world = February.Value;
        var ids = Scenario.Countries.Single(c => c.Id == "RUS").Regions.Select(r => r.Id).ToHashSet();
        var crops = Scenario.FoodMarket!.Regions.Where(c => ids.Contains(c.RegionId)).ToDictionary(c => c.RegionId);
        var south = crops["RU-KDA"];
        var north = crops["RU-CHU"];
        Assert.True(south.HarvestMonth < north.HarvestMonth);
        Assert.True(south.AnnualHarvest / south.MonthlyDemand > north.AnnualHarvest / north.MonthlyDemand);
        var power = world.Power!.Countries["RUS"];
        Assert.Equal(power.Generation, power.Regions.Sum(r => r.Generation), 6);
        Assert.True(power.Regions.Count(r => r.Generation > 0) > 40);
        var transfers = world.Regions.Where(r => ids.Contains(r.Id)).Select(r => r.Accounts!.ServiceEqualization).ToArray();
        Assert.Contains(transfers, x => x > 0);
        Assert.Contains(transfers, x => x < 0);
        Assert.Equal(0, transfers.Sum(), 6);
        Assert.True(RegionalBalance.Isolation(Scenario.Countries.Single(c => c.Id == "RUS").Regions.Single(r => r.Id == "RU-CHU")) > .5);
    }

    [Fact]
    public void RussianResourceReceiptsFollowExtractionAndLiquidSavingsAreCountedOnce()
    {
        var power = February.Value.Power!;
        var book = power.Countries["RUS"];
        var levy = ResourceFinance.Assessment(power, book);
        Assert.True(levy > 0);
        var fuels = book.Fuels.Select((f, i) => i == 3 ? f : f with { Production = 0 }).ToArray();
        Assert.Equal(0, ResourceFinance.Assessment(power, book with { Fuels = fuels }));
        var law = February.Value.Countries.Single(c => c.Id == "RUS").PublicAccounts!.Law;
        Assert.Null(law.Reserve);
        Assert.Equal(0, ResourceFinance.Saving(law, new(2004, 1, 1), 22, 100));
        var voted = law with { Reserve = new(2002, .5, 0, .02) };
        var saving = ResourceFinance.Saving(voted, new(2002, 1, 1), 22, 100);
        Assert.Equal(10, saving);
        var credit = new SovereignCredit(.03, .04, 10, 0);
        var surplus = Economy.SettleBudget(100, 50, 0, 0, 100, 0, 0, credit, 0, saving);
        Assert.Equal(40, surplus.PrincipalRepaid);
        Assert.Equal(10, surplus.Cash);
        var reserve = ResourceFinance.Balance(0, saving, surplus, 0);
        Assert.Equal(surplus.Cash, reserve);
        var deficit = Economy.SettleBudget(50, 58, 0, 0, 60, surplus.Cash, 0, credit, 0, saving);
        Assert.Equal(2, ResourceFinance.Balance(reserve, saving, deficit, 0));
    }

    [Fact]
    public void RussianCensusBreakStaysInHistoryAndDoesNotCreateArrivals()
    {
        var country = Scenario.Countries.Single(c => c.Id == "RUS");
        Assert.Equal(1358944, country.Historical!.Single(t => t.Year == 2002).NetMigration);
        var live = AutonomousWorld.Open(Scenario);
        var market = new MigrationMarket(live, live.Migration!, new Dictionary<string, int>());
        var current = live.Countries.Single(c => c.Id == country.Id);
        var baseline = current.Historical!.Single(t => t.Year == 2000).NetMigration!.Value;
        Assert.Equal((int)Math.Round(baseline * Math.Pow(.94, 2)), market.NetTarget(current, 2002));
        Assert.Equal((int)Math.Round(baseline * Math.Pow(.94, 3)), market.NetTarget(current, 2003));
    }

    [Fact]
    public void RussianPensionNeedsLegislationAndEmploymentRespondsToLocalOrders()
    {
        var report = February.Value.Countries.Single(c => c.Id == "RUS").EconomyReport!;
        Assert.Equal(60, report.Labour.RetirementMen);
        Assert.Equal(55, report.Labour.RetirementWomen);
        Assert.Equal(57.5, report.Labour.RetirementAge);
        var law = February.Value.Countries.Single(c => c.Id == "RUS").PublicAccounts!.Law.Retirement!;
        Assert.Equal((60d, 55d), RetirementRules.Ages(law, new DateOnly(2028, 1, 1)));
        Assert.Equal("Mining", February.Value.Regions.Single(r => r.Id == "RU-KEM").Accounts!.DominantIndustry);
        var slump = report with { Industries = [.. report.Industries.Select(i => i with { Demand = 0 })] };
        Assert.True(RegionalBalance.EmployerShock("RU-KEM", slump) < 0);
        Assert.Equal(0, RegionalBalance.EmployerShock("RU-MOS", slump));
        Assert.True(RegionalBalance.RecoveryHiring("RUS", .88, 3, 0) > 0);
        Assert.Equal(0, RegionalBalance.RecoveryHiring("RUS", .88, 3, 1));
    }

    [Fact]
    public void RussianActingPresidentCanWinAFirstTermOrFaceAnActualChallenger()
    {
        var definition = PoliticalOpening.Prepare(Scenario.Countries.Single(c => c.Id == "RUS"), Scenario.Start);
        var current = February.Value.Countries.Single(c => c.Id == "RUS");
        Assert.Empty(definition.CompetitiveElections!.Presidency!.Ballots);
        Assert.True(current.ExecutiveCycle!.Officeholder.Acting);
        ExecutiveCycle Poll(double approval) => ExecutiveCalendar.Advance(current with { GovernmentSupport = approval },
            definition, new(2000, 3, 26)).ExecutiveCycle!;
        var result = Assert.IsType<ExecutiveTransition>(Poll(80).PendingTransition);
        Assert.Equal(current.ExecutiveCycle.Officeholder.Name, result.Winner!.Name);
        Assert.Equal("independent", result.Winner.PartyId);
        Assert.False(result.IncumbentReelected);
        var elected = ExecutiveCalendar.Advance(current with { ExecutiveCycle = Poll(80) }, definition,
            result.Inauguration).ExecutiveCycle!.Officeholder;
        Assert.False(elected.Acting);
        Assert.Equal(1, elected.ConsecutiveTerms);
        Assert.Equal(result.Winner.Name, elected.Name);
        var contested = Assert.IsType<ExecutiveRunoff>(Poll(10).Runoff);
        Assert.Equal(new DateOnly(2000, 4, 16), contested.Poll);
        Assert.Equal("independent", contested.First.PartyId);
        Assert.Equal("RU2", contested.Second.PartyId);
    }
}
