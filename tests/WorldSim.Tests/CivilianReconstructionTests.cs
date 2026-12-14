using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ReconstructionPreservesSectorBalancesAndRestoresEssentialServicesFirst()
    {
        var world = February.Value;
        var definition = Scenario.Countries[0].Regions[0];
        var region = world.Regions[0] with { Accounts = null, Infrastructure = null };
        var first = world.Regions[0].Accounts! with
        {
            ProductiveCapital = 90,
            ConflictCapitalLoss = 10,
            CapitalRecovery = new(10, 0, 0)
        };
        var ledger = InfrastructureLedger.Settle(definition, region, first, world.Date, [], null)!;
        region = region with { Infrastructure = ledger, Accounts = first };
        var month = world.Date.AddMonths(1);
        var paid = first with { ConflictCapitalLoss = 0, CapitalRecovery = new(7, 3, 5, 1) };
        var repaired = InfrastructureLedger.Settle(definition, region, paid, month, [], null)!;
        Assert.True(repaired.Power / ledger.Power < repaired.Industry / ledger.Industry);
        Assert.Equal(7, repaired.Power + repaired.Industry + repaired.Services + repaired.Transport, 9);
        Assert.Equal(5, repaired.TotalSpending);
        Assert.Equal(1, repaired.TotalGrants);
        var idle = paid with { CapitalRecovery = new(7, 0, 0) };
        var unchanged = InfrastructureLedger.Settle(definition, region with { Infrastructure = repaired, Accounts = paid },
            idle, month.AddMonths(1), [], null)!;
        Assert.Equal(repaired.Power, unchanged.Power, 10);
        var early = InfrastructureLedger.RepairLimit(region, month, 100, false);
        Assert.True(InfrastructureLedger.RepairLimit(region, month, 100, true) < early);
        Assert.True(InfrastructureLedger.RepairLimit(region, month.AddYears(1), 100, false) > early);
    }

    [Fact]
    public void ReconstructionReportMatchesPaidWorkAndTwoIndependentDisplacementLedgers()
    {
        var world = February.Value;
        var reports = world.Countries.Select(c => c.Progress?.Reconstruction).OfType<CivilianReconstruction>().ToArray();
        Assert.NotEmpty(reports);
        var refugees = world.Migration!.Refugees ?? [];
        var domestic = world.Security!.Displacement ?? [];
        var closingAway = domestic.Sum(d => d.Away - d.DisplacedThisMonth + d.ReturnedThisMonth);
        Assert.Equal(closingAway + refugees.Sum(g => (long)g.Away), reports.Sum(r => r.Displaced));
        Assert.Equal(domestic.Sum(d => d.LastMonthReturned) + refugees.Sum(g => (long)g.Returned), reports.Sum(r => r.Returned));
        var repairs = world.Regions.Where(r => r.Accounts!.CapitalRecovery is not null).ToArray();
        Assert.Equal(repairs.Length, reports.Sum(r => r.RecoveringRegions));
        var rates = Scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var regionRates = Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Rate: rates[c.CurrencyId])))
            .ToDictionary(x => x.Id, x => x.Rate);
        var spending = repairs.Sum(r => r.Accounts!.CapitalRecovery!.SettledSpending / regionRates[r.Id]);
        Assert.Equal(spending, reports.Sum(r => r.RepairSpendingUsd), 7);
        Assert.All(repairs, r => Assert.InRange(r.Accounts!.CapitalRecovery!.SettledSpending, 0,
            r.Accounts.Expenditure.PrivateInvestment + 1e-8));
        Assert.All(reports, r => Assert.InRange(r.RestoredShare, 0, 1));
    }

    [Fact]
    public void ReconstructionReturnsObserveCurrentConditionsAndShareHousingWithoutCreatingResidents()
    {
        var world = February.Value;
        var home = Scenario.Countries[0];
        var host = Scenario.Countries[1];
        var a = home.Regions[0];
        var b = host.Regions[0];
        var scenario = Scenario with
        {
            Countries = [home with { Regions = [a], Historical = null },
            host with { Regions = [b], Historical = null }]
        };
        var month = world.Date;
        var definition = new MigrationDefinition([new(a.Id, a.Population - 1_050 + 20, .1),
            new(b.Id, b.Population + 5_000, .1)], [], [new(home.Id, month, null, 12)]);
        var market = new MigrationMarket(scenario, definition, new Dictionary<string, int> { [a.Id] = 0, [b.Id] = 1 });
        var quiet = world.Security! with
        {
            CivilianImpacts = [],
            CivilianCasualties = [],
            ServiceDeathsByResidence = null,
            VitalBalances = [],
            Displacement = [new(a.Id, b.Id, 50, LastActiveOn: month.AddMonths(-6))],
            Administration = [],
            PlayerEffects = null
        };
        var homeRegion = world.Regions[0] with
        {
            EnergyCoverage = 1,
            HealthCoverage = 1,
            Employment = 1,
            Infrastructure = null,
            Accounts = null,
            Housing = null
        };
        var prior = world with
        {
            Countries = [world.Countries[0], world.Countries[1]],
            Regions = [homeRegion, world.Regions.First(r => r.Id == b.Id) with { Housing = null }],
            Security = quiet,
            Migration = new(month.AddMonths(-1), [new(a.Id, 0, 1000, 0, 0), new(b.Id, 1000, 0, 0, 0)],
                [], [new(a.Id, b.Id, 1000, 0, 0, 5)])
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var blocked = market.Close(prior, quiet with { CivilianImpacts = [new(a.Id, 0, [], .05)] },
            month, month.AddMonths(1), events);
        Assert.Equal(0, Assert.Single(blocked.Refugees!.Value).QuietMonths);
        Assert.Equal(0, blocked.MonthlyReturnLimits![a.Id]);
        Assert.Empty(blocked.Flows);
        var open = market.Close(prior, quiet, month, month.AddMonths(1), events);
        var returned = Assert.Single(open.Refugees!.Value);
        Assert.Equal(12, returned.Returned);
        Assert.Equal(988, returned.Away);
        Assert.Equal(12, Assert.Single(open.Flows).Moved);
        var group = Assert.Single(quiet.Displacement!.Value);
        Assert.Equal(8, CivilianReturns.Remaining(group, open));
        Assert.Equal(0, CivilianReturns.Remaining(group with { ReturnedThisMonth = 8 }, open));
        Assert.Equal(0, CivilianReturns.Remaining(group with { LastActiveOn = month.AddMonths(1) }, open));
        var presence = DisplacementLedger.PresenceChanges(quiet, open);
        Assert.Equal(0, presence.Values.Sum());
        Assert.Equal(-1038, presence[a.Id]);
    }

    [Fact]
    public void ReconstructionPacesSmallCohortsAcrossLegacySaveAndQuietPeriods()
    {
        var group = JsonSerializer.Deserialize<RefugeeGroup>(
            """{"origin":"a","shelter":"b","away":1,"arrived":0,"returned":0}""", ScenarioLoader.JsonOptions)!;
        var requested = 0;
        for (var month = 0; month < 30 && requested == 0; month++)
            (group, requested) = CivilianReturns.Plan(group, 1);
        Assert.Equal(1, requested);
        var stable = group with { Away = 1000 };
        Assert.True(CivilianReturns.Plan(stable, 1).Requested > CivilianReturns.Plan(stable, .5).Requested);
        Assert.Equal(0, CivilianReturns.Plan(stable, 0).Requested);
        Assert.Equal(0, CivilianReturns.Readiness(February.Value.Regions[0] with { EnergyCoverage = 0 }, 0));
        Assert.Equal(group, JsonSerializer.Deserialize<RefugeeGroup>(JsonSerializer.Serialize(group)));
    }
}
