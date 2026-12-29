using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("DZA")]
    [InlineData("CAF")]
    [InlineData("LKA")]
    public void MinistrySupplyNeedsARealMajorityButCanEndTheInheritedShutdown(string id)
    {
        var c = RegimeCountry(id);
        var on = February.Value.Date.AddMonths(1);
        var g = c.Institutions!.Government!;
        var charter = g.Charter!;
        Assert.NotNull(charter.Articles?.Ministry);
        var order = g with { Legislature = new(8, 8, "Shutdown", Dispute: "Appropriations"), Influence = null };
        var book = c.PublicAccounts!;
        var temporary = book with
        {
            Law = book.Law with
            {
                Start = on.AddMonths(-8),
                Status = "Shutdown",
                ProvisionalMonths = 8
            }
        };
        var life = c.Politics!;
        var lead = life.Parties.First(p => p.Admitted).Id;
        var member = life.PartiesDetail!;
        var pact = member.Pact with { Budget = "Provisional", Supply = null };
        var chamber = new AssemblyState(on.AddMonths(-1), new Dictionary<string, int> { [lead] = 100 }, [lead]);
        var ready = WithOrder(c with
        {
            Assembly = chamber,
            PublicAccounts = temporary,
            GovernmentSupport = 80,
            Politics = life with
            {
                PartiesDetail = member with { Pact = pact },
                Bills = [],
                Congress = null,
                PresidentialPact = null
            }
        }, order);
        var talks = new BudgetTalks(on, "Floor", ready.GovernmentTerm, lead, [], "Spending priorities", 1);
        BudgetVote Division(CountryState country) => BudgetProcess.Vote(country, on, talks, [], false);
        var vote = Division(ready);
        Assert.True(vote.InFavor >= vote.Required);
        Assert.True(vote.Passed);
        Assert.False(Division(ready with { Assembly = chamber with { Caretaker = true } }).Passed);
        var minority = ready with
        {
            Assembly = chamber with { Seats = new Dictionary<string, int> { [lead] = 15, ["opposition"] = 85 } }
        };
        Assert.False(Division(minority).Passed);
        var normal = order with { Charter = charter with { Articles = null } };
        Assert.False(Division(WithOrder(ready, normal)).Passed);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var rejected = BudgetProcess.Advance(minority, temporary, on, false, null, events);
        Assert.Equal(9, rejected.PublicAccounts!.Law.ProvisionalMonths);
        Assert.Equal(9, LegislativeConsent.Track(rejected, order, on.AddMonths(1), 1).BudgetMonths);
        var enacted = BudgetProcess.Advance(ready, temporary, on, false, null, events);
        Assert.Equal("Enacted", enacted.PublicAccounts!.Law.Status);
        Assert.Equal(0, enacted.PublicAccounts.Law.ProvisionalMonths);
        var next = on.AddMonths(1);
        var result = LegislativeConsent.Track(enacted, order, next, 1);
        Assert.Equal(0, result.StalledMonths);
        Assert.Equal(0, result.BudgetMonths);
        Assert.Equal("Funded", result.Appropriations);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var district = def.Regions.Select(r => (r, regions[r.Id], r.Population)).ToArray();
        var reviewed = new PoliticalMonth(def, enacted, next, 77, events).Close(district);
        Assert.Equal("In force", reviewed.Politics!.PartiesDetail!.Pact.Budget);
    }
}
