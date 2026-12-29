using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void AgeStopsAtDeathWithoutChangingEarlierReportsOrANewLife()
    {
        var end = new DateOnly(2021, 1, 2);
        var holder = new OfficeHolder(4, 1, new(1956, 2, 2), end, "deceased", "parliament", 2, 0, 40, 35, 18)
        {
            Dead = end
        };
        Assert.Equal(63, holder.Age(end.AddYears(-1)));
        Assert.Equal(64, holder.Age(end));
        Assert.Equal(64, holder.Age(end.AddYears(5)));
        Assert.Equal(64, (holder with { Dead = null }).Age(end.AddYears(5)));
        var fresh = holder with { Status = "opposition", Dead = null, Born = end.AddYears(-36) };
        Assert.Equal(41, fresh.Age(end.AddYears(5)));
    }

    private static WorldState ChangeCrown(WorldState world, CrownState crown)
    {
        var c = world.Countries[^1];
        var g = c.Institutions!.Government!;
        return world with
        {
            Countries = world.Countries.SetItem(world.Countries.Length - 1, c with
            { Institutions = c.Institutions with { Government = g with { Crown = crown } } })
        };
    }

    [Theory]
    [InlineData("absolute", true)]
    [InlineData("parliamentCrown", false)]
    public void CrownAccessionOnlyEndsTheMandateOfTheSovereignAndARegentCannotTakeIt(string form, bool rules)
    {
        var engine = new WorldEngine(Scenario);
        var (world, _) = Found(engine, Prague with { Form = form, Route = rules ? "dynasty" : "royalCharter" });
        var former = world.Countries[^1].Institutions!.Government!.Crown!;
        Assert.NotNull(former.Heir);
        var next = former with
        {
            Acceded = world.Date.AddDays(1),
            Age = 17,
            Generation = former.Generation + 1,
            Regency = Regency.Minority
        };
        var first = Calendar(engine, ChangeCrown(world, next));
        if (!rules)
        {
            Assert.Equal(Office(world).Leader.Mandate, Office(first).Leader.Mandate);
            Assert.Equal("office", Office(first).Leader.Status);
            return;
        }
        Assert.Equal("deceased", Office(first).Leader.Status);
        Assert.Equal(first.Date, Office(first).Leader.Dead);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(first, Submit(first, "inherit", confirm: true)));
        var endRegency = ChangeCrown(first, next with { Age = 18, Regency = Regency.None });
        var successor = Calendar(engine, engine.Govern(endRegency, Submit(endRegency, "inherit", confirm: true)).World);
        Assert.Equal("office", Office(successor).Leader.Status);
        Assert.Equal(next.Acceded, Office(successor).Leader.Acceded);
        Assert.Equal(2, Office(successor).Leader.Generation);
        Assert.Null(Office(successor).Leader.Dead);
        Assert.Equal(18, Office(successor).Leader.Age(successor.Date));
        Assert.Equal(2, Office(successor).Terms.Length);
        Assert.Equal(first.Date, Office(successor).Terms[0].Closing!.On);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(successor, Submit(world, "resign", confirm: true)));
    }

    [Fact]
    public void ANewCareerMustEarnAnElectoralMandateAndCanRegisterOrJoinAnOppositionParty()
    {
        var engine = new WorldEngine(Scenario);
        var (world, _) = Found(engine, Prague);
        world = Until(engine, world, world.Date.AddMonths(1));
        var office = Office(world);
        var old = ChangeOffice(world, office with { Leader = office.Leader with { Born = world.Date.AddYears(-116) } });
        var dead = Calendar(engine, old, world.Date.AddMonths(1).DayNumber - world.Date.DayNumber);
        Assert.Equal("deceased", Office(dead).Leader.Status);
        Assert.Equal(world.Countries[^1].GovernmentTerm + 1, dead.Countries[^1].GovernmentTerm);
        var start = Calendar(engine, engine.Govern(dead, Submit(dead, "career", confirm: true)).World);
        var country = start.Countries[^1];
        Assert.Null(Office(start).Party);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(start, Submit(start, "campaign")));
        var group = country.Politics!.Parties.First(p => PlayerAuthority.OppositionParty(country, p));
        var join = Calendar(engine, engine.Govern(start, Submit(start, "join", group.Id)).World);
        Assert.Equal(group.Id, Office(join).Party);
        Assert.Equal("opposition", Office(join).Leader.Status);
        var register = Calendar(engine, engine.Govern(start, Submit(start, "party", option: "regional")).World);
        var slate = Office(register).Party;
        Assert.NotNull(slate);
        Assert.Equal(0, Office(register).Leader.Capital);
        Assert.Equal(country.Politics.Parties.Length + 1, register.Countries[^1].Politics!.Parties.Length);
        var runner = Calendar(engine, engine.Govern(register, Submit(register, "campaign")).World);
        Assert.True(Office(runner).Leader.Campaigning);
        Assert.Equal("opposition", Office(runner).Leader.Status);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(runner, Submit(runner, "tax", value: 15)));
        var winner = runner.Countries[^1];
        winner = winner with
        {
            GovernmentTerm = winner.GovernmentTerm + 1,
            Institutions = winner.Institutions! with { Government = winner.Institutions.Government! with { GoverningParty = slate } }
        };
        var result = Calendar(engine, runner with { Countries = runner.Countries.SetItem(runner.Countries.Length - 1, winner) });
        Assert.Equal("office", Office(result).Leader.Status);
        Assert.Equal(2, Office(result).Leader.Generation);
        Assert.Equal("election", Office(result).Terms[^1].Entry);
        Assert.Equal(2, Office(result).Terms.Length);
    }
}
