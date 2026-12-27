using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CabinetSurvivalUsesActualBallotsRatherThanAPluralitySeatBonus()
    {
        var c = RegimeCountry("GBR");
        var p = c.Politics!.Parties[0] with { Base = 41, Poll = 48 };
        var chamber = c.Assembly! with
        {
            Ballots = [new("north", 700, 500, new Dictionary<string, long> { [p.Id] = 330, ["others"] = 170 }),
                new("south", 900, 500, new Dictionary<string, long> { [p.Id] = 320, ["others"] = 180 })
                {
                    ListVotes = new Dictionary<string, long> { [p.Id] = 110, ["others"] = 390 }
                }]
        };
        Assert.Equal(4, CabinetSurvival.PollingGain(chamber, [p.Id], [p], 100, 65), 8);
        Assert.Equal(7, CabinetSurvival.PollingGain(chamber with { Ballots = null }, [p.Id], [p], 100, 65), 8);
        Assert.Equal(0, CabinetSurvival.PollingGain(chamber, [p.Id, "unidentified"], [p], 100, 65));
    }

    [Fact]
    public void CabinetSurvivalDoesNotReadIndependentVotesAsASurgeInPartySupport()
    {
        var c = RegimeCountry("IRL");
        var profile = Scenario.Countries.Single(d => d.Id == c.Id).Assembly!;
        var id = profile.Map!.Transferable!.Independent!;
        var party = c.Politics!.Parties[0] with { Poll = 50, Base = 50 };
        var chamber = c.Assembly! with
        {
            Ballots = [new("district", 2000, 1000, new Dictionary<string, long>
            {
                [party.Id] = 450, ["a-former-opponent"] = 450, [id] = 100
            })]
        };
        Assert.Equal(0, CabinetSurvival.PollingGain(chamber, [party.Id], [party], 90, 45, profile), 8);
        var stronger = party with { Poll = 55 };
        Assert.Equal(5, CabinetSurvival.PollingGain(chamber, [party.Id], [stronger], 90, 45, profile), 8);
    }

    [Fact]
    public void CabinetSurvivalDatesCoalitionMembershipFromTheLastAccession()
    {
        var c = RegimeCountry("CZE");
        var today = new DateOnly(2002, 1, 1);
        var pact = new LegislativeTerm(2, 25, 1, "In force", 61, ["A", "B"], []);
        var history = c.Politics!.PartiesDetail! with
        {
            Cabinets =
            [
                new(today.AddMonths(-29), 1, "Coalition", ["A", "B"], "A"),
                new(today.AddMonths(-24), 2, "Coalition", ["A", "B"], "A"),
                new(today.AddMonths(-8), 2, "Minority", ["A"], "A"),
                new(today.AddMonths(-2), 2, "Coalition", ["A", "B"], "A"),
                new(today.AddMonths(-1), 2, "New agreement", ["A", "B"], "A")
            ]
        };
        Assert.Equal(25, CabinetSurvival.MembershipMonths(history, pact, "A", today));
        Assert.Equal(3, CabinetSurvival.MembershipMonths(history, pact, "B", today));
        Assert.Equal(4, CabinetSurvival.MembershipMonths(history, pact, "B", today.AddMonths(1)));
        Assert.Equal(25, CabinetSurvival.MembershipMonths(null, pact, "B", today));
        var lead = c.Politics.Parties[0];
        var junior = c.Politics.Parties[1] with { Admitted = true };
        Assert.Equal(1, CabinetSurvival.Withdrawal(junior, lead, 0, 100, 92, 0, 1, 700, true));
        Assert.Equal(1, CabinetSurvival.Withdrawal(junior with { Admitted = false }, lead, 9, 100, 92, 0, 1, 700, true));
    }

    [Fact]
    public void CabinetSurvivalRequiresConsentForUnityAndAllowsReconciliation()
    {
        var c = RegimeCountry("CZE");
        var today = new DateOnly(2003, 5, 1);
        var a = c.Politics!.Parties[0] with { Id = "A", Admitted = true, Organization = null };
        var b = a with { Id = "B" };
        var d = a with { Id = "D" };
        var chamber = c.Assembly! with
        {
            Cabinet = ["A"],
            Seats = new Dictionary<string, int> { ["A"] = 44, ["B"] = 42, ["D"] = 14 }
        };
        var history = c.Politics.PartiesDetail! with
        {
            Cabinets =
            [
                new(today.AddMonths(-19), 2, "Coalition", ["A", "B"], "A"),
                new(today.AddMonths(-1), 2, "Minority", ["A"], "A")
            ],
            Relations = [new("B", "A", 60), new("A", "D", 55)]
        };
        Assert.Equal(60, history.Trust("A", "B"));
        Assert.Equal(50, history.Trust("B", "D"));
        Assert.Equal(100, history.Trust("B", "B"));
        PoliticalParty? Ally(PartySystem ties, DateOnly date, string? banned = null) =>
            CabinetSurvival.UnityPartner(chamber, [a, b, d], ties, 2, date, banned, .8);
        Assert.Equal(d, Ally(history, today));
        Assert.Null(Ally(history, today, "D"));
        Assert.Equal(b, Ally(history, today.AddMonths(6)));
        Assert.Equal(d, Ally(history, today.AddMonths(6), "B"));
        Assert.Null(Ally(history, today.AddMonths(6), "A"));
        var hostile = history with { Relations = [new("A", "B", 15), new("D", "A", 55)] };
        Assert.Equal(d, Ally(hostile, today.AddMonths(12)));
        Assert.Null(CabinetSurvival.UnityPartner(chamber, [a, b with { Admitted = false }], history, 2,
            today.AddMonths(12), null, 1));
        Assert.Null(CabinetSurvival.UnityPartner(chamber with { Seats = new Dictionary<string, int> { ["A"] = 44, ["B"] = 0 } },
            [a, b], history, 2, today.AddMonths(12), null, 1));
    }

    [Fact]
    public void CabinetSurvivalDistinguishesInternalPressureFromAChangeOfCabinet()
    {
        var c = RegimeCountry("CZE");
        var party = c.Politics!.Parties[0] with { Cohesion = 80, Base = 30, Poll = 31 };
        var junior = c.Politics.Parties[1] with { Admitted = true };
        Assert.Equal(0, CabinetSurvival.Challenge(party, 15, 72, 30, 1, 5, 5, true));
        var ordinary = CabinetSurvival.Challenge(party, 70, 18, 60, 0, 0, 7, false);
        var crisis = CabinetSurvival.Challenge(party with { Poll = 9 }, 15, 72, 30, 1, 5, 33, false);
        Assert.InRange(crisis, ordinary + .1, .35);
        Assert.Equal(0, CabinetSurvival.Withdrawal(junior, party, 8, 100, 15, 70, 2, 345, true));
        var stable = CabinetSurvival.Withdrawal(junior, party, 8, 100, 83, 4, 12, 700, false);
        var disputes = CabinetSurvival.Withdrawal(junior, party, 8, 100, 23, 100, 36, 152, true);
        Assert.InRange(disputes, stable + .1, .35);
        Assert.Equal(1, CabinetSurvival.Withdrawal(junior, party, 0, 100, 83, 0, 8, 540, false));
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(6, 20)]
    public void CabinetSurvivalDoesNotGrantPhantomSeatsDuringAProtectedPeriod(int months, int untilPoll)
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var on = new DateOnly(2000, 4, 1);
        var pact = c.Politics!.PartiesDetail!;
        var sponsor = c.Assembly!.Cabinet![0];
        var junior = c.Politics.Parties.First(p => p.Admitted && p.Id != sponsor).Id;
        var state = c with
        {
            NextElection = on.AddDays(untilPoll),
            Assembly = c.Assembly with
            {
                Seats = new Dictionary<string, int> { [sponsor] = 200, [junior] = 0 },
                Confidence = null,
                Cabinet = [sponsor, junior]
            },
            Politics = c.Politics with
            {
                PartiesDetail = pact with
                {
                    Pact = pact.Pact with { Term = c.GovernmentTerm, Months = months - 1, Partners = [sponsor, junior] }
                }
            }
        };
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = new PoliticalMonth(def, state, on, 77, events)
            .Close(def.Regions.Select(r => (r, regions[r.Id], r.Population)).ToArray());
        Assert.Equal(sponsor, Assert.Single(next.Assembly!.Cabinet!));
        Assert.Equal(state.NextElection, next.NextElection);
        Assert.Single(events, e => e.Title == "Coalition exit");
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("JPN")]
    [InlineData("GBR")]
    public void CabinetSurvivalTransfersOfficeOnlyAfterAWinningPartyVoteAndInvestiture(string id)
    {
        var country = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var law = country.Institutions!.Government!.Charter!;
        var house = country.Assembly!;
        var lead = country.Politics!.Parties.Single(p => p.Id == house.Cabinet![0]);
        var date = new DateOnly(2000, 4, 1);
        var rival = lead.Leader with { Name = "new-chair" };
        var chair = lead with
        {
            Admitted = true,
            Organization = lead.Organization! with { Congress = new(date, "Reformers", 61, rival.Name) },
            Leader = rival
        };
        var state = country with
        {
            Assembly = house with
            {
                Cabinet = [lead.Id],
                Seats = new Dictionary<string, int> { [lead.Id] = 53, ["other"] = 47 },
                Confidence = null
            },
            Politics = country.Politics with { Parties = [chair] }
        };
        var seats = state.Assembly!;
        CabinetAppointment? Nominate(ConstitutionalRules rules, AssemblyState a, DateOnly on) =>
            CabinetSurvival.Replacement(state, rules, [chair], a, on);
        Assert.Null(Nominate(law, seats, date.AddDays(1)));
        Assert.Null(Nominate(law, seats with { Caretaker = true }, date));
        var minority = seats with { Seats = new Dictionary<string, int> { [lead.Id] = 45, ["other"] = 55 } };
        Assert.Null(Nominate(law, minority, date));
        Assert.Null(Nominate(law with { Executive = ExecutiveModel.Presidential }, seats, date));
        Assert.Null(Nominate(law with { Representation = new() { Premier = new() } }, seats, date));
        var result = Assert.IsType<CabinetAppointment>(Nominate(law, seats, date));
        Assert.True(result.LeadershipChange);
        Assert.True(date < result.Date);
        var transfer = state with { Assembly = seats with { Pending = result with { CauseId = "party-vote" } } };
        Assert.Same(transfer, AssemblyCalendar.Appoint(transfer, def, date, null));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ElectionCalendar.Advance(transfer, def, result.Date, events);
        Assert.Equal(state.NextElection, next.NextElection);
        Assert.Equal(state.GovernmentTerm + 1, next.GovernmentTerm);
        Assert.Equal(state.GovernmentSupport, next.GovernmentSupport);
        Assert.Equal(seats.Cabinet, next.Assembly!.Cabinet);
        Assert.Equal(rival, next.Politics!.Power.Leader);
        Assert.Equal("party-vote", Assert.Single(events, e => e.Type == "cabinet_formed").CauseId);
        Assert.Null(next.Assembly.Pending);
        Assert.Same(next, AssemblyCalendar.Appoint(next, def, result.Date, events));
    }
}
