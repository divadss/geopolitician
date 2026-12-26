using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FederalDistrictsPreserveOrdinalPriorityIncludingExactCensusTies()
    {
        foreach (var size in new[] { 4, 17, 83, 435 })
        {
            var people = new Dictionary<string, long> { ["R"] = 100, ["K"] = 80, ["B"] = 100, ["A"] = 80 };
            var expected = people.Keys.Order(StringComparer.Ordinal).ToDictionary(k => k, _ => 1);
            for (int i = expected.Count; i < size; i++)
            {
                var next = expected.MaxBy(x => people[x.Key] / Math.Sqrt(x.Value * (x.Value + 1d)));
                expected[next.Key]++;
            }
            Assert.Equal(expected, FederalElections.Apportion(people, size));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => FederalElections.Apportion(new Dictionary<string, long>(), 4));
    }

    [Fact]
    public void FederalDistrictsUseTheActiveConstitutionAndParticipatingRegions()
    {
        var state = RegimeCountry("USA");
        var country = Scenario.Countries.Single(c => c.Id == state.Id);
        var def = country with { Id = "TST" };
        var plan = def.Assembly!.Map!.Federal!;
        var renewal = def.Charter!.Representation!.Renewal!;
        def.Assembly.Map.Validate(def);
        var poll = def.ExecutiveElectionLaw!.FirstElection;
        var elected = ExecutiveCalendar.Advance(state with { Id = "TST" }, def, poll);
        var result = Assert.IsType<PresidentialResult>(elected.ExecutiveCycle!.Result);
        Assert.Equal(538, result.States.Sum(s => s.Electors.Values.Sum()));
        var order = state.Institutions!.Government!;
        var direct = WithOrder(state, order with { Charter = def.Charter with { Head = HeadSelection.Popular } });
        Assert.Null(ExecutiveCalendar.Advance(direct, def, poll).ExecutiveCycle!.Result);
        var life = state.Politics!;
        var regions = life.Regions.Where(r => r.Id != "US-TX" && r.Id != "US-DC").ToImmutableArray();
        var residents = regions.ToDictionary(r => r.Id, r => r.Eligible);
        var changed = FederalElections.Close(life, new(2000, 5, 1), life.Parties, regions, residents, plan, renewal, 435)!;
        Assert.Equal(435, changed.Districts.Values.Sum());
        Assert.Equal(98, changed.Senators.Count);
        Assert.Empty(changed.SeparateElectors!);
        Assert.False(changed.Districts.ContainsKey("US-TX"));
        var reduced = life with { Regions = regions, Congress = changed };
        var returned = FederalElections.President(reduced, poll, [new("A", "US1", "A"), new("B", "US8", "B")], plan);
        Assert.Equal(533, returned.States.Sum(s => s.Electors.Values.Sum()));
        Assert.Empty(FederalElections.Allocate("US-ME", 2, [], poll, plan).Electors);
        var empty = reduced with { Regions = [.. regions.Select(r => r with { Turnout = 0 })] };
        var (vacancies, ballots) = FederalElections.House(empty, changed, poll, plan);
        Assert.Equal(435, vacancies["vacant"]);
        Assert.All(ballots, b => Assert.Empty(b.Votes));
        var emptyBallot = FederalElections.President(empty, poll, [new("A", "US1", "A"), new("B", "US8", "B")], plan);
        Assert.Empty(emptyBallot.Winner);
        Assert.False(emptyBallot.HouseDecision);
        Assert.All(emptyBallot.States, s => Assert.Empty(s.Electors));
        var bad = plan with { First = plan.Second };
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Federal: bad).Validate(def));
        var incompatible = def with { Charter = def.Charter with { Structure = StateStructure.Unitary } };
        Assert.Throws<InvalidDataException>(() => def.Assembly.Map.Validate(incompatible));
    }

    [Fact]
    public void FederalDistrictsRequireAQuorumAndAnAbsoluteMajorityOfStateDelegations()
    {
        var state = RegimeCountry("USA");
        var life = state.Politics!;
        var poll = new DateOnly(2000, 11, 7);
        var seats = new Dictionary<string, int> { ["NW"] = 1, ["NE"] = 2, ["SW"] = 1, ["SE"] = 2 };
        var congress = new FederalCongress(1990, seats, [new("NW", 1, "US1", 1994), new("NE", 1, "US1", 1994)]);
        static RegionalBallot Return(string id, int first, int second) =>
            new(id, 100, 65, new Dictionary<string, long>(), new Dictionary<string, int> { ["US1"] = first, ["US8"] = second });
        var house = state.Assembly! with { Ballots = [Return("NW", 1, 0), Return("NE", 2, 0)] };
        ElectionCandidate[] slate = [new("A", "US1", "A"), new("B", "US8", "B")];
        var absent = ContingentElection.Count(house, congress, life, slate, 1);
        Assert.False(absent.Quorum);
        Assert.Equal(3, absent.Required);
        house = house with { Ballots = [.. house.Ballots!, Return("SE", 1, 1), Return("SW", 0, 1), Return("OTHER", 1, 0)] };
        var split = ContingentElection.Count(house, congress, life, slate, 1);
        Assert.True(split.Quorum);
        Assert.Equal(4, split.Present);
        Assert.Equal(2, split.Votes["US1"]);
        Assert.Equal(1, split.Votes["US8"]);
        Assert.False(split.Delegations.ContainsKey("SE"));
        Assert.False(split.Delegations.ContainsKey("OTHER"));

        var tally = FederalElections.College([
            new("NW", new Dictionary<string, int> { ["US1"] = 4 }, new Dictionary<string, long> { ["US1"] = 75 }),
            new("SE", new Dictionary<string, int> { ["US8"] = 4 }, new Dictionary<string, long> { ["US8"] = 46 })
        ], poll, slate);
        Assert.True(tally.HouseDecision);
        Assert.Empty(tally.Winner);
        var calendar = Scenario.Countries.Single(c => c.Id == state.Id);
        var due = ContingentElection.FirstVote(poll, calendar.Assembly!.Map!.Federal!);
        Assert.Equal(new DateOnly(2001, 1, 6), due);
        var handover = new DateOnly(2001, 1, 20);
        var cycle = state.ExecutiveCycle! with
        {
            LastElection = poll,
            NextElection = poll.AddYears(4),
            Result = tally,
            Delegation = new(due, handover, FederalElections.Finalists(tally, slate), 4)
        };
        var persisted = JsonSerializer.Deserialize<ExecutiveCycle>(JsonSerializer.Serialize(cycle))!;
        Assert.Equal(due, ExecutiveCalendar.NextChange(persisted));
        var pending = state with { Assembly = house, Politics = life with { Congress = congress }, ExecutiveCycle = persisted };
        var firstVote = ExecutiveCalendar.Advance(pending, calendar, due);
        var first = firstVote.ExecutiveCycle!;
        Assert.False(first.Officeholder.Acting);
        Assert.Empty(first.Result!.Winner);
        Assert.Equal(handover, ExecutiveCalendar.NextChange(first));
        var caretaker = ExecutiveCalendar.Advance(firstVote, calendar, handover);
        Assert.True(caretaker.ExecutiveCycle!.Officeholder.Acting);
        Assert.Equal("US1", caretaker.ExecutiveCycle.Officeholder.PartyId);
        Assert.Empty(caretaker.ExecutiveCycle.Result!.Winner);
        var floor = ExecutiveCalendar.NextChange(caretaker.ExecutiveCycle);
        var agreement = house with
        {
            Ballots = [Return("NW", 1, 0), Return("NE", 2, 0), Return("SE", 2, 0), Return("SW", 0, 1)]
        };
        var decided = ExecutiveCalendar.Advance(caretaker with { Assembly = agreement }, calendar, floor);
        var elected = decided.ExecutiveCycle!;
        Assert.Null(elected.Delegation);
        Assert.False(elected.Officeholder.Acting);
        Assert.Equal("US1", elected.Result!.Winner);
        Assert.Equal(3, elected.Result.Division!.Votes["US1"]);
        Assert.Equal(3, elected.Result.Division.Round);
        Assert.Equal(floor, elected.Officeholder.TermStarted);
        Assert.Equal(poll.AddYears(4), ExecutiveCalendar.NextChange(elected));
    }
}
