using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FoundingMandateCountsLocalVotersAndSeparatesPublicFromMilitaryBacking()
    {
        ImmutableArray<Constituency> districts = [
            new("West", "West", 900, 80, 52, [], null, null),
            new("East", "East", 100, 50, 52, [], null, null)];
        Mandate west = new("West", 80, 80, true);
        Mandate east = new("East", 30, 50, true);
        var expected = 52 + .75 * (.72 * (80 - 52) + .05 * (30 - 52));
        var vote = FoundingMandate.From([west, east], districts, 60, null, 25, 100);
        Assert.Equal(expected, vote.Approval, 9);
        Assert.Equal(.25, vote.Alignment);
        Assert.Equal(vote, FoundingMandate.From([east, west], districts, 60, null, 25, 100));
        Assert.Equal(52, FoundingMandate.From([west with { Turnout = 0 }], districts, 60, null, 125, 0).Approval);
        var movement = new RegionalMovement("local", "P", "R", "Home", 0, 0, 0, 0, 0, 85, 0, 40,
            1, "Insurgency", null, 0, 0, 0);
        var rebellion = FoundingMandate.From([], districts, 60, movement, 0, 0);
        Assert.Equal(0, rebellion.Alignment);
        Assert.True(vote.Approval > rebellion.Approval);
        Assert.Equal(rebellion, FoundingMandate.From([], districts, 60, movement with { Control = 100 }, 0, 0));
        Assert.True(FoundingMandate.From([], districts, 60, movement with { Support = 20 }, 0, 0).Approval < 52);
    }

    [Fact]
    public void FoundingMandateExpiresAndDoesNotInheritTheParentsOfficerLoyaltyOrApproval()
    {
        var since = new DateOnly(2250, 8, 2);
        var host = RegimeCountry("FRA");
        var c = WithOrder(host, host.Institutions!.Government! with { ArmyLoyalty = 4, OfficerAmbition = 85 });
        var independent = CharterDraft.Founding(c, since, 1, new(73, .7));
        var transferred = CharterDraft.Founding(c, since, 1, new(73, 0));
        var disputed = CharterDraft.Founding(c, since, 1, new(23, 0));
        Assert.True(independent.ArmyLoyalty > transferred.ArmyLoyalty && transferred.ArmyLoyalty > disputed.ArmyLoyalty);
        Assert.True(independent.OfficerAmbition > transferred.OfficerAmbition);
        Assert.True(transferred.SecurityLoyalty > disputed.SecurityLoyalty);
        Assert.Equal(73, independent.FoundingApproval);
        Assert.Equal(independent.ArmyLoyalty, CharterDraft.Founding(c with { GovernmentSupport = 0 }, since, 1, new(73, .7)).ArmyLoyalty);
        var early = FoundingMandate.ApprovalTarget(30, 73, since, since.AddMonths(1));
        var later = FoundingMandate.ApprovalTarget(30, 73, since, since.AddMonths(13));
        Assert.True(early > later && later > 30);
        Assert.Equal(30, FoundingMandate.ApprovalTarget(30, 73, since, since.AddYears(2)));
    }

    [Fact]
    public void FoundingMandateCanOnlyCountTroopsActuallyTransferredToTheNewState()
    {
        var world = February.Value;
        var def = Scenario.Countries.Single(d => d.Id == "FRA");
        var independence = new Independence("TMP", "Test", "tmp", def.Id, [def.Regions[0].Id], world.Date);
        var security = world.Security!;
        var force = security.Defense.Single(d => d.CountryId == def.Id);
        var original = MilitarySuccession.Divide(security, Scenario.Security!, def, independence, .1, 0, out var zero);
        var split = MilitarySuccession.Divide(security, Scenario.Security!, def, independence, .1, int.MaxValue, out var joined);
        var transferred = split.Defense.Single(d => d.CountryId == independence.Id).ActivePersonnel!.Value;
        Assert.Equal(0, zero);
        Assert.InRange(joined, 1, transferred);
        Assert.Equal(joined, transferred - original.Defense.Single(d => d.CountryId == independence.Id).ActivePersonnel);
        Assert.Equal(force.ActivePersonnel, transferred + split.Defense.Single(d => d.CountryId == def.Id).ActivePersonnel);
    }
}
