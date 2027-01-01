using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MandatePreservesLocalAccountsAndDoesNotImplyFullSovereignty()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var kosovo = world.Countries.Single(c => c.Id == "KOS");
        Assert.Equal(new TerritorialMandate("International", "UNMIK", "KFOR", true, true, "SRB"), kosovo.Mandate);
        Assert.NotNull(kosovo.Budget);
        Assert.NotNull(kosovo.Development);
        Assert.True(world.Regions.Single(r => r.Id == "KOS").NominalOutput > 0);
        Assert.DoesNotContain(world.Security!.Administration ?? [], a => a.RegionId == "KOS");
        Assert.Equal(1, world.Constitution.MarketAccess(kosovo.Id));
        foreach (var id in new[] { "KOS", "TLS", "PSX", "SAH" })
        {
            var c = world.Countries.Single(x => x.Id == id);
            Assert.NotNull(c.Mandate);
            if (id != "KOS") Assert.Null(c.Mandate.Sovereign);
            Assert.False(CollectiveDefense.CanCommit(c));
            Assert.False(DeploymentAuthorization.Opening(c, null, world.Date, executiveOrder: true)!.Permitted);
            Assert.True(DeploymentAuthorization.Decide(c, null, world.Date, DeploymentMission.Defence)!.Permitted);
            Assert.Same(world, engine.Declare(world, id, "FRA", null));
        }
        foreach (var id in new[] { "TWN", "COK", "NIU", "SRB" })
            Assert.Null(world.Countries.Single(c => c.Id == id).Mandate);
        var old = world with { Countries = world.Countries.Replace(kosovo, kosovo with { Mandate = null }) };
        Assert.Equal(kosovo.Mandate, engine.RestoreElections(old).Countries.Single(c => c.Id == "KOS").Mandate);
    }

    [Theory]
    [InlineData("TLS", "tl", "Transferred")]
    [InlineData("KOS", "xk", "Declared")]
    public void MandateSettlementChangesTheFlagAndSurvivesReload(string id, string flag, string stage)
    {
        var opening = February.Value;
        var engine = new WorldEngine(Scenario);
        Assert.Equal("un", Scenario.Countries.Single(c => c.Id == id).Flag);
        var constitution = opening.Constitution ?? new([], [], []);
        var result = opening;
        for (var year = 2000; year < 2100; year++)
        {
            var process = result.Constitution?.Processes.Where(p => p.Id == id) ?? [];
            result = engine.ReviewStatehood(opening with
            {
                Date = new(year, 2, 2),
                Constitution = constitution with { Processes = [.. process] }
            });
            if (result.Countries.Single(c => c.Id == id).Mandate == null) break;
        }
        Assert.Equal(stage, result.Constitution!.Processes.Single(p => p.Id == id).Stage);
        Assert.Equal(flag, Scenario.At(result).Countries.Single(c => c.Id == id).Flag);
        var local = engine.RestoreElections(result).Countries.Single(c => c.Id == id);
        Assert.Null(local.Mandate);
        Assert.NotEqual("External", CommandLaw.Commander(local));
        Assert.Equal(opening.Regions, result.Regions);
    }

    [Fact]
    public void MandateRulesFollowPowersAndRequireConsentForDirectAdministration()
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "FRA");
        var administration = new TerritorialMandate("International", "Civil", "Force", true, true, "BEL");
        var restricted = country with { Mandate = administration };
        Assert.True(CampaignAims.Restricted(restricted, "DEU"));
        Assert.False(CampaignAims.Restricted(restricted with { Mandate = null }, "DEU"));
        var ballot = new ConstitutionalProcess(country.Id, "Area", "Unilateral declaration", [country.Id], [],
            "Rejected", 0, world.Date, [new(country.Id, 44, 75, true)], "", "");
        string Outcome(double support, bool consent) =>
            WorldEngine.ReviewAlternative(ballot, administration, support, consent).Stage;
        Assert.Equal("Rejected", Outcome(95, false));
        Assert.Equal("Autonomy", Outcome(30, true));
        Assert.Equal("Rejected", WorldEngine.ReviewAlternative(ballot, administration with { Sovereign = null }, 95, true).Stage);
        var returnVote = ballot with { Mandates = [new(country.Id, 30, 75, true)] };
        Assert.Equal("Reintegrated", WorldEngine.ReviewAlternative(returnVote, administration, 90, true).Stage);
        Assert.Equal("Rejected", WorldEngine.ReviewAlternative(ballot with
        {
            Mandates = [new(country.Id, 65, 75, false)]
        }, administration, 90, true).Stage);
    }
}
