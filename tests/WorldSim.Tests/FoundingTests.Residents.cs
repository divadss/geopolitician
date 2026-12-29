using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void ResidentRightsApplyOnlyBetweenSignatoriesAndResumeWithoutASecondGrant()
    {
        var engine = new WorldEngine(Scenario);
        var (world, state) = Found(engine, Prague, "PS-RESIDENTS");
        var home = state.Id;
        var parent = state.Parent;
        var other = world.Countries.First(c => c.Id != parent && c.Id != home).Id;
        Assert.False(OrganizationPolicy.LabourAccess(world, parent, home));
        var compact = new ForeignAgreement("citizenship", parent, world.Date);
        Assert.False(OrganizationPolicy.CitizenshipAccess(Treaties(world, compact with { On = world.Date.AddDays(1) }), home, parent));
        var agreed = Treaties(world, compact);
        Assert.True(OrganizationPolicy.LabourAccess(agreed, parent, home));
        Assert.True(OrganizationPolicy.LabourAccess(agreed, home, parent));
        Assert.False(OrganizationPolicy.CitizenshipAccess(agreed, home, other));
        Assert.False(OrganizationPolicy.CitizenshipAccess(Treaties(world, compact with { Ended = world.Date }), home, parent));

        var conflict = engine.Declare(agreed, parent, home, null, mandate: "Border dispute");
        var war = Assert.Single(conflict.Security!.Disputes, d => d.Opposes(parent, home));
        Assert.False(OrganizationPolicy.LabourAccess(conflict, home, parent));
        var peace = conflict with
        {
            Security = conflict.Security with
            {
                Disputes = conflict.Security.Disputes.Replace(war, war with { PeaceOn = conflict.Date })
            }
        };
        Assert.True(OrganizationPolicy.LabourAccess(peace, parent, home));
        Assert.Single(peace.PlayerStates!.States[0].Diplomacy!.Treaties);
    }

    [Fact]
    public void AResidenceConventionRequiresTheCorrectPartnerAndExplicitConsent()
    {
        var world = Presidential.Value;
        var state = world.PlayerStates!.States[0];
        var engine = new WorldEngine(Scenario);
        var order = Submit(world, "treaty", state.Parent, "citizenship");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order));
        var third = world.Countries.First(c => c.Id != state.Parent && c.Id != state.Id && c.Institutions?.HasState == true);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Target = third.Id, Confirm = true }));
        var filed = engine.Govern(world, order with { Confirm = true });
        var denied = Calendar(engine, filed.World, 1);
        Assert.False(OrganizationPolicy.CitizenshipAccess(denied, state.Parent, state.Id));
        Assert.Contains(Office(denied).Minutes, record => record.Action == "treaty" && record.Result == "failed");
    }

    [Fact]
    public void PartitionReportsPensionCoverageWithoutReplayingTheClosedMonth()
    {
        var world = Presidential.Value;
        var state = world.PlayerStates!.States[0];
        var reported = February.Value.Countries.First(c => c.Id == state.Parent).Budget!.Pensions!;
        var accounts = world.Countries.First(c => c.Id == state.Parent).Budget!;
        Assert.Equal(reported, accounts.Pensions);
        Assert.Null(world.Countries[^1].Budget!.Pensions);
        var rights = Assert.IsType<PensionDivision>(state.Partition!.Pensions);
        Assert.Equal(rights.Recipients, state.Partition.PensionRecipients);
        Assert.Equal(reported.Beneficiaries, rights.Retained + rights.Recipients);
        Assert.Equal(reported.Payments, rights.Monthly + rights.RetainedMonthly, 7);
        Assert.NotEmpty(rights.Cohorts);
        Assert.All(rights.Cohorts, group => Assert.InRange(group.YearsElsewhere, 0, group.InsuredYears));
        var rules = Scenario.At(world).Pensions!.Value;
        var origin = Scenario.Pensions!.Value.Single(plan => plan.CountryId == state.Parent);
        var plans = rules.Where(plan => plan.CountryId == state.Id || plan.CountryId == state.Parent).ToArray();
        var successor = plans.Single(p => p.CountryId == state.Id);
        Assert.Equal((long)Math.Round(origin.OpeningBeneficiaries * (double)rights.Recipients / reported.Beneficiaries),
            successor.OpeningBeneficiaries);
        Assert.Equal(origin.AnnualSpendingMillions * rights.Monthly / reported.Payments, successor.AnnualSpendingMillions, 6);
        Assert.Equal(origin.OpeningBeneficiaries, plans.Sum(plan => plan.OpeningBeneficiaries));
        Assert.Equal(origin.AnnualSpendingMillions, plans.Sum(plan => plan.AnnualSpendingMillions), 6);
    }
}
