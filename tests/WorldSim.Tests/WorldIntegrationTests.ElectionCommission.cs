using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ElectionCommissionNeedsCurrentEvidenceAndDoesNotInventAVoteForAnExcludedParty(string id)
    {
        var vote = CertifiedChamber(id);
        var house = vote.Assembly!;
        var life = vote.Politics!;
        var lists = life.Parties.Where(p => p.Admitted &&
            ElectionField.ReceivedVotes(house.Ballots!, p.Id)).Take(2).ToArray();
        var lead = lists[0].Id;
        var rival = lists[1].Id;
        var on = house.Election.AddYears(3);
        var poll = on.AddMonths(1);
        var order = vote.Institutions!.Government! with
        {
            Level = RegimeState.Restricted,
            LastFraud = house.Election.AddMonths(1),
            ElectoralBias = 16,
            Organization = 15,
            SuppressedParty = null,
            Vetting = null,
            Registration = null
        };
        var axes = vote.Institutions.Practice.Axes with
        { Competition = 12, ExecutiveChecks = 18, CivilLiberties = 24 };
        var chamber = house with
        {
            Cabinet = [lead],
            Pending = null,
            Seats = new Dictionary<string, int> { [lead] = 60, [rival] = 40 }
        };
        life = life with { Power = life.Power with { MediaControl = 83 } };
        var state = vote with { Politics = life, Assembly = chamber, NextElection = poll };
        string? Sponsor(RegimeState g, CountryState? country = null, PoliticalAxes? institutions = null) =>
            ElectionCommission.Sponsor(country ?? state, g, institutions ?? axes, on);
        Assert.Equal(lead, Sponsor(order));
        Assert.Null(Sponsor(order with { ElectoralBias = 7 }));
        Assert.Null(Sponsor(order with { LastFraud = house.Election.AddDays(-1) }));
        var disputed = new RegimeChange(house.Election.AddDays(10), "Disputed election",
            order.Level, order.Form, order.Authority);
        var later = order with { LastFraud = on.AddMonths(-1), History = [disputed] };
        Assert.Equal(lead, Sponsor(later));
        Assert.Null(Sponsor(later with { History = [] }));
        Assert.Null(Sponsor(later with { History = [disputed with { Date = house.Election.AddDays(-1) }] }));
        Assert.Null(Sponsor(later with { History = [disputed with { Date = house.Election.AddMonths(3) }] }));
        Assert.Null(Sponsor(later with { History = [disputed with { Reason = "Political opening" }] }));
        Assert.Null(Sponsor(order with { Authority = RegimeState.Junta }));
        Assert.Null(Sponsor(order, institutions: axes with { ExecutiveChecks = 25 }));
        Assert.Null(Sponsor(order, state with { Assembly = chamber with { Caretaker = true } }));
        Assert.Null(Sponsor(order, state with
        {
            Assembly = chamber with { Seats = new Dictionary<string, int> { [lead] = 50, [rival] = 50 } }
        }));
        Assert.Empty(ElectionCommission.Screen(life, order, lead, on, poll, _ => 1).Excluded);

        // Check the monthly calendar with an imminent, genuine poll. The
        // commission may decide to admit everyone but must review exactly
        // once, and lose the power to do so when checks are restored.
        var start = order with { Reviewed = on.AddMonths(-1) };
        var current = state with
        {
            Institutions = vote.Institutions with
            {
                Government = start,
                Practice = vote.Institutions.Practice with { Axes = axes }
            }
        };
        var scheduled = ReviewOrder(current, new(Army: false, Fighting: false));
        var gate = scheduled.Institutions!.Government!.Vetting;
        Assert.NotNull(gate);
        Assert.Equal(lead, gate.CommissionParty);
        Assert.Equal(on, gate.On);
        Assert.True(gate.Expires > poll);
        var recovered = current with
        {
            Institutions = current.Institutions with
            {
                Government = start with { Vetting = gate },
                Practice = current.Institutions.Practice with { Axes = axes with { ExecutiveChecks = 70 } }
            }
        };
        Assert.Null(ReviewOrder(recovered, new(Army: false, Fighting: false)).Institutions!.Government!.Vetting);

        var review = ElectionCommission.Screen(life, order, lead, on, poll, _ => 0);
        Assert.DoesNotContain(lead, review.Excluded);
        Assert.Contains(rival, review.Excluded);
        var pending = order with { Vetting = review };
        Assert.False(ElectionField.Permitted(pending, pending.Charter, rival, poll, out _));
        Assert.True(ElectionField.Permitted(pending, pending.Charter, lead, poll, out _));
        Assert.True(ElectionField.Permitted(pending with { ElectoralBias = 0 }, pending.Charter, rival, poll, out _));
        Assert.True(ElectionField.Permitted(pending, pending.Charter, rival, review.Expires, out _));
        Assert.False(ElectionField.AtPoll(life, pending, pending.Charter, poll).Parties.Single(p => p.Id == rival).Admitted);
        Assert.True(life.Parties.Single(p => p.Id == rival).Admitted);
        Assert.Null(ElectionCommission.Standing(state, pending));

        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        var elected = ElectionCalendar.Advance(WithOrder(state, pending), def, poll, seed: Scenario.EventSeed);
        Assert.Equal(poll, elected.Assembly!.Election);
        Assert.False(ElectionField.ReceivedVotes(elected.Assembly.Ballots!, rival));

        var ballot = new RegionalBallot("one", 1200, 1000, new Dictionary<string, long> { [lead] = 1000 }, null);
        var certified = state with
        {
            Assembly = chamber with { Election = poll, Ballots = [ballot], Seats = new Dictionary<string, int> { [lead] = 100 } },
            ElectionCycle = new(poll, 4),
            NextElection = poll.AddYears(4)
        };
        var after = order with { Registration = ElectionCommission.Standing(certified, pending) };
        Assert.NotNull(after.Registration);
        var restored = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(after))!;
        Assert.True(ElectionField.RetainsRegistration(certified, restored, rival, review.Expires));
        Assert.False(RegimeCalendar.ContestedMandate(certified, restored, review.Expires));
        Assert.False(ElectionField.RetainsRegistration(certified, restored with { SuppressedParty = rival }, rival, review.Expires));
        Assert.Null(ElectionCommission.Standing(certified with { ElectionCycle = null }, restored));
        Assert.Null(ElectionCommission.Standing(certified with
        {
            Assembly = certified.Assembly with { Election = poll.AddYears(4) },
            ElectionCycle = new(poll.AddYears(4), 4)
        }, restored));
    }
}
