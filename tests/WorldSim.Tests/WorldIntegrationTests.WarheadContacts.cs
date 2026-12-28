using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    public void NuclearWarheadsProduceOnlyOrdinaryDepotContactsInActiveRegions(string owner)
    {
        var date = February.Value.Date;
        var calendar = new AirCampaignCalendar(Scenario, Scenario.Security!);
        var source = February.Value.Security!.Defense.First(f => f.Composition != null);
        var force = source with
        {
            CountryId = owner,
            DeploymentSupply = null,
            Composition = source.Composition! with { Formations = [new("troops", "base", MilitaryBranch.Land, 50)] }
        };
        var battle = new BattleState("front", "active", owner, date, 0, 0, 0, 0, [0]);
        var war = new DisputeState("war", "", "a", "b", "", "", 0, 0, date, null, null, "",
            [battle, battle with { Id = "past", RegionId = "closed", ClosedOn = date },
                battle with { Id = "talks", RegionId = "truce", CeasefireUntil = date.AddDays(1) }]);
        IEnumerable<AirContact> Depots(DefenseState defender, WarheadInventory? inventory) =>
            calendar.Observe(war, defender, date, inventory).Where(c => c.Target == StrikeTarget.Depot);

        Assert.Empty(Depots(force, null));
        Assert.Empty(Depots(force, new(1, [new("active", 0, Destroyed: 1)])));
        Assert.Empty(Depots(force, new(1, [new("active", 0, Sealed: 1, Blocked: true)])));
        var inventory = new WarheadInventory(4, [new("active", 1), new("closed", 1), new("truce", 1), new("rear", 1)]);
        var expected = new AirContact(war.Id, owner, StrikeTarget.Depot, "active", null, date, 1, "");
        Assert.Equal(expected, Assert.Single(Depots(force, inventory)));
        Assert.Equal(expected, Assert.Single(Depots(force, new(1, [new("active", 0, Sealed: 1)]))));

        var area = new RegionalDeploymentSupply("active", 20, 1, 0, null)
        {
            Warehouse = new(new(1, 0, 0, 0), default, default, default, default, default, 1, 0)
        };
        var supplied = force with { DeploymentSupply = new([area], 0) };
        Assert.Equal(expected, Assert.Single(Depots(supplied, null)));
        var reports = new AirCampaignCalendar.ContactSelection();
        foreach (var contact in Depots(supplied, inventory)) reports.Offer(contact, date);
        Assert.Equal(expected, Assert.Single(reports.Snapshot()));
    }
}
