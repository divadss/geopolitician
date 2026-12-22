using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void DissolvedMovementCannotRetainSeatsOrBlockTheNextElection()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var assembly = country.Assembly!;
        var size = assembly.Seats.Values.Sum();
        const string dissolved = "former-movement";
        var seats = new Dictionary<string, int>(StringComparer.Ordinal) { [dissolved] = 15 };
        foreach (var (id, count) in assembly.Seats) seats.Add(id, count);
        seats[assembly.Seats.MaxBy(s => s.Value).Key] -= 15;
        var chamber = assembly with { Seats = seats };
        var poll = new DateOnly(2050, 1, 1);
        var life = country.Politics!;
        var profile = life.WithParties(definition);
        var state = country with { Assembly = chamber };
        var full = AssemblyCalendar.Elect(state, profile, poll, null, null, 50);
        var (retained, _) = PoliticalBallots.Count(profile, chamber, life, poll, true);
        var fallback = AssemblyCalendar.Elect(state with { Politics = null }, definition, poll, null, null, 50);
        foreach (var result in new[] { full.Assembly!.Seats, retained, fallback.Assembly!.Seats })
        {
            Assert.Equal(size, result.Values.Sum());
            Assert.DoesNotContain(dissolved, result.Keys);
        }
    }

    [Fact]
    public void PartySystemAccountsAndFlowsBalanceInAllOpeningCountries()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var next = world;
        while (next.Date.Month == 2) next = engine.Advance(next, true);
        Assert.Equal(198, next.Countries.Length);
        var fiji = next.Countries.Single(c => c.Id == "FJI");
        Assert.Equal("fiji-labour-party", fiji.Assembly!.Cabinet![0]);
        Assert.Equal("Alternative vote", fiji.Politics!.System.Method);
        foreach (var country in next.Countries)
        {
            var life = country.Politics!;
            var system = life.PartiesDetail!;
            Assert.Equal(2, system.Samples.Count);
            Assert.Equal(life.Parties.Length * (life.Parties.Length - 1) / 2, system.Relations.Count);
            Assert.All(life.Groups, g => Assert.InRange(g.Participation, 0, 100));
            Assert.InRange(system.Undecided, 1, 35);
            foreach (var p in life.Parties)
            {
                var a = p.Organization!;
                Assert.Equal(100, a.Wings.Sum(w => w.Share), 6);
                Assert.InRange(a.Activists, 0, a.Members);
                Assert.True(a.Debt >= 0 && a.Cash >= 0);
                var before = world.Countries.Single(c => c.Id == country.Id).Politics!.Parties.Single(q => q.Id == p.Id).Organization!;
                Assert.Equal(before.Cash - before.Debt + a.Dues + a.PublicGrant + a.Donations - a.Spending, a.Cash - a.Debt, 5);
                var item = system.Changes.Single(m => m.Party == p.Id);
                Assert.Equal(item.Change, item.Performance + item.Organization + item.Programme + item.Other, 7);
                double Level(OpinionSample s) => s.Support[p.Id] * (1 - s.Undecided / 100);
                Assert.Equal(Level(system.Samples[1]) - Level(system.Samples[0]),
                    system.Flows.Where(f => f.To == p.Id).Sum(f => f.Points) -
                    system.Flows.Where(f => f.From == p.Id).Sum(f => f.Points), 6);
            }
            Assert.All(life.Bills.Where(b => b.Decided != null && b.Division?.Count > 0),
                b => Assert.Equal(b.Yes, b.Division!.Values.Sum()));
        }
    }

    [Fact]
    public void TheRunnerUpCanFormAnAlternativeMajorityAndItsLeaderTakesOffice()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var life = country.Politics!;
        var platform = life.Parties[0].Program;
        var parties = life.Parties.Take(4).Select((p, i) => p with
        {
            Admitted = true,
            Program = platform with { Liberties = i == 0 ? 0 : 90 }
        }).ToImmutableArray();
        string[] ids = [.. parties.Select(p => p.Id)];
        int[] distribution = [82, 62, 37, 19];
        var chamber = country.Assembly! with { Seats = ids.Zip(distribution).ToDictionary() };
        var result = PoliticalBallots.Negotiate(life with { Parties = parties }, chamber, ids, 101);
        Assert.Equal(ids[1], result.Cabinet[0]);
        Assert.Equal(118, result.Cabinet.Sum(id => chamber.Seats[id]));
        Assert.DoesNotContain(ids[0], result.Cabinet);
        var date = life.AsOf.AddDays(result.Delay);
        var nominee = parties[1];
        var pending = chamber with { Pending = new(date, result.Cabinet, new(nominee.Leader.Name, nominee.Id, nominee.Name)) };
        var appointed = AssemblyCalendar.Appoint(country with { Assembly = pending },
            Scenario.Countries.Single(d => d.Id == country.Id), date, null);
        Assert.Equal(ids[1], appointed.Assembly!.Cabinet![0]);
        Assert.Equal(country.GovernmentTerm + 1, appointed.GovernmentTerm);
    }

    [Fact]
    public void JointListClearsThresholdWithoutChangingCountedVotes()
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var life = country.Politics!;
        var values = new double[] { 94, 3, 3 };
        var parties = life.Parties.Take(3).Select((p, i) => p with
        {
            Admitted = true,
            Support = values[i],
            Official = values[i],
            Organization = p.Organization! with { ListPartner = i == 0 ? null : life.Parties[3 - i].Id }
        }).ToImmutableArray();
        var sample = life with
        {
            Parties = parties,
            System = new("D’Hondt", 5, 0, false),
            Regions = [new("r", "R", 100, 100, 80, [.. values], null, null)]
        };
        var (seats, ballots) = PoliticalBallots.Count(sample.WithParties(Scenario.Countries.Single(d => d.Id == country.Id)),
            country.Assembly!, sample, new(2006, 6, 1), false);
        Assert.Equal(200, seats.Values.Sum());
        Assert.Equal(6, seats[parties[1].Id]);
        Assert.Equal(3, Assert.Single(ballots).Votes[parties[2].Id]);
    }

    [Theory]
    [InlineData("Tax reform")]
    [InlineData("Social insurance")]
    [InlineData("Housing")]
    [InlineData("Migration")]
    [InlineData("Clean energy")]
    [InlineData("Trade")]
    [InlineData("Transport")]
    [InlineData("Education")]
    [InlineData("Healthcare")]
    [InlineData("Regional powers")]
    [InlineData("Cooperation")]
    public void PolicyMeasuresTakeEffectOnlyAfterAdoption(string title)
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "CZE");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        CountryState Settle(string status)
        {
            var bill = new Bill(title, world.Date.AddMonths(-1), world.Date, 150, 200, status, 0);
            return ClosePoliticalMonth(country with { Politics = country.Politics! with { Bills = [bill] } },
                definition, world.Date.AddMonths(1));
        }
        var enacted = Settle("Adopted");
        Assert.Equal(0, Settle("Rejected").Effect(title));
        Assert.InRange(enacted.Effect(title), .001, .2);
        Assert.Equal(0, country.Effect(title));
        if (title == "Tax reform") Assert.True(enacted.IncomeTaxRate > country.IncomeTaxRate);
        if (title == "Regional powers") Assert.True(enacted.Institutions!.Practice.Axes.Decentralization > country.Institutions!.Practice.Axes.Decentralization);
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(80, false)]
    public void FailedConfidenceRequiresAnAlternativeMajorityOrAnEarlyElection(int ministers, bool early)
    {
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var life = country.Politics!;
        var model = life.PartiesDetail!;
        var date = new DateOnly(2000, 9, 1);
        var house = country.Assembly! with
        {
            Cabinet = ["CZ2"],
            Confidence = null,
            Seats = new Dictionary<string, int> { ["CZ2"] = ministers, ["CZ5"] = 200 - ministers }
        };
        var crisis = country with
        {
            GovernmentSupport = 0,
            Assembly = house,
            NextElection = date.AddYears(2),
            Politics = life with { PartiesDetail = model with { Pact = model.Pact with { Months = 15, Disputes = 9 } } }
        };
        var result = ClosePoliticalMonth(crisis, definition, date);
        Assert.Equal(date, result.Assembly!.ConfidenceLostOn);
        Assert.Equal(early, result.Assembly.Pending!.Caretaker);
        Assert.Equal(early ? date.AddDays(60) : crisis.NextElection, result.NextElection);
        Assert.Equal(early, result.ElectionCycle!.EarlyElectionCalledOn == date);
        if (!early) Assert.Equal("CZ5", Assert.Single(result.Assembly.Pending.Parties));
    }

    [Fact]
    public void FloorCrossingPreservesSeatsAndTheLastConfirmedBallot()
    {
        var c = February.Value.Countries.Single(x => x.Id == "CZE");
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var life = c.Politics!;
        var close = life.Parties[0].Program;
        var parties = life.Parties.Select((p, i) => p with
        {
            Program = close,
            Cohesion = i == 0 ? 0 : 80
        }).ToImmutableArray();
        var initial = c with { Politics = life with { Parties = parties } };
        var changed = Enumerable.Range(2000, 15).Select(y => ClosePoliticalMonth(initial, definition, new(y, 3, 1)))
            .First(x => x.Politics!.History.Any(e => e.Kind == "Floor crossing"));
        Assert.Equal(200, changed.Assembly!.Seats.Values.Sum());
        Assert.Same(initial.Assembly!.Ballots, changed.Assembly.Ballots);
        Assert.Equal(1, initial.Assembly.Seats[parties[0].Id] - changed.Assembly.Seats[parties[0].Id]);
    }

    [Fact]
    public void APartyPollCannotPromiseAnUnattainableMajorityOfReservedSeats()
    {
        var country = February.Value.Countries.Single(c => c.Id == "NIU");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var life = country.Politics!;
        var model = life.PartiesDetail!;
        var initial = country with
        {
            Politics = life with { PartiesDetail = model with { Pact = model.Pact with { Months = 25 } } }
        };
        Assert.Equal(11, initial.Assembly!.Seats["independent"]);
        foreach (var year in Enumerable.Range(2002, 12))
        {
            var date = new DateOnly(year, 6, 1);
            var scheduled = date.AddYears(1);
            var closed = ClosePoliticalMonth(initial with { NextElection = scheduled }, definition, date);
            Assert.Null(closed.ElectionCycle!.EarlyElectionCalledOn);
            Assert.Equal(scheduled, closed.NextElection);
        }
    }

    [Fact]
    public void PoliticalOpeningAllowsDissolvedPartiesToReturnAfterTwoYears()
    {
        // Use the same competitive institutions but an incumbent with no registered rivals.
        var country = February.Value.Countries.Single(c => c.Id == "CZE");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id) with { Regime = "Electoral autocracy" };
        var life = country.Politics!;
        var incumbent = life.Parties.Single(p => p.Id == "CZ2");
        var closed = new DateOnly(2000, 1, 1);
        var former = new FormerParty("former", "Former party", 40, incumbent.Program, "Dissolution", closed.AddYears(-4), closed);
        var merged = former with { Id = "merged", Name = "Merged party", Reason = "Merger" };
        var initial = country with
        {
            Assembly = country.Assembly! with
            {
                Seats = new Dictionary<string, int> { [incumbent.Id] = 200 },
                Cabinet = [incumbent.Id],
                Confidence = null
            },
            Politics = life with
            {
                Parties = [incumbent with { Support = 100, Base = 100 }],
                Regions = [.. life.Regions.Select(r => r with { Support = [100], Branches = null })],
                PartiesDetail = life.PartiesDetail! with { Archive = [merged, former] }
            }
        };
        var early = ClosePoliticalMonth(initial, definition, closed.AddYears(1)).Politics!;
        Assert.DoesNotContain(early.Parties, p => p.Id == former.Id || p.Id == merged.Id);
        var reopened = ClosePoliticalMonth(initial, definition, closed.AddYears(2)).Politics!;
        Assert.Equal("Restored", reopened.Parties.Single(p => p.Id == former.Id).Organization!.Origin);
        Assert.Equal(merged.Id, Assert.Single(reopened.PartiesDetail!.Archive).Id);
        Assert.Equal(100, reopened.Parties.Sum(p => p.Support), 7);
    }

    [Fact]
    public void OldSavesResumeAndPartyRecordsStayBounded()
    {
        var country = February.Value.Countries.Single(c => c.Id == "GHA");
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var life = country.Politics!;
        Assert.True(life.Parties.Select(p => p.Program.Market).Distinct().Count() > 1);
        var legacy = life with { PartiesDetail = null, Parties = [.. life.Parties.Select(p => p with { Organization = null })] };
        var item = country with { Politics = legacy };
        for (var month = 1; month <= 65; month++)
            item = ClosePoliticalMonth(item, definition, life.AsOf.AddMonths(month));
        var stored = JsonSerializer.Serialize(item.Politics);
        var restored = JsonSerializer.Deserialize<PoliticalLife>(stored)!;
        Assert.Equal(stored, JsonSerializer.Serialize(restored));
        Assert.Equal(60, restored.PartiesDetail!.Samples.Count);
        Assert.All(restored.Parties, p => Assert.NotNull(p.Organization));
        Assert.Contains(restored.Parties, p => p.Organization!.Congress != null);
    }
}
