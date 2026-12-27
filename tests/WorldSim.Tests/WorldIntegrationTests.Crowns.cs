using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("KHM")]
    [InlineData("MYS")]
    [InlineData("GBR")]
    public void CrownAmendmentsCannotTurnAWeakLegislatureIntoARoyalExecutive(string id)
    {
        var c = RegimeCountry(id);
        var original = c.Institutions!.Government!;
        var order = original with
        {
            Influence = null,
            SecurityLoyalty = 97,
            Organization = 10,
            Resilience = 52,
            Protest = 0
        };
        var weak = c.Institutions.Practice.Axes with { Competition = 12, ExecutiveChecks = 13 };
        var court = c.Politics!.Power with { Legitimacy = 93, ReformPressure = 5 };
        var reform = court with { Legitimacy = 25, ReformPressure = 84 };
        var strong = weak with { Competition = 77, ExecutiveChecks = 84 };
        var royal = new ConstitutionalRules(ExecutiveModel.Royal, HeadSelection.Hereditary, 64,
            Crown: new(SuccessionLaw.Equal, 52));
        Assert.Equal(0, RegimeCalendar.CrownAdjustment(order, weak, court, true, 0));
        Assert.Equal(0, RegimeCalendar.CrownAdjustment(order with { Charter = null }, weak, court, true, 0));
        var executive = order with { Charter = royal };
        Assert.InRange(RegimeCalendar.CrownAdjustment(executive, weak, court, true, .03), 1, 4);
        Assert.InRange(RegimeCalendar.CrownAdjustment(executive, strong, reform, true, .03), -4, -1);
        Assert.Equal(0, RegimeCalendar.CrownAdjustment(executive, strong, reform, false, 0));
        Assert.Equal(0, RegimeCalendar.CrownAdjustment(executive with { Authority = RegimeState.Junta }, weak, court, true, 0));
        foreach (var strength in new[] { 95, 97, 98, 99, 100 })
        {
            var absolute = executive with { Charter = royal with { HeadPower = strength } };
            var step = RegimeCalendar.CrownAdjustment(absolute, weak, court, false, 0);
            Assert.Equal(Math.Max(0, 98 - strength), step);
            Assert.Equal(0, RegimeCalendar.CrownAdjustment(absolute, weak, court, false, .03));
        }
    }

    [Fact]
    public void CrownOrderDistinguishesBirthGenderKinshipAndCouncilBacking()
    {
        var older = new Claimant(21, true, false, 50);
        var younger = new Claimant(19, false, false, 40);
        var cousin = new Claimant(35, false, true, 80);
        Assert.True(CrownCalendar.Precedes(SuccessionLaw.Equal, older, younger));
        Assert.False(CrownCalendar.Precedes(SuccessionLaw.MaleLine, older, null));
        Assert.True(CrownCalendar.Precedes(SuccessionLaw.MalePreference, younger, older));
        Assert.False(CrownCalendar.Precedes(SuccessionLaw.MalePreference, cousin, older));
        Assert.True(CrownCalendar.Precedes(SuccessionLaw.FamilyCouncil, cousin, younger));
        var invalid = new ConstitutionalRules(ExecutiveModel.Parliamentary, HeadSelection.Hereditary,
            10, Crown: new(SuccessionLaw.MaleLine, 35, HeirAge: 12, HeirFemale: true));
        Assert.Throws<InvalidDataException>(() => invalid.Validate("test"));
    }

    [Fact]
    public void CrownMinorityDisputeAbdicationAndRecoverySurviveReload()
    {
        var law = new CrownLaw(SuccessionLaw.Equal, 52, HeirAge: 17, HeirFemale: true);
        var prior = CrownCalendar.Opening(law, Scenario.Start);
        var date = Scenario.Start.AddMonths(1);
        static double Death(string purpose) => purpose == "mortality" ? 0 : .5;
        var court = new RoyalCourt(71, 79, 10);
        var next = CrownCalendar.Review(law, prior, court, date, Death);
        Assert.True(next.Changed);
        Assert.Equal(17, next.State.Age);
        Assert.True(next.State.Female);
        Assert.Equal(Regency.Minority, next.State.Regency);
        Assert.Equal(date, next.State.Acceded);
        var saved = JsonSerializer.Deserialize<CrownState>(JsonSerializer.Serialize(next.State));
        Assert.Equal(next.State, CrownCalendar.Review(law, saved, court, date, Death).State);
        var adult = CrownCalendar.Review(law, saved, court, date.AddYears(1), _ => .5);
        Assert.Equal(Regency.None, adult.State.Regency);
        var incapacity = CrownCalendar.Review(law, prior with { Health = 24 }, court, date, _ => .5);
        Assert.Equal(Regency.Incapacity, incapacity.State.Regency);
        var challenged = CrownCalendar.Review(law, prior, new(5, 15, 98), date,
            key => key == "challenge" ? 0 : Death(key));
        Assert.Equal(Regency.Disputed, challenged.State.Regency);
        Assert.NotNull(challenged.State.Challenger);
        var confirmed = CrownCalendar.Review(law, challenged.State, court, date.AddMonths(1), _ => .95);
        Assert.True(confirmed.Changed);
        Assert.Null(confirmed.State.Challenger);
        var abdication = CrownCalendar.Review(law, prior with { Age = 78, Heir = new(45, true, false, 92) }, court,
            date, key => key == "abdication" ? 0 : .5);
        Assert.Equal("Sovereign abdicated", abdication.Reason);
        Assert.Equal(45, abdication.State.Age);
    }

    [Fact]
    public void CrownElectionRespectsRotationTermRenewalAndDeadlock()
    {
        var law = new CrownLaw(SuccessionLaw.Elective, 65, TermYears: 5, ServedMonths: 59, Rotating: true);
        var prior = CrownCalendar.Opening(law, Scenario.Start);
        var date = Scenario.Start.AddMonths(1);
        static double Vote(string purpose) => purpose == "renewal" ? 0 : .9;
        var court = new RoyalCourt(65, 75, 4);
        var renewed = CrownCalendar.Review(law with { Rotating = false }, prior, court, date, Vote);
        Assert.False(renewed.Changed);
        Assert.Equal(0, renewed.State.MandateMonths);
        Assert.True(CrownCalendar.Review(law, prior, court, date, Vote).Changed);
        var blocked = CrownCalendar.Review(law, prior, new RoyalCourt(14, 12, 72), date,
            key => key == "electors" ? 0 : .9);
        Assert.Equal(Regency.Interregnum, blocked.State.Regency);
        var elected = CrownCalendar.Review(law, blocked.State, court, date.AddMonths(1), Vote);
        Assert.True(elected.Changed);
        Assert.Equal(Regency.None, elected.State.Regency);
        Assert.True(elected.State.CouncilSupport >= 51);
    }

    [Fact]
    public void CrownIsSharedAcrossSovereignGovernmentsWithoutSharingTheirCabinets()
    {
        var world = February.Value;
        var shared = world.Countries.Where(c => c.Institutions!.Government!.Charter?.Crown?.SharedHouse != null).ToArray();
        Assert.Equal(18, shared.Length);
        var first = shared[0].Institutions!.Government!.Crown!;
        Assert.All(shared, c => Assert.Equal(first, c.Institutions!.Government!.Crown));
        Assert.True(first.Female);
        var britain = RegimeCountry("GBR");
        var office = britain.ParliamentaryOffices!;
        var government = britain.Institutions!.Government!;
        var dying = first with { Age = 110 };
        var snapshot = world.Countries.Select(c => c.Institutions!.Government!.Charter?.Crown?.SharedHouse == null
            ? c : WithOrder(c, c.Institutions!.Government! with { Crown = dying })).ToImmutableArray();
        var date = government.Reviewed.AddMonths(1);
        var house = Assert.Single(CrownCalendar.Shared(snapshot, Scenario.Countries, date, 2000)).Value;
        var reverse = Assert.Single(CrownCalendar.Shared([.. snapshot.Reverse()], [.. Scenario.Countries.Reverse()], date, 2000)).Value;
        Assert.Equal(house, reverse);
        Assert.True(house.Changed);
        var successor = ReviewOrder(britain, new(SharedCrown: house));
        Assert.Equal(date, successor.ParliamentaryOffices!.HeadOfState.InOfficeSince);
        Assert.Equal(office.HeadOfGovernment, successor.ParliamentaryOffices.HeadOfGovernment);
        Assert.Equal(britain.GovernmentTerm, successor.GovernmentTerm);
        var republic = WithOrder(britain, government with
        {
            Form = "Republic",
            Charter = new(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 6),
            Crown = null
        });
        Assert.Null(ReviewOrder(republic, new(SharedCrown: house)).Institutions!.Government!.Crown);
        Assert.Equal(house.State, ReviewOrder(RegimeCountry("CAN"), new(SharedCrown: house)).Institutions!.Government!.Crown);
    }

    [Fact]
    public void CrownRegencyTransfersActualPowerWithoutRewritingTheLaw()
    {
        var c = RegimeCountry("QAT");
        var g = c.Institutions!.Government!;
        var incapacitated = g with { Crown = g.Crown! with { Regency = Regency.Incapacity } };
        var normal = InstitutionalReview.Evaluate(c, c.Institutions, g, new());
        var actual = InstitutionalReview.Evaluate(c, c.Institutions, incapacitated, new());
        Assert.Equal(normal.Legal, actual.Legal);
        Assert.True(actual.Actual.Head < normal.Actual.Head);
        Assert.True(actual.Actual.Cabinet > normal.Actual.Cabinet);
        Assert.Equal(100, actual.Actual.Total, 8);
        var joint = RegimeCountry("AND");
        var date = joint.Institutions!.Government!.Reviewed.AddMonths(1);
        var changed = ReviewOrder(joint, new(JointAccession: date));
        Assert.Equal(date, changed.Institutions!.Government!.Crown!.Acceded);
        Assert.Equal(joint.GovernmentTerm, changed.GovernmentTerm);
    }

    [Fact]
    public void CrownRestorationRequiresTimeAProposalAndItsOwnMajority()
    {
        var first = Scenario.Start;
        var memory = new CrownMemory(first, 65, SuccessionLaw.Equal);
        Assert.False(CrownCalendar.Propose(memory, first.AddYears(4), 0));
        Assert.False(CrownCalendar.Propose(memory with { LastBallot = first }, first.AddYears(7), 0));
        Assert.False(CrownCalendar.Propose(memory, first.AddYears(10), .1));
        Assert.True(CrownCalendar.Propose(memory, first.AddYears(10), .01));
        Assert.True(CrownCalendar.Ratify(memory, 42, 52, .55));
        Assert.False(CrownCalendar.Ratify(memory with { Support = 30 }, 42, 52, .55));
    }

    [Theory]
    [InlineData(SuccessionLaw.MaleLine)]
    [InlineData(SuccessionLaw.Equal)]
    [InlineData(SuccessionLaw.FamilyCouncil)]
    [InlineData(SuccessionLaw.Elective)]
    public void CrownCalendarOperatesForFiveCenturiesWithoutFutureHolders(SuccessionLaw rule)
    {
        var law = new CrownLaw(rule, 63);
        var now = Scenario.Start;
        var state = CrownCalendar.Opening(law, now);
        for (var i = 0; i < 6000; i++)
        {
            now = now.AddMonths(1);
            state = CrownCalendar.Review(law, state, new(65, 60, 35), now,
                key => RandomEventCalendar.Sample(17, now, "succession", key)).State;
            Assert.InRange(state.Age, 0, 120);
            if (rule == SuccessionLaw.MaleLine) Assert.False(state.Female);
        }
        Assert.True(state.Generation >= 5);
    }
}
