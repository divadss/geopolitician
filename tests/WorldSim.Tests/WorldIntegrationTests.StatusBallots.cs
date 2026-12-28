using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState RegionalPetition(string parent, string area, string? recipient = null)
    {
        var world = February.Value;
        var date = new DateOnly(2002, 2, 2);
        var movement = new RegionalMovement("REG-" + area, parent, area, "Region", .7, .8, .7, .6, .5, 85, .05,
            0, 6, "Petition", null, 0, 0, 5, recipient, Transit: true);
        var petition = new StatusBallot(area, parent, movement.Name, movement.Id, recipient, date, date,
            "Petition", null, true, [], []);
        var state = world.Security! with
        {
            Disputes = [],
            Administration = [],
            Occupations = [],
            ContestedControl = [],
            CivilConflicts = [],
            Displacement = [],
            DefensePacts = []
        };
        if (recipient != null)
            state = state with
            {
                DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                    .Add(BilateralDiplomacy.Key(parent, recipient), new(95, 95))
            };
        return world with
        {
            Date = date,
            Security = state,
            Events = [],
            Countries = [.. world.Countries.Select(c => c.Id != parent && c.Id != recipient ? c : c with
            {
                GovernmentSupport = 90, Assembly = null,
                Politics = c.Politics! with
                {
                    Turnout = 71, Power = c.Politics.Power with { Stability = 72, Competition = 80, Legitimacy = 70 },
                    Regions = [.. c.Politics.Regions.Select(r => r.Id != area ? r : r with { Turnout = 71 })]
                }
            })],
            Constitution = new([], [], [])
            {
                Order = TerritorialOrder.Empty with { Movements = [movement], Ballots = [petition] }
            }
        };
    }

    private static StatusBallot Poll(WorldState world) => Assert.Single(world.Constitution!.Order!.Ballots!.Value);

    [Theory]
    [InlineData("CZE", "CZ-71")]
    [InlineData("DEU", "DE-HE")]
    public void ARegionalPetitionNeedsAnObservedVoteAndAnEffectiveGovernmentMandate(string parent, string area)
    {
        var engine = new WorldEngine(Scenario);
        var world = RegionalPetition(parent, area);
        WorldState Next(WorldState prior) => engine.ReviewStatusBallots(prior with { Date = prior.Date.AddMonths(3), Events = [] });
        var authorized = Next(world);
        Assert.Equal("Authorized", Poll(authorized).Stage);
        Assert.Equal(3, Poll(authorized).Observers.Length);
        Assert.DoesNotContain(parent, Poll(authorized).Observers);
        Assert.Null(Poll(Next(authorized)).Vote);
        var interrupted = Next(authorized with
        {
            Countries = [.. authorized.Countries.Select(c => c.Id == parent ? c with { GovernmentTerm = c.GovernmentTerm + 1 } : c)]
        });
        Assert.Equal("Mandate changed", Poll(interrupted).Reason);
        Assert.Null(Poll(interrupted).Vote);
        var restored = JsonSerializer.Deserialize<TerritorialOrder>(JsonSerializer.Serialize(authorized.Constitution!.Order));
        var vote = Next(Next(authorized with { Constitution = authorized.Constitution with { Order = restored } }));
        Assert.Equal("Certified", Poll(vote).Stage);
        var result = Poll(vote).Vote!;
        Assert.True(result.Yes > result.No);
        Assert.Equal(result.Cast, result.Yes + result.No + result.Invalid);
        Assert.InRange(result.Cast, 1, result.Electorate - result.Inaccessible);
        Assert.Empty(vote.Constitution!.States);
        var approved = Next(vote);
        Assert.Equal("Ratified", Poll(approved).Stage);
        Assert.True(Assert.Single(Poll(approved).Decisions).Approved);
        Assert.Same(approved, engine.ReviewStatusBallots(approved));
        var before = approved.Countries.Sum(c => c.Development?.Observation.Population ?? 0);
        var effective = engine.ReviewConstitution(approved);
        Assert.Equal("Enacted", Poll(effective).Stage);
        var newId = Poll(effective).Movement;
        Assert.Single(effective.Constitution!.States, s => s.Id == newId);
        Assert.Equal(before, effective.Countries.Sum(c => c.Development?.Observation.Population ?? 0));
        Assert.Single(effective.Countries, c => c.Id == newId);
        Assert.Equal(Poll(vote).Vote, Poll(effective).Vote);
    }

    [Fact]
    public void OccupationDisplacementAndUnrepresentedVotersInterruptARegionalPoll()
    {
        var world = RegionalPetition("CZE", "CZ-71");
        var engine = new WorldEngine(Scenario);
        var date = world.Date.AddMonths(3);
        var occupation = world.Security! with
        {
            Occupations = [new("CZ-71", "CZE", "DEU", "test", "war", "battle", world.Date)]
        };
        var occupied = engine.ReviewStatusBallots(world with { Date = date, Security = occupation });
        Assert.Equal(date, Poll(occupied).Interrupted);
        Assert.Empty(Poll(occupied).Decisions);
        var displaced = world.Security! with { Displacement = [new("CZ-71", "CZ-64", 400_000)] };
        var interrupted = engine.ReviewStatusBallots(occupied with { Date = date.AddMonths(3), Security = displaced });
        Assert.Equal("Voters cannot reach polling stations", Poll(interrupted).Reason);
        var quiet = engine.ReviewStatusBallots(interrupted with { Date = date.AddMonths(6), Security = world.Security });
        Assert.Equal(quiet.Date, Poll(quiet).QuietSince);
        var tooEarly = engine.ReviewStatusBallots(quiet with { Date = date.AddMonths(9) });
        Assert.NotNull(Poll(tooEarly).Interrupted);
        var resumed = engine.ReviewStatusBallots(tooEarly with { Date = date.AddMonths(12) });
        Assert.Null(Poll(resumed).Interrupted);
        Assert.Equal("Authorized", Poll(resumed).Stage);
        var outcome = engine.ReviewStatusBallots(resumed with
        {
            Date = resumed.Date.AddMonths(6),
            Security = world.Security! with { Displacement = [new("CZ-71", "CZ-64", 30_000)] }
        });
        var result = Poll(outcome).Vote!;
        Assert.True(result.Displaced > result.Inaccessible);
        Assert.True(result.Inaccessible > 0);
        Assert.True(result.Cast <= result.Electorate - result.Inaccessible);
    }

    [Fact]
    public void TheQuarterlyReviewIsLiveAndARecountRetainsTheOriginalBallots()
    {
        const string area = "CZ-71";
        var world = RegionalPetition("CZE", area);
        var engine = new WorldEngine(Scenario);
        var authorized = engine.Advance(world with { Date = world.Date.AddMonths(3).AddDays(-1) }, true);
        Assert.Equal("Authorized", Poll(authorized).Stage);
        Assert.Single(authorized.Events, e => e.Type == "territorial_vote");
        var following = engine.Advance(authorized, true);
        Assert.Equal(Poll(authorized), Poll(following));
        Assert.DoesNotContain(following.Events, e => e.Type == "territorial_vote");
        var date = authorized.Date.AddMonths(6);
        var order = authorized.Constitution!.Order!;
        var ballot = order.Movements[0];
        var district = authorized.Regions.Single(r => r.Id == area);
        var swing = 7 * (RandomEventCalendar.Sample(Scenario.EventSeed, date, "territorial-vote-support", area) - .5);
        var support = 49.12 - swing - .12 * (50 - district.Satisfaction) + 7 * ballot.Dependency;
        var close = authorized with
        {
            Date = date,
            Constitution = authorized.Constitution with
            {
                Order = order with { Movements = [ballot with { Support = support }] }
            }
        };
        var narrow = engine.ReviewStatusBallots(close);
        Assert.Equal("Recount", Poll(narrow).Stage);
        var certified = engine.ReviewStatusBallots(narrow with { Date = date.AddMonths(3) });
        Assert.Equal("Certified", Poll(certified).Stage);
        Assert.Equal(Poll(narrow).Vote, Poll(certified).Vote);
        Assert.Equal(Poll(narrow).Observers, Poll(certified).Observers);
        var low = engine.ReviewStatusBallots(authorized with
        {
            Date = date,
            Countries = [.. authorized.Countries.Select(c => c.Id != "CZE" ? c : c with
            {
                Politics = c.Politics! with
                {
                    Turnout = 5, Power = c.Politics.Power with { Legitimacy = 5 },
                    Regions = [.. c.Politics.Regions.Select(r => r.Id != area ? r : r with { Turnout = 5 })]
                }
            })]
        });
        Assert.Equal("Turnout below quorum", Poll(low).Reason);
        Assert.Equal("Rejected", Poll(low).Stage);
    }

    [Fact]
    public void PeaceTermsOpenAPetitionWithoutChangingSovereigntyByThemselves()
    {
        var world = RegionalPetition("CZE", "CZ-71");
        var order = world.Constitution!.Order!;
        var movement = order.Movements[0] with { PeaceYear = world.Date.Year, Support = 98 };
        var proposed = world with
        {
            Date = world.Date.AddDays(-1),
            Constitution = world.Constitution with { Order = order with { Movements = [movement], Ballots = null } }
        };
        var engine = new WorldEngine(Scenario);
        var next = engine.Advance(proposed, true);
        var petition = Poll(next);
        Assert.Equal("Petition", petition.Stage);
        Assert.True(petition.PeaceSettlement);
        Assert.Null(petition.Recipient);
        Assert.Null(petition.Vote);
        Assert.Equal(proposed.Countries.Length, next.Countries.Length);
        Assert.Single(next.Events, e => e.Type == "territorial_vote");
    }

    [Fact]
    public void PublicStatusNeverReleasesFuturePollsOrUndisclosedForeignFunding()
    {
        var world = RegionalPetition("CZE", "CZ-71");
        var order = world.Constitution!.Order!;
        var hidden = order with
        {
            Movements = [order.Movements[0] with { PeaceYear = world.Date.Year + 1, FundingUsd = 5, Sponsor = "POL" }],
            Ballots = [Poll(world) with { Vote = new(world.Date.AddDays(1), 100, 0, 0, 60, 30, 1) }]
        };
        var filtered = Server.TerritorialViews.PublicOrder(world with
        {
            Constitution = world.Constitution with { Order = hidden },
            Security = null
        })!.Order!;
        Assert.Empty(filtered.Ballots!.Value);
        var movement = Assert.Single(filtered.Movements);
        Assert.Null(movement.Sponsor);
        Assert.Equal(0, movement.FundingUsd);
        Assert.DoesNotContain("PeaceYear", JsonSerializer.Serialize(movement));
        Assert.Same(world.Constitution, Server.TerritorialViews.PublicOrder(world));
    }

    [Fact]
    public void BothGovernmentsAndTheElectorateMustAgreeToAccession()
    {
        var world = RegionalPetition("CZE", "CZ-71", "POL");
        var engine = new WorldEngine(Scenario);
        var first = engine.ReviewStatusBallots(world with { Date = world.Date.AddMonths(3) });
        Assert.Equal(2, Poll(first).Decisions.Length);
        Assert.DoesNotContain("POL", Poll(first).Observers);
        var noBorder = engine.ReviewStatusBallots(first with
        {
            Date = first.Date.AddMonths(6),
            Security = first.Security! with
            {
                Administration = [new("PL-DS", "POL", "DEU", "DEU", "transfer", first.Date, "test", "DEU"),
                    new("PL-OP", "POL", "DEU", "DEU", "transfer", first.Date, "test", "DEU")]
            }
        });
        Assert.Equal("No shared land border", Poll(noBorder).Reason);
        Assert.Null(Poll(noBorder).Vote);
        var voted = engine.ReviewStatusBallots(first with { Date = first.Date.AddMonths(6) });
        var objection = engine.ReviewStatusBallots(voted with
        {
            Date = voted.Date.AddMonths(3),
            Security = world.Security! with
            {
                DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty.Add(BilateralDiplomacy.Key("CZE", "POL"), new(10, -70))
            }
        });
        Assert.Equal("Declined", Poll(objection).Stage);
        Assert.DoesNotContain(objection.Security!.Administration!.Value, a => a.RegionId == "CZ-71");
        var certified = engine.ReviewStatusBallots(voted with { Date = voted.Date.AddMonths(3) });
        var effective = engine.ReviewConstitution(certified);
        Assert.Equal("Enacted", Poll(effective).Stage);
        Assert.Equal("POL", effective.Security!.Administration!.Value.Single(a => a.RegionId == "CZ-71").Sovereign);
        Assert.Empty(effective.Constitution!.States);
        var held = first.Constitution!.Order!;
        var lost = engine.ReviewStatusBallots(first with
        {
            Date = voted.Date,
            Constitution = first.Constitution with { Order = held with { Movements = [held.Movements[0] with { Support = 10 }] } }
        });
        Assert.Equal("Rejected", Poll(lost).Stage);
        Assert.Equal("No local majority", Poll(lost).Reason);
        Assert.False(Poll(lost).Active);
    }
}
