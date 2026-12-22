using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AutonomousWorldSeparatesReferenceDataFromTheFirstMonthlyClose()
    {
        var scenario = Scenario;
        var clean = AutonomousWorld.Open(scenario);
        Assert.Null(clean.Shock);
        Assert.Empty(clean.SeasonalHarvestShortfalls ?? []);
        Assert.Empty(clean.InstitutionalReforms ?? []);
        Assert.All(clean.Security!.Disputes, d => Assert.Null(d.OpeningPeaceReviewOn));
        Assert.All(clean.Security.TradeCases ?? [], c => Assert.True(c.AvailableOn <= scenario.Start));
        Assert.All(clean.Countries, c => Assert.All(c.Historical ?? [], y => Assert.True(y.Year <= scenario.Start.Year)));
        Assert.NotNull(AutonomousWorld.Open(scenario with { ReferenceExperiment = true }).Shock);

        var noisy = scenario with
        {
            Countries = [.. clean.Countries.Select(c => c with
            {
                Historical = [.. c.Historical ?? [], new(2001, .09, .09, 4, 100000000)]
            })],
            Shock = new("AAA", scenario.Start.AddDays(1), scenario.Start.AddMonths(3), 1)
        };
        var engine = new WorldEngine(noisy);
        var world = engine.Create();
        while (world.Date.Month == 1) world = engine.Advance(world, true);
        var expected = February.Value;
        Assert.Equal(expected.EnergyFlows.ToArray(), world.EnergyFlows.ToArray());
        Assert.Equal(JsonSerializer.Serialize(expected.Security!.VitalBalances), JsonSerializer.Serialize(world.Security!.VitalBalances));
        Assert.Equal(JsonSerializer.Serialize(expected.Countries.Select(c => c.Development?.Observation)),
            JsonSerializer.Serialize(world.Countries.Select(c => c.Development?.Observation)));
    }

    [Fact]
    public void AutonomousTreatiesLimitCoverageAndBasingEvenAfterReload()
    {
        var date = new DateOnly(2037, 1, 1);
        var pact = new DefensePact("alliance", "Alliance", date, false, ["AAA", "BBB"], 80, [])
        { Providers = ["BBB"], Recipients = ["AAA"] };
        Assert.True(pact.Owes("BBB", "AAA"));
        Assert.False(pact.Owes("AAA", "BBB"));
        Assert.False((pact with { Members = ["AAA"] }).Owes("BBB", "AAA"));
        Assert.False((pact with { DissolvedOn = date }).Owes("BBB", "AAA"));
        var baseRights = new StationAgreement("AAA", "BBB", "r", date, date.AddYears(1), "Agreement", null, 70, 0)
        { Air = false, Capacity = 120 };
        var copy = JsonSerializer.Deserialize<StationAgreement>(JsonSerializer.Serialize(baseRights))!;
        Assert.True(copy.Allows(MilitaryBranch.Land, date, 120));
        Assert.False(copy.Allows(MilitaryBranch.Air, date));
        Assert.False(copy.Allows(MilitaryBranch.Land, date, 121));
        Assert.False(copy.Allows(MilitaryBranch.Navy, copy.Until));
        Assert.False((copy with { Ended = date }).Allows(MilitaryBranch.Land, date));
    }

    [Fact]
    public void AutonomousLawsRequireConsentAndMoneyAtTheVote()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CHN");
        var date = new DateOnly(2041, 5, 1);
        var state = country.Institutions! with
        {
            Government = null,
            Statutes = new(ChildLimit: 1, Proposal: "Family limits", Introduced: date.AddMonths(-6))
        };
        var power = country.Politics!.Power with { Stability = 80, Legitimacy = 80, Approval = 80 };
        Statutes Decide(string id, double cash) => Legislation.Review(country with
        {
            Id = id,
            Assembly = null,
            GovernmentSupport = 80,
            Budget = new(100, 0, 0, 0, 0, 0, cash)
        }, state, power, date, 0, _ => { }).Statutes!;
        Assert.Equal(2, Decide("AAA", 1).ChildLimit);
        Assert.Equal(Decide("AAA", 1), Decide("CHN", 1));
        Assert.Equal(1, Decide("CHN", 0).ChildLimit);
        Assert.Equal(1, Legislation.Current(JsonSerializer.Deserialize<InstitutionState>(JsonSerializer.Serialize(state))).ChildLimit);
        Assert.Equal(1, DevelopmentPlanning.BirthWeight("r", 1, .8, 0));
        Assert.True(DevelopmentPlanning.BirthWeight("r", 1, .8) < DevelopmentPlanning.BirthWeight("r", 2, .8));
    }

    [Fact]
    public void AutonomousSettlementDatesFollowActualNegotiations()
    {
        var path = StatusPath.All.First(p => p.Split);
        var first = path.Live(2030, null, 75, 60, 35, .1, 5);
        var later = path.Live(2080, null, 75, 60, 35, .1, 5);
        Assert.Equal(first.FirstYear + 50, later.FirstYear);
        Assert.True(first.Center > path.Live(2030, null, 10, 20, 75, 0, 5).Center);
        var war = first.Step(12, new(2030, 1, 1), ["r"], null, 0, 5, true, true);
        Assert.Equal("Suspended", war.Stage);
        Assert.Equal(0, war.Years);
    }
}
