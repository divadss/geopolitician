using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState MinistryChamber(string profile, DateOnly on, int first = 70, int second = 66,
        bool replacement = false)
    {
        var c = HungChamber("GRC", on.AddYears(-2), replacement);
        var rules = Scenario.Countries.Single(d => d.Id == profile).Charter!;
        var parties = c.Politics!.Parties.Select(p => p with { Cohesion = 90 }).ToImmutableArray();
        var seats = new Dictionary<string, int>
        {
            [parties[0].Id] = first,
            [parties[1].Id] = second,
            [parties[2].Id] = 200 - first - second
        };
        var order = c.Institutions!.Government! with
        {
            Charter = rules,
            Indirect = new(parties[0].Id, on.AddYears(-1), on.AddYears(3), 0, 0),
            GoverningParty = parties[0].Id
        };
        return WithOrder(c, order) with
        {
            ExecutiveCycle = null,
            Assembly = new(on.AddYears(-2), seats, [parties[0].Id]),
            Politics = c.Politics with { AsOf = on, Parties = parties, Senate = null },
            GovernmentSupport = 5
        };
    }

    private static CountryState NominateMinistry(CountryState c, DateOnly on, ImmutableArray<WorldEvent>.Builder events)
    {
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var rule = c.Institutions!.Government!.Charter!.Procedure.Ministry!;
        return c with
        {
            Assembly = PresidentialMinistry.Propose(c, definition, c.Politics!, c.Assembly!, rule, on, "poll", events)
        };
    }

    private static CountryState VoteOnMinistry(CountryState c, ImmutableArray<WorldEvent>.Builder events)
    {
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var due = c.Assembly!.Pending!.Date;
        Assert.True(ElectionCalendar.IsDue(c, definition, due));
        return ElectionCalendar.Advance(c, definition, due, events, seed: 11);
    }

    [Theory]
    [InlineData("DZA", 2, 75, false)]
    [InlineData("RUS", 3, 90, true)]
    [InlineData("RUS", 3, 90, true, true)]
    public void PresidentialMinistryRejectsBeforeCallingAnElectionAndOnlyInstallsWhenAuthorized(
        string profile, int rounds, int delay, bool appoint, bool replacement = false)
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = NominateMinistry(MinistryChamber(profile, on, replacement: replacement), on, events);
        var original = c.NextElection;
        var term = c.GovernmentTerm;
        var order = c.Institutions!.Government!;
        for (var n = 0; n < rounds; n++)
        {
            var chamber = c.Assembly!;
            var appointment = chamber.Pending!;
            Assert.True(chamber.Caretaker);
            Assert.Equal(original, c.NextElection);
            Assert.Equal(n, appointment.Presidential!.Refusals);
            Assert.Equal(on, appointment.Presidential.Requested);
            var saved = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(chamber))!;
            Assert.Equal(appointment.Presidential, saved.Pending!.Presidential);
            c = VoteOnMinistry(c with { Assembly = saved }, events);
            on = appointment.Date;
            Assert.Equal(appointment.CauseId,
                Assert.Single(events, e => e.Type == "cabinet_formation_failed" && e.Date == on).CauseId);
        }

        Assert.Null(c.Assembly!.Pending);
        Assert.Equal(!appoint, c.Assembly.Caretaker);
        Assert.Null(c.Assembly.Investiture);
        Assert.Equal(appoint ? on : (DateOnly?)null, c.Assembly.AppointedOn);
        Assert.Equal(term + (appoint ? 1 : 0), c.GovernmentTerm);
        Assert.Equal(order.Indirect, c.Institutions!.Government!.Indirect);
        Assert.Equal(on.AddDays(delay), c.NextElection);
        Assert.Equal(on, c.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Single(events, e => e.Type == "early_election_called");
    }

    [Theory]
    [InlineData("UKR", true)]
    [InlineData("RUS", true)]
    [InlineData("TWN", false)]
    [InlineData("NAM", false)]
    public void MinistryVoteRequiresCurrentEligibilityAndReportsOnlyDivisionsThatTookPlace(string profile, bool vote)
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = NominateMinistry(MinistryChamber(profile, on, 120, 45), on, events);
        var first = c.Politics!.Parties[0].Id;
        Assert.Equal(first, c.Assembly!.Pending!.Nominee.PartyId);
        var approved = VoteOnMinistry(c, events);
        Assert.Equal(c.Assembly.Pending.Date, approved.Assembly!.AppointedOn);
        Assert.False(approved.Assembly.Caretaker);
        Assert.Equal(first, approved.Assembly.Cabinet![0]);
        Assert.Equal(vote, approved.Assembly.Investiture != null);
        if (vote) Assert.True(approved.Assembly.Investiture!.Votes.Approves(InvestitureRule.Absolute));
        var stopped = WithOrder(c, c.Institutions!.Government! with { SuppressedParty = first });
        var result = VoteOnMinistry(stopped, events);
        Assert.True(result.Assembly!.Caretaker);
        Assert.Null(result.Assembly.AppointedOn);
        Assert.NotEqual(first, result.Assembly.Pending!.Nominee.PartyId);
        Assert.Equal(0, result.Assembly.Pending.Presidential!.Refusals);
        Assert.Equal(c.GovernmentTerm, result.GovernmentTerm);
    }

    [Theory]
    [InlineData("KAZ")]
    [InlineData("HTI")]
    public void MinistryVoteNeedsTwoFunctioningChambersWhenSpecified(string profile)
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = NominateMinistry(MinistryChamber(profile, on, 120, 45), on, events);
        var first = c.Politics!.Parties[0].Id;
        var other = c.Politics.Parties[1].Id;
        var blocked = new Dictionary<string, int> { [first] = 4, [other] = 6 };
        var ok = new Dictionary<string, int> { [first] = 6, [other] = 4 };
        var empty = new Dictionary<string, int> { ["vacant-seats"] = 10 };
        var yes = VoteOnMinistry(c with { Politics = c.Politics with { Senate = ok } }, events);
        Assert.False(yes.Assembly!.Caretaker);
        Assert.Equal(6, yes.Assembly.UpperInvestiture!.Votes.Yes);
        Assert.Equal(10, yes.Assembly.UpperInvestiture.Votes.Total);
        Assert.Equal(c.GovernmentTerm + 1, yes.GovernmentTerm);
        foreach (var senate in new[] { blocked, empty, null })
        {
            var no = VoteOnMinistry(c with { Politics = c.Politics with { Senate = senate } }, events);
            Assert.True(no.Assembly!.Caretaker);
            Assert.Null(no.Assembly.Investiture);
            Assert.Equal(c.GovernmentTerm, no.GovernmentTerm);
            Assert.Equal(senate == blocked ? 1 : 0, no.Assembly.Pending!.Presidential!.Refusals);
        }
    }

    [Theory]
    [InlineData("RUS", MinistryOutcome.Referred)]
    [InlineData("EGY", MinistryOutcome.Referred)]
    [InlineData("NAM", MinistryOutcome.MinisterRemoved)]
    [InlineData("TGO", MinistryOutcome.Replacement)]
    [InlineData("UKR", MinistryOutcome.Dismissed)]
    public void MinistryCensureObservesTheScopeOfTheVoteAndKeepsThePresidency(string profile, MinistryOutcome outcome)
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = MinistryChamber(profile, on, 10, 120);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var rule = c.Institutions!.Government!.Charter!.Procedure.Ministry!;
        var result = PresidentialMinistry.DecideCensure(c, definition, c.Politics!, c.Assembly!, rule, on,
            11, events, out var early);
        Assert.False(early);
        Assert.True(result.Censure!.Approved);
        Assert.Equal(outcome, result.Censure.Outcome);
        Assert.Equal(outcome == MinistryOutcome.Replacement ? 134 : 101, result.Censure.Required);
        Assert.Single(events, e => e.Type == "cabinet_censure");
        Assert.False(PresidentialMinistry.MayCensure(result, rule, on));
        if (outcome == MinistryOutcome.Referred)
        {
            Assert.Null(result.Pending);
            var repeated = PresidentialMinistry.DecideCensure(c with { Assembly = result }, definition,
                c.Politics!, result, rule, on.AddMonths(1), 11, events, out early);
            Assert.Equal(early ? MinistryOutcome.Dissolved : MinistryOutcome.Dismissed, repeated.Censure!.Outcome);
            Assert.Equal(profile == "EGY", repeated.Censure.PublicSupport.HasValue);
            var late = PresidentialMinistry.DecideCensure(c with { Assembly = result }, definition, c.Politics!,
                result, rule, on.AddMonths(4), 11, events, out early);
            Assert.Equal(MinistryOutcome.Referred, late.Censure!.Outcome);
            Assert.False(early);
        }
        else if (outcome == MinistryOutcome.MinisterRemoved)
        {
            Assert.False(result.Caretaker);
            Assert.Same(c.Assembly!.Cabinet, result.Cabinet);
            Assert.Null(result.Pending);
            Assert.Null(result.ConfidenceLostOn);
        }
        else
        {
            Assert.True(result.Caretaker);
            Assert.Equal(on, result.ConfidenceLostOn);
            Assert.Equal(outcome == MinistryOutcome.Replacement, result.Pending!.Presidential!.Substitute);
            if (outcome == MinistryOutcome.Replacement)
            {
                var installed = VoteOnMinistry(c with { Assembly = result }, events);
                Assert.Equal(c.Institutions.Government.Indirect, installed.Institutions!.Government!.Indirect);
                Assert.Equal(c.Politics!.Parties[1].Id, installed.Assembly!.Cabinet![0]);
                Assert.False(installed.Assembly.Caretaker);
            }
        }
    }

    [Fact]
    public void MinistryCensureRespectsProtectionVacancyAndConstitutionalReplacement()
    {
        var on = new DateOnly(2002, 1, 6);
        var c = MinistryChamber("UKR", on);
        var chamber = c.Assembly! with { AppointedOn = on };
        var rules = c.Institutions!.Government!.Charter!;
        var law = rules.Procedure.Ministry!;
        Assert.False(PresidentialMinistry.MayCensure(chamber, law, on.AddYears(1).AddDays(-1)));
        Assert.True(PresidentialMinistry.MayCensure(chamber, law, on.AddYears(1)));
        Assert.False(PresidentialMinistry.MayCensure(chamber, new(CensureRule.None, 12), on.AddYears(1)));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var proposal = NominateMinistry(c, on, events);
        var revised = WithOrder(proposal, c.Institutions.Government with { Charter = rules with { Articles = null } });
        var expired = VoteOnMinistry(revised, events);
        Assert.Null(expired.Assembly!.Pending);
        Assert.Equal(c.GovernmentTerm, expired.GovernmentTerm);
        var haiti = RegimeCountry("HTI");
        Assert.Equal(0, PoliticalBallots.Occupied(haiti.Assembly!));
        var empty = PresidentialMinistry.Count(haiti, haiti.Politics!, haiti.Assembly!,
            haiti.Institutions!.Government!.Charter!.Procedure.Ministry!, on);
        Assert.False(empty.Approved);
        Assert.Equal(0, empty.Yes);
        Assert.Throws<InvalidDataException>(() => (rules with { Executive = ExecutiveModel.Presidential }).Validate(c.Id));
        Assert.Throws<InvalidDataException>(() =>
            (rules with { Articles = new() { Ministry = law with { NominationDays = 0 } } }).Validate(c.Id));
    }

    [Theory]
    [InlineData("KGZ", 35, 70, 60, 45)]
    [InlineData("TJK", 181, 0, 63, 33)]
    public void PresidentialMinistryReformsChambersOnlyWhenElectionTakesPlace(string id, int former,
        int formerUpper, int seats, int upper)
    {
        var c = RegimeCountry(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        Assert.Equal(former, c.Assembly!.Seats.Values.Sum());
        Assert.Equal(formerUpper, c.Politics!.System.UpperSeats);
        var on = c.NextElection.AddMonths(3);
        var delayed = c with { NextElection = on };
        var later = ElectionCalendar.Advance(delayed, definition, c.NextElection, seed: 11);
        Assert.Equal(c.Assembly, later.Assembly);
        Assert.Equal(formerUpper, PoliticalBallots.Rules(definition, chamber: later.Assembly).UpperSeats);
        var replaced = ElectionCalendar.Advance(later, definition, on, seed: 11);
        Assert.Equal(on, replaced.Assembly!.Election);
        Assert.Equal(seats, replaced.Assembly.Seats.Values.Sum());
        Assert.Equal(upper, PoliticalBallots.Rules(definition, chamber: replaced.Assembly).UpperSeats);
        var statute = c.Politics.System with { Act = new(Seats: 111) };
        var alternate = PoliticalBallots.Count(definition, c.Assembly, c.Politics with { System = statute }, on, false);
        Assert.Equal(111, alternate.Item1.Values.Sum());
    }

    [Fact]
    public void PresidentialMinistryFillsTheVacantChamberBeforeRequestingConfidence()
    {
        var c = RegimeCountry("HTI");
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        Assert.Equal(0, PoliticalBallots.Occupied(c.Assembly!));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var polled = ElectionCalendar.Advance(c, definition, c.NextElection, events, seed: 11);
        Assert.Equal(83, PoliticalBallots.Occupied(polled.Assembly!));
        Assert.True(polled.Assembly!.Caretaker);
        var nomination = polled.Assembly.Pending!;
        Assert.Equal(0, nomination.Presidential!.Refusals);
        Assert.Equal(c.NextElection, nomination.Presidential.Requested);
        Assert.Null(polled.Assembly.Investiture);
        Assert.Equal(Assert.Single(events, e => e.Type == "general_election").Id,
            Assert.Single(events, e => e.Type == "cabinet_nomination").CauseId);
    }

    [Theory]
    [InlineData("HTI", 83, 0)]
    [InlineData("SDN", 400, 0)]
    [InlineData("BLR", 110, 74)]
    public void PoliticalCalendarUsesTheOpeningCampaignAndNeverImportsResultsWhenNobodyMayRun(
        string id, int size, int unaffiliated)
    {
        var c = RegimeCountry(id);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var poll = c.NextElection;
        var life = c.Politics!;
        Assert.Contains(life.Parties, p => p.Admitted && definition.Assembly!.Parties.ContainsKey(p.Id));
        var empty = definition with { Assembly = definition.Assembly! with { Results = new Dictionary<int, AssemblyBaseline>() } };
        var first = AssemblyCalendar.Elect(c, definition, poll, null, null, 50).Assembly!;
        var second = AssemblyCalendar.Elect(c, empty, poll, null, null, 50).Assembly!;
        Assert.Equal(size, PoliticalBallots.Occupied(first));
        Assert.Equal(first.Seats.OrderBy(p => p.Key), second.Seats.OrderBy(p => p.Key));
        var barred = c with { Politics = life with { Parties = [.. life.Parties.Select(p => p with { Admitted = false })] } };
        var excluded = AssemblyCalendar.Elect(barred, definition, poll, null, null, 50);
        Assert.Equal(size, excluded.Assembly!.Seats.Values.Sum());
        Assert.Equal(unaffiliated, PoliticalBallots.Occupied(excluded.Assembly));
        Assert.Null(excluded.LegislativeWinner);
        Assert.Null(excluded.Assembly.Pending);
    }

    [Fact]
    public void PresidentialMinistryCanBeChosenByTheUpperHouseAloneAfterItsRenewal()
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = MinistryChamber("KGZ", on, 120, 80);
        var upper = c.Politics!.Parties[2].Id;
        var senate = new Dictionary<string, int> { [upper] = 45 };
        var appointed = NominateMinistry(c with { Politics = c.Politics with { Senate = senate } }, on, events);
        Assert.Equal(upper, appointed.Assembly!.Pending!.Nominee.PartyId);
        var approved = VoteOnMinistry(appointed, events);
        Assert.Equal(upper, approved.Assembly!.Cabinet![0]);
        Assert.Null(approved.Assembly.Investiture);
        Assert.Equal(45, approved.Assembly.UpperInvestiture!.Votes.Yes);
        var afterPoll = appointed with { Assembly = appointed.Assembly with { Election = on.AddDays(1) } };
        var waiting = VoteOnMinistry(afterPoll, events);
        Assert.True(waiting.Assembly!.Caretaker);
        Assert.Null(waiting.Assembly.UpperInvestiture);
        Assert.Equal(0, waiting.Assembly.Pending!.Presidential!.Refusals);
    }

    [Fact]
    public void PresidentialMinistryUsesAnActingNomineeOnlyWhenDissolutionIsPermitted()
    {
        var on = new DateOnly(2002, 1, 6);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = MinistryChamber("BLR", on);
        var protectedTerm = c with { Assembly = c.Assembly! with { Election = on.AddMonths(-8), Caretaker = true } };
        Assert.False(LegislativeConsent.AfterPresidentialRefusals(protectedTerm, on, 2));
        Assert.True(LegislativeConsent.AfterPresidentialRefusals(protectedTerm, on.AddMonths(4), 2));
        var first = VoteOnMinistry(NominateMinistry(c, on, events), events);
        var second = VoteOnMinistry(first, events);
        Assert.True(second.Assembly!.Caretaker);
        Assert.False(second.Assembly.IndependentCaretaker);
        Assert.Null(second.Assembly.Investiture);
        Assert.Equal(first.Assembly!.Pending!.Nominee.PartyId, second.Assembly.Cabinet![0]);
        Assert.Equal(second.Assembly.AppointedOn!.Value.AddDays(75), second.NextElection);
        Assert.Single(events, e => e.Type == "early_election_called");
    }

    [Fact]
    public void PresidentialMinistryCannotInstallAnOutgoingNomineeAtTheInauguration()
    {
        var on = new DateOnly(2000, 2, 4);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var c = NominateMinistry(RegimeCountry("RUS"), on, events);
        var next = c.Politics!.Parties.Last(p => p.Admitted && p.Id != c.Assembly!.Pending!.Nominee.PartyId);
        var due = c.Assembly!.Pending!.Date;
        var installed = VoteOnMinistry(c with
        {
            ExecutiveCycle = c.ExecutiveCycle! with { PendingTransition = new(due, false, new(null, next.Id, next.Name)) }
        }, events);
        Assert.DoesNotContain(events, e => e.Type is "cabinet_formed" or "cabinet_formation_failed");
        Assert.Equal(c.GovernmentTerm, installed.GovernmentTerm);
        Assert.Equal(next.Id, installed.ExecutiveCycle!.Officeholder.PartyId);
        Assert.Equal(next.Id, installed.Assembly!.Pending!.Presidential!.Sponsor);
        Assert.Equal(due, installed.Assembly.Pending.Presidential.Requested);
        Assert.True(installed.Assembly.Pending.Date > due);
    }

    [Fact]
    public void PresidentialMinistryResignationsDependOnServiceAndPartyCohesion()
    {
        var on = new DateOnly(2012, 1, 1);
        var premier = RegimeCountry("BFA").Politics!.Parties[0];
        var since = on.AddYears(-9);
        var calm = PresidentialMinistry.ResignationRisk(since, on, premier, 0);
        Assert.Equal(0, PresidentialMinistry.ResignationRisk(on.AddYears(-1), on, premier, 3));
        Assert.InRange(calm, .012, .032);
        Assert.True(PresidentialMinistry.ResignationRisk(since, on, premier with { Cohesion = 0 }, 3) > calm);
        var rival = premier with { Organization = premier.Organization! with { Congress = new(on, "Reform", 60, "Chair") } };
        Assert.True(PresidentialMinistry.ResignationRisk(since, on, rival, 0) > .3);
        Assert.Equal(calm, PresidentialMinistry.ResignationRisk(since, on.AddDays(1), rival, 0));
    }

    [Fact]
    public void MinistryCensureByEitherHouseDiffersFromARequiredJointMajority()
    {
        var on = new DateOnly(2002, 1, 6);
        var c = MinistryChamber("HTI", on, 10, 120);
        var id = c.Politics!.Parties[0].Id;
        var life = c.Politics with { Senate = new Dictionary<string, int> { [id] = 15 } };
        var rule = c.Institutions!.Government!.Charter!.Procedure.Ministry!;
        var vote = PresidentialMinistry.Count(c, life, c.Assembly!, rule, on);
        Assert.True(vote.Approved);
        Assert.True(vote.UpperYes < vote.UpperRequired);
        var successor = c.Assembly! with { Censure = vote, AppointedOn = on.AddDays(21) };
        Assert.False(PresidentialMinistry.MayCensure(successor, rule, on.AddMonths(11)));
        Assert.True(PresidentialMinistry.MayCensure(successor, rule, on.AddYears(1)));
        var joint = PresidentialMinistry.Count(c, life, c.Assembly!, rule with { EitherMayCensure = false }, on);
        Assert.False(joint.Approved);
        var upper = PresidentialMinistry.Count(c, life, c.Assembly!, rule with
        {
            Chambers = MinistryChambers.Upper,
            EitherMayCensure = false
        }, on);
        Assert.False(upper.Approved);
        var opponent = life.Parties[1].Id;
        life = life with { Senate = new Dictionary<string, int> { [opponent] = 15 } };
        Assert.True(PresidentialMinistry.Count(c, life, c.Assembly!, rule with
        {
            Chambers = MinistryChambers.Upper,
            EitherMayCensure = false
        }, on).Approved);
    }

    [Fact]
    public void PresidentialMinistryContinuesAfterAConstitutionalPollAndOnlyItsAppointmentEndsTheInterim()
    {
        var on = new DateOnly(2002, 1, 6);
        var c = MinistryChamber("TWN", on, replacement: true);
        var order = c.Institutions!.Government! with
        {
            Presidency = null,
            Indirect = null,
            PartyTerms = 0,
            GoverningParty = null,
            System = RegimeState.Dual,
            Elections = new(4, 5, 2, new(Seats: 200))
        };
        c = WithOrder(c, order) with { NextElection = on, Assembly = null };
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var election = ElectionCalendar.Advance(c, definition, on, events, seed: 11);
        Assert.NotNull(election.Institutions!.Government!.Presidency);
        Assert.Equal(0, election.Institutions.Government.PartyTerms);
        Assert.Equal(200, PoliticalBallots.Occupied(election.Assembly!));
        Assert.NotNull(election.Assembly!.Pending!.Presidential);
        Assert.True(election.Assembly.Caretaker);
        var formed = VoteOnMinistry(election, events);
        Assert.Equal(1, formed.Institutions!.Government!.PartyTerms);
        Assert.Equal(election.Institutions.Government.Presidency, formed.Institutions.Government.Presidency);
        Assert.False(formed.Assembly!.Caretaker);
        Assert.Null(formed.Assembly.Investiture);
        Assert.Equal(formed.Assembly.Cabinet![0], formed.Institutions.Government.GoverningParty);
    }

    [Fact]
    public void MinistryCensureCannotExtendThePresidentsResponsePeriodOrBypassAnEmergency()
    {
        var on = new DateOnly(2002, 1, 6);
        var c = MinistryChamber("TWN", on);
        Assert.False(LegislativeConsent.MayDissolve(c, on, true));
        var approved = new MinistryDivision(on, CensureRule.Majority, 200, 101, 101, MinistryOutcome.Dismissed);
        c = c with { Assembly = c.Assembly! with { Censure = approved } };
        Assert.False(LegislativeConsent.MayDissolve(c, on.AddDays(-1), true));
        Assert.True(LegislativeConsent.MayDissolve(c, on.AddDays(10), true));
        Assert.False(LegislativeConsent.MayDissolve(c, on.AddDays(11), true));
        Assert.False(LegislativeConsent.MayDissolve(c, on.AddDays(1), true, emergency: true));
    }
}
