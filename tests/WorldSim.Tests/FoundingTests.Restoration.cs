using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Title(WorldState world, string name, int days = 1)
    {
        var order = world.Constitution!.Order!;
        var former = order.Status(world.Countries[^1].Id)!;
        var title = former with
        {
            Status = name,
            Host = name == "In exile" ? "AUT" : null,
            Since = world.Date.AddDays(days)
        };
        return world with
        {
            Constitution = world.Constitution with { Order = order with { Governments = order.Governments.Replace(former, title) } }
        };
    }

    private static WorldState DisplacedAfterCession(WorldEngine engine)
    {
        var world = Presidential.Value;
        var player = world.PlayerStates!.States[0];
        world = Administration(world, player.Region, player.Id, "CZE", true);
        world = Administration(world, "CZ-31", "CZE", player.Id, true);
        world = Administration(world, "CZ-64", "CZE", player.Id, true);
        RegionalOccupation Held(string region, string holder) =>
            new(region, player.Id, holder, "former", "settled", "battle-" + region, world.Date) { Resistance = .6 };
        var security = world.Security! with
        {
            // Even a stale occupation of the former capital cannot undo a transfer.
            Occupations = [Held(player.Region, "DEU"), Held("CZ-64", "SVK"), Held("CZ-31", "DEU")]
        };
        return Calendar(engine, Title(world with { Security = security }, "In exile"));
    }

    private static LegalAction Petition(WorldState world) => Assert.Single(
        PlayerAuthority.Powers(world, world.PlayerStates!.States[0], world.Countries[^1]), x => x.Id == "restore");

    [Theory]
    [InlineData("CZ-31", "DEU")]
    [InlineData("CZ-64", "SVK")]
    public void ExileCanAskOnlyForWithdrawalFromTheChosenSovereignRegion(string region, string controller)
    {
        var engine = new WorldEngine(Scenario);
        var world = DisplacedAfterCession(engine);
        var state = world.PlayerStates!.States[0];
        Assert.Equal(["CZ-31", "CZ-64"], Petition(world).ReturnRegions!.Value);
        var order = Submit(world, "restore");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Region = state.Region }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Region = "AT-9" }));
        var (pending, receipt) = engine.Govern(world, order with { Region = region });
        var motion = Assert.Single(Office(pending).Agenda, m => m.Id == order.Id);
        Assert.Equal(new WithdrawalRequest(controller, "battle-" + region), motion.Withdrawal);
        Assert.Equal(motion, JsonSerializer.Deserialize<OfficialMotion>(JsonSerializer.Serialize(motion)));
        var resolved = engine.ReviewPlayerStates(pending with { Date = receipt.Review!.Value });
        var chosen = Assert.Single(resolved.Security!.Occupations!.Value, o => o.WithdrawalOn != null);
        Assert.Equal(region, chosen.RegionId);
        Assert.Equal(resolved.Date.AddDays(14), chosen.WithdrawalOn);
        Assert.Equal(region, Office(resolved).Minutes[^1].Target);
        Assert.Equal("withdrawal", Office(resolved).Minutes[^1].Reason);
        Assert.Equal("exile", Office(resolved).Leader.Status);
        Assert.NotNull(Petition(resolved).Obstacle);
        Assert.Equal(resolved.Date.AddDays(90), Petition(resolved).NextRequestOn);
        Assert.Null(Office(resolved).NextPetition);
    }

    [Fact]
    public void ANewOccupationOrTransferCannotInheritAPendingWithdrawalRequest()
    {
        var engine = new WorldEngine(Scenario);
        var world = DisplacedAfterCession(engine);
        var (pending, receipt) = engine.Govern(world, Submit(world, "restore") with { Region = "CZ-31" });
        var security = pending.Security!;
        var area = security.Occupations!.Value.Single(o => o.RegionId == "CZ-31");
        var title = security.Administration!.Value.Single(a => a.RegionId == "CZ-31");
        foreach (var changed in new[]
        {
            security with { Occupations = security.Occupations.Value.Replace(area, area with { Controller = "POL" }) },
            security with { Occupations = security.Occupations.Value.Replace(area, area with { BattleId = "new" }) },
            security with { Occupations = security.Occupations.Value.Replace(area, area with { CessionOn = world.Date.AddDays(15) }) },
            security with { Occupations = security.Occupations.Value.Remove(area) },
            security with { Administration = security.Administration.Value.Replace(title, title with { Sovereign = "CZE" }) },
            security with { ContestedControl = [new(area.RegionId, world.Date, [])] }
        })
        {
            var closed = engine.ReviewPlayerStates(pending with { Date = receipt.Review!.Value, Security = changed });
            Assert.All(closed.Security!.Occupations!.Value, o => Assert.Null(o.WithdrawalOn));
            Assert.Equal("cancelled", Office(closed).Minutes[^1].Result);
            Assert.Null(Office(closed).NextPetition);
            Assert.Null(Office(closed).NextRestoration);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestorationWaitsForAPriorDecisionOnlyAndKeepsTheDeadlineFromOlderSaves(bool success)
    {
        var engine = new WorldEngine(Scenario);
        var world = DisplacedAfterCession(engine);
        var office = Office(world);
        var normal = ChangeOffice(world, office with { NextPetition = world.Date.AddDays(60) });
        Assert.Null(Petition(normal).Obstacle);
        var (pending, _) = engine.Govern(normal, Submit(normal, "restore") with { Region = "CZ-64" });
        Assert.Contains(Office(pending).Agenda, m => m.Action == "restore");
        var request = new OfficeRecord(world.Date, "restore", success ? "implemented" : "failed",
            success ? "withdrawal" : "isolation", "diplomacy", "foreign");
        var limit = world.Date.AddDays(90);
        var legacy = office with { NextPetition = limit, Minutes = office.Minutes.Add(request) };
        var older = ChangeOffice(world, JsonSerializer.Deserialize<GovernmentOffice>(JsonSerializer.Serialize(legacy))!);
        Assert.Equal(limit, Petition(older).NextRequestOn);
        Assert.NotNull(Petition(older with { Date = limit.AddDays(-1) }).Obstacle);
        Assert.Null(Petition(older with { Date = limit }).Obstacle);
        var dates = PlayerAuthority.SeparatePetitionDates(Office(older), world.Date);
        Assert.Null(dates.NextPetition);
        Assert.Equal(limit, dates.NextRestoration);
        Assert.Same(dates, PlayerAuthority.SeparatePetitionDates(dates, world.Date));
        var cancelled = ChangeOffice(world, legacy with { Minutes = [request with { Result = "cancelled" }] });
        Assert.Null(Petition(cancelled).NextRequestOn);
    }

    [Fact]
    public void DissolutionKeepsTheLastReviewInTheProfileButRemovesLivePowersAndRecognition()
    {
        var engine = new WorldEngine(Scenario);
        var exile = DisplacedAfterCession(engine);
        Assert.NotNull(Server.TerritorialViews.RecognitionReviews(exile));
        var dissolved = Calendar(engine, Title(exile, "Dissolved"));
        var state = dissolved.PlayerStates!.States[0];
        Assert.Null(Server.TerritorialViews.RecognitionReviews(dissolved));
        var title = dissolved.Constitution!.Order!.Status(state.Id);
        Assert.Null(Server.TerritorialViews.DissolvedOn(title, exile.Date));
        Assert.Equal(dissolved.Date, Server.TerritorialViews.DissolvedOn(title, dissolved.Date));
        Assert.Equal(exile.PlayerStates!.States[0].Diplomacy!.Reviewed, state.Diplomacy!.Reviewed);
        Assert.NotNull(Petition(dissolved).Obstacle);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(dissolved, Submit(dissolved, "restore")));
        var restored = Calendar(engine, Title(dissolved, "Independent"));
        Assert.NotNull(Server.TerritorialViews.RecognitionReviews(restored));
        Assert.NotEqual("exile", Office(restored).Leader.Status);
    }

    [Theory]
    [InlineData("Partial recognition")]
    [InlineData("Unrecognized")]
    [InlineData("Independent")]
    [InlineData("Restored")]
    public void RestoredTerritoryAllowsReturnWithoutImplyingASeatInTheGovernment(string status)
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var leader = Office(world).Leader;
        var exile = Calendar(engine, Title(world, "In exile"));
        var absent = Office(exile);
        Assert.Equal("exile", absent.Leader.Status);
        Assert.Equal("AUT", absent.Leader.Host);
        Assert.Equal("occupation", absent.Leader.Cause);
        var stale = Calendar(engine, Title(exile, status, -2));
        Assert.Equal("exile", Office(stale).Leader.Status);
        var restored = Calendar(engine, Title(exile, status));
        var home = Office(restored);
        Assert.Equal("opposition", home.Leader.Status);
        Assert.Equal("restored", home.Leader.Cause);
        Assert.Equal(leader.Mandate + 2, home.Leader.Mandate);
        Assert.Null(home.Leader.Host);
        Assert.True(restored.PlayerStates!.Protected(world.Countries[^1].Id));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(restored, Submit(world, "tax", value: 15)));
        Assert.Equal("exile", Office(Calendar(engine, Title(exile, "Dissolved"))).Leader.Status);
        var coup = ChangeOffice(exile, absent with { Leader = absent.Leader with { Cause = "coup" } });
        Assert.Equal("exile", Office(Calendar(engine, Title(coup, status))).Leader.Status);
    }

    [Fact]
    public void RestoredCrownContinuesAnUninterruptedReignWithoutConsumingAnElection()
    {
        var engine = new WorldEngine(Scenario);
        var (world, _) = Found(engine, Prague with { Form = "absolute", Route = "dynasty" });
        var king = Office(world).Leader;
        var exile = Calendar(engine, Title(world, "In exile"));
        var restored = Calendar(engine, Title(exile, "Partial recognition"));
        var back = Office(restored).Leader;
        Assert.Equal("office", back.Status);
        Assert.Equal("restored", back.Cause);
        Assert.Equal(king.Elected, back.Elected);
        Assert.Equal(king.Acceded, back.Acceded);
        Assert.Equal(king.Generation, back.Generation);
        Assert.Equal("absolute", back.Form);
        Assert.Equal("restored", Office(restored).Terms[^1].Entry);
    }
}
