using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("SOM")]
    [InlineData("THA")]
    public void CouncilAgreementRequiresBothRegionalAndPopulationMajorities(string id)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var life = c.Politics!;
        var bloc = life.Regions[0] with { LocalSupport = 75, Authority = 80 };
        var first = bloc with { Id = "A", Eligible = 620 };
        var second = bloc with { Id = "B", Eligible = 210 };
        var third = bloc with { Id = "C", Eligible = 170 };
        var empty = bloc with { Id = "D", Eligible = 0 };
        c = c with { Politics = life with { Regions = [first, second, third, empty] } };
        LocalGovernment Council(string region) => new(region, LocalRule.Council, "Local council",
            order.Since, 1, .7, 0);
        var all = ImmutableArray.Create(Council("A"), Council("B"), Council("C"), Council("D"));
        CouncilAgreement Ballot(ImmutableArray<LocalGovernment> seats, string yes) =>
            Assert.IsType<CouncilAgreement>(RegionalAuthority.Reassemble(c, order, seats,
                key => yes.Contains(key[^1]) ? 0 : .999));
        var smaller = Ballot(all, "BCD");
        Assert.Equal(new CouncilAgreement(3, 2, 1000, 380), smaller);
        Assert.False(smaller.Passed);
        var largest = Ballot(all, "AD");
        Assert.Equal(620, largest.Represented);
        Assert.False(largest.Passed);
        var consensus = Ballot(all, "AB");
        Assert.True(consensus.Passed);
        Assert.Equal(830, consensus.Represented);
        Assert.False(new CouncilAgreement(3, 2, 1000, 500).Passed);
        Assert.False(new CouncilAgreement(4, 2, 1000, 800).Passed);
        foreach (var unavailable in new[]
        {
            all[0] with { Rule = LocalRule.Rival },
            all[0] with { Rule = LocalRule.Foreign },
            all[0] with { Capacity = .24 },
            all[0] with { Control = .5 }
        })
            Assert.Equal(smaller, Ballot(all.SetItem(0, unavailable), "ABC"));
        Assert.Null(RegionalAuthority.Reassemble(c with { Politics = life with { Regions = [empty] } },
            order, all, _ => 0));
        Assert.Null(RegionalAuthority.Reassemble(c, order, [], _ => 0));
        c = c with { Politics = life with { Regions = [third, first, second] } };
        Assert.Equal(consensus, Ballot(all, "AB"));
    }

    [Theory]
    [InlineData("SOM")]
    [InlineData("CZE")]
    public void CouncilAgreementRecordsRejectionAndRatificationWithoutCallingAnElection(string id)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government! with
        {
            Authority = Collapse,
            Level = Closed,
            CalmMonths = 5,
            EmergencyMonths = 15,
            NewConstitution = true,
            Elections = null,
            Cooldown = 0,
            RivalControl = 0,
            Protest = 0,
            StrikeMonths = 0,
            LastStrikeEnd = c.Institutions.Government!.Reviewed
        };
        var day = g.Reviewed.AddMonths(1);
        var life = c.Politics!;
        var region = life.Regions[0] with { Authority = 70, LocalSupport = 60 };
        var state = WithOrder(c, g) with
        {
            Politics = life with
            {
                Regions = [region with { Id = "A", Eligible = 650 }, region with { Id = "B", Eligible = 350 }]
            },
            Society = c.Society! with { Administration = 68 },
            NextElection = DateOnly.MaxValue,
            ElectionCycle = null,
            ExecutiveCycle = null
        };
        int Seed(DateOnly date, bool approval) => Enumerable.Range(1, 10000).First(seed =>
        {
            double Draw(string key) => RandomEventCalendar.Sample(seed, date, "constitution/" + key, id);
            return Draw("regional conference") < .09 && (approval
                ? Draw("local assent/A") < .25 && Draw("local assent/B") < .25
                : Draw("local assent/A") > .9);
        });
        var yes = Seed(day, true);
        var lost = ReviewOrder(state, new(Army: false), Seed(day, false));
        var fragmented = lost.Institutions!.Government!;
        Assert.Equal(Collapse, fragmented.Authority);
        var rejection = Assert.Single(fragmented.History, e => e.CouncilVote != null);
        Assert.False(rejection.CouncilVote!.Passed);
        var again = ReviewOrder(lost, new(Army: false), Seed(day.AddMonths(1), true));
        Assert.Equal(Collapse, again.Institutions!.Government!.Authority);
        Assert.Single(again.Institutions.Government.History, e => e.CouncilVote != null);

        var restored = ReviewOrder(state, new(Army: false), yes);
        var authority = restored.Institutions!.Government!;
        Assert.Equal(Interim, authority.Authority);
        Assert.Equal(Closed, authority.Level);
        Assert.True(authority.Suspended);
        Assert.Equal(DateOnly.MaxValue, restored.NextElection);
        Assert.Null(restored.ElectionCycle);
        var agreement = Assert.Single(authority.History, e => e.CouncilVote != null);
        Assert.True(agreement.CouncilVote!.Passed);
        Assert.Equal(1000, agreement.CouncilVote.Represented);
        Assert.Equal(agreement, JsonSerializer.Deserialize<RegimeChange>(JsonSerializer.Serialize(agreement)));

        foreach (var signal in new PoliticalSignals[]
        {
            new(Army: false, Rebellion: true), new(Army: false, Divided: true),
            new(Army: false, Fighting: true), new(Army: false, Occupied: .15)
        })
        {
            var stopped = ReviewOrder(state, signal, yes).Institutions!.Government!;
            Assert.Equal(0, stopped.CalmMonths);
            Assert.Equal(Collapse, stopped.Authority);
            Assert.DoesNotContain(stopped.History, e => e.CouncilVote != null);
        }
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CivilSettlementCannotBypassAnArmedSplitThroughTheCalmPeriod(string id)
    {
        var state = NegotiatingAuthority(id);
        var g = state.Institutions!.Government! with { Protest = 0, CalmMonths = 5, NegotiationMonths = 5 };
        var day = g.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, day, "constitution/convention", id) < .02);
        foreach (var signal in new PoliticalSignals[] { new(Army: false, Rebellion: true), new(Army: false, Divided: true) })
        {
            var held = ReviewOrder(WithOrder(state, g), signal, seed).Institutions!.Government!;
            Assert.Equal(0, held.CalmMonths);
            Assert.Equal(0, held.NegotiationMonths);
            Assert.Null(held.LastConvention);
        }
    }
}
