using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CabinetIdentitySeparatesIndependentCaretakersFromOutgoingMinisters(string id)
    {
        var c = RegimeCountry(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var on = c.Politics!.AsOf.AddMonths(1);
        var former = c.Assembly!.Cabinet![0];
        var outgoing = c with { Assembly = c.Assembly with { Caretaker = true, OutgoingSince = on } };
        Assert.Equal(former, PoliticalMonth.IncumbentId(outgoing));
        var continued = ClosePoliticalMonth(outgoing, definition, on).Politics!;
        Assert.Equal(c.Politics.Ministers, continued.Ministers);
        Assert.Contains(former, continued.PartiesDetail!.Pact.Partners);
        var independent = WithOrder(c, c.Institutions!.Government! with { GoverningParty = former }) with
        {
            Assembly = c.Assembly with { Cabinet = [], Caretaker = true, OutgoingSince = null, Pending = null },
            Politics = c.Politics with { PresidentialPact = new(former, [former], 10, 100, 0, 50, false) }
        };
        Assert.Null(PoliticalMonth.IncumbentId(independent));
        var revised = ClosePoliticalMonth(independent, definition, on);
        var life = revised.Politics!;
        Assert.Null(life.PresidentialPact);
        Assert.NotEmpty(life.Ministers);
        Assert.All(life.Ministers, m =>
        {
            Assert.Equal("Independent", m.Party);
            Assert.Empty(m.Name);
        });
        var detail = life.PartiesDetail!;
        Assert.Empty(detail.Pact.Partners);
        Assert.Empty(detail.Pact.Priorities);
        Assert.Null(detail.Cabinets[^1].Premier);
        Assert.DoesNotContain(detail.Commitments, p => p.Term == detail.Pact.Term && p.Agreed);
        Assert.Equal(former, PoliticalMonth.IncumbentId(revised with { Assembly = c.Assembly }));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CabinetIdentityEndsAllMinisterialPrivilegesAtTheTransferOfPower(string id)
    {
        var c = RegimeCountry(id);
        var original = c.Politics!.PartiesDetail!;
        var next = ReviewOrder(c, new(Invader: "RUS", Occupied: .74, Refuge: "DEU"));
        var order = next.Institutions!.Government!;
        Assert.True(order.Suspended);
        Assert.Null(PoliticalMonth.IncumbentId(next));
        var after = next.Politics!;
        Assert.Empty(after.Ministers);
        Assert.Null(after.Direction);
        Assert.Null(after.PresidentialPact);
        var records = after.PartiesDetail!;
        Assert.Equal(original.Pact.Budget, records.Pact.Budget);
        Assert.Empty(records.Pact.Partners);
        Assert.Equal(next.GovernmentTerm, records.Pact.Term);
        Assert.Equal(order.Authority, records.Cabinets[^1].Arrangement);
        Assert.Equal(original.Cabinets[^1], records.Cabinets[^2]);
        var monthly = ClosePoliticalMonth(next, Scenario.Countries.Single(d => d.Id == id), order.Reviewed.AddMonths(1)).Politics!;
        Assert.Equal(order.Authority, monthly.Agreement);
        Assert.Empty(monthly.PartiesDetail!.Pact.Partners);
        Assert.All(monthly.Ministers, m => Assert.Equal("Independent", m.Party));
        Assert.NotEmpty(c.Politics.Ministers);
    }

    [Theory]
    [InlineData("PRK")]
    [InlineData("COD")]
    public void CabinetIdentityKeepsUnregisteredOpinionOutOfTheRulingCommittee(string id)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var committee = Assert.IsType<ExecutiveCouncil>(order.Committee);
        var opinion = c.Politics!.Parties.Single(p => p.Id == "civic-forum");
        var group = c.Politics.Parties.Single(p => p.Id != opinion.Id);
        Assert.False(opinion.Admitted);
        Assert.Equal(group.Id, committee.Party);
        var stale = WithOrder(c, order with
        {
            Committee = committee with { Party = opinion.Id },
            GoverningParty = opinion.Id
        }) with
        { Politics = c.Politics with { Parties = [opinion with { Support = 98, Admitted = true }, group] } };
        var repaired = ReviewOrder(stale, new(Army: false));
        Assert.Equal(group.Id, repaired.Institutions!.Government!.Committee?.Party);
        if (order.Charter!.Executive == ExecutiveModel.Party)
        {
            Assert.Equal(group.Id, PoliticalMonth.IncumbentId(repaired));
            Assert.False(repaired.Politics!.Parties.Single(p => p.Id == opinion.Id).Admitted);
        }
        var chamber = RegimeCountry("CZE").Assembly! with { Seats = new Dictionary<string, int> { [opinion.Id] = 100 } };
        Assert.Equal(opinion.Id, PoliticalMonth.StrongestOrganization(stale.Politics!.Parties,
            chamber, opinion.Id, current: true)?.Id);
    }
}
