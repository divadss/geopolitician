using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void ReactionsFollowTheCalendarOnceAndPersistWithTheHandover()
    {
        var engine = new WorldEngine(Scenario);
        var market = Market(Start.Value);
        var quote = market.Quote(Prague, 1);
        var world = market.Reserve(new(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement), "PS-STORY");
        var first = world.PlayerStates!.States[0].Story!;
        Assert.Equal(world.Date, first.Local!.On);
        Assert.False(string.IsNullOrEmpty(first.Local.Party));
        Assert.Contains(first.Local.Text, Assert.Single(world.Events).Explanation, StringComparison.Ordinal);
        Assert.Null(first.Garrison);
        Assert.Null(first.Trade);
        var half = Calendar(engine, world, (quote.Effective.DayNumber - world.Date.DayNumber + 1) / 2);
        var second = half.PlayerStates!.States[0].Story!;
        Assert.Equal(first.Local, second.Local);
        Assert.Equal(half.Date, second.Garrison!.On);
        Assert.Contains(second.Garrison.Text, Assert.Single(half.Events).Explanation, StringComparison.Ordinal);
        Assert.Null(second.Trade);
        Assert.Empty(Calendar(engine, half).Events);
        var founded = engine.ReviewPlayerStates(February.Value with { PlayerStates = half.PlayerStates });
        var player = founded.PlayerStates!.States[0];
        Assert.Equal("Founded", player.Status);
        Assert.Equal(second.Garrison, player.Story!.Garrison);
        Assert.Equal(quote.Effective, player.Story.Trade!.On);
        Assert.Equal(45 + player.Story.Capital, player.Office!.Leader.Capital);
        Assert.Equal(player.Story, JsonSerializer.Deserialize<FoundingStory>(JsonSerializer.Serialize(player.Story)));
        Assert.Equal(player.Story, Calendar(engine, founded).PlayerStates!.States[0].Story);
        Assert.InRange(player.Effective.DayNumber - player.Confirmed.DayNumber, 1, 40);
    }

    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("AUT", "AT-9")]
    public void LocalResponseUsesTheCurrentCouncilAndCharterWithoutNamingPoliticians(string country, string region)
    {
        var (_, donor) = TwoHouses("parliament");
        var life = donor.Politics!;
        var councillors = life.Parties[0] with
        {
            Admitted = true,
            Id = "local-list",
            Name = "Municipal party",
            Program = life.Parties[0].Program with { Devolution = 90 }
        };
        var opposition = councillors with { Name = "Opposition", Id = "other", Program = councillors.Program with { Devolution = 10 } };
        life = life with
        {
            Parties = [councillors, opposition],
            Regions = [new(region, region, 30000, 71, 50, [25, 75], councillors.Name, "Private name")]
        };
        var parent = Start.Value.Countries.First(c => c.Id == country) with { Politics = life };
        var model = FoundingCatalog.Forms.First(f => f.Id == "parliament");
        var draft = Prague with { Parent = country, Region = region, Charter = new(Autonomy: "central") };
        var day = Start.Value.Date;
        var protest = FoundingReactions.Local(parent, draft, model, day);
        Assert.Equal(councillors.Name, protest.Party);
        Assert.True(protest.Capital < 0);
        Assert.DoesNotContain("Private name", FoundingReactions.Describe(protest), StringComparison.Ordinal);
        var autonomy = FoundingReactions.Local(parent, draft with { Charter = new(Autonomy: "regional") }, model, day);
        Assert.True(autonomy.Capital > 0);
        parent = parent with { Politics = life with { Parties = [councillors with { Admitted = false }, opposition] } };
        var next = FoundingReactions.Local(parent, draft, model, day);
        Assert.Equal(opposition.Name, next.Party);
        Assert.NotEqual(protest.Text, next.Text);
        Assert.Null(FoundingReactions.Local(parent with { Politics = null }, draft, model, day).Party);
    }

    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("AUT", "AT-9")]
    public void FoundingBeforeTheFirstSurveyUsesOnlyEligibleListsAndLocalVotes(string parent, string region)
    {
        var world = Start.Value;
        var definition = Scenario.Countries.First(c => c.Id == parent);
        var state = world.Countries.First(c => c.Id == parent) with { Politics = null };
        var parties = ElectionField.Groups(definition, state, world.Date, false).Take(2).ToArray();
        Assert.Equal(2, parties.Length);
        var ballot = new RegionalBallot(region, 5000, 3200,
            new Dictionary<string, long> { [parties[0].Id] = 1000, [parties[1].Id] = 2200 });
        state = state with { Assembly = state.Assembly! with { Ballots = [ballot] } };
        var model = FoundingCatalog.Forms.First(f => f.Id == "parliament");
        var draft = Prague with { Parent = parent, Region = region, Charter = new() };
        string? Selected(CountryState c) => FoundingReactions.Local(c, draft, model, world.Date, definition).Party;
        Assert.Equal(parties[1].Label, Selected(state));
        var order = February.Value.Countries.First(c => c.Id == parent).Institutions!.Government!;
        state = state with
        {
            Institutions = state.Institutions! with
            {
                Government = order with { SuppressedParty = parties[1].Id }
            }
        };
        Assert.Equal(parties[0].Label, Selected(state));
        Assert.Null(Selected(state with { Assembly = null }));
    }

    [Fact]
    public void GarrisonAndTradersReactToAvailableForcesAndDeliveredTrade()
    {
        var world = February.Value;
        var (founded, state) = Found(new(Scenario), Prague with { Route = "coup", Form = "personal" });
        var route = FoundingCatalog.Routes.First(r => r.Id == state.Route);
        var opening = Start.Value;
        var without = opening with { Security = opening.Security! with { Defense = [] } };
        Assert.True(FoundingReactions.Garrison(opening, state, route).Capital > 0);
        Assert.True(FoundingReactions.Garrison(without, state, route).Capital < 0);
        Assert.Equal(state.Effective, state.Story!.Garrison!.On);
        Assert.Equal(30 + state.Story.Capital, Office(founded).Leader.Capital);
        var parent = world.Countries.First(c => c.Id == state.Parent);
        var economy = world.Countries.First(c => c.EconomyReport?.Links != null).EconomyReport!;
        var links = economy.Links! with
        {
            Partners = [new("POL", 0, 0, 1, 8, 0), new("SVK", 0, 100, .4, 3, 0), new("AUT", 10, 0, .8, 4, 0)]
        };
        parent = parent with { EconomyReport = economy with { Links = links } };
        var response = FoundingReactions.Trade(world, parent, state, state.Partition!);
        Assert.Equal("SVK", response.Country);
        Assert.True(response.Capital < 0);
        var closed = world.Countries.First(c => c.Id == "SVK");
        var lost = world with { Countries = world.Countries.Replace(closed, closed with { Institutions = null }) };
        Assert.Equal("AUT", FoundingReactions.Trade(lost, parent, state, state.Partition!).Country);
        parent = parent with { EconomyReport = null };
        Assert.Null(FoundingReactions.Trade(world, parent, state, state.Partition!).Country);
    }
}
