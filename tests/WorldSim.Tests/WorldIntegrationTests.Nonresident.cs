using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NonresidentPollBeforeTheFirstSurveyUsesCampaignListsAndTheNewDistrictLaw()
    {
        var engine = new WorldEngine(Scenario);
        var definition = engine.PlayableScenario.Countries.Single(d => d.Id == "HRV");
        var state = engine.Create().Countries.Single(c => c.Id == definition.Id);
        Assert.Null(state.Politics);
        Assert.Equal(127, state.Assembly!.OrdinarySize(null));
        Assert.Equal(new DateOnly(2000, 1, 3), state.NextElection);

        AssemblyState Elect(CountryDefinition law, CountryState c) =>
            ElectionCalendar.Advance(c, law, c.NextElection, seed: Scenario.EventSeed).Assembly!;
        var assembly = Elect(definition, state);
        var tally = Assert.IsType<NonresidentTally>(assembly.Nonresident);
        Assert.True(tally.ByTurnout);
        Assert.Equal(460000, tally.Registered);
        Assert.InRange(tally.Votes, 106586, 106588);
        Assert.Equal(5, tally.Reserved);
        Assert.Equal(tally.Reserved, assembly.Seats["HR996"]);
        Assert.Equal(145, assembly.OrdinarySize(null));
        Assert.Equal(145 + tally.Seats, assembly.Seats.Values.Sum());
        var ballots = assembly.Ballots!;
        Assert.Equal(21, ballots.Count);
        Assert.All(ballots, ballot =>
        {
            Assert.Equal(ballot.Turnout, ballot.Votes.Values.Sum());
            Assert.InRange(ballot.Turnout, 1, ballot.Eligible);
        });
        Assert.Equal(NonresidentVoting.Quota(definition.Assembly!.Map!.Nonresident!,
            ballots.Sum(b => b.Turnout), tally.Votes), tally.Seats);
        Assert.InRange(tally.Seats, 1, 14);
        Assert.True(assembly.Seats["HR650"] > assembly.Seats["HR1"]);
        Assert.NotNull(assembly.Pending);
        Assert.DoesNotContain("HR1", assembly.Pending.Parties);
        Assert.Contains("HR660", assembly.Pending.Parties.Concat(assembly.Pending.Confidence?.Parties ?? []));
        Assert.Equal(assembly.Nonresident,
            JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(assembly))!.Nonresident);

        var baseline = definition.PoliticalBaseline!;
        var reverse = definition with
        {
            PoliticalBaseline = baseline with
            {
                Landscape = baseline.Landscape! with
                {
                    Campaign = new(new Dictionary<string, double> { ["HR1"] = 70, ["HR650"] = 30 }, true)
                }
            }
        };
        var alternate = Elect(reverse, state);
        Assert.True(alternate.Seats["HR1"] > alternate.Seats["HR650"]);
        Assert.DoesNotContain("HR660", alternate.Seats.Keys);
        Assert.Equal(tally, alternate.Nonresident);
        var institutions = RegimeCountry("HRV").Institutions!;
        var excluded = Elect(reverse, state with
        {
            Institutions = institutions with { Government = institutions.Government! with { SuppressedParty = "HR1" } }
        });
        Assert.DoesNotContain("HR1", excluded.Seats.Keys);
        Assert.Equal(140 + tally.Seats, excluded.Seats["HR650"]);
        Assert.All(excluded.Ballots!, b => Assert.DoesNotContain("HR1", b.Votes.Keys));
    }

    [Fact]
    public void NonresidentAndReservedSeatsCannotInflateTheFirstDomesticSurvey()
    {
        var state = RegimeCountry("HRV");
        var votes = OpeningContest.DomesticVotes(state.Assembly!.Ballots!);
        var total = votes.Values.Sum();
        Assert.Equal(4, votes.Count);
        foreach (var (id, count) in votes)
        {
            var party = state.Politics!.Parties.Single(p => p.Id == id);
            Assert.Equal(100d * count / total, party.Base, 6);
        }
        Assert.DoesNotContain(state.Politics!.Parties, p => p.Id == "HR996");
    }

    [Fact]
    public void NonresidentQuotaRoundsHalfUpAndCannotCompoundOverMultipleTerms()
    {
        var state = RegimeCountry("HRV");
        var life = state.Politics!;
        var definition = life.WithParties(Scenario.Countries.Single(c => c.Id == state.Id));
        var plan = definition.Assembly!.Map!.Nonresident!;
        Assert.Equal(0, NonresidentVoting.Quota(plan, 0, 1000));
        Assert.Equal(0, NonresidentVoting.Quota(plan, 100, 0));
        Assert.Equal(1, NonresidentVoting.Quota(plan, 1400, 14));
        Assert.Equal(2, NonresidentVoting.Quota(plan, 1400, 15));
        Assert.Equal(14, NonresidentVoting.Quota(plan, 1400, 20000));

        var chamber = state.Assembly!;
        var date = state.NextElection;
        for (var i = 0; i < 4; i++)
        {
            var (seats, ballots) = PoliticalBallots.Count(definition, chamber, life, date, false, 0, out var tally);
            Assert.NotNull(tally);
            Assert.Equal(145 + tally.Seats, seats.Values.Sum());
            Assert.Equal(5, seats["HR996"]);
            Assert.Equal(21, ballots.Count);
            chamber = new(date, seats) { Nonresident = tally };
            Assert.Equal(145, chamber.OrdinarySize(null));
            date = date.AddYears(4);
        }
    }

    [Fact]
    public void NonresidentFixedConstituenciesKeepDomesticBallotsAndExternalVotersSeparate()
    {
        var country = RegimeCountry("PRT");
        var life = country.Politics!;
        var def = life.WithParties(Scenario.Countries.Single(c => c.Id == country.Id));
        var chamber = country.Assembly!;
        var (seats, ballots) = PoliticalBallots.Count(def, chamber, life, country.NextElection, false, 0, out var tally);
        Assert.NotNull(tally);
        Assert.False(tally.ByTurnout);
        Assert.Equal(183550, tally.Registered);
        Assert.InRange(tally.Votes, 1, tally.Registered);
        Assert.Equal(4, tally.Seats);
        Assert.Equal(20, ballots.Count);
        Assert.Equal(226, ballots.Sum(b => b.Seats!.Values.Sum()));
        Assert.Equal(230, seats.Values.Sum());
        var (more, repeat) = PoliticalBallots.Count(def, chamber, life, country.NextElection, false, 20000, out var growth);
        Assert.NotNull(growth);
        Assert.Equal(193550, growth.Registered);
        Assert.True(growth.Votes > tally.Votes);
        Assert.Equal(tally.Seats, growth.Seats);
        Assert.Equal(230, more.Values.Sum());
        Assert.Equal(ballots.Select(b => b.Turnout), repeat.Select(b => b.Turnout));
        Assert.Equal(life.Regions.Sum(r => r.Eligible), ballots.Sum(b => b.Eligible));
        Assert.Equal(230, (new AssemblyState(country.NextElection, seats) { Nonresident = tally }).OrdinarySize(null));

        foreach (var changed in new[]
        {
            life with { System = life.System with { Method = "Sainte-Laguë" } },
            life with { System = life.System with { Act = new(Districts: 17) } },
            life with { Regions = life.Regions.RemoveAt(0) }
        })
        {
            var (replacement, _) = PoliticalBallots.Count(def, chamber, changed, country.NextElection, false, 0, out var legacy);
            Assert.Null(legacy);
            Assert.Equal(230, replacement.Values.Sum());
        }
    }

    [Fact]
    public void ReturnedConstituencyWithoutOpeningCensusRetainsOneVoteAndItsShareOfSeats()
    {
        var country = RegimeCountry("PRT");
        var life = country.Politics!;
        var definition = life.WithParties(Scenario.Countries.Single(c => c.Id == country.Id));
        var district = definition.Regions.MaxBy(r => r.Population)!;
        var after = definition with { Regions = definition.Regions.Remove(district) };
        var original = Assert.Single(life.Regions, r => r.Id == district.Id);
        var (seats, ballots) = PoliticalBallots.Count(after, country.Assembly!, life, country.NextElection, false, 0, out var tally);
        var returned = Assert.Single(ballots, b => b.RegionId == district.Id);
        Assert.NotNull(tally);
        Assert.Equal(183550, tally.Registered);
        Assert.Equal(life.Regions.Sum(r => r.Eligible), ballots.Sum(b => b.Eligible));
        Assert.Equal(original.Eligible, returned.Eligible);
        Assert.Equal(returned.Turnout, returned.Votes.Values.Sum());
        Assert.True(returned.Seats!.Values.Sum() > 0);
        Assert.Equal(226, ballots.Sum(b => b.Seats!.Values.Sum()));
        Assert.Equal(230, seats.Values.Sum());

        var smaller = life with { Regions = life.Regions.Replace(original, original with { Eligible = original.Eligible / 3 }) };
        var (_, fewer) = PoliticalBallots.Count(after, country.Assembly!, smaller, country.NextElection, false);
        var revised = Assert.Single(fewer, b => b.RegionId == district.Id);
        Assert.True(revised.Seats!.Values.Sum() < returned.Seats.Values.Sum());
    }

    [Fact]
    public void NonresidentVoteObeysRestrictionsEnactedAfterTheLastSurvey()
    {
        var country = RegimeCountry("PRT");
        var life = country.Politics!;
        var def = life.WithParties(Scenario.Countries.Single(c => c.Id == country.Id));
        var order = country.Institutions!.Government!;
        var first = life.Parties.Where(p => p.Admitted).MaxBy(p => p.Official)!;
        Assert.Same(life, ElectionField.AtPoll(life, order, def.Charter, country.NextElection));
        var changed = country with
        {
            Institutions = country.Institutions with { Government = order with { SuppressedParty = first.Id } }
        };
        var vote = AssemblyCalendar.Elect(changed, def, changed.NextElection, null, null, 50).Assembly!;
        Assert.NotNull(vote.Nonresident);
        Assert.DoesNotContain(first.Id, vote.Seats.Keys);
        Assert.All(vote.Ballots!, r => Assert.DoesNotContain(first.Id, r.Votes.Keys));
        Assert.Equal(230, vote.Seats.Values.Sum());
        Assert.True(life.Parties.Single(p => p.Id == first.Id).Admitted);
    }

    [Fact]
    public void NonresidentDistrictsRejectInvalidRegistersAndDoubleCounting()
    {
        var croatia = Scenario.Countries.Single(c => c.Id == "HRV");
        var map = croatia.Assembly!.Map!;
        var plan = map.Nonresident!;
        var roll = plan.Abroad[0];
        map.Validate(croatia);
        void Reject(NonresidentDistricts altered) =>
            Assert.Throws<InvalidDataException>(() => (map with { Nonresident = altered }).Validate(croatia));
        Reject(plan with { Abroad = [roll with { Registered = -1 }] });
        Reject(plan with { Abroad = [roll with { ValidVotes = roll.Registered + 1 }] });
        Reject(plan with { Abroad = [roll with { Support = new Dictionary<string, double> { ["HR996"] = 100 } }] });
        Reject(plan with { ReservedGroup = "HR1" });
        var areas = plan.Areas!.ToArray();
        areas[0] = new Dictionary<string, double>(areas[0]) { ["HR-01"] = .4 };
        Reject(plan with { Areas = areas });
    }
}
