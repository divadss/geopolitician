using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("AUT", "AT-9")]
    public void FoundingBranchesWeightTheLocalElectorateAndExcludeClosedLists(string country, string region)
    {
        var world = February.Value;
        var definition = Scenario.Countries.First(c => c.Id == country);
        var parent = world.Countries.First(c => c.Id == country);
        var life = parent.Politics!;
        var source = life.Regions.First(r => r.Id == region);
        var parties = life.Parties.Where(p => FoundingParties.Organisation(definition, p)).Take(3).ToArray();
        Assert.Equal(3, parties.Length);
        var a = source with { Eligible = 20000, Turnout = 50, Support = [60, 10, 30, 0] };
        var b = source with { Id = "second", Eligible = 40000, Turnout = 75, Support = [20, 40, 20, 20] };
        var forum = parties[2] with { Id = "civic-forum" };
        parent = parent with { Politics = life with { Parties = [.. parties, forum] } };
        var branches = FoundingParties.Branches(definition, parent, [a, b], world.Date);
        Assert.Equal(3, branches.Length);
        Assert.Equal(100, branches.Sum(g => g.Support), 8);
        Assert.Equal(100 * 12d / 34, branches[0].Support, 8);
        Assert.Equal(100 * 13d / 34, branches[1].Support, 8);
        Assert.Equal(parties[0].Program, branches[0].Program);
        var changed = parent with
        {
            Institutions = parent.Institutions! with
            {
                Government = parent.Institutions.Government! with { SuppressedParty = parties[1].Id }
            }
        };
        var allowed = FoundingParties.Branches(definition, changed, [a, b], world.Date);
        Assert.Equal([parties[0].Id, parties[2].Id], allowed.Select(g => g.Id));
        Assert.True(FoundingParties.Branches(definition, changed, [a with { Support = [100, 0, 0] }], world.Date).IsDefault);
        Assert.True(FoundingParties.Branches(definition, parent, [a], life.AsOf.AddDays(-1)).IsDefault);
    }

    [Fact]
    public void FoundingBranchesOpenACompetitiveFieldWithoutInheritingOfficesOrSeats()
    {
        var engine = new WorldEngine(Scenario);
        var (world, _) = Found(engine, Prague);
        var child = world.Countries[^1];
        var branches = child.FoundingBranches;
        Assert.True(branches.Length >= 3);
        Assert.Null(child.Assembly);
        Assert.Null(child.Politics);
        Assert.True(FoundingParties.CanRegister(child, []));
        var autocracy = Presidential.Value.Countries[^1];
        Assert.False(FoundingParties.CanRegister(autocracy, []));
        var restored = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(child))!;
        Assert.Equal(branches.ToArray(), restored.FoundingBranches.ToArray());
        var first = Until(engine, world, world.Date.AddMonths(1));
        var current = first.Countries[^1];
        Assert.True(current.FoundingBranches.IsDefault);
        Assert.Null(current.Assembly);
        Assert.Equal(child.NextElection, current.NextElection);
        Assert.Equal(branches.Select(g => g.Id).Order(), current.Politics!.Parties.Select(p => p.Id).Order());
        Assert.Contains(current.Politics.Parties, p => p.Id == Office(first).Party && p.Admitted);
        Assert.DoesNotContain(current.Politics.Parties, p =>
            February.Value.Countries.First(c => c.Id == Prague.Parent).Politics!.Parties.Any(old => old.Leader == p.Leader));
    }
}
