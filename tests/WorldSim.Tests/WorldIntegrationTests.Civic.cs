using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AllSuccessorProfilesRetainPhysicalGeographyAndCurrencyButNoInheritedTreaties()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        JsonElement Profile(Scenario scenario, WorldState snapshot, string id)
        {
            var profile = HistoricalViews.Find(scenario, snapshot, id);
            Assert.NotNull(profile);
            return JsonSerializer.SerializeToElement(profile, ScenarioLoader.JsonOptions);
        }
        var regions = 0;
        var states = 0;
        foreach (var plan in engine.Initiatives().Where(p => p.Members.Length == 1))
        {
            var successor = new Independence(plan.Id, plan.Name, plan.Flag, plan.Members[0], [.. plan.Regions], world.Date);
            var split = world with { Constitution = new([], [successor], []) };
            var scenario = Scenario.At(split);
            var currency = Scenario.Countries.Single(c => c.Id == successor.Parent).CurrencyId;
            var national = Profile(scenario, split, plan.Id);
            Assert.Equal("Independent state", national.GetProperty("identity").GetProperty("status").GetString());
            Assert.Equal(currency, national.GetProperty("currency").GetProperty("id").GetString());
            Assert.Equal(0, national.GetProperty("assurances").GetArrayLength());
            Assert.Equal(0, national.GetProperty("organizations").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, national.GetProperty("religion").ValueKind);
            states++;
            foreach (var region in successor.Regions)
            {
                var old = Profile(Scenario, world, region);
                var revised = Profile(scenario, split, region);
                Assert.Equal(old.GetProperty("terrain").GetRawText(), revised.GetProperty("terrain").GetRawText());
                Assert.Equal(plan.Name, revised.GetProperty("identity").GetProperty("administration").GetString());
                Assert.Equal(currency, revised.GetProperty("currency").GetProperty("id").GetString());
                Assert.NotEqual(plan.Name, old.GetProperty("identity").GetProperty("administration").GetString());
                regions++;
            }
        }
        Assert.Equal(58, states);
        Assert.Equal(151, regions);
        Assert.Equal("Geographic area", Profile(Scenario, world, "BRT").GetProperty("identity").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("MLT")]
    [InlineData("IRL")]
    public void TransferablePartyVoteCanWinMultipleSeatsInEachRegion(string id)
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == id);
        var life = country.Politics!;
        var definition = life.WithParties(Scenario.Countries.Single(c => c.Id == id));
        var (seats, ballots) = PoliticalBallots.Count(definition, country.Assembly!, life, world.Date.AddDays(1), false);
        var winner = life.Parties.MaxBy(p => ballots.Sum(b => b.Votes.GetValueOrDefault(p.Id)))!.Id;
        var share = ballots.Sum(b => b.Votes.GetValueOrDefault(winner)) / (double)ballots.Sum(b => b.Turnout);
        Assert.Equal(country.Assembly!.Seats.Values.Sum(), seats.Values.Sum());
        Assert.Contains(ballots, b => b.Seats?.GetValueOrDefault(winner) > 1);
        Assert.InRange(seats[winner] / (double)seats.Values.Sum(), share - .12, share + .12);
        if (id == "MLT") Assert.True(seats[winner] > seats.Values.Sum() / 2);
    }

    [Fact]
    public void TransferableListsRetainSurplusesAndTransferOnlyEliminatedRemainders()
    {
        var country = February.Value.Countries.Single(c => c.Id == "MLT");
        var life = country.Politics!;
        var entry = life.Parties[0];
        PoliticalParty Party(string id, int votes, int market) => entry with
        {
            Id = id,
            Program = entry.Program with { Market = market },
            Admitted = true,
            Support = votes,
            Official = votes,
            PreferenceVotes = 0
        };
        var ballot = life with
        {
            Parties = [Party("A", 42, 0), Party("B", 46, 100), Party("C", 12, 10)],
            Regions = [new("district", "Test", 100, 100, 100, [42, 46, 12], null, null)]
        };
        var chamber = new AssemblyState(new(2000, 1, 1), new Dictionary<string, int> { ["A"] = 2, ["B"] = 1 });
        var definition = ballot.WithParties(Scenario.Countries.Single(c => c.Id == "MLT"));
        var (seats, ballots) = PoliticalBallots.Count(definition, chamber, ballot, new(2100, 1, 1), false);
        Assert.Equal(100, ballots.Single().Votes.Values.Sum());
        // A and B have 16 and 20 after the two whole Droop quotas.
        // Enough second preferences transfer from C to A to reverse the lead.
        var district = ballots.Single().Seats!;
        Assert.Equal(2, district["A"]);
        Assert.Equal(1, district["B"]);
        // Three parties contested the election and only A and B won seats.
        // Malta awards the national first-preference winner a one-seat majority.
        Assert.Equal(2, seats["A"]);
        Assert.Equal(3, seats["B"]);
        var amended = ballot with { System = ballot.System with { Act = new(Method: "Transferable vote") } };
        var (ordinary, _) = PoliticalBallots.Count(definition, chamber, amended, new(2100, 1, 1), false);
        Assert.Equal(2, ordinary["A"]);
        Assert.Equal(1, ordinary["B"]);
    }

    private static CountryState ClosePoliticalMonth(CountryState country, CountryDefinition definition, DateOnly date)
    {
        var model = new PoliticalMonth(definition, country, date, Scenario.EventSeed, ImmutableArray.CreateBuilder<WorldEvent>());
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        return model.Close(definition.Regions.Select(r => (r, regions[r.Id], r.Population)));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("USA")]
    [InlineData("IRL")]
    public void PaidSupportIncreasesBallotWeightsBeforeAndAfterMonthlyPolling(string id)
    {
        var world = February.Value;
        var definition = Scenario.Countries.Single(c => c.Id == id);
        var before = world.Countries.Single(c => c.Id == id);
        var party = before.Politics!.Parties.Where(p => p.Admitted).MaxBy(p => p.Support)!;
        var order = new InterventionOrder(Guid.NewGuid(), Guid.NewGuid(), id, "party", 20_000, 1, 1, Party: party.Id);
        var plan = new WorldEngine(Scenario).Intervene(world, order, new(true, 1, []));
        var after = plan.World.Countries.Single(c => c.Id == id);
        Assert.Same(before.Assembly, after.Assembly);
        Assert.Equal(party.Support + 10, after.Politics!.Parties.Single(p => p.Id == party.Id).Support, 6);
        var history = after.Politics.PartiesDetail!;
        Assert.Equal(party.Support + 10, history.Samples[^1].Support[party.Id], 6);
        Assert.Equal(before.Politics.PartiesDetail!.Samples.Count, history.Samples.Count);
        Assert.Equal(party.Support, before.Politics.PartiesDetail.Samples[^1].Support[party.Id], 6);
        long Count(CountryState c)
        {
            var life = c.Politics!;
            var (_, ballots) = PoliticalBallots.Count(life.WithParties(definition), c.Assembly!, life, life.AsOf.AddDays(1), false);
            return ballots.Sum(b => b.Votes.GetValueOrDefault(party.Id));
        }
        Assert.True(after.Politics.Parties.Single(p => p.Id == party.Id).Official > party.Official);
        Assert.All(after.Politics.Regions, r => Assert.Equal(100d, r.Support.Sum(), 7));
        Assert.True(Count(after) > Count(before));
        var date = world.Date.AddMonths(1);
        Assert.True(Count(ClosePoliticalMonth(after, definition, date)) > Count(ClosePoliticalMonth(before, definition, date)));
    }

    [Fact]
    public void OrdinaryBillsWaitForValidMandatesButPermanentCouncilsCanStillDecide()
    {
        var world = February.Value;
        var def = Scenario.Countries.Single(c => c.Id == "CZE");
        var country = world.Countries.Single(c => c.Id == def.Id);
        var bill = new Bill("Social insurance", world.Date, null, 0, 0, "Proposed", 0);
        country = country with { Politics = country.Politics! with { Bills = [bill] } };
        var suspended = country with { Assembly = null, ElectionCycle = country.ElectionCycle! with { SuspendedOn = world.Date } };
        var provisional = country with { Assembly = country.Assembly! with { Provisional = true } };
        var annulled = provisional with { ElectionCycle = country.ElectionCycle! with { RerunOrderedOn = world.Date } };
        foreach (var blocked in new[] { suspended, provisional, annulled })
        {
            var held = ClosePoliticalMonth(blocked, def, new(2000, 8, 1));
            Assert.Equal(bill, Assert.Single(held.Politics!.Bills));
            var returned = held with { Assembly = country.Assembly, ElectionCycle = country.ElectionCycle };
            var renewed = ClosePoliticalMonth(returned, def, new(2000, 9, 1));
            Assert.Equal(200, Assert.Single(renewed.Politics!.Bills).Total);
        }
        var council = ClosePoliticalMonth(country with { Assembly = null, ElectionCycle = null },
            def with { Assembly = null, ElectionLaw = null }, new(2000, 3, 1));
        Assert.Equal(100, Assert.Single(council.Politics!.Bills).Total);
    }

    [Fact]
    public void ChangingTradeBlocRestartsNegotiationsButCannotChangeRatifiedFederation()
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        var world = engine.ReviewConstitution(opening with { Date = opening.Date.AddDays(1) });
        var plan = world.Constitution!.Processes.Single(p => p.Id == "USE");
        var blocs = world.Blocs!.Value;
        var eu = blocs.Single(b => b.Id == "EU");
        var first = eu.Members[0];
        var smaller = eu with { Members = eu.Members.Remove(first) };
        var federation = new Federation("USE", plan.Name, "eu", eu.Members, world.Date, first, 60, .15);
        WorldState Review(string stage, EconomicBloc bloc, int year)
        {
            var prior = plan with { Stage = stage, Years = 4 };
            return engine.ReviewConstitution(world with
            {
                Date = new(year, 2, 2),
                Blocs = blocs.Replace(eu, bloc),
                Constitution = new([prior], [], stage == "Federation" ? [federation] : [])
            });
        }
        var reset = Review("Negotiations", smaller, 2001).Constitution!.Processes.Single(p => p.Id == "USE");
        Assert.Equal("Monitoring", reset.Stage);
        Assert.DoesNotContain(first, reset.Members);
        Assert.InRange(reset.Years, 0, 1);
        var ratified = Review("Ratified", smaller, 2001).Constitution!.Processes.Single(p => p.Id == "USE");
        Assert.Equal(eu.Members.ToArray(), ratified.Members.ToArray());
        var live = Review("Federation", smaller, 2001).Constitution!;
        Assert.Equal(first, Assert.Single(live.Federations).Chair);
        Assert.Equal(eu.Members.Length, live.Processes.Single(p => p.Id == "USE").Mandates.Length);
        var dissolved = eu with { Dissolved = world.Date.AddYears(1), Members = [] };
        Assert.Equal(eu.Members[1], Assert.Single(Review("Federation", dissolved, 2004).Constitution!.Federations).Chair);
    }
}
