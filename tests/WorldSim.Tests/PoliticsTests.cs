using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PoliticsTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    private static WorldState Month(WorldEngine engine, WorldState world)
    {
        var date = world.Date.AddMonths(1);
        while (world.Date < date) world = engine.Advance(world, true);
        return world;
    }

    [Fact]
    public void SmallAssembliesCountActualMembersAndRequireASecondDecision()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = Month(engine, engine.Create());
        var bill = new Bill("Public investment", world.Date, null, 0, 0, "Proposed", 0);
        foreach (var (id, seats) in new[] { ("FSM", 14), ("TON", 30), ("VAT", 7), ("MCO", 18) })
        {
            var country = world.Countries.Single(c => c.Id == id);
            var def = scenario.Countries.Single(c => c.Id == id);
            var regions = def.Regions.Select(r => (r, world.Regions.Single(s => s.Id == r.Id), r.Population)).ToArray();
            var state = country with { Politics = country.Politics! with { Bills = [bill] } };
            for (int seed = 0; seed < 12; seed++)
            {
                var result = new PoliticalMonth(def, state, world.Date.AddMonths(1), seed,
                    ImmutableArray.CreateBuilder<WorldEvent>()).Close(regions);
                var vote = result.Politics!.Bills[0];
                Assert.Equal(seats, vote.Total);
                Assert.Equal(vote.Yes, vote.Division!.Values.Sum());
                if (id == "FSM")
                {
                    Assert.Equal(vote.Yes >= 10, vote.DelegationsYes.HasValue);
                    Assert.Equal(vote.DelegationsYes >= 3, vote.Status == "Adopted");
                }
                if (id is "TON" or "MCO")
                {
                    Assert.Equal(vote.Yes > seats / 2, vote.Assent.HasValue);
                    Assert.Equal(vote.Assent == true, vote.Status == "Adopted");
                }
            }
        }
    }

    [Fact]
    public void TheFirstClosePreservesHistoricalAnchorsAndSeparatesPerceptions()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var first = Month(engine, opening);
        Assert.All(opening.Countries, c => Assert.Null(c.Politics));
        var all = first.Countries.ToDictionary(c => c.Id, c => c.Politics!);
        Assert.Equal(198, all.Count);
        Assert.Equal("Theocracy", all["VAT"].Power.Regime);
        Assert.Equal("Appointed commission", all["VAT"].System.Method);
        Assert.Equal("Federal Congress", all["FSM"].Power.Pillar);
        Assert.Equal("Royal cabinet", all["TON"].Power.Pillar);
        Assert.Equal("Prince", all["MCO"].Power.Pillar);
        Assert.Equal("Interim self-government", all["PSX"].Power.Regime);
        Assert.DoesNotContain(scenario.Countries, c => c.Regime == "Unspecified");
        Assert.Equal("Absolute monarchy", all["BRN"].Power.Regime);
        foreach (var id in "AND ATG BHS BLZ DMA GRD KIR KNA LCA LIE MHL NRU PLW SMR TUV VCT WSM".Split(' '))
        {
            var definition = scenario.Countries.Single(c => c.Id == id);
            Assert.NotNull(definition.ElectionLaw);
            Assert.NotNull(definition.Assembly);
            Assert.True(definition.ModeledPolitics);
            Assert.Equal("Electoral democracy", all[id].Power.Regime);
        }
        foreach (var life in all.Values)
        {
            Assert.Equal(first.Date, life.AsOf);
            Assert.Equal(100, life.Parties.Sum(p => p.Support), 7);
            Assert.Equal(100, life.Parties.Sum(p => p.Poll), 7);
            Assert.Equal(100, life.Groups.Sum(g => g.Share), 7);
            Assert.Equal(100, life.Power.Blocs.Sum(b => b.Influence), 7);
            Assert.All(life.Regions, r => Assert.Equal(100, r.Support.Sum(), 7));
            Assert.All(life.Bills, b => Assert.Equal("Proposed", b.Status));
            Assert.Equal(0, life.Payroll);
        }
        var north = first.Countries.Single(c => c.Id == "PRK");
        var access = Assert.IsType<AccessState>(north.Access);
        Assert.True(access.Isolation > first.Countries.Single(c => c.Id == "CHN").Access!.Isolation);
        Assert.True(access.ExchangePremium > 1);
        Assert.True(access.FinancialAccess < .05);
        Assert.Equal(access, JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(north))!.Access);
        var closed = scenario.Countries.Where(c => c.Regime == "Closed autocracy").Select(c => all[c.Id].Power).ToArray();
        Assert.True(closed.Select(p => p.Lobby).Distinct().Count() >= 3);
        Assert.NotEqual("Trade unions", all["PRK"].Power.Lobby);
        Assert.All(closed, power => Assert.Contains(power.Blocs, bloc => bloc.Name == power.Lobby));
        Assert.DoesNotContain(all["PRK"].Parties, p => p.Name == "Civic forum");
        Assert.Equal("Non-competitive selection", all["PRK"].System.Method);
        Assert.Contains(all["PRK"].Power.Blocs, b => b.Name == "Party officials");
        Assert.Equal("Dynastic succession", scenario.Countries.Single(c => c.Id == "PRK").Institutions!.Succession);
        var czechia = all["CZE"];
        Assert.Equal(85, czechia.Parties.Single(p => p.Id == "CZ5").Program.Market);
        Assert.Equal(70, czechia.Parties.Single(p => p.Id == "CZ2").Program.Welfare);
        Assert.Equal(81, czechia.Senate!.Values.Sum());
        Assert.InRange(czechia.Turnout, 64, 82);
        Assert.True(all["AUS"].Turnout > all["JPN"].Turnout);
        Assert.Equal("Absolute monarchy", all["SAU"].Power.Regime);
        Assert.DoesNotContain(all["SAU"].Parties, p => p.Admitted);
        Assert.Single(all["CHN"].Parties, p => p.Admitted);
        Assert.Equal("Military government", all["MMR"].Power.Regime);
        Assert.True(all["PRK"].Power.Declared - all["PRK"].Power.Approval > 5);
        Assert.True(all["PRK"].Power.MediaControl > czechia.Power.MediaControl);
        var saved = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(first.Countries.Single(c => c.Id == "CZE")))!;
        Assert.Equal(JsonSerializer.Serialize(czechia), JsonSerializer.Serialize(saved.Politics));
        var second = Month(engine, first);
        Assert.Contains(second.Countries, c => c.Politics!.Bills.Any(b => b.Status == "Adopted"));
        var third = Month(engine, second);
        Assert.Contains(third.Countries, c => c.Politics!.Payroll != 0);
        Assert.All(czechia.Bills, b => Assert.Null(b.Decided));
    }

    [Fact]
    public void ReformsMoveGraduallyAndCabinetSupportHasMemory()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = Month(engine, engine.Create());
        var country = world.Countries.Single(c => c.Id == "DEU");
        var def = scenario.Countries.Single(d => d.Id == country.Id);
        var life = country.Politics!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = world.Date.AddMonths(1);
        var bill = new Bill("Executive powers", world.Date.AddMonths(-1), world.Date, 400, 669, "Adopted", 0);
        CountryState Settle(double approval, Bill proposal)
        {
            var changed = country with { GovernmentSupport = approval, Politics = life with { Bills = [proposal] } };
            return new PoliticalMonth(def, changed, next, 2000, events)
                .Close(def.Regions.Select(r => (r, world.Regions.Single(s => s.Id == r.Id), r.Population)));
        }
        var weak = Settle(0, bill);
        var strong = Settle(100, bill with { Status = "Rejected" });
        Assert.InRange(strong.Politics!.Memory - weak.Politics!.Memory, .01, 9.001);
        Assert.True(weak.Politics!.Bills[0].Implementation is > 0 and < 1);
        Assert.True(weak.Institutions!.Practice.Axes.Competition < country.Institutions!.Practice.Axes.Competition);
        Assert.Equal(country.Institutions.Practice.Axes, strong.Institutions!.Practice.Axes);
        Assert.Contains(events, e => e.Id == weak.Institutions.LastChangeId);
        Assert.Equal(country.Assembly, weak.Assembly);
        Assert.NotEqual(strong.Politics.Parties[0].Support, weak.Politics.Parties[0].Support);
    }

    [Fact]
    public void DivisorsAndThresholdsChangeRepresentationWithoutLosingSeats()
    {
        Dictionary<string, double> votes = new() { ["A"] = 51, ["B"] = 31, ["C"] = 16, ["D"] = 2 };
        var dhondt = PoliticalBallots.Divide(votes, 5, 0);
        var sainte = PoliticalBallots.Divide(votes, 5, 0, true);
        Assert.Equal(3, dhondt["A"]);
        Assert.Equal(2, sainte["B"]);
        Assert.Equal(5, sainte.Values.Sum());
        var threshold = PoliticalBallots.Divide(votes, 200, 5);
        Assert.DoesNotContain("D", threshold.Keys);
        Assert.Equal(200, threshold.Values.Sum());
    }

    [Fact]
    public void BallotsUseCurrentOpinionAndKeepDistrictAndChamberTotals()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = Month(engine, engine.Create());
        foreach (var id in new[] { "CZE", "FRA", "DEU", "SWE", "AUS", "IRL", "USA", "JPN", "CHN" })
        {
            var country = world.Countries.Single(c => c.Id == id);
            var life = country.Politics!;
            var definition = life.WithParties(scenario.Countries.Single(c => c.Id == id));
            var chamber = country.Assembly!;
            var poll = new DateOnly(2031, 5, 1);
            var (seats, ballots) = PoliticalBallots.Count(definition, chamber, life, poll, false);
            if (definition.Assembly?.Map?.Mixed is { } mixed)
            {
                Assert.Equal(mixed.Direct, ballots.Sum(b => b.Seats!.Values.Sum()));
                Assert.Equal(seats.Values.Sum(), mixed.Direct + ballots.Sum(b => b.ListSeats!.Values.Sum()));
                Assert.InRange(seats.Values.Sum(), mixed.Total, mixed.Total + mixed.Direct);
            }
            else Assert.Equal(life.System.Act?.Seats ?? chamber.Seats.Values.Sum(), seats.Values.Sum());
            Assert.All(ballots, b =>
            {
                Assert.Equal(b.Turnout, b.Votes.Values.Sum());
                Assert.InRange(b.Turnout, 0, b.Eligible);
            });
            if (id != "CZE") continue;
            var challenger = life.Parties.Single(p => p.Id == "CZ6");
            var swing = life with { Parties = [.. life.Parties.Select(p => p with { Official = p.Id == challenger.Id ? 100 : 0 })] };
            var elected = AssemblyCalendar.Elect(country with { Politics = swing }, definition, poll, null, null, 50);
            Assert.Equal(challenger.Id, elected.LegislativeWinner?.PartyId);
            Assert.Equal(200, elected.Assembly!.Seats[challenger.Id]);
            Assert.Equal(challenger.Leader.Name, elected.Assembly.Pending?.Nominee.Name);
        }
    }

    [Fact]
    public void AnInternalSuccessionAndPartySplitCanOccurWithoutAScheduledElection()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var first = Month(engine, engine.Create());
        var date = new DateOnly(2002, 1, 1);
        CountryState Settle(CountryState country, int seed)
        {
            var def = scenario.Countries.Single(d => d.Id == country.Id);
            var month = new PoliticalMonth(def, country, date, seed, ImmutableArray.CreateBuilder<WorldEvent>());
            return month.Close(def.Regions.Select(r => (r, first.Regions.Single(s => s.Id == r.Id), r.Population)));
        }
        var saudi = first.Countries.Single(c => c.Id == "SAU");
        var life = saudi.Politics!;
        var retired = life.Power.Leader with { Age = 85 };
        // A royal household follows its own calendar. Retirement in a party
        // committee must not generate a second claimant to the same throne.
        var royal = Settle(saudi with { Politics = life with { Power = life.Power with { Leader = retired } } }, 42);
        Assert.Null(royal.Politics!.Power.Contest);
        var order = royal.Institutions!.Government!;
        var dying = order.Crown! with { Age = 110 };
        var definition = scenario.Countries.Single(d => d.Id == royal.Id);
        var inherited = RegimeCalendar.Review(definition, royal with
        {
            Institutions = royal.Institutions with { Government = order with { Crown = dying, Cooldown = 2 } }
        }, new(Army: false), date, 42, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal(1, inherited.Institutions!.Government!.Crown!.Generation);
        Assert.Equal(date, inherited.NationalOffice!.InOfficeSince);
        Assert.Null(inherited.Politics!.Power.Contest);

        // A non-royal system without a scheduled poll can still conduct an
        // internal leadership contest with the same population and economy.
        var appointed = saudi with
        {
            NationalOffice = new(retired.Name, first.Date),
            Institutions = saudi.Institutions! with
            {
                Government = order with
                {
                    Form = "Republic",
                    Level = RegimeState.Restricted,
                    Authority = "Personalist rule",
                    Charter = new(ExecutiveModel.Presidential, HeadSelection.Appointment, 69),
                    Crown = null
                }
            },
            Politics = life with { Power = life.Power with { Leader = retired } }
        };
        var successor = Settle(appointed, 42);
        Assert.NotNull(successor.Politics!.Power.Contest);
        Assert.Null(successor.Politics.Power.Contest.Winner);
        for (var i = 0; i < 3; i++)
        {
            date = date.AddMonths(1);
            successor = Settle(successor, 42);
        }
        Assert.NotNull(successor.Politics!.Power.Contest!.Winner);
        Assert.NotEqual(retired.Name, successor.Politics!.Power.Leader.Name);
        date = new DateOnly(2002, 1, 1);
        Assert.Equal(successor.NationalOffice?.Name, successor.Politics.Power.Leader.Name);
        var czechia = first.Countries.Single(c => c.Id == "CZE");
        var divided = czechia.Politics! with { Parties = [.. czechia.Politics!.Parties.Select(p => p with { Cohesion = 15 })] };
        var seed = Enumerable.Range(0, 1000).First(s => RandomEventCalendar.Sample(s, date, "entry", "CZE") < .03);
        var split = Settle(czechia with { Politics = divided }, seed);
        Assert.Contains(split.Politics!.History, r => r.Kind == "Party split");
        Assert.Equal(100, split.Politics.Parties.Sum(p => p.Support), 7);
        Assert.Equal(czechia.Assembly, split.Assembly);

        // A small party with no seats and a compatible programme is
        // absorbed in January, before the regular review of defections.
        var host = divided.Parties.First(p => czechia.Assembly!.Seats.ContainsKey(p.Id) &&
            p.Admitted && p.Organization != null && p.Support > 1);
        var former = host with
        {
            Id = "unseated",
            Name = "Unseated party",
            Support = .1,
            Poll = .1,
            Base = .1,
            Organization = host.Organization! with { WeakMonths = 24 }
        };
        var merging = divided with
        {
            Regions = [.. divided.Regions.Select(r => r with { Support = r.Support.Add(0) })],
            Parties = [.. divided.Parties.Select(p => p == host
                ? p with { Support = p.Support - .1, Base = p.Base - .1, Poll = p.Poll - .1 } : p), former]
        };
        var absorbed = Settle(czechia with { Politics = merging }, seed);
        Assert.Contains(absorbed.Politics!.History, r => r.Date == date && r.Kind == "Merger" && r.Detail.Contains(former.Name, StringComparison.Ordinal));
        Assert.DoesNotContain(absorbed.Politics.History, r => r.Date == date && r.Kind == "Floor crossing");
        Assert.DoesNotContain(absorbed.Politics.Parties, p => p.Id == former.Id);
        Assert.Equal(czechia.Assembly, absorbed.Assembly);
    }
}
