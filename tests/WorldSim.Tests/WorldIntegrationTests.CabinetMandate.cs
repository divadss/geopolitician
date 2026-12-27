using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BEL", "BE21", 6, 94)]
    [InlineData("LSO", "lesotho-congress-for-democracy", 1, 79)]
    [InlineData("SRB", "RS630", 2, 192)]
    [InlineData("VUT", "melanesian-progressive-party", 5, 32)]
    public void CabinetMandateStartsWithTheInstalledMinistry(string id, string lead, int count, int seats)
    {
        var c = RegimeCountry(id);
        var chamber = c.Assembly!;
        var roster = chamber.Cabinet!;
        Assert.Equal(lead, PoliticalMonth.IncumbentId(c));
        Assert.Equal(count, roster.Count);
        Assert.Equal(seats, roster.Sum(p => chamber.Seats[p]));
        Assert.Equal(roster, c.Politics!.PartiesDetail!.Pact.Partners);
        var parties = c.Politics.Parties.Where(p => roster.Contains(p.Id)).Select(p => p.Name).ToHashSet();
        Assert.All(c.Politics.Ministers, m => Assert.Contains(m.Party, parties));
        if (id == "VUT")
        {
            Assert.Equal(2, chamber.Seats["independents"]);
            Assert.Equal(52, chamber.Seats.Values.Sum());
            Assert.Equal(6, chamber.Seats[lead]);
        }
    }

    [Theory]
    [InlineData("ARG", "alliance-for-work-justice-and-education", "radical-civic-union")]
    [InlineData("CYP", "CY610", "CY6")]
    public void CabinetMandateDoesNotConfuseTheTicketWithItsJointList(string id, string list, string ticket)
    {
        var c = RegimeCountry(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var chamber = c.Assembly!;
        var cycle = c.ExecutiveCycle!;
        var g = c.Institutions!.Government!;
        var caucus = Assert.IsType<ExecutiveCaucus>(chamber.OpeningExecutive);
        Assert.Equal(ticket, cycle.Officeholder.PartyId);
        Assert.Equal(ticket, InstitutionalReview.President(c, g));
        Assert.Equal(list, PoliticalMonth.IncumbentId(c));
        Assert.Equal(list, g.Influence!.CabinetParty);
        Assert.Equal(list, c.Politics!.PartiesDetail!.Pact.Partners[0]);
        Assert.Equal(caucus, JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(chamber))!.OpeningExecutive);
        var unlinked = c with { Assembly = chamber with { OpeningExecutive = null } };
        Assert.Equal(ticket, PoliticalMonth.IncumbentId(unlinked));
        Assert.Equal(ticket, PoliticalMonth.IncumbentId(c with { GovernmentTerm = c.GovernmentTerm + 1 }));
        Assert.Equal(ticket, PoliticalMonth.IncumbentId(c with { Assembly = chamber with { Seats = new Dictionary<string, int>() } }));
        Assert.Equal(ticket, InstitutionalReview.Cabinet(c, g with { NewConstitution = true }));
        Assert.Null(PoliticalMonth.IncumbentId(c with { ExecutiveCycle = cycle with { Officeholder = cycle.Officeholder with { Acting = true } } }));
        var successor = cycle.Officeholder with { PartyId = "other" };
        Assert.Equal("other", PoliticalMonth.IncumbentId(c with { ExecutiveCycle = cycle with { Officeholder = successor } }));
        Assert.Throws<InvalidDataException>(() => (caucus with { List = "absent" }).Validate(definition, definition.Assembly!));
        Assert.Throws<InvalidDataException>(() => (caucus with { Ticket = "unknown" }).Validate(definition, definition.Assembly!));
    }

    [Theory]
    [InlineData("AGO")]
    [InlineData("BDI")]
    [InlineData("ERI")]
    [InlineData("IDN")]
    [InlineData("IRQ")]
    [InlineData("MAR")]
    [InlineData("PSX")]
    [InlineData("TKM")]
    public void CabinetMandateUsesAnIdentifiedOpeningGroupWithoutManufacturingAParliamentaryMajority(string id)
    {
        var c = RegimeCountry(id);
        var chamber = c.Assembly!;
        var caucus = Assert.IsType<ExecutiveCaucus>(chamber.OpeningExecutive);
        Assert.Null(caucus.Ticket);
        Assert.Null(chamber.Cabinet);
        Assert.Equal(caucus.List, PoliticalMonth.IncumbentId(c));
        Assert.Contains(caucus.List, c.Politics!.PartiesDetail!.Pact.Partners);
        Assert.Equal(Scenario.Countries.Single(d => d.Id == id).Assembly!.Opening.Seats, chamber.Seats);
    }

    [Theory]
    [InlineData("PRK")]
    [InlineData("CUB")]
    [InlineData("LAO")]
    [InlineData("CHN")]
    [InlineData("VNM")]
    [InlineData("SAH")]
    [InlineData("KIR")]
    public void CabinetMandateIncludesTheGoverningOrganisationBeforeTheFirstReview(string id)
    {
        var c = RegimeCountry(id);
        var leader = PoliticalMonth.IncumbentId(c);
        var life = c.Politics!;
        var party = life.Parties.Single(p => p.Id == leader);
        Assert.Contains(party.Id, life.PartiesDetail!.Pact.Partners);
        Assert.Contains(life.Ministers, m => m.Party == party.Name);
        var incomplete = c with { Politics = life with { Ministers = [] } };
        var closed = ClosePoliticalMonth(incomplete, Scenario.Countries.Single(d => d.Id == id), life.AsOf.AddMonths(1));
        Assert.Contains(closed.Politics!.Ministers, m => m.Party == party.Name);
    }

    [Theory]
    [InlineData("USA")]
    [InlineData("CZE")]
    public void CabinetMandateWeightsPolicyByCurrentOfficesAndIgnoresPopularityAlone(string id)
    {
        var c = RegimeCountry(id);
        var leader = PoliticalMonth.IncumbentId(c);
        var life = c.Politics!;
        var first = life.Parties.Single(p => p.Id == leader);
        var second = life.Parties.First(p => p.Admitted && p.Id != first.Id);
        var pro = first with
        {
            Support = 2,
            Program = first.Program with { Defence = 90, Welfare = 80, Environment = 70, Integration = 100, Openness = 100 }
        };
        var anti = second with
        {
            Support = 98,
            Program = second.Program with { Defence = 10, Welfare = 10, Environment = 10, Integration = 0, Openness = 0 }
        };
        var chamber = c.Assembly! with { Seats = new Dictionary<string, int> { [first.Id] = 60, [second.Id] = 40 } };
        var state = c with { Assembly = chamber, Politics = life with { Parties = [pro, anti], Direction = null } };
        var policy = new CabinetMandate(state);
        Assert.Equal((70d, 80d), policy.Utilities());
        Assert.Equal(90, DefenseIndustryMarket.Preference(state));
        Assert.Equal(90, policy.ForeignPolicy().Defence);
        var hostile = state with { Politics = state.Politics with { Parties = [pro with { Program = anti.Program }, anti] } };
        Assert.True(TradeDiplomacy.Pressure(hostile) > TradeDiplomacy.Pressure(state));
        var coalition = state with
        {
            Politics = state.Politics with
            {
                PresidentialPact = new(first.Id, [first.Id, second.Id], 100, 51, 0, 0, false)
            }
        };
        Assert.Equal(58, DefenseIndustryMarket.Preference(coalition));
        Assert.Equal((40d, 45d), new CabinetMandate(coalition).Utilities());
        var expired = coalition with { GovernmentTerm = coalition.GovernmentTerm + 1 };
        Assert.Equal(90, DefenseIndustryMarket.Preference(expired));
        var suspended = WithOrder(coalition, c.Institutions!.Government! with { Authority = RegimeState.Occupation });
        Assert.Equal(50, DefenseIndustryMarket.Preference(suspended));
        Assert.Equal((45d, 50d), new CabinetMandate(suspended).Utilities());
        Assert.Equal((50d, 50d, 50d), new CabinetMandate(suspended).ForeignPolicy());
    }

    [Fact]
    public void CabinetMandateDoesNotTreatTwoMissingNamesAsReelection()
    {
        var c = RegimeCountry("USA");
        var cycle = c.ExecutiveCycle!;
        var holder = cycle.Officeholder with { Name = null };
        cycle = cycle with { Officeholder = holder };
        var state = c with
        {
            ExecutiveCycle = cycle,
            GovernmentSupport = 81,
            Politics = c.Politics! with { Trust = 0, Power = c.Politics.Power with { Legitimacy = 0 } }
        };
        Assert.True(PresidentialBallots.Confirmed(state, cycle, new(null, holder.PartyId!, "Incumbent")));
        Assert.False(PresidentialBallots.Confirmed(state, cycle, new(null, "unrelated", "Challenger")));
    }
}
