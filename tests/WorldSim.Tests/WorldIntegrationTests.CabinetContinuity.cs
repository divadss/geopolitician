using System.Collections.Immutable;
using WorldSim.Cli;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CabinetContinuityKeepsPartiesButLimitsBusinessUntilAppointment()
    {
        var c = RegimeCountry("CZE");
        var rules = c.Institutions!.Government!.Charter!;
        var former = c.Assembly!;
        var day = c.NextElection;
        var parties = c.Politics!.Parties.Where(p => p.Admitted).Take(2).ToArray();
        var next = parties.First(p => p.Id != former.Cabinet![0]);
        var appointment = new CabinetAppointment(day.AddDays(28), [next.Id], new(next.Leader.Name, next.Id, next.Name));
        var chamber = former with { Election = day, Pending = appointment, Confidence = null };
        var outgoing = CaretakerMandate.AfterElection(chamber, former, day, rules);
        Assert.True(outgoing.Caretaker);
        Assert.False(outgoing.IndependentCaretaker);
        Assert.Equal(day, outgoing.OutgoingSince);
        Assert.Same(former.Cabinet, outgoing.Cabinet);
        Assert.Null(outgoing.ConfidenceLostOn);
        Assert.False(CaretakerMandate.CanVote(outgoing, day, "Tax reform"));
        Assert.Equal(day, CaretakerMandate.Continue(outgoing, day.AddDays(1)).OutgoingSince);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var appointed = AssemblyCalendar.Appoint(c with { Assembly = outgoing }, definition, appointment.Date, null);
        Assert.False(appointed.Assembly!.Caretaker);
        Assert.Null(appointed.Assembly.OutgoingSince);
        Assert.Equal(next.Id, Assert.Single(appointed.Assembly.Cabinet!));
        Assert.True(CaretakerMandate.CanVote(appointed.Assembly, appointment.Date, "Tax reform"));
        var independent = CaretakerMandate.Appointment(day.AddDays(14));
        var technocrats = AssemblyCalendar.Appoint(c with { Assembly = outgoing with { Pending = independent } },
            definition, independent.Date, null);
        Assert.True(technocrats.Assembly!.IndependentCaretaker);
        Assert.Null(technocrats.Assembly.OutgoingSince);
    }

    [Fact]
    public void CabinetContinuityRequiresNeitherAResignationOnRenewalNorAChangeDuringReview()
    {
        var c = RegimeCountry("GBR");
        var rules = c.Institutions!.Government!.Charter!;
        var former = c.Assembly!;
        var cabinet = former.Cabinet!;
        var day = c.NextElection;
        var nominee = c.Politics!.Parties.Single(p => p.Id == cabinet[0]);
        var reappointment = new CabinetAppointment(day.AddDays(1), cabinet, new(nominee.Leader.Name, nominee.Id, nominee.Name));
        var house = former with { Election = day, Pending = reappointment };
        Assert.Same(house, CaretakerMandate.AfterElection(house, former, day, rules));
        var provisional = house with { Provisional = true };
        Assert.Same(provisional, CaretakerMandate.AfterElection(provisional, former, day, rules));
        Assert.Null(CaretakerMandate.Continue(provisional, day).OutgoingSince);
    }

    [Fact]
    public void CabinetLedgerCountsFormalResignationOnlyOnceAndSeparatesInterimTransfers()
    {
        var world = February.Value;
        var c = RegimeCountry("CZE");
        var ledger = new CabinetLedger();
        var day = c.NextElection;
        var house = CaretakerMandate.Continue(c.Assembly!, day) with { Election = day };
        void Close(AssemblyState chamber, DateOnly on, params string[] events) => ledger.Observe(world with
        {
            Date = on,
            Countries = [c with { Assembly = chamber }],
            Events = [.. events.Select(e => new WorldEvent(e, e, on, c.Id, null, e, "", null))]
        });
        Close(house, day, "general_election");
        var term = Assert.Single(ledger.Appointments);
        Assert.True(term.Continuation);
        Assert.True(term.Caretaker);
        Assert.Equal(house.Cabinet!.Count, term.Parties);
        var vote = day.AddDays(45);
        var ministry = house with { OutgoingSince = null, Caretaker = false };
        Close(ministry, vote, "cabinet_formed");
        var failed = day.AddDays(100);
        var resignation = CaretakerMandate.Continue(ministry, failed) with { ConfidenceLostOn = failed };
        Close(resignation, failed, "government_lost_confidence", "early_election_called");
        Assert.Equal(3, ledger.Appointments.Count);
        Assert.True(ledger.Appointments[^1].Caretaker);
        Assert.False(ledger.Appointments[^1].Continuation);
        Close(resignation with { Election = failed.AddDays(60) }, failed.AddDays(60), "general_election");
        Assert.Equal(3, ledger.Appointments.Count);
        var handover = failed.AddDays(90);
        Close(resignation with { OutgoingSince = handover }, handover, "cabinet_nomination");
        Assert.Equal(4, ledger.Appointments.Count);
        Assert.True(ledger.Appointments[^1].Continuation);
        var dismissal = failed.AddDays(95);
        Close(resignation with { OutgoingSince = dismissal }, dismissal, "cabinet_dismissal", "cabinet_nomination");
        Assert.Equal(5, ledger.Appointments.Count);
        Assert.False(ledger.Appointments[^1].Continuation);
    }

    [Fact]
    public void CabinetNegotiationsTakeLongerWhenTheHouseFragmentsIntoComparableBlocs()
    {
        var c = RegimeCountry("DNK");
        var life = c.Politics!;
        var model = life.Parties[0];
        var rivals = Enumerable.Range(1, 8).Select(i => model with { Admitted = true, Id = $"party-{i}" }).ToImmutableArray();
        var updated = life with { Parties = rivals, PartiesDetail = null, Trust = 55 };
        CabinetOffer Form(int first, int second, int others)
        {
            var seats = rivals.Select((p, index) => (p.Id, Count: index == 0 ? first : index == 1 ? second : others))
                .ToDictionary(x => x.Id, x => x.Count);
            var house = new AssemblyState(life.AsOf, seats, null);
            return PoliticalBallots.Negotiate(updated, house, [.. rivals.Select(p => p.Id)], 101);
        }
        var concentrated = Form(97, 97, 1);
        var fragmented = Form(25, 25, 25);
        Assert.True(concentrated.Votes >= 101 && fragmented.Votes >= 101);
        Assert.True(concentrated.Delay < fragmented.Delay);
        Assert.True(fragmented.Delay > 90);
        Assert.True(Form(105, 89, 1).Delay < concentrated.Delay);
    }

    [Fact]
    public void CampaignReachReflectsUndecidedVotersAndLoyaltyWithoutOverwritingApproval()
    {
        var life = RegimeCountry("DNK").Politics!;
        var power = life.Power with { Stability = 70, Competition = 80, Approval = 40 };
        var party = life.Parties[0] with { Loyalty = 65, Campaign = 60 };
        var baseReach = PoliticalMonth.CampaignReach(party, power, 12);
        Assert.True(PoliticalMonth.CampaignReach(party, power, 40) > baseReach);
        Assert.True(PoliticalMonth.CampaignReach(party, power with { Stability = 22 }, 12) > baseReach);
        Assert.True(PoliticalMonth.CampaignReach(party with { Loyalty = 95 }, power, 12) < baseReach);
        Assert.True(PoliticalMonth.CivicSupport(power with { Approval = 80 }) > PoliticalMonth.CivicSupport(power));
        Assert.Equal(PoliticalMonth.CivicSupport(power), PoliticalMonth.CivicSupport(power with { Declared = 100 }));
    }
}
