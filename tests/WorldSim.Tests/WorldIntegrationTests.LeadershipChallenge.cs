using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(true, 10, "Security services", false)]
    [InlineData(false, 85, "Security services", false)]
    [InlineData(true, 85, "Security services", true)]
    [InlineData(true, 85, "Dissolved faction", false)]
    public void LeadershipChallengeRequiresAContinuingCrisisAndAnActiveMajority(bool crisis,
        int support, string bloc, bool replaced)
    {
        var date = new DateOnly(2000, 6, 1);
        var country = ChallengedLeadership(date, support, bloc, crisis);
        var definition = Scenario.Countries.Single(d => d.Id == country.Id);
        var after = ClosePoliticalMonth(country, definition, date);
        var power = after.Politics!.Power;
        var contest = Assert.IsType<SuccessionContest>(power.Contest);
        Assert.True(contest.Forced);
        Assert.Equal(replaced ? bloc : power.Pillar, contest.Winner);
        Assert.Equal(replaced, MilitaryIntervention.CoerciveSuccession(contest));
        Assert.Equal(replaced, after.Politics.History.Any(h => h.Date == date && h.Kind == "Succession"));
        if (replaced)
        {
            Assert.Equal(date, after.NationalOffice!.InOfficeSince);
        }
        else
        {
            Assert.Equal(country.NationalOffice, after.NationalOffice);
            Assert.Equal(country.Politics!.Power.Leader, power.Leader);
            Assert.Contains(after.Politics.History, h => h.Date == date && h.Kind == "Leadership challenge defeated");
        }
    }

    [Fact]
    public void LeadershipChallengeEndsAsOrdinarySuccessionWhenTheOfficeFallsVacant()
    {
        var date = new DateOnly(2000, 6, 1);
        var country = ChallengedLeadership(date, 85, "Security services", true, 85);
        var definition = Scenario.Countries.Single(d => d.Id == country.Id);
        var after = ClosePoliticalMonth(country, definition, date);
        Assert.Equal(date, after.NationalOffice!.InOfficeSince);
        var contest = Assert.IsType<SuccessionContest>(after.Politics!.Power.Contest);
        Assert.False(contest.Forced);
        Assert.False(MilitaryIntervention.CoerciveSuccession(contest));
    }

    [Fact]
    public void LeadershipChallengeCannotBeWonByANonexistentSecurityForce()
    {
        var date = new DateOnly(2000, 6, 1);
        var country = ChallengedLeadership(date, 85, "Security services", true) with { Safety = null };
        var definition = Scenario.Countries.Single(d => d.Id == country.Id);
        var after = ClosePoliticalMonth(country, definition, date);
        Assert.Equal(country.NationalOffice, after.NationalOffice);
        Assert.Equal(after.Politics!.Power.Pillar, after.Politics.Power.Contest!.Winner);
    }

    private static CountryState ChallengedLeadership(DateOnly date, int votes, string bloc, bool crisis, int age = 55)
    {
        var country = RegimeCountry("AFG");
        var life = country.Politics!;
        var power = life.Power with
        {
            Leader = life.Power.Leader with { Age = age, Health = 82 },
            Contest = new(life.Power.Pillar, bloc, votes, date.AddMonths(-3)) { Forced = true },
            CrisisMonths = 8
        };
        return country with
        {
            Politics = life with { Power = power },
            Assembly = crisis ? new(date.AddYears(-1), new Dictionary<string, int> { ["Ruling bloc"] = 1 },
                ConfidenceLostOn: date.AddMonths(-8)) : null
        };
    }
}
