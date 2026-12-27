using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AutonomousCalendarAChangeOfParliamentarySlatesDoesNotElectTheOnlyUnchangedTicket()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var c = opening.Countries.Single(d => d.Id == "HRV");
        var def = engine.PlayableScenario.Countries.Single(d => d.Id == c.Id);
        var elected = ElectionCalendar.Advance(c, def, c.NextElection, seed: Scenario.EventSeed);
        var survey = def.PoliticalBaseline!.Landscape!.Presidency!;
        var on = elected.ExecutiveCycle!.NextElection;
        Assert.Null(elected.Politics);
        Assert.True(survey.AsOf < elected.Assembly!.Election && elected.Assembly.Election < on);
        Assert.Single(survey.Support.Keys, id => elected.Assembly.Seats.GetValueOrDefault(id) > 0);
        var result = ExecutiveCampaigns.Nominees(def, elected, on, survey).ToArray();
        Assert.Equal(survey.Support.Count, result.Length);
        Assert.All(result, t => Assert.InRange(
            Math.Abs(t.Weight / 1000d - 100 * survey.Support[t.PartyId] / survey.Support.Values.Sum()), 0, .00051));
        var vote = ExecutiveCalendar.Advance(elected, def, on);
        Assert.NotNull(vote.ExecutiveCycle!.Runoff);
        Assert.Null(vote.ExecutiveCycle.PendingTransition);
    }

    [Theory]
    [InlineData("FIN")]
    [InlineData("HRV")]
    public void AutonomousCalendarComparablePollUsesCurrentVotesWithoutConvertingSeatsIntoVotes(string id)
    {
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        var c = RegimeCountry(id) with { Politics = null };
        var scheduled = def.ExecutiveElectionLaw!.FirstElection;
        var source = def.PoliticalBaseline!.Landscape!.Presidency!;
        var tickets = source.Support.Keys.Take(2).ToArray();
        var survey = source with
        {
            Support = new Dictionary<string, double> { [tickets[0]] = 40, [tickets[1]] = 40 },
            RegisteredOnly = true
        };
        var opposingSeats = new Dictionary<string, int> { [tickets[0]] = 1, [tickets[1]] = 9 };
        var votes = new Dictionary<string, long> { [tickets[0]] = 75, [tickets[1]] = 25 };
        var election = scheduled.AddDays(-1);
        var assembly = new AssemblyState(election, opposingSeats, Ballots: [new("region", 100, 100, votes)]);
        int Weight(AssemblyState chamber) => ExecutiveCampaigns.Nominees(def, c with { Assembly = chamber }, scheduled, survey)
            .Single(candidate => candidate.PartyId == tickets[0]).Weight;
        var prior = Math.Exp(-(scheduled.DayNumber - survey.AsOf.DayNumber) / 180d);
        Assert.Equal((int)Math.Round(1000 * (50 * prior + 75 * (1 - prior))), Weight(assembly));
        var unmatched = assembly with { Ballots = null, Seats = new Dictionary<string, int> { [tickets[0]] = 10 } };
        Assert.Equal(50000, Weight(unmatched));
    }
}
