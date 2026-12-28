using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void VenezuelaKeepsTheOpeningAssemblyAndSchedulesBothTransitionalElectionsTogether()
    {
        var c = February.Value.Countries.Single(x => x.Id == "VEN");
        Assert.Equal(50, c.Assembly!.Seats["VE602"]);
        Assert.DoesNotContain(c.Politics!.Parties, p => p.Id == "VE602");
        var party = Assert.Single(c.Politics.Parties, p => p.Id == "VE8");
        Assert.True(party.Admitted);
        Assert.Equal("Hugo Chávez", party.Leader.Name);
        var recorded = Scenario.Countries.Single(x => x.Id == "VEN");
        Assert.Equal(new DateOnly(2000, 7, 30), recorded.ExecutiveElectionLaw!.FirstElection);
        Assert.Equal(recorded.ElectionLaw!.FirstElection, recorded.ExecutiveElectionLaw.FirstElection);
        Assert.True(recorded.ExecutiveElectionLaw.Notice?.Provisional);
        Assert.Equal(new DateOnly(2000, 6, 25), c.ExecutiveCycle!.NextElection);
        Assert.Equal(c.NextElection, c.ExecutiveCycle.NextElection);
        Assert.Equal(6, recorded.ExecutiveElectionLaw.TermYears);
        Assert.Equal("VE8", c.ExecutiveCycle.Officeholder.PartyId);
    }

    [Fact]
    public void VenezuelanRegionalProfilesPreserveNationalEmploymentAndLeaveSmallIslandsAlone()
    {
        var country = Scenario.Countries.Single(x => x.Id == "VEN");
        var regions = country.Regions;
        Assert.Equal(24, regions.Count(r => RegionalProfile.For(r.Id) != null));
        Assert.Null(RegionalProfile.For("VEN+99?"));
        Assert.Null(RegionalProfile.For("VE-W"));
        Assert.Equal("Energy", RegionalProfile.Specialization("VE-V"));
        Assert.Equal("Finance", RegionalProfile.Specialization("VE-A"));
        var profiled = regions.Where(r => RegionalProfile.For(r.Id) != null).ToArray();
        double Workers(RegionDefinition r) => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment;
        Assert.Equal(.2298898393, profiled.Sum(r => Workers(r) * r.Labor!.IndustrialJobShare) / profiled.Sum(Workers), 8);
        Assert.True(profiled.Max(r => r.IndustrialShare) - profiled.Min(r => r.IndustrialShare) > .25);
        var workforce = regions.Sum(r => r.Population) * country.Opening!.LaborForceShare;
        Assert.Equal(workforce, regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 3);
        Assert.Equal(workforce * country.Opening.Employment,
            regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 3);
        var report = February.Value.Countries.Single(x => x.Id == "VEN").EconomyReport!;
        Assert.True(report.External.Other?.Inputs > 0);
        Assert.True(report.External.Other?.Sales > 0);
    }

    [Fact]
    public void VenezuelanCrudeIsCountedOnceAndTheAccountSurvivesReload()
    {
        var world = February.Value;
        var grid = world.Power!.Countries["VEN"];
        Assert.InRange(grid.ReservoirTwh, 0, Scenario.EnergyOrigins["VEN"].Generation[4] / 4);
        var account = world.Countries.Single(x => x.Id == "VEN").EconomyReport!.Petroleum!;
        Assert.Equal(grid.Fuels[0].Production, account.Light + account.Heavy + account.ExtraHeavy, 9);
        Assert.Equal(account.RevenueUsd, account.CostsUsd + account.PublicClaimUsd +
            account.InvestmentUsd + account.RetainedUsd, 8);
        Assert.Equal(account, JsonSerializer.Deserialize<PetroleumAccount>(JsonSerializer.Serialize(account)));
        foreach (var fuel in grid.Fuels)
            Assert.Equal(fuel.Opening + fuel.Production + fuel.Imports,
                fuel.Used + fuel.Closing + fuel.Exports, 8);
    }

    [Fact]
    public void VenezuelaPeerEcuadorRetainsMonetaryPolicyEvenWithAnExplicitExchangePeg()
    {
        var floating = February.Value.Currencies.Single(c => c.Id == "ECS");
        Assert.NotEqual(25_000, floating.UnitsPerDollar);
        var scenario = Scenario with
        {
            Currencies = [.. Scenario.Currencies.Select(c => c.Id == "ECS" ? c with { Peg = new("USD", 25_000) } : c)]
        };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var treasury = opening.Countries.Single(c => c.Id == "ECU");
        // A peg does not suppress monetary financing when a deficit exists.
        // The calibrated treasury can now run a surplus, so create a tax
        // shortfall explicitly and verify that the unconstrained one does not print.
        var normal = engine.Advance(opening with { Date = new(2000, 1, 31) }, true);
        var solvent = normal.Countries.Single(c => c.Id == "ECU");
        if (solvent.Budget!.Balance >= 0) Assert.Equal(0, solvent.EconomyReport!.Petroleum!.MoneyFinanceUsd);
        var accounts = treasury.PublicAccounts!;
        var law = accounts.Law;
        var reduced = treasury with
        {
            IncomeTaxRate = 0,
            PublicAccounts = accounts with { Law = law with { Taxes = law.Taxes with { Standard = 0, Reduced = 0 } } }
        };
        var world = engine.Advance(opening with
        {
            Date = new(2000, 1, 31),
            Countries = opening.Countries.Replace(treasury, reduced)
        }, true);
        var sucre = world.Currencies.Single(c => c.Id == "ECS");
        var dollar = world.Currencies.Single(c => c.Id == "USD");
        Assert.Equal(25_000 * dollar.UnitsPerDollar, sucre.UnitsPerDollar);
        Assert.NotEqual(dollar.PolicyRate, sucre.PolicyRate);
        var country = world.Countries.Single(c => c.Id == "ECU");
        var account = country.EconomyReport!.Petroleum!;
        var budget = country.Budget!;
        var deficit = Math.Min(budget.NewBorrowing, Math.Max(0, -budget.Balance)) / sucre.UnitsPerDollar;
        Assert.True(account.MoneyFinanceUsd > 0);
        Assert.InRange(account.MoneyFinanceUsd, 0, deficit);
        Assert.InRange(account.ExchangeControls, 0, .10);
    }

    [Fact]
    public void VenezuelanStrikeRequiresMobilizationAndCannotImmediatelyRepeat()
    {
        var world = February.Value;
        var c = world.Countries.Single(x => x.Id == "VEN");
        var report = c.EconomyReport!;
        var oil = report.Petroleum!;
        var power = world.Power!;
        PetroleumAccount Next(PetroleumAccount last) => PetroleumEconomy.Close(PetroleumEconomy.Profile(c.Id)!,
            c with { EconomyReport = report with { Petroleum = last } }, report, power, power.Countries[c.Id],
            Scenario.EnergyOrigins[c.Id], 680, c.Development!.Observation.NominalOutputUsd, true, 0);
        Assert.Equal(0, Next(oil with { Polarization = 0 }).StrikeMonths);
        var strike = Next(oil with { Polarization = .95 });
        Assert.InRange(strike.StrikeMonths, 2, 4);
        var settled = strike;
        for (var i = 0; i < strike.StrikeMonths; i++) settled = Next(settled);
        Assert.Equal(0, settled.StrikeMonths);
        Assert.True(settled.Expertise < strike.Expertise);
        Assert.Equal(0, Next(settled).StrikeMonths);
    }

    [Fact]
    public void VenezuelaSupplyShockAffectsMigrationAndDollarizedStatesCannotMonetizeDebt()
    {
        var world = February.Value;
        var c = world.Countries.Single(x => x.Id == "VEN");
        var report = c.EconomyReport!;
        var power = world.Power!;
        var grid = power.Countries[c.Id];
        var fuels = grid.Fuels.ToArray();
        fuels[0] = fuels[0] with { Production = .4 * fuels[0].Production };
        PetroleumAccount Close(PowerAccount g, bool sovereign) => PetroleumEconomy.Close(
            PetroleumEconomy.Profile(c.Id)!, c, report, power, g, Scenario.EnergyOrigins[c.Id],
            680, c.Development!.Observation.NominalOutputUsd, sovereign, .99);
        var normal = Close(grid, true);
        var loss = Close(grid with { Fuels = fuels }, true);
        Assert.True(loss.DeparturePressure > normal.DeparturePressure);
        Assert.True(loss.PublicClaimUsd < normal.PublicClaimUsd);
        Assert.True(loss.Medicine < normal.Medicine);
        var shared = Close(grid with { Fuels = fuels }, false);
        Assert.Equal(0, shared.MoneyFinanceUsd);
        Assert.Equal(0, shared.MoneyPressure);
        Assert.Equal(0, shared.ExchangeControls);
    }
}
