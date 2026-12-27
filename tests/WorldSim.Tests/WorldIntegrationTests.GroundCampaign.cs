using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ParallelFrontsGiveOneTrainingDayAndOnlyLocalDestinationsToEachArmy()
    {
        var start = Scenario.Start;
        var date = start.AddDays(59);
        var side = SuppliedLine();
        var report = Kit([]) with
        {
            Units =
            [
                new("C", "column", 100, 0, 0, "land", 0, 0),
                new("C", "relief", 50, 0, 0, "land", 0, 0),
                new("E", "en route", 0, 500, 0, "land", 2, 0),
                new("F", "withdrawn", 50, 0, 0, "land", 0, 0),
                new("G", "future", 50, 0, 0, "land", 0, 0)
            ]
        };
        BattleState Front(string region, RegionalParties? parties, bool limited = false) =>
            new(region, region, parties?.SideB ?? "B", start, 0, 18, 0, 0, [], LocalParties: parties)
            {
                Line = new(date, "Advance", 0, 30, 0, 1, 1, 1, region == "north" ? side with { Report = report } : side,
                    side, [new(.4, .4, 0, 0) { Hours = 8, EngagedA = side.Engaged, EngagedB = side.Engaged }], 0, 0, 0)
                { LimitedTheatre = limited }
            };
        var strategy = new WarStrategy(start,
        [
            DelegateFor("A", "A") with { GroundDays = 28 },
            DelegateFor("B", "B") with { GroundDays = 18 },
            DelegateFor("C", "A") with { GroundDays = 0 },
            DelegateFor("D", "B") with { GroundDays = 20 },
            DelegateFor("E", "A") with { GroundDays = 7 },
            DelegateFor("F", "A") with { GroundDays = 22, Left = date.AddDays(-1) },
            DelegateFor("G", "A") with { GroundDays = 0, Joined = date.AddDays(1) }
        ], []);
        var war = new DisputeState("campaign", "", "A", "B", "", "", 0, 0, start, null, null, "",
            [
                Front("north", null),
                Front("east", new("A", "D")),
                Front("west", new("E", "D"), limited: true),
                Front("south", new("E", "B")) with { Suspended = true },
                Front("coast", new("E", "B")) with { CeasefireUntil = date.AddDays(3) }
            ], Chronicle: new(start, date.AddDays(-1), "Combat", 56, 1726, 1, 0, 0, 0, 0, [], [])
            { Strategy = strategy }, Initiator: "A",
            Partners: [.. strategy.Members.Skip(2).Select(m => new WarPartner(m.Country, m.Side, m.Side, m.Joined, "", true, m.Left))]);
        var state = new SecurityState([], [war]);
        var updates = war.Battles.Take(3).Select(b => new BattleDay(b.Id, date, "Active", 0, 0, 18, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), RegionId: b.RegionId)
        { Line = b.Line }).ToImmutableArray();
        var after = new ConflictEvolution(Scenario).Record(state, state with { BattleUpdates = updates }, date,
            ImmutableArray.CreateBuilder<WorldEvent>());
        var history = after.Disputes.Single().Chronicle!;
        Assert.Equal(57, history.Days);
        Assert.Equal(1729, history.FrontDays);
        var days = history.Strategy!.Members.ToDictionary(m => m.Country, m => m.GroundDays);
        Assert.Equal(29, days["A"]);
        Assert.Equal(19, days["B"]);
        Assert.Equal(1, days["C"]);
        Assert.Equal(21, days["D"]);
        Assert.Equal(7, days["E"]);
        Assert.Equal(22, days["F"]);
        Assert.Equal(0, days["G"]);
        var restored = JsonSerializer.Deserialize<DisputeState>(JsonSerializer.Serialize(after.Disputes.Single()))!;
        var current = GroundCampaign.Current([restored], date);
        Assert.Equal(4, current.Count);
        Assert.Equal(29, current["A"].Days);
        Assert.True(current["A"].Regions.SetEquals(["north", "east"]));
        Assert.Equal("north", Assert.Single(current["B"].Regions));
        Assert.Equal("north", Assert.Single(current["C"].Regions));
        Assert.Equal("east", Assert.Single(current["D"].Regions));
    }

    [Fact]
    public void LegacyTrainingCreditIsBoundedByLocalActionAndAccession()
    {
        var start = Scenario.Start;
        var through = start.AddDays(59);
        var side = SuppliedLine();
        var line = new FieldFront(through, "Advance", 0, 30, 0, 1, 1, 1, side, side, [], 0, 0, 0);
        var a = DelegateFor("A", "A");
        var c = DelegateFor("C", "B") with { Joined = through.AddDays(-2) };
        var war = new DisputeState("campaign", "", "A", "B", "", "", 0, 0, start, null, null, "",
            [
                new("one", "north", "B", start, 0, 39, 0, 0, []) { Line = line },
                new("two", "east", "C", start, 0, 25, 0, 0, [], LocalParties: new("A", "C")) { Line = line }
            ], Chronicle: new(start, through, "Combat", 55, 1800, 1, 0, 0, 0, 0, [], [])
            { Strategy = new(through, [a, c], []) }, Initiator: "A", Partners: [new("C", "B", "B", c.Joined, "", true)]);
        var current = GroundCampaign.Current([war], through);
        Assert.Equal(39, current["A"].Days);
        Assert.Equal(39, current["B"].Days);
        Assert.Equal(3, current["C"].Days);
        Assert.Equal(40, GroundCampaign.Record(a, ["A", "C"], war, war, through.AddDays(1)));
        Assert.Equal(4, GroundCampaign.Record(c, ["A", "C"], war, war, through.AddDays(1)));
        Assert.Equal(1, GroundCampaign.Record(a, ["A"], war, war with { WarSince = through.AddDays(1) }, through.AddDays(1)));
    }
}
