using System.Collections.Immutable;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void StrategicMapLimitsLookbackAndNeverUsesThePortAsTheSiteOfASinking()
    {
        var day = February.Value.Date;
        var state = NuclearWar();
        StrategicIncidentRecord Raid(int age, bool underway = false, int hits = 1)
        {
            var date = day.AddDays(-age);
            var contact = new AirContact("war", "CZE", underway ? StrikeTarget.Convoy : StrikeTarget.Depot, "port",
                null, date, .5, "news")
            { Position = underway ? new("origin", "port", .25) : null };
            var mission = new MissionReport(contact, StrikePlatform.Fighter, "origin", 0, false, false, 1, hits)
            { Supplies = default(FieldCargo).WithRounds(new(5, 6, 7, 8, 9)) };
            return new(new("raid", date, "war", "USA", "port", StrategicIncidentKind.Bombardment), "event")
            { Mission = mission };
        }

        var old = Raid(2, true);
        var missing = old with { Mission = old.Mission! with { Contact = old.Mission!.Contact with { Position = null } } };
        state = state with
        { StrategicHistory = [Raid(7), Raid(6), missing, Raid(1, true), Raid(0, hits: 0), Raid(0), Raid(-1)] };
        var current = StrategicSituation.Read(state, day)!;
        Assert.Empty(current.Reports);
        Assert.Equal(2, current.Losses.Count);
        var land = Assert.Single(current.Losses, loss => loss.RegionId != null);
        Assert.Equal(2, land.Incidents);
        Assert.Equal(70, land.Tons);
        Assert.Equal(12, land.Rounds.Tank);
        Assert.Equal(day, land.On);
        var sea = Assert.Single(current.Losses, loss => loss.AtSea != null);
        Assert.True(sea.Shipment);
        Assert.Null(sea.RegionId);
        Assert.Equal(.25, sea.AtSea!.Progress);
        Assert.Equal(35, sea.Tons);
        Assert.Empty(StrategicSituation.Read(state, day.AddDays(8))!.Losses);
        Assert.Empty(StrategicSituation.Read(state, day.AddDays(-8))!.Losses);
    }

    [Fact]
    public void StrategicMapShowsPublicReviewOnlyFromItsAnnouncement()
    {
        var today = February.Value.Date;
        var state = NuclearWar();
        var affairs = state.NuclearAffairs!;
        var item = affairs.Countries["IND"];
        var weakened = item with { Doctrine = item.Doctrine! with { Credibility = .4, ReviewStarted = today, BreachOn = today } };
        var result = state with { NuclearAffairs = affairs with { Countries = affairs.Countries.SetItem("IND", weakened) } };
        var seen = StrategicSituation.Read(result, today)!.Countries.Single(c => c.CountryId == "IND");
        Assert.True(seen.Pledged);
        Assert.Equal(.4, seen.Credibility);
        Assert.Equal(today, seen.ReviewStarted);
        Assert.Equal(today, seen.BreachOn);
        var previous = StrategicSituation.Read(result, today.AddDays(-1))!.Countries.Single(c => c.CountryId == "IND");
        Assert.Null(previous.ReviewStarted);
        Assert.Null(previous.BreachOn);
        Assert.Null(StrategicSituation.Read(result, today)!.Countries.Single(c => c.CountryId == "USA").Credibility);
    }

    [Fact]
    public void StrategicMapKeepsRecoveryWhenTheReportExpiresButNeverDrawsAFictitiousImpact()
    {
        var day = February.Value.Date;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ReviewDays(NuclearWar(), 5727, 0, 4, events);
        var on = day.AddDays(3);
        var map = StrategicSituation.Read(next, on)!;
        var report = Assert.Single(map.Reports);
        Assert.Equal(Assert.Single(map.Areas).RegionId, report.RegionId);
        Assert.False(report.Intercepted);
        Assert.True(Assert.Single(map.Countries, x => x.CountryId == "CHN").Pledged);
        Assert.True(Assert.Single(map.Countries, x => x.CountryId == "IND").Pledged);
        var previous = StrategicSituation.Read(next, day)!;
        Assert.Empty(previous.Reports);
        Assert.Empty(previous.Areas);
        Assert.DoesNotContain(previous.Countries, x => x.CountryId == report.Actor);
        Assert.DoesNotContain(previous.Stores, x => x.CountryId == report.Actor);
        var later = StrategicSituation.Read(next, on.AddDays(30))!;
        Assert.Empty(later.Reports);
        Assert.Single(later.Areas);
        var clear = NuclearWar();
        var note = new NuclearCrisisReport("news", "survival", day, day, "USA", "CZE");
        var attempted = new NuclearAction("USA", "Ballistic missile", 2, 2, 2, "Intercepted", null);
        clear = clear with { NuclearAffairs = clear.NuclearAffairs! with { Reports = [note, note with { Action = attempted }] } };
        var stopped = StrategicSituation.Read(clear, day)!;
        var marker = Assert.Single(stopped.Reports);
        Assert.True(marker.Intercepted);
        Assert.Null(marker.RegionId);
        Assert.Empty(stopped.Areas);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AmmunitionBalanceDoesNotDoubleChargeCombatIssuesOrGrantThemBackNextMorning(bool useWholeIssue)
    {
        var on = February.Value.Date;
        var active = NuclearWar().Defense.First(f => f.CountryId == "USA") with { ApprovedMonthlyBudget = 0 };
        var book = active.Sustainment!;
        var rules = Scenario.Security!;
        var issue = new AmmunitionLoad(2, 3, 5, 7, 11);
        var load = default(FieldCargo).WithRounds(issue);
        var warehouse = CampaignModel.Consume(load.Scale(2), default, default, load, default, default, 0)
            with
        { OnRoute = [new(on.AddDays(1), load.Scale(.5))] };
        active = active with
        {
            DeploymentSupply = new DeploymentSupply([new RegionalDeploymentSupply("r", 20, 1, 0, null)
            { Warehouse = warehouse }], 0)
            { IssuedOn = on }
        };
        var spent = useWholeIssue ? issue : new AmmunitionLoad(1, 2, 3, 2, 9);
        var accounted = AmmunitionLedger.Settle(active.DeploymentSupply, on,
            new Dictionary<string, AmmunitionLoad> { ["r"] = spent })!;
        active = active with { DeploymentSupply = accounted };
        Assert.Equal(spent, accounted.At("r")!.Warehouse!.Used.Rounds);
        var next = WarProduction.Produce(active, rules, on, book,
            new(spent.Heavy.Total, spent.SmallArms, spent.Aviation, 0, 0), .5, 0, 0, 0, requested: spent.Heavy);
        var report = AmmunitionBalance.Read(rules, active with { Sustainment = next }, on)!;
        Assert.Equal(spent, report.Used);
        Assert.Equal(issue.Scale(2), report.Stocked.Add(report.Used));
        Assert.Equal(issue.Scale(.5), report.InTransit);
        Assert.Equal(book.Stock.Shells - spent.Heavy.Total, report.Stock.Heavy.Total, 7);
        Assert.Equal(book.Stock.SmallArms - spent.SmallArms, report.Stock.SmallArms, 7);
        Assert.Equal(book.Stock.Aviation - spent.Aviation, report.Stock.Aviation, 7);
        Assert.Equal(report.Stock.Tons, report.Stocked.Tons + report.InTransit.Tons + report.Free.Tons, 7);
        var quiet = WarProduction.Produce(active, rules, on.AddDays(1), next, default, 0, 0, 0, 0);
        Assert.Equal(default, quiet.Used);
        Assert.Equal(next.Stock, quiet.Stock);
        Assert.Null(AmmunitionBalance.Read(rules, active with { Sustainment = next }, on.AddDays(-1)));
    }
}
