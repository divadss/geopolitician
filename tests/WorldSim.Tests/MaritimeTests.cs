using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;
using static WorldSim.Simulation.SeaPassages.Basin;

namespace WorldSim.Tests;

public sealed class MaritimeTests
{
    private static readonly DateOnly Month = new(2000, 1, 1);

    [Fact]
    public void CommercialPassagesDivertOnlyTheUnservedShareAndKeepFiniteCapacity()
    {
        var open = new SeaPassages(Month, new Dictionary<string, double>());
        var split = open.Book(Atlantic, Indian, 1500).ToArray();
        Assert.Equal(1500, split.Sum(s => s.Slots));
        Assert.Contains(split, s => s.Via.Contains("Suez") && !s.Rerouted);
        Assert.Contains(split, s => s.Via.Contains("Cape of Good Hope") && s.Rerouted);
        var report = open.Report();
        Assert.Equal(8, report.Length);
        Assert.Equal(split.Sum(s => s.Fees), report.Sum(p => p.FeesUsd), 7);
        Assert.All(report, p => Assert.InRange(p.Used, 0, p.Available));
        Assert.Equal(1400, report.Single(p => p.Id == "Suez").Used);
        Assert.DoesNotContain(open.Book(Indian, Atlantic, 10), s => s.Via.Contains("Suez"));
    }

    [Fact]
    public void PassageClosuresDoNotInventRoutesOutOfAnIsolatedBasin()
    {
        var sea = new SeaPassages(Month, new Dictionary<string, double> { ["Suez"] = 1, ["Hormuz"] = 1 });
        Assert.Empty(sea.Book(Gulf, Atlantic, 20));
        var detour = Assert.Single(sea.Book(Atlantic, Indian, 20));
        Assert.True(detour.Rerouted);
        Assert.Equal(20, detour.Slots);
        Assert.Contains("Cape of Good Hope", detour.Via);
        Assert.All(sea.Report(), p => Assert.Equal(0, p.Used));
    }

    [Fact]
    public void OlderFleetsSpendMoreWithinTheSameBudget()
    {
        var service = new ServiceAccounts(new(MilitaryBranch.Navy, 25000, 0, 1), 100, 100, 60, 30, 10);
        var force = new DefenseState("ABC", 25000, 0, 100, 0,
            Composition: new([service], [new("ABC-1", MilitaryBranch.Navy, 25000)], 0, "Test", EvidenceStatus.Estimated));
        var opening = MaritimeAccounts.Account(force, Month, 1, [], true).Navy!;
        Assert.Equal(3, opening.Fleets.Length);
        DefenseState Settle(double age) => MaritimeAccounts.Account(force with
        {
            Navy = opening with { Fleets = [.. opening.Fleets.Select(f => f with { AgeYears = age })] }
        }, Month, 1, [new("ABC-1", 250, 1, .5)], false);
        var old = Settle(30);
        var young = Settle(3);
        Assert.True(old.Navy!.AgeCost > young.Navy!.AgeCost);
        Assert.Equal(.5, old.Navy.LocalOrders);
        var booked = old.Composition!.Services.Single();
        Assert.Equal(100d, booked.Operations + booked.Investment + booked.Payroll);
        Assert.True(booked.Investment < young.Composition!.Services.Single().Investment);
    }

    [Fact]
    public void WorldClosesSharedShippingAndNavyBooksAndPersistsIndependentHistories()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Contains(world.Security!.Defense, d => d.Navy?.Fleets.Length > 1);
        var available = MaritimeAccounts.Yards(scenario, world);
        var closed = new MaritimeTrade(scenario, world, Month, available, _ => 1,
            new Dictionary<string, double> { ["Suez"] = 1, ["Panama"] = 1, ["Malacca"] = 1 });
        var result = closed.Industry("GBR", "CHN", 1);
        Assert.Equal(1, result.Delivered, 8);
        var redirected = closed.Finish();
        Assert.Contains(redirected.Shipments, s => s.Rerouted);
        Assert.Equal(.8, redirected.Shipments.Sum(s => s.ValueUsd), 8);
        var blocked = new MaritimeTrade(scenario, world, Month, available, _ => 0);
        Assert.Equal(.2, blocked.Industry("GBR", "CHN", 1).Delivered, 8);
        Assert.Equal(.8, blocked.Finish().Shipments.Sum(s => s.HeldUsd), 8);
        while (world.Date < Month.AddMonths(2)) world = engine.Advance(world, true);
        var report = Assert.IsType<MaritimeMonth>(world.CivilTransport!.Maritime);
        Assert.Equal(Month.AddMonths(1), report.Month);
        Assert.Contains(report.Shipments, s => s.Traffic == "industry" && s.ValueUsd > 0);
        Assert.Contains(report.Shipments, s => s.Traffic == "energy" && s.ValueUsd > 0);
        Assert.Contains(report.Ports, p => p.Yard?.Jobs > 0);
        Assert.Contains(report.Passages, p => p.Used > 0);
        Assert.Equal(report.Shipments.Sum(s => s.Slots) * 2, report.Ports.Sum(p => p.Handled), 6);
        Assert.Equal(report.Shipments.Sum(s => s.FeesUsd), report.Passages.Sum(p => p.FeesUsd), 6);
        Assert.All(report.Ports, p => Assert.InRange(p.Handled, 0, p.Capacity + 1e-8));
        Assert.All(report.Shipments, s => Assert.True(s.HeldUsd == 0 || s.ValueUsd == 0));
        Assert.Equal(report.Shipments.Length, JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(report))!.Shipments.Length);
        foreach (var state in world.Security!.Defense.Where(d => d.Navy != null))
        {
            var service = state.Composition!.Services.Single(s => s.Plan.Branch == MilitaryBranch.Navy);
            var ledger = JsonSerializer.Deserialize<NavyLedger>(JsonSerializer.Serialize(state.Navy))!;
            Assert.Equal(service.Plan.Personnel, ledger.Fleets.Sum(f => f.Personnel));
            Assert.Equal(ledger.Fleets.Length, ledger.Fleets.Select(f => f.Id).Distinct().Count());
            Assert.All(ledger.Fleets, f => Assert.Equal(2, f.History.Length));
            if (service.Spent is not { } spent) continue;
            Assert.Equal(spent, (service.Payroll + service.Operations + service.Investment)!.Value, 7);
            Assert.Equal(spent, ledger.Fleets.Sum(f => f.History[^1].Spending ?? 0), 7);
            Assert.InRange(ledger.LocalOrders!.Value, 0, service.Investment!.Value);
        }
    }
}
