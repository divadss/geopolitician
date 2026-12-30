using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState ParliamentOfHundred(WorldEngine engine, string form = "parliament")
    {
        var (world, _) = Found(engine, Prague with { Form = form });
        var (_, donor) = TwoHouses("parliament");
        var sample = donor.Politics!.Parties[0] with { Admitted = true, Credibility = 90, Loyalty = 100 };
        var seats = new Dictionary<string, int> { ["Lead"] = 30, ["Middle"] = 15, ["Small"] = 10, ["Other"] = 45 };
        var country = world.Countries[^1];
        var office = Office(world);
        country = country with
        {
            Assembly = new(world.Date, seats, ["Lead"]),
            Politics = donor.Politics with
            {
                Parties = [.. seats.Keys.Select(id => sample with { Id = id, Name = id })],
                Ministers = [new("Finance", "Lead", "Lead", 82, 85), new("Defence", "Other", "Other", 71, 74)],
                PartiesDetail = null,
                Senate = null,
                Term = country.GovernmentTerm
            },
            Institutions = country.Institutions! with
            {
                Government = country.Institutions.Government! with { GoverningParty = "Lead" }
            }
        };
        return ChangeOffice(world with { Countries = world.Countries.SetItem(world.Countries.Length - 1, country) },
            office with { Party = "Lead", Leader = office.Leader with { Popularity = 90, Capital = 80 } });
    }

    private static PlayerOrder CabinetVote(WorldState world, params CoalitionSeat[] seats) =>
        Submit(world, "coalition") with { Coalition = new([.. seats]) };

    private static WorldState MinorityAgreement(WorldEngine engine, WorldState world)
    {
        var request = CabinetVote(world, new("Middle", Portfolio: "Finance"), new("Small", Outside: true, Pledge: "food"));
        var serial = JsonSerializer.Serialize(request, JsonSerializerOptions.Web);
        var decoded = JsonSerializer.Deserialize<PlayerOrder>(serial, JsonSerializerOptions.Web);
        Assert.Equal(request, decoded);
        return Vote(engine, world, decoded!);
    }

    [Fact]
    public void CoalitionCountsOnlySignatoriesAndReservesActualPortfolios()
    {
        var engine = new WorldEngine(Scenario);
        var world = ParliamentOfHundred(engine);
        var signed = MinorityAgreement(engine, world);
        var country = signed.Countries[^1];
        var agreement = Assert.IsType<CabinetAgreement>(Office(signed).Agreement);
        Assert.Equal(2, agreement.Partners.Length);
        Assert.Equal(["Lead", "Middle"], country.Assembly!.Cabinet);
        Assert.True(country.Assembly.Confidence!.Backs("Small", signed.Date));
        Assert.Equal("Minority", country.Politics!.Agreement);
        Assert.Contains(country.Politics.Ministers, m => m.Office == "Finance" && m.Party == "Middle");
        Assert.DoesNotContain(country.Politics.Ministers, m => m.Party is "Other" or "Small");
        var record = Assert.Single(Office(signed).Minutes, m => m.Action == "coalition" && m.Result == "implemented");
        Assert.Equal(55, record.Votes);
        Assert.Equal(51, record.Required);
        Assert.Null(agreement.ConfidenceOn);
        var majority = Vote(engine, world, CabinetVote(world, new("Middle"), new("Small")));
        Assert.Equal("Coalition", majority.Countries[^1].Politics!.Agreement);
        Assert.Equal(["Middle", "Small"], majority.Countries[^1].Politics!.Ministers.Select(m => m.Party).Order());
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, Submit(signed, "minister", "Defence", "Small")));
        Assert.Equal(3, majority.Countries[^1].Assembly!.Cabinet!.Count);
        Assert.Null(majority.Countries[^1].Assembly!.Confidence);
    }

    [Theory]
    [InlineData("parliament", true)]
    [InlineData("president", false)]
    public void CoalitionKeepsPortfoliosBetweenMonthlyReportsAndReopensAfterARealReshuffle(string form, bool opposition)
    {
        var engine = new WorldEngine(Scenario);
        var world = ParliamentOfHundred(engine, form);
        var country = world.Countries[^1];
        var life = country.Politics!;
        var partner = life.Parties.Single(p => p.Id == "Middle");
        var local = partner with { Name = "Regional Union" };
        country = country with { Politics = life with { Parties = life.Parties.Replace(partner, local) } };
        world = world with { Countries = world.Countries.SetItem(world.Countries.Length - 1, country) };
        if (opposition)
        {
            var office = Office(world);
            world = ChangeOffice(world, office with { Leader = office.Leader with { Status = "opposition" } });
        }
        var joined = MinorityAgreement(engine, world);
        var deal = Office(joined).Agreement!;
        Assert.Contains(Office(joined).Minutes, n => n.Action == "coalition" && n.Result == "implemented" && n.Votes == 55);
        Assert.Equal("office", Office(joined).Leader.Status);
        country = joined.Countries[^1];
        life = country.Politics!;
        var minister = life.Ministers.Single(m => m.Office == "Finance");
        Assert.Equal(local.Name, minister.Party);
        Assert.Equal(local.Id, life.MinistryParty(minister)?.Id);
        Assert.Equal(local.Id, life.MinistryParty(minister with { Party = local.Id })?.Id);
        Assert.Null(life.MinistryParty(minister with { Party = "Independent", Name = local.Name }));
        Assert.True(CoalitionPolitics.InForce(deal, country));
        Assert.False(CoalitionPolitics.InForce(deal, country with { GovernmentTerm = country.GovernmentTerm + 1 }));
        Assert.False(CoalitionPolitics.InForce(deal, country with
        {
            Assembly = country.Assembly! with { Cabinet = ["Lead"] }
        }));
        var stable = Calendar(engine, joined);
        Assert.All(Office(stable).Agreement!.Partners, m => Assert.Null(m.Departed));
        var reshuffle = country with
        {
            Politics = life with { Ministers = life.Ministers.Replace(minister, minister with { Party = "Lead" }) }
        };
        var changed = Calendar(engine, stable with { Countries = stable.Countries.SetItem(stable.Countries.Length - 1, reshuffle) });
        var revised = Office(changed).Agreement!;
        Assert.Contains(revised.Partners, m => m.Seat.Party == local.Id && m.Cause == "portfolio");
        Assert.Equal(form == "parliament", revised.ConfidenceOn.HasValue);
    }

    [Fact]
    public void CoalitionCannotInventSeatsOrOfferTheSameMinistryTwice()
    {
        var engine = new WorldEngine(Scenario);
        var world = ParliamentOfHundred(engine);
        foreach (var illegal in new[]
        {
            CabinetVote(world, new("Middle"), new("Middle")),
            CabinetVote(world, new("Middle"), new("Small"), new("Other")),
            CabinetVote(world, new("Other", Portfolio: "Finance"), new("Small", Portfolio: "Finance")),
            CabinetVote(world, new CoalitionSeat("Other", Outside: true, Portfolio: "Defence")),
            CabinetVote(world, new CoalitionSeat("Lead")),
            CabinetVote(world, new CoalitionSeat("Other", Pledge: "nonexistent")),
            CabinetVote(world, new CoalitionSeat("Unknown"))
        }) Assert.Throws<InvalidOperationException>(() => engine.Govern(world, illegal));
        var defeated = Vote(engine, world, CabinetVote(world, new CoalitionSeat("Middle")));
        Assert.Null(Office(defeated).Agreement);
        Assert.Contains(Office(defeated).Minutes, m => m.Action == "coalition" && m.Votes == 45 && m.Reason == "seats");
    }

    [Fact]
    public void CoalitionPortfolioLossEndsSupportWithoutRemovingAPresident()
    {
        var engine = new WorldEngine(Scenario);
        var signed = MinorityAgreement(engine, ParliamentOfHundred(engine, "president"));
        var country = signed.Countries[^1];
        var life = country.Politics!;
        var post = life.Ministers.Single(m => m.Office == "Finance");
        var changed = country with
        {
            Politics = life with { Ministers = life.Ministers.Replace(post, post with { Party = "Lead" }) }
        };
        var broken = Calendar(engine, signed with { Countries = signed.Countries.SetItem(signed.Countries.Length - 1, changed) });
        var agreement = Office(broken).Agreement!;
        Assert.Contains(agreement.Partners, p => p.Seat.Party == "Middle" && p.Cause == "portfolio");
        Assert.Null(agreement.ConfidenceOn);
        Assert.Equal("office", Office(Calendar(engine, broken, 15)).Leader.Status);
    }

    [Fact]
    public void CoalitionBreachTriggersAConfidenceVoteThatCanBeAvertedByANewMajority()
    {
        var engine = new WorldEngine(Scenario);
        var signed = MinorityAgreement(engine, ParliamentOfHundred(engine));
        var broken = Vote(engine, signed, Submit(signed, "pledge", "food", "withdraw", confirm: true));
        var agreement = Office(broken).Agreement!;
        Assert.Contains(agreement.Partners, p => p.Seat.Party == "Small" && p.Departed == broken.Date && p.Cause == "brokenPromise");
        Assert.Null(broken.Countries[^1].Assembly!.Confidence);
        Assert.Equal(broken.Date.AddDays(WorldEngine.PersonalReview), agreement.ConfidenceOn);
        var saved = Vote(engine, broken, CabinetVote(broken, new CoalitionSeat("Other")));
        Assert.Null(Office(saved).Agreement!.ConfidenceOn);
        Assert.Equal("office", Office(Calendar(engine, saved, 14)).Leader.Status);
        Assert.Equal("office", Office(Calendar(engine, broken, WorldEngine.PersonalReview - 1)).Leader.Status);
        var lost = Calendar(engine, broken, WorldEngine.PersonalReview);
        Assert.Equal("opposition", Office(lost).Leader.Status);
        Assert.Equal("confidence", Office(lost).Leader.Cause);
        Assert.True(lost.Countries[^1].Assembly!.Caretaker);
        Assert.Null(Office(lost).Agreement);
    }
}
