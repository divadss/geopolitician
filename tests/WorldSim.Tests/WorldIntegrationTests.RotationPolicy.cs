using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ExpeditionReviewCabinetsDecideOncePerMonthAndLoseAuthorityImmediately()
    {
        var world = February.Value;
        var date = new DateOnly(2000, 2, 1);
        var war = CampaignAfterBattle(date, false, 120);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null });
        string[] allies = ["IND", "IRN", "AUS", "FRA", "JPN", "EGY"];
        war = war with { Partners = [.. allies.Select(id => new WarPartner(id, "IRQ", "IRQ", war.WarSince!.Value, "Treaty", true))] };
        foreach (var id in allies) countries[id] = countries[id] with { GovernmentSupport = 12 };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = war;
        for (var i = 0; i < 29; i++)
            next = CoalitionSettlement.Review(next, countries, forces, date.AddDays(i), events, 42);
        Assert.Equal(allies.Length, events.Count);
        Assert.True(events.Select(e => e.Date).Distinct().Count() > 1);
        Assert.All(next.Partners!.Value, p => Assert.Equal(
            date.AddDays(CoalitionSettlement.ReviewDay(42, war, p.CountryId, date) - 1), p.LeftOn));
        var country = allies.First(id => CoalitionSettlement.ReviewDay(42, war, id, date) != 1);
        var governance = world.Security.Defense.Single(f => f.CountryId == country).Governance!;
        forces[country] = forces[country] with { Governance = governance with { Authority = MilitaryAuthority.NoAuthority } };
        next = CoalitionSettlement.Review(war, countries, forces, date, events, 42);
        Assert.Equal(date, next.Partners!.Value.Single(p => p.CountryId == country).LeftOn);
    }

    [Theory]
    [InlineData("IRN", true)]
    [InlineData("POL", false)]
    public void ExpeditionReviewLocalMandateDependsOnWhoCrossesTheBorder(string ally, bool sideA)
    {
        var world = February.Value;
        var war = CampaignAfterBattle(world.Date, false, 120);
        var partner = sideA ? "IRQ" : "KWT";
        var opponent = sideA ? "KWT" : "IRQ";
        war = war with { Partners = [new(ally, partner, partner, war.WarSince!.Value, "Treaty", true)] };
        var battle = war.Battles.Single() with
        {
            Dynamic = true,
            ClosedOn = null,
            Administrator = ally,
            ActiveDays = 0,
            Suspended = true,
            LocalParties = sideA ? new(ally, opponent) : new(opponent, ally)
        };
        var host = world.Security!.Defense.Single(f => f.CountryId == ally);
        host = host with { Governance = host.Governance! with { Authority = MilitaryAuthority.Caretaker, CanAuthorize = false } };
        var entrant = world.Security.Defense.Single(f => f.CountryId == opponent);
        entrant = entrant with { Governance = entrant.Governance! with { Authority = MilitaryAuthority.Civilian, CanAuthorize = true } };
        bool CanFight(BattleState line) => WarEffort.HomeDefence(war, line, sideA ? host : entrant, sideA ? entrant : host);
        Assert.True(CanFight(battle));
        Assert.False(CanFight(battle with { Administrator = opponent }));
        Assert.False(CanFight(battle with { CeasefireUntil = world.Date }));
        var truce = battle with { ActiveDays = 30, CeasefireUntil = world.Date.AddDays(-14) };
        bool CanRenew(BattleState line) => WarEffort.DefensiveRenewal(war, line, sideA ? host : entrant,
            sideA ? entrant : host, world.Date);
        Assert.True(CanRenew(truce));
        Assert.False(CanRenew(truce with { Administrator = opponent }));
        Assert.False(CanRenew(truce with { CeasefireUntil = world.Date }));
        entrant = entrant with { Governance = host.Governance };
        Assert.False(CanFight(battle));
        Assert.False(CanRenew(truce));
    }

    [Fact]
    public void ExpeditionReviewAirClassesRespectRangePayloadAndReadyCounts()
    {
        var air = new AirSupport(0, 0, 0, 0, 0, 0, false, new(1, 1, 1, 1, 1, 0, 0));
        TransportFleet Fleet(string model) => TransportFleet.From(
            [new(EquipmentCategory.Aircraft, 5, 50, Model: model, Groups: [new(EquipmentType.TransportAircraft, 5, 50, 2)])],
            air, 1);
        var light = Fleet("An-26");
        var tactical = Fleet("C-130J");
        var heavy = Fleet("Il-76");
        var large = Fleet("An-124");
        Assert.Equal(44, light.Seats);
        Assert.Equal(0, light.Capacity(3000, false));
        Assert.True(tactical.Capacity(3000, false) > 0);
        Assert.Equal(0, tactical.Capacity(6500, false));
        Assert.True(heavy.Cost(6500, false) > 1);
        Assert.True(large.Capacity(6500, true) > heavy.Capacity(6500, true));
        Assert.True(double.IsPositiveInfinity(large.Cost(16000, true)));
        Assert.True((heavy with { Refuel = 1 }).Capacity(10000, false) > 0);
    }

    [Fact]
    public void ExpeditionReviewLostRangeBlocksOnlyTheAffectedSupplyRoute()
    {
        var near = BridgeGroup("airport", "near", 2);
        var far = BridgeGroup("airport", "far", 6);
        ArmyFormation[] groups = [near, far];
        var capacity = new BridgeTransport(500, 0, l => l.LandingBattle == "far" ? double.PositiveInfinity : 1);
        foreach (var g in groups) capacity.Reserve(g);
        capacity.Limit(new() { ["near"] = 20, ["far"] = 20 }, new() { ["near"] = 1000, ["far"] = 1000 },
            groups.ToLookup(g => g.Mission!.RegionId));
        Assert.Equal(1, capacity.Share(near));
        Assert.Equal(0, capacity.Share(far));
    }
}
