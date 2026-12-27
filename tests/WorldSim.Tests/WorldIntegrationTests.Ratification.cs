using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(StateStructure.Unitary, StateStructure.Devolved, 1)]
    [InlineData(StateStructure.Devolved, StateStructure.Federal, 1)]
    [InlineData(StateStructure.Federal, StateStructure.Confederation, 1)]
    [InlineData(StateStructure.Confederation, StateStructure.Federal, -1)]
    [InlineData(StateStructure.Federal, StateStructure.Devolved, -1)]
    [InlineData(StateStructure.Devolved, StateStructure.Unitary, -1)]
    public void RatificationChangesOnlyTerritorialPowersAndRequiresAQualifiedVote(StateStructure from,
        StateStructure to, int direction)
    {
        var c = RegimeCountry("CZE");
        var law = c.Institutions!;
        var order = law.Government!;
        var now = order.Reviewed;
        var charter = order.Charter! with { Structure = from, Civic = new(MandatoryCharter: true, Quorum: .30) };
        var score = direction == 1 ? 93d : 7d;
        var life = c.Politics!;
        var bill = new Bill("Regional powers", now.AddMonths(-3), now, 80, 100, "In force", 1, Direction: direction);
        var popular = life with
        {
            Parties = [.. life.Parties.Select(p => p with { Program = p.Program with { Devolution = score } })],
            Regions = [.. life.Regions.Select(r => r with { Turnout = 85, LocalSupport = 89 })],
            Power = life.Power with { Legitimacy = 86 },
            Bills = [bill]
        };
        var initial = WithOrder(c with
        {
            GovernmentSupport = 89,
            Politics = popular,
            Assembly = c.Assembly! with { Caretaker = false },
            Institutions = law with
            {
                Practice = law.Practice with { Axes = law.Practice.Axes with { Decentralization = score } },
                Laws = law.Laws with { Axes = law.Laws.Axes with { Decentralization = score } }
            }
        }, order with { Charter = charter, Form = charter.Form, Cooldown = 18 });
        var defeated = ReviewOrder(initial with { Politics = popular with { Bills = [bill with { Yes = 66 }] } }, new());
        Assert.Equal(charter, defeated.Institutions!.Government!.Charter);
        var unconfirmed = ReviewOrder(initial with { Assembly = initial.Assembly! with { Provisional = true } }, new());
        Assert.Null(unconfirmed.Institutions!.Government!.LastRatification);
        var halted = ReviewOrder(initial with { ElectionCycle = new(bill.Proposed, 4, SuspendedOn: bill.Proposed) }, new());
        Assert.Null(halted.Institutions!.Government!.LastRatification);
        var passed = ReviewOrder(initial, new());
        var next = passed.Institutions!.Government!;
        var approval = Assert.IsType<CharterDecision>(next.LastRatification);
        Assert.True(approval.Passed);
        Assert.True(approval.Amendment);
        Assert.Equal(80, approval.Yes);
        Assert.True(approval.Turnout > .30);
        Assert.Equal(charter with { Structure = to }, next.Charter);
        Assert.Equal(order.Since, next.Since);
        Assert.Equal(initial.NextElection, passed.NextElection);
        Assert.Equal(initial.GovernmentTerm, passed.GovernmentTerm);
        Assert.True(direction * (passed.Institutions.Practice.Axes.Decentralization - score) > 0);
        Assert.Same(approval, ReviewOrder(passed, new()).Institutions!.Government!.LastRatification);
        Assert.Equal(approval, JsonSerializer.Deserialize<CharterDecision>(JsonSerializer.Serialize(approval)));
    }

    [Fact]
    public void RatificationWithoutDelegatesLetsVotersDecideEvenWhenTheDraftInitiallyTrails()
    {
        var c = RegimeCountry("CZE");
        var life = c.Politics!;
        var first = life.Regions[0] with { Eligible = 1000, Turnout = 80, LocalSupport = 75 };
        var other = life.Regions[1] with { Eligible = 1000, Turnout = 20, LocalSupport = 25 };
        var state = c with { Politics = life with { Regions = [first, other] }, GovernmentSupport = 50 };
        CharterDecision Count(CountryState s, double support) => CharterRatification.Count(s,
            StateStructure.Unitary, StateStructure.Unitary, null, false, support, life.AsOf, _ => .5);
        var disputed = state with { Assembly = state.Assembly! with { Provisional = true } };
        var suspended = state with { ElectionCycle = new(life.AsOf, 4, SuspendedOn: life.AsOf) };
        foreach (var sample in new[] { state with { Assembly = null }, disputed, suspended })
        {
            Assert.True(CharterRatification.RequiresElectorate(sample));
            var vote = Count(sample, 49);
            Assert.Equal(0, vote.Delegates);
            Assert.Equal(.5, vote.Turnout);
            Assert.Equal(52.45, vote.Support!.Value, 8);
            Assert.True(vote.Passed);
            var rejected = Count(sample, 45);
            Assert.False(rejected.Passed);
            Assert.Equal(.5, rejected.Turnout);
            var reverse = sample with
            {
                Politics = life with { Regions = [first with { Turnout = 20 }, other with { Turnout = 80 }] }
            };
            Assert.False(Count(reverse, 51).Passed);
        }
    }

    [Fact]
    public void RatificationRequiresEachMajorityAndTurnoutAndNeverCreatesVoters()
    {
        var c = RegimeCountry("CZE");
        var life = c.Politics!;
        var sample = life.Regions[0];
        var delegates = new AssemblyState(life.AsOf, new Dictionary<string, int> { ["delegates"] = 100 })
        { Constituent = true };
        var voters = ImmutableArray.Create(
            sample with { Id = "Large", Eligible = 10000, Turnout = 70, LocalSupport = 95 },
            sample with { Id = "Small", Eligible = 1000, Turnout = 70, LocalSupport = 5 },
            sample with { Id = "Empty", Eligible = 0, Turnout = 95, LocalSupport = 95 });
        var state = c with { Politics = life with { Regions = voters }, Assembly = delegates, GovernmentSupport = 50 };
        CharterDecision Vote(CivicRules rules, double support) => CharterRatification.Count(state, StateStructure.Federal,
            StateStructure.Federal, rules, false, support, life.AsOf, _ => .5);

        var federal = new CivicRules(MandatoryCharter: true, DoubleMajority: true, Quorum: .5);
        var tied = Vote(federal, 55);
        Assert.False(tied.Passed);
        Assert.Equal(1, tied.Assenting);
        Assert.Equal(2, tied.Regions);
        Assert.True(tied.Support > 50);
        Assert.Null(Vote(federal, 50).Support);
        Assert.True(Vote(federal with { HalfWeights = ["Small"] }, 55).Passed);
        Assert.True(Vote(federal with { VotingRegions = ["Large"] }, 55).Passed);
        Assert.False(Vote(federal with { Quorum = .7 }, 80).Passed);
        Assert.True(Vote(federal, 80).Passed);
        state = state with { Politics = life with { Regions = [] } };
        Assert.False(Vote(federal, 90).Passed);
        Assert.False(Vote(federal with { DoubleMajority = false }, 90).Passed);
    }

    [Fact]
    public void RatificationRespectsVestedGroupObjectionsInTheElectedChamber()
    {
        var c = RegimeCountry("CZE");
        var order = c.Institutions!.Government!;
        var life = c.Politics!;
        var majority = life.Parties[0];
        var minority = life.Parties[1];
        var sharing = new PowerSharingRules(Groups: [new("A", [majority.Id]), new("B", [minority.Id])], VitalInterest: true);
        var constitution = order.Charter! with { Sharing = sharing };
        var house = new AssemblyState(life.AsOf, new Dictionary<string, int>
        {
            [majority.Id] = 90,
            [minority.Id] = 10,
            ["vacant"] = 20
        });
        var test = WithOrder(c with
        {
            Assembly = house,
            Politics = life with
            {
                Parties =
            [
                majority with { Program = majority.Program with { Liberties = 100, Devolution = 100 } },
                minority with { Program = minority.Program with { Liberties = 0, Devolution = 0 } }
            ]
            }
        }, order with { Charter = constitution });
        var failed = CharterRatification.Count(test, StateStructure.Unitary, StateStructure.Devolved, null, false,
            55, life.AsOf, _ => .5);
        Assert.Equal(100, failed.Delegates);
        Assert.True(failed.Yes > 50);
        Assert.False(failed.Passed);
        Assert.Equal("B", failed.Objection);
        var passed = CharterRatification.Count(test, StateStructure.Unitary, StateStructure.Devolved, null, false,
            90, life.AsOf, _ => .5);
        Assert.True(passed.Passed);
        Assert.Null(passed.Objection);
    }

    [Fact]
    public void RatificationAndRedraftingRetainExistingCommunityAndNeutralityGuarantees()
    {
        foreach (var country in February.Value.Countries)
        {
            var order = country.Institutions!.Government!;
            var previous = order.Charter!;
            var rules = CharterDraft.Negotiate(country, order, country.Institutions.Practice.Axes, order.Monarchy, false, _ => .5);
            rules.Validate(country.Id);
            Assert.Equal(previous.Neutrality, rules.Neutrality);
            Assert.Equal(previous.Civic, rules.Civic);
            Assert.Equal(previous.Sharing?.Groups, rules.Sharing?.Groups);
            Assert.Equal(previous.Sharing?.VitalInterest, rules.Sharing?.VitalInterest);
        }
    }
}
