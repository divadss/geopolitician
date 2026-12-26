using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("ITA")]
    public void CaretakerMandateExpiresEvenWhenEarlyElectionsAreForbidden(string id)
    {
        var c = RegimeCountry(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var start = c.Politics!.AsOf;
        var parties = c.Politics.Parties.Where(p => p.Admitted).Take(2).ToArray();
        var seats = new Dictionary<string, int> { [parties[0].Id] = 63, [parties[1].Id] = 37 };
        var cabinet = new AssemblyState(start, seats, [], Caretaker: true, ConfidenceLostOn: start.AddDays(-7),
            Confidence: new([parties[0].Id], "Temporary reform mandate", start));
        var order = c.Institutions!.Government!;
        var charter = order.Charter! with { Articles = new(Dissolution: DissolutionRule.Fixed) };
        var initial = WithOrder(c with { NextElection = start.AddYears(2), Assembly = cabinet }, order with { Charter = charter });
        var expiry = start.AddDays(180);
        Assert.Equal(expiry, CaretakerMandate.Expires(cabinet));
        Assert.False(CaretakerMandate.CanVote(cabinet, start, "Executive powers"));
        Assert.True(CaretakerMandate.CanVote(cabinet, expiry.AddDays(-1), "Tax reform"));
        Assert.False(CaretakerMandate.CanVote(cabinet, expiry, "Tax reform"));
        var shortOfVotes = cabinet with { Confidence = new([parties[1].Id, parties[1].Id], "Temporary mandate", start) };
        Assert.False(CaretakerMandate.Supported(shortOfVotes, start));
        Assert.Null(CaretakerMandate.SeekConfidence(initial, cabinet, c.Politics, c.Politics.Parties, start, charter));
        var result = ClosePoliticalMonth(initial, definition, start.AddMonths(6));
        Assert.Null(result.Assembly!.Confidence);
        Assert.True(result.Assembly.Caretaker);
        Assert.Equal(initial.NextElection, result.NextElection);
        var pending = Assert.IsType<CabinetAppointment>(result.Assembly.Pending);
        Assert.Equal(parties[0].Id, pending.Nominee.PartyId);
        Assert.Null(result.ElectionCycle!.EarlyElectionCalledOn);
        var restored = AssemblyCalendar.Appoint(result, definition, pending.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.False(restored.Assembly!.Caretaker);
        Assert.Null(restored.Assembly.ConfidenceLostOn);
        Assert.Equal(initial.GovernmentTerm + 1, restored.GovernmentTerm);
        Assert.Equal(initial.NextElection, restored.NextElection);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IND")]
    public void InterestBalanceRequiresConcentratedPrivateAssetsAndWeakOversightAndCanRecover(string id)
    {
        var c = RegimeCountry(id);
        var economic = c.EconomyReport!;
        var companies = economic.Industries.Select(s => s with
        {
            Capital = 100,
            Concentration = .98,
            PublicShare = 0
        });
        var households = economic.Households with
        {
            Groups = [.. economic.Households.Groups.Select(g => g with
            { Savings = g.Fifth == 5 ? 1000 : 0, Income = g.Fifth == 5 ? 80 : 5, Debt = 0 })]
        };
        var report = economic with { Industries = [.. companies], Households = households };
        var law = c.Institutions!.Practice;
        OwnershipShares owners = new(1, 0, 0, 0);
        var rules = c.Institutions with
        {
            Practice = law with
            {
                Ownership = new(owners, owners),
                Axes = law.Axes with
                {
                    Competition = 12,
                    ExecutiveChecks = 4,
                    CivilLiberties = 8,
                    Economic = law.Axes.Economic with { BusinessEntry = 8 }
                }
            }
        };
        var politics = c.Politics! with { Power = c.Politics.Power with { Patronage = 95, Interests = null } };
        void AdvanceMonths(int months)
        {
            for (int i = 0; i < months; i++)
            {
                var interest = InterestPolitics.Close(report, rules, politics, false);
                politics = politics with { Power = politics.Power with { Interests = interest } };
            }
        }
        AdvanceMonths(1);
        Assert.False(politics.Power.Interests!.Oligarchic);
        AdvanceMonths(35);
        var peak = politics.Power.Interests!;
        Assert.Equal(1, peak.LiquidShare);
        Assert.True(peak.Oligarchic);
        var party = politics.Parties[0];
        var bill = new Bill("Payroll relief", politics.AsOf, null, 0, 0, "Proposed", 0);
        var favor = InterestPolitics.Influence(peak, party, bill);
        Assert.InRange(favor, .1, 6);
        Assert.Equal(-favor, InterestPolitics.Influence(peak, party, bill with { Direction = -1 }), 10);
        Assert.True(InterestPolitics.Influence(peak, party, bill with { Title = "Electoral safeguards" }) < 0);
        Assert.Equal(0, InterestPolitics.Influence(peak, party, bill with { Title = "Regional powers" }));
        rules = rules with
        {
            Practice = rules.Practice with
            {
                Axes = law.Axes with
                {
                    Competition = 96,
                    ExecutiveChecks = 98,
                    CivilLiberties = 96,
                    Economic = law.Axes.Economic with { BusinessEntry = 98 }
                }
            }
        };
        var scrutinized = InterestPolitics.Close(report, rules, politics, true);
        Assert.True(scrutinized.Capture < InterestPolitics.Close(report, rules, politics, false).Capture);
        AdvanceMonths(36);
        Assert.False(politics.Power.Interests!.Oligarchic);
        Assert.True(politics.Power.Interests.Capture < peak.Capture / 3);
        owners = new(0, 1, 0, 0);
        var fullPublic = rules with { Practice = rules.Practice with { Ownership = new(owners, owners) } };
        Assert.Equal(0, InterestPolitics.Close(report, fullPublic, null, false).Capture);
    }
}
