using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class TheatreTests
{
    private static readonly DateOnly Day = new(2000, 1, 1);
    private static readonly FieldForce Force = new(4000, 2500, .68, .87, .8, .8, .2, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);
    private static readonly WarMandate Member = new("A", "A", Day, new(1000, 100, 100, 100, null, 0, 0), 1, null,
        new("Territorial control", "X", 70, 0), new("Reduce threat", null, 40, 0), 60);

    [Fact]
    public void SitesRemainAttachedToGroundAndDisputedSpaceIsNotDoubleCounted()
    {
        var line = new FieldFront(Day, "Siege", 0, 60, .85, 1, .2, .5, Force, Force,
            [new(.2, .6, .1, .1), new(.8, .1, .1, .1), new(.1, .9, .1, .1)], 0, 0, 0)
        {
            Sites = [new("port", "P", new(.4, .45), 1), new("airport", "A", new(.1, .3), 1)]
        };
        var refined = line with { Sectors = FieldOperations.Subdivide(line.Sectors) };
        Assert.Equal(1, line.Sites[0].Holder(refined.Sectors));
        Assert.Equal(0, line.Sites[1].Holder(line.Sectors));
        Assert.Equal(line.InfrastructureA, refined.InfrastructureA, 10);
        Assert.Equal(line.PopulationA, refined.PopulationA, 10);
        Assert.True(line.PopulationA > line.ControlA);
        Assert.True(line.InfrastructureA + line.InfrastructureB <= 1);
        Assert.True(line.PopulationA + line.PopulationB <= 1);
        Assert.True(FieldOperations.Corridor(line, true) > FieldOperations.Corridor(line, false));
        var loaded = JsonSerializer.Deserialize<FieldFront>(JsonSerializer.Serialize(line))!;
        Assert.Equal(line.InfrastructureA, loaded.InfrastructureA);
    }

    [Fact]
    public void PortWithinPocketNeedsAWorkingRouteForRelief()
    {
        ImmutableArray<ContactSector> prior = [new(.2, .8, 0, 0), new(.7, .3, 0, 0), new(.2, .8, 0, 0)];
        ImmutableArray<ContactSector> cut = [new(.01, .98, 0, 0), prior[1], new(.01, .98, 0, 0)];
        ImmutableArray<FrontSite> sites = [new("port", "P", new(.5, .42), 1)];
        int Days(FieldForce army) => FieldOperations.Pockets(cut, prior, true, true, 1, sites, army, Force)[1].PocketA;
        Assert.Equal(0, Days(Force));
        Assert.Equal(1, Days(Force with { Routes = 0 }));
        Assert.Equal(1, Days(Force with { Delivery = .1 }));
    }

    [Fact]
    public void ForwardIssuesAndMissedInterceptionsNeverCreateOrSpendRoundsTwice()
    {
        var f = new DefenseState("A", 50000, 0, 100, 80)
        {
            Conventional = new(Day, Day, [.. MissileLogistics.Kinds.Select(k => new MissileMagazine(k, 100, 100, 60, []))]),
            DeploymentSupply = new([new("east", 14000, 1, 0, null), new("west", 8600, 1, 0, null)], 0)
        };
        f = f with { Depots = ForwardSupply.Distribute(f, Day) };
        var kind = MissileKind.AirToAir;
        int At(string r) => MissileLogistics.Available(f, kind, r);
        var east = At("east");
        var west = At("west");
        Assert.True(east > 0 && west > 0);
        Assert.Equal(100, east + west + At("home"));
        f = MissileLogistics.Spend(f, kind, east + 1, "east");
        f = MissileLogistics.Missed(f, kind, 2);
        Assert.Equal(0, At("east"));
        Assert.Equal(west, At("west"));
        Assert.Equal(3, f.Conventional![kind].Shortfall);
        Assert.Equal(east, f.Conventional[kind].Used);
        f = f with { Depots = ForwardSupply.Distribute(f, Day.AddDays(1)) };
        Assert.Equal(0, At("east"));
        f = f with { Depots = ForwardSupply.Distribute(f, Day.AddDays(20)) };
        Assert.True(At("east") > 0);
        f = MissileLogistics.Spend(f, kind, 500);
        Assert.True(f.Conventional![kind].Balances());
        Assert.Equal(0, At("east") + At("west") + At("home"));
        Assert.Equal(100, f.Conventional[MissileKind.AntiTank].Quantity);
    }

    [Fact]
    public void ConfirmationLagsRealityAndFinalReportReconciles()
    {
        var war = new DisputeState("w", "War", "A", "B", "X", "Y", 0, 0, Day, null, null, "Open", []);
        var member = Member with { Killed = 120, Limits = new("general", 100, 0, 0, "defend") };
        member = member with { Briefing = StaffReports.CloseMember(war, member, Day.AddDays(1)) };
        Assert.False(member.Limits!.Reached(member));
        Assert.Equal(120, member.Killed);
        member = member with { Briefing = StaffReports.CloseMember(war, member, Day.AddDays(3)) };
        Assert.True(member.Limits.Reached(member));
        var final = StaffReports.CloseMember(war with { PeaceOn = Day.AddDays(4) }, member with { Killed = 140 }, Day.AddDays(4));
        Assert.Equal(140, final.Confirmed);
        Assert.Equal(final.Confirmed, final.Reported);
        Assert.NotNull(final.Assessment);
    }

    [Fact]
    public void CostIsAgainstAnnualOutputAndCivilianDeathsUseIndependentCeiling()
    {
        var limits = new CampaignLimits("regional", 0, 30, 5, "contain");
        Assert.True(limits.Valid());
        Assert.False((limits with { OutputPercent = -1 }).Valid());
        Assert.False((limits with { Response = "move" }).Valid());
        Assert.False(limits.Reached(Member with { CostUsd = 59, CivilDeaths = 29, Killed = 5000 }));
        Assert.True(limits.Reached(Member with { CostUsd = 60 }));
        Assert.True(limits.Reached(Member with { CivilDeaths = 30 }));
    }

    [Fact]
    public void LocalPreparationDefenceAndExhaustionHaveOppositeEffects()
    {
        var fresh = new SectorWorks(1, 0, 0, 0, 0, 0, 0, 0);
        double Speed(SectorWorks works) => FieldOperations.AdvanceRate(Force, Force, works, true);
        Assert.True(Speed(fresh) > Speed(default));
        Assert.True(Speed(fresh with { StrainA = 1 }) < Speed(default));
        Assert.True(Speed(fresh with { RearB = 1 }) < Speed(default));
        var limit = new TheatreOrder("Defend", "Defend", Day, Day.AddDays(10), 1, 0, 0, 0, 0, .5, true);
        Assert.Equal(0, FieldOperations.AdvanceRate(Force with { Order = limit }, Force, fresh, true));
    }

    [Fact]
    public void ShipsCanRefitAbroadButRecoverFasterAtHome()
    {
        var port = ConflictRecoveryCalendar.FleetCycle(.5, 0, 1, false, .6);
        var station = ConflictRecoveryCalendar.FleetCycle(.5, 0, 1, true, .6);
        var patrol = ConflictRecoveryCalendar.FleetCycle(.5, 1, 1, true, .6);
        Assert.True(port < station && station < .5 && patrol > .5);
    }

    [Fact]
    public void ConvoyProtectionReducesPremiumWithoutImplyingSeaControl()
    {
        var exposed = new PortHazard("p", "r", 0, .4, 0, 0, 100, 0);
        Assert.True(MaritimeTrade.Insurance(exposed) > MaritimeTrade.Insurance(exposed with { Escort = 1 }));
        Assert.True(MaritimeTrade.Insurance(exposed) < MaritimeTrade.Insurance(exposed with { SeaControl = -.7 }));
        Assert.Equal(0, MaritimeTrade.Insurance(null));
    }
}
