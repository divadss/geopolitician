using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState CabinetFixture(string id, bool coalition = false, double market = 90, double rights = 5)
    {
        var c = RegimeCountry(id);
        var life = c.Politics!;
        var lead = life.Parties.First(p => p.Admitted);
        var partner = life.Parties.First(p => p.Admitted && p != lead);
        var programme = new Manifesto(market, 100 - market, 100 - market, 5, 5, 5, 5, 5, 5, rights, 5, 95);
        var seats = new Dictionary<string, int> { [lead.Id] = coalition ? 40 : 70, [partner.Id] = coalition ? 60 : 30 };
        return c with
        {
            Assembly = new(life.AsOf, seats, coalition ? [lead.Id, partner.Id] : [lead.Id]),
            GovernmentTerm = c.GovernmentTerm + 1,
            Politics = life with
            {
                Parties = [lead with { Program = programme, Support = 20 },
                    partner with { Program = programme with { Liberties = 90, Market = 50 }, Support = 80 }]
            }
        };
    }

    private static CountryState CloseCabinet(CountryState c, int month = 1) =>
        PoliticalDirection.Close(c, February.Value.Date.AddMonths(month), 42, ImmutableArray.CreateBuilder<WorldEvent>());

    [Theory]
    [InlineData("CZE")]
    [InlineData("HUN")]
    [InlineData("IND")]
    public void MandateUsesTheIncumbentAndPivotalPartnersRatherThanPolls(string country)
    {
        var c = CabinetFixture(country);
        var lead = c.Politics!.Parties[0];
        var partner = c.Politics.Parties[1];
        Assert.True(PoliticalDirection.Incompatible(lead, partner));
        Assert.False(PoliticalDirection.Incompatible(partner, partner));
        var majority = CloseCabinet(c);
        var direction = majority.Politics!.Direction!;
        Assert.Equal(lead.Id, direction.Party);
        Assert.Equal("Extremist", direction.Intent.Character);
        Assert.True(direction.Pressure > .2);
        Assert.True(direction.FirstHundred(direction.Since.AddDays(99)));
        Assert.False(direction.FirstHundred(direction.Since.AddDays(100)));
        var coalition = CloseCabinet(CabinetFixture(country, true));
        Assert.True(coalition.Politics!.Direction!.Veto);
        Assert.Equal(0, coalition.Politics.Direction.Pressure);
        Assert.Equal(coalition.Institutions!.Practice.Ownership, c.Institutions!.Practice.Ownership);
        Assert.True(ReviewOrder(majority, new()).Institutions!.Practice.Axes.ExecutiveChecks <
            ReviewOrder(coalition, new()).Institutions!.Practice.Axes.ExecutiveChecks);
        var outgoing = c.Assembly! with { Caretaker = true, OutgoingSince = c.Politics.AsOf };
        var caretaker = CloseCabinet(c with { Assembly = outgoing });
        var limited = Assert.IsType<GovernmentDirection>(caretaker.Politics!.Direction);
        Assert.Equal(lead.Id, limited.Party);
        Assert.Equal(0, limited.Power);
        Assert.Equal(0, limited.Pressure);
        var independent = CloseCabinet(c with { Assembly = outgoing with { OutgoingSince = null } });
        Assert.Null(PoliticalMonth.IncumbentId(independent));
        Assert.Null(independent.Politics!.Direction);
    }

    [Fact]
    public void MandateSeparatesEconomicRadicalismFromAttacksOnElections()
    {
        var left = CabinetFixture("CZE", market: 5, rights: 90);
        var right = CabinetFixture("CZE", market: 95, rights: 90);
        var a = CloseCabinet(left);
        var b = CloseCabinet(right);
        Assert.Equal("Radical", a.Politics!.Direction!.Intent.Character);
        Assert.Equal(0, a.Politics.Direction.Pressure);
        Assert.Equal(0, b.Politics!.Direction!.Pressure);
        Assert.True(a.Politics.Direction.Controls > b.Politics.Direction.Controls);
        var opening = left.Institutions!.Practice.Ownership.Industry;
        var nationalized = a.Institutions!.Practice.Ownership.Industry;
        var privatized = b.Institutions!.Practice.Ownership.Industry;
        Assert.True(nationalized.Public > opening.Public);
        Assert.True(privatized.Public < opening.Public);
        Assert.Equal(opening.Total, nationalized.Total, 10);
        Assert.Equal(opening.Total, privatized.Total, 10);
        Assert.Equal(opening.Common, privatized.Common);
        Assert.Equal(opening.Cooperative, nationalized.Cooperative);
    }

    [Fact]
    public void MandateDraftReformRequiresAnArmyAndWorksInBothDirections()
    {
        var c = CabinetFixture("CZE");
        var first = February.Value.Date.AddMonths(1);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = PoliticalDirection.Close(c, first, 42, events, true);
        Assert.Null(next.Politics!.Direction!.Draft);
        var date = Enumerable.Range(4, 240).Select(first.AddMonths)
            .First(d => RandomEventCalendar.Sample(42, d, "service reform", c.Id) < .03);
        Assert.Null(PoliticalDirection.Close(next, date, 42, events).Politics!.Direction!.Draft);
        var drafted = PoliticalDirection.Close(next, date, 42, events, true);
        Assert.True(drafted.Politics!.Direction!.Draft);
        var lead = drafted.Politics.Parties[0];
        var revised = drafted with
        {
            Politics = drafted.Politics with
            {
                Parties = drafted.Politics.Parties.SetItem(0, lead with { Program = lead.Program with { Defence = 5 } })
            }
        };
        var later = Enumerable.Range(1, 240).Select(date.AddMonths)
            .First(d => RandomEventCalendar.Sample(42, d, "service reform", c.Id) < .03);
        Assert.False(PoliticalDirection.Close(revised, later, 42, events, true).Politics!.Direction!.Draft);
    }

    [Fact]
    public void MandateLegacySaveStartsWithoutAnElectionShock()
    {
        var c = CabinetFixture("IND");
        var initial = CloseCabinet(c with { Politics = c.Politics! with { Direction = null } });
        var direction = initial.Politics!.Direction!;
        Assert.Equal(0, direction.MarketShock);
        Assert.Equal(0, direction.Distance);
        Assert.False(direction.Review(direction.Since.AddMonths(1)));
    }

    [Fact]
    public void MandateShockFadesAndLosingPowerDoesNotInstantlyRestoreRights()
    {
        var c = CloseCabinet(CabinetFixture("CZE"));
        var start = c.Politics!.Direction!;
        Assert.True(start.MarketShock > 0);
        for (var month = 2; month <= 20; month++) c = CloseCabinet(c, month);
        var before = c.Politics!.Direction!;
        Assert.Equal(before, JsonSerializer.Deserialize<GovernmentDirection>(JsonSerializer.Serialize(before)));
        Assert.True(before.MarketShock < .02 * start.MarketShock);
        Assert.True(before.Appointments > start.Appointments && before.Capture > .15);
        var challenger = c.Politics.Parties[1];
        var changed = c with
        {
            GovernmentTerm = c.GovernmentTerm + 1,
            Assembly = new(February.Value.Date.AddMonths(21), new Dictionary<string, int> { [challenger.Id] = 100 }, [challenger.Id])
        };
        var first = CloseCabinet(changed, 21);
        var after = first.Politics!.Direction!;
        Assert.Equal(0, after.Pressure);
        Assert.True(after.Recovery > 0 && after.Capture > 0 && after.Capture < before.Capture);
        Assert.True(ReviewOrder(first, new()).Institutions!.Practice.Axes.ExecutiveChecks >
            first.Institutions!.Practice.Axes.ExecutiveChecks);
    }
}
