using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static (PlayerState State, CountryState Country) TwoHouses(string form)
    {
        var world = Presidential.Value;
        var player = world.PlayerStates!.States[0];
        var donor = world.Countries.First(c => c.Assembly is { Seats.Count: > 0 } && c.Politics is { Parties.Length: > 0 });
        var party = donor.Politics!.Parties[0] with { Cohesion = 100, Loyalty = 100 };
        var country = world.Countries[^1] with
        {
            Assembly = donor.Assembly! with { Seats = new Dictionary<string, int> { [party.Id] = 100 }, Caretaker = false },
            Politics = donor.Politics with { Parties = [party], Senate = new Dictionary<string, int> { [party.Id] = 30 } }
        };
        var office = Office(world);
        return (player with
        {
            Charter = player.Charter with { Chambers = 2 },
            Office = office with { Party = party.Id, Leader = office.Leader with { Form = form, Popularity = 100 } }
        }, country);
    }

    private static OfficialMotion Ballot(LegalAction law) => new(Guid.NewGuid(), 1, law.Id,
        law.Id == "reform" ? "parliament" : null, null, 25, false, default, default, "filed", law.Authority, law.Sponsor, 0);

    [Fact]
    public void DualCrownRequiresActualMajoritiesInBothHouses()
    {
        var (state, country) = TwoHouses("dualCrown");
        var powers = PlayerAuthority.Powers(Presidential.Value, state, country);
        var revenue = Assert.Single(powers, p => p.Id == "tax");
        Assert.Null(revenue.Obstacle);
        Assert.Equal(new ApprovalRule("chamber", 100, 51, 30, 16), revenue.Approval);
        Assert.Equal(1, revenue.EnactmentDays);
        var reform = Assert.Single(powers, p => p.Id == "reform");
        Assert.Equal(new ApprovalRule("chamber", 100, 67, 30, 20), reform.Approval);
        Assert.Equal(7, reform.EnactmentDays);
        Assert.Equal(new Division(true, "chamber", 95, 51, new(95, 51, 29, 16)),
            PlayerAuthority.Decide(state, country, Ballot(revenue)));
        foreach (var chamber in new[] { country.Assembly! with { Provisional = true }, country.Assembly! with { Constituent = true } })
        {
            var pending = country with { Assembly = chamber };
            var suspended = Assert.Single(PlayerAuthority.Powers(Presidential.Value, state, pending), p => p.Id == "tax");
            Assert.NotNull(suspended.Obstacle);
            Assert.Equal(new Division(false, "caretaker"), PlayerAuthority.Decide(state, pending, Ballot(revenue)));
        }
        var minority = country with
        {
            Politics = country.Politics! with
            {
                Senate = new Dictionary<string, int> { [state.Office!.Party!] = 15, ["vacant"] = 15 }
            }
        };
        Assert.Equal(new Division(false, "upper", 14, 16, new(95, 51, 14, 16)),
            PlayerAuthority.Decide(state, minority, Ballot(revenue)));
        Assert.Equal(new Division(false, "upper", 14, 20, new(95, 67, 14, 20)),
            PlayerAuthority.Decide(state, minority, Ballot(reform)));
    }

    [Fact]
    public void ADeclaredButVacantSenateDoesNotSilentlyApproveTreaties()
    {
        var (state, country) = TwoHouses("parliament");
        country = country with { Politics = country.Politics! with { Senate = null } };
        var powers = PlayerAuthority.Powers(Presidential.Value, state, country);
        var treaty = Assert.Single(powers, p => p.Id == "treaty");
        Assert.NotNull(treaty.Obstacle);
        Assert.Equal("chamber", treaty.Approval!.Body);
        Assert.Equal(0, treaty.Approval.UpperMembers);
        Assert.Equal(new Division(false, "upper"), PlayerAuthority.Decide(state, country, Ballot(treaty)));
        var minister = Assert.Single(powers, p => p.Id == "minister");
        Assert.Null(minister.Approval!.UpperMembers);
        Assert.True(PlayerAuthority.Decide(state, country, Ballot(minister)).Approved);
        var oneHouse = state with { Charter = state.Charter with { Chambers = 1 } };
        var single = PlayerAuthority.Decide(oneHouse, country, Ballot(treaty));
        Assert.True(single.Approved);
        Assert.Null(single.Chambers);
        country = country with { Assembly = country.Assembly! with { Caretaker = true } };
        Assert.NotNull(PlayerAuthority.Powers(Presidential.Value, oneHouse, country).First(p => p.Id == treaty.Id).Obstacle);
        Assert.False(PlayerAuthority.Decide(oneHouse, country, Ballot(treaty)).Approved);
    }

    [Fact]
    public void CouncilsAndDirectOrdersDoNotBorrowParliamentarySeatCounts()
    {
        var (state, country) = TwoHouses("junta");
        var powers = PlayerAuthority.Powers(Presidential.Value, state, country);
        var treaty = Assert.Single(powers, p => p.Id == "treaty");
        var reform = Assert.Single(powers, p => p.Id == "reform");
        Assert.Equal(new ApprovalRule("military", 7, 4, null, null), treaty.Approval);
        Assert.Equal(new ApprovalRule("military", 7, 5, null, null), reform.Approval);
        Assert.Equal(treaty.Approval!.Required, PlayerAuthority.Decide(state, country, Ballot(treaty)).Required);
        var dictator = Presidential.Value.PlayerStates!.States[0];
        Assert.Null(PlayerAuthority.Powers(Presidential.Value, dictator, country).First(p => p.Id == "tax").Approval);
        var exile = state with { Office = state.Office! with { Leader = state.Office.Leader with { Status = "exile" } } };
        var petition = Assert.Single(PlayerAuthority.Powers(Presidential.Value, exile, country with { Assembly = null }));
        Assert.Equal("restore", petition.Id);
        Assert.Null(petition.Approval);
        Assert.True(PlayerAuthority.Decide(exile, country, Ballot(petition)).Approved);
    }
}
