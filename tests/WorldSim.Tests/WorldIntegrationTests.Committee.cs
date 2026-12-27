using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CHN", 7)]
    [InlineData("VNM", 19)]
    [InlineData("CUB", 24)]
    [InlineData("LAO", 9)]
    [InlineData("PRK", 10)]
    public void CommitteeSeparatesPartyOfficeAndStateMandate(string id, int seats)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government!;
        var committee = Assert.IsType<ExecutiveCouncil>(g.Committee);
        Assert.Equal(seats, committee.Seats);
        Assert.Equal(seats, committee.ReformSeats + committee.ConservativeSeats);
        Assert.Equal(committee.Party, Assert.Single(c.Politics!.Parties, p => p.Admitted).Id);
        Assert.Equal(committee, JsonSerializer.Deserialize<ExecutiveCouncil>(JsonSerializer.Serialize(committee)));
        Assert.True(committee.NextCongress > g.Reviewed);
        Assert.True(committee.StateElection > g.Reviewed);
        Assert.True(committee.Surveillance > 0);
        Assert.True(g.Influence!.Actual.Party > 0);
        Assert.Null(c.ExecutiveCycle);
        Assert.Equal(id == "PRK", committee.Basis == LeadershipBasis.Family);
        Assert.Null(g.Crown);
    }

    [Theory]
    [InlineData("SAH")]
    [InlineData("CZE")]
    public void PartyOfficeCanConferTheStateMandateWhileTheCouncilHasItsOwnTerm(string id)
    {
        var definition = Scenario.Countries.Single(d => d.Id == "SAH") with { Id = id };
        var current = RegimeCountry("SAH") with { Id = id };
        var g = current.Institutions!.Government!;
        var office = Assert.IsType<ExecutiveCouncil>(g.Committee);
        Assert.True(g.Charter!.Leadership!.ExOfficio);
        Assert.Equal(29, office.Seats);
        Assert.Equal(18, g.Charter.Leadership.CouncilMonths);
        Assert.Equal(office.Congress.AddYears(3), office.NextCongress);
        Assert.Equal(DateOnly.MaxValue, office.StateElection);
        Assert.Equal(office.LeadershipSince, office.StateSince);
        Assert.True(office.JointOffice);
        var date = g.Reviewed.AddMonths(1);
        var initial = current.Assembly! with { Election = date.AddMonths(-18) };
        var government = g with { Cooldown = 4, Committee = office with { Congress = initial.Election } };
        var before = WithOrder(current with { Assembly = initial }, government);
        var events = System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>();
        CountryState Step(CountryState state, int seed = 2000, bool war = false) =>
            RegimeCalendar.Review(definition, state, new(Army: false, Fighting: war), date, seed, events);
        Assert.Equal(initial.Election, Step(before, war: true).Assembly!.Election);
        var quiet = Step(before);
        Assert.Equal(date, quiet.Assembly!.Election);
        Assert.Equal(51, quiet.Assembly.Seats[office.Party]);
        Assert.All(quiet.Assembly.Ballots!, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
        Assert.Equal(current.GovernmentTerm, quiet.GovernmentTerm);
        Assert.Equal(office.StateSince, quiet.Institutions!.Government!.Committee!.StateSince);
        Assert.Single(events, e => e.Type == "constitutional_poll");
        var withdrawn = WithOrder(before, government with
        {
            Charter = g.Charter with { Leadership = g.Charter.Leadership with { CouncilMonths = 0 } }
        });
        Assert.Equal(initial.Election, Step(withdrawn).Assembly!.Election);
        var life = current.Politics!;
        var dying = current with { Politics = life with { Power = life.Power with { Leader = life.Power.Leader with { Health = 0 } } } };
        var succession = Enumerable.Range(1, 200).Select(i => Step(WithOrder(dying, government), i))
            .First(s => s.Institutions!.Government!.Committee?.LeadershipSince == date);
        var next = succession.Institutions!.Government!.Committee!;
        Assert.True(next.JointOffice);
        Assert.Equal(date, next.StateSince);
        Assert.Equal(DateOnly.MaxValue, next.StateElection);
        Assert.Equal(date, succession.NationalOffice!.InOfficeSince);
        Assert.Equal(current.GovernmentTerm + 1, succession.GovernmentTerm);
        Assert.Null(succession.NationalOffice.Name);
    }

    [Fact]
    public void PartyOfficeCannotRequireTwoIncompatibleMandates()
    {
        var rules = new LeadershipRules { ExOfficio = true };
        var charter = new ConstitutionalRules(ExecutiveModel.Party, HeadSelection.PartyCongress, 60) { Leadership = rules };
        charter.Validate("XYZ");
        Assert.Throws<InvalidDataException>(() => (rules with { Separate = true }).Validate("XYZ"));
        Assert.Throws<InvalidDataException>(() => (rules with { StateLimit = 1 }).Validate("XYZ"));
        Assert.Throws<InvalidDataException>(() => (rules with { CouncilMonths = 2 }).Validate("XYZ"));
        Assert.Throws<InvalidDataException>(() => (charter with { Executive = ExecutiveModel.Presidential }).Validate("XYZ"));
    }

    [Fact]
    public void CommitteeTermLimitTransfersTheStatePostWithoutCallingAPartyCongress()
    {
        var c = RegimeCountry("CHN");
        var g = c.Institutions!.Government!;
        var date = g.Reviewed.AddMonths(1);
        var committee = g.Committee! with { StateElection = date, StateTerms = 2 };
        Assert.Equal(2, g.Charter!.Leadership!.StateLimit);
        var before = WithOrder(c, g with { Committee = committee, Cooldown = 2 });
        var next = ReviewOrder(before, new(Army: false, Intelligence: 65));
        var after = next.Institutions!.Government!.Committee!;
        Assert.Equal(date, next.NationalOffice!.InOfficeSince);
        Assert.Equal(1, after.StateTerms);
        Assert.False(after.JointOffice);
        Assert.Equal(committee.LeadershipSince, after.LeadershipSince);
        Assert.Equal(committee.NextCongress, after.NextCongress);
        Assert.Equal(c.GovernmentTerm, next.GovernmentTerm);
        Assert.Equal(date.AddYears(5), after.StateElection);
        Assert.Null(next.ExecutiveCycle);
        Assert.Equal(DateOnly.MaxValue, RegimeCountry("TKM").Institutions!.Government!.Committee!.StateElection);
    }

    [Fact]
    public void CommitteeVotesRenewGenerationsWithoutChangingTheNumberOfSeats()
    {
        var g = RegimeCountry("VNM").Institutions!.Government!;
        var council = g.Committee!;
        var date = council.NextCongress;
        var unchanged = council with { AverageAge = 68, ReformSeats = 0 };
        var rested = ExecutiveCommittee.Renew(unchanged, g.Charter!.Leadership!, date, 90, .75);
        Assert.InRange(rested.Turnover, 1, council.Seats);
        Assert.True(rested.AverageAge < 68);
        Assert.True(rested.ReformSeats > 0);
        Assert.Equal(rested.Seats, rested.ReformSeats + rested.ConservativeSeats);
        Assert.Equal(date.AddYears(5), rested.NextCongress);
        var reformers = council with { ReformSeats = council.Seats };
        Assert.True(ExecutiveCommittee.Vote(reformers, LeadershipMotion.Reform, date, 50, _ => .5).Passed);
        Assert.False(ExecutiveCommittee.Vote(unchanged, LeadershipMotion.Reform, date, 50, _ => .5).Passed);
        Assert.True(ExecutiveCommittee.Monitoring(95, 80, 12) > ExecutiveCommittee.Monitoring(24, 80, 12));
        Assert.True(ExecutiveCommittee.Monitoring(95, 80, 12) > ExecutiveCommittee.Monitoring(95, 22, 75));
    }

    [Fact]
    public void CommitteeDeadlockCreatesAnActingCouncilAndCanEndInAnInterimGovernment()
    {
        var c = RegimeCountry("LAO");
        var g = c.Institutions!.Government!;
        var office = g.Committee!;
        var life = c.Politics!;
        var broken = c with
        {
            Politics = life with
            {
                Parties = [.. life.Parties.Select(p => p with { Cohesion = 0 })],
                Power = life.Power with { Stability = 8, Loyalty = 0, Leader = life.Power.Leader with { Health = 0 } }
            }
        };
        CountryState Step(int vacancy, int seed) => ReviewOrder(WithOrder(broken, g with
        {
            Committee = office with { Vacancy = vacancy },
            Cooldown = 4,
            SecurityLoyalty = 0
        }), new(Army: false), seed);
        var initial = Step(0, 7).Institutions!.Government!;
        Assert.Equal(1, initial.Committee!.Vacancy);
        Assert.Equal(0, initial.Influence!.Actual.Head);
        var collapsed = Enumerable.Range(1, 150).Select(seed => Step(6, seed))
            .First(x => x.Institutions!.Government!.Authority == RegimeState.Interim);
        Assert.Null(collapsed.Institutions!.Government!.Committee);
        Assert.Null(collapsed.Institutions.Government.LastCoup);
        Assert.Equal(DateOnly.MaxValue, collapsed.NextElection);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("BRA")]
    public void CommitteeMonopolyCanFormOutsideOriginalPartyStatesAndEndsAfterReopening(string id)
    {
        var initial = RegimeCountry(id);
        var g = initial.Institutions!.Government!;
        var life = initial.Politics!;
        var charter = new ConstitutionalRules(ExecutiveModel.Presidential, HeadSelection.Popular, 90);
        var order = g with
        {
            Authority = "Personalist rule",
            Charter = charter,
            Level = RegimeState.Closed,
            Form = charter.Form,
            System = charter.System,
            ElectoralBias = 28,
            Offset = 5,
            Cooldown = 0
        };
        var axes = initial.Institutions.Practice.Axes with { Competition = 10, ExecutiveChecks = 18, CivilLiberties = 14 };
        var country = initial with
        {
            Politics = life with
            {
                Power = life.Power with { MediaControl = 96, Loyalty = 87, Competition = 10, CrisisMonths = 0 },
                Parties = [.. life.Parties.Select(p => p with { Admitted = true, Support = 51, Cohesion = 75 })]
            },
            Institutions = initial.Institutions with
            {
                Practice = initial.Institutions.Practice with { Axes = axes },
                Government = order
            }
        };
        var day = order.Reviewed.AddMonths(1);
        var party = Enumerable.Range(1, 10000)
            .Where(seed => RandomEventCalendar.Sample(seed, day, "constitution/party monopoly", id) < .002)
            .Select(seed => ReviewOrder(country, new(Army: false), seed))
            .First(x => x.Institutions!.Government!.Charter?.Executive == ExecutiveModel.Party);
        var s = party.Institutions!.Government!;
        Assert.NotNull(s.Committee);
        Assert.Equal(DateOnly.MaxValue, party.NextElection);
        Assert.Single(party.Politics!.Parties, p => p.Admitted);
        Assert.NotNull(DevelopmentPlanning.Review(party, day));
        Assert.Equal(1, s.PartyTerms);
        Assert.Equal(s.Committee.Party, Assert.Single(party.Assembly!.Cabinet!));
        Assert.False(party.Assembly.Provisional);
        var bill = new Bill("Education", day, null, 0, 0, "Proposed", 0);
        var following = ClosePoliticalMonth(party with { Politics = party.Politics with { Bills = [bill] } },
            Scenario.Countries.Single(d => d.Id == id), day.AddMonths(1));
        Assert.Single(following.Politics!.Parties, p => p.Admitted);
        Assert.Equal(day.AddMonths(1), following.Politics.Bills.Single(b => b.Title == "Education").Decided);
        var opened = ReviewOrder(WithOrder(party, s with
        {
            Level = RegimeState.Electoral,
            Charter = charter,
            Authority = RegimeState.Civil,
            Cooldown = 4
        }), new(Army: false));
        Assert.Null(opened.Institutions!.Government!.Committee);
        Assert.Null(DevelopmentPlanning.Review(opened, day.AddMonths(1)));
        var free = ClosePoliticalMonth(opened, Scenario.Countries.Single(d => d.Id == id), day.AddMonths(2));
        Assert.True(free.Politics!.Parties.Count(p => p.Admitted) > 1);
    }

    [Fact]
    public void CommitteeLeadershipCanChangeHandsInsideTheRulingPartyWithoutAnArmy()
    {
        var c = RegimeCountry("VNM");
        var g = c.Institutions!.Government!;
        var bureau = g.Committee!;
        var life = c.Politics!;
        var day = g.Reviewed.AddMonths(1);
        var crisis = WithOrder(c, g with
        {
            Cooldown = 5,
            SecurityLoyalty = 18,
            Protest = 72,
            Committee = bureau with { Concentration = 30, NextCongress = day.AddYears(2) }
        }) with
        {
            Politics = life with { Power = life.Power with { Stability = 16, CrisisMonths = 4, Loyalty = 4 } }
        };
        var chosen = Enumerable.Range(1, 2000).Where(i =>
                RandomEventCalendar.Sample(i, day, "constitution/leadership challenge", c.Id) < .02)
            .Select(i => ReviewOrder(crisis, new(Army: false, Intelligence: 0), i))
            .First(x => x.Institutions!.Government!.History.Any(r => r.Reason == "Palace coup"));
        var result = chosen.Institutions!.Government!;
        Assert.Null(result.LastCoup);
        Assert.Equal(day, result.Committee!.LeadershipSince);
        Assert.Equal(bureau.Generations + 1, result.Committee.Generations);
        Assert.Equal(bureau.Party, result.Committee.Party);
        Assert.False(result.Military);
        Assert.False(result.Suspended);
    }

    [Fact]
    public void CommitteeDoesNotTurnADynastyIntoAMonarchyOrImposeItAfterWithdrawalOfSupport()
    {
        var c = RegimeCountry("PRK");
        var g = c.Institutions!.Government!;
        var life = c.Politics!;
        var end = c with
        {
            Politics = life with
            {
                Power = life.Power with
                {
                    Leader = life.Power.Leader with { Health = 0 },
                    Loyalty = 100
                }
            }
        };
        ExecutiveCouncil Next(int confidence)
        {
            var next = Enumerable.Range(1, 100).Select(i => ReviewOrder(WithOrder(end, g with
            {
                Committee = g.Committee! with { FamilySupport = confidence },
                SecurityLoyalty = 100,
                Cooldown = 3
            }), new(Army: false), i)).First(x => x.Institutions!.Government!.Committee?.Generations == 1);
            Assert.False(next.Institutions!.Government!.Monarchy);
            Assert.Null(next.Institutions.Government.Crown);
            return next.Institutions.Government.Committee!;
        }
        Assert.Equal(LeadershipBasis.Family, Next(90).Basis);
        Assert.Equal(LeadershipBasis.Collective, Next(8).Basis);
    }
}
