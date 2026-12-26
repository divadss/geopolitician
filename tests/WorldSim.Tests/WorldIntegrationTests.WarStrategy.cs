using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WarMandate DelegateFor(string id, string side, double minimum = 50) =>
        new(id, side, Scenario.Start, new(1000, 100, 100, 100, null, 0, 0), 1, null,
            new("Territorial control", "X", 70, 0), new("Reduce threat", null, 40, 0), 60,
            Minimum: minimum, Willingness: 65, OpenToPeace: true);

    [Fact]
    public void UnanimousDelegationsCannotBackdateTermsOrOverruleAJointSignatory()
    {
        var date = Scenario.Start;
        var today = date.AddDays(90);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: "A",
            Partners: [new("C", "A", "A", date, "", true, Consent: 100)]);
        var a = DelegateFor("A", "A");
        var b = DelegateFor("B", "B");
        var c = DelegateFor("C", "A");
        var history = new ConflictHistory(date, date, "Ceasefire", 90, 0, 0, 2, 100, 100, 40, [], [], QuietDays: 89);
        var council = new WarStrategy(today, [a, b, c], []);
        Assert.False(ConflictEvolution.Approved(history with { Strategy = council }));
        var absent = council with { Members = [a, b] };
        var bid = WarStrategyCalendar.Bargain(war, history, absent, today, events);
        Assert.False(bid.Accepted);
        Assert.False(WarStrategyCalendar.Bargain(war, history, bid, today.AddDays(1), events).Accepted);
        foreach (var member in council.Members)
        {
            var veto = council with { Members = council.Members.Replace(member, member with { OpenToPeace = false }) };
            Assert.False(WarStrategyCalendar.Bargain(war, history, veto, today, events).Accepted);
        }
        var accepted = WarStrategyCalendar.Bargain(war, history, council, today, events);
        Assert.True(ConflictEvolution.Approved(history with { Strategy = accepted }));
        Assert.Equal(today, accepted.AcceptedOn);
        Assert.Same(accepted, WarStrategyCalendar.Bargain(war, history, accepted, today.AddDays(1), events));
    }

    [Fact]
    public void AnUnanimousPeaceVoteCannotBackdateConsentOrOverrideAnOpposingCabinet()
    {
        var date = Scenario.Start;
        var history = new ConflictHistory(date, date, "Fighting", 30, 30, 30, 3, 100, 100, 5, [], []);
        var war = new DisputeState("w", "", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: "A");
        var council = new WarStrategy(date, [DelegateFor("A", "A"), DelegateFor("B", "B")], []);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = date.AddDays(40);
        var accepted = WarStrategyCalendar.Bargain(war, history, council, vote, events);
        Assert.True(accepted.Accepted);
        Assert.Equal(vote, accepted.AcceptedOn);
        var veto = council with { Members = council.Members.SetItem(0, council.Members[0] with { OpenToPeace = false }) };
        Assert.False(WarStrategyCalendar.Bargain(war, history, veto, vote, events).Accepted);
    }

    [Fact]
    public void WarStrategyOnlyConcedesAgainstActualGainsAndIncludesJointSignatories()
    {
        var date = Scenario.Start;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: "A",
            Partners: [new("C", "A", "A", date, "", true)]);
        var h = new ConflictHistory(date, date, "Stalemate", 300, 300, 1, 200, 80, 80, 80, [], [], CostUsd: 1000);
        var a = DelegateFor("A", "A", 60);
        var b = DelegateFor("B", "B", 35);
        var c = DelegateFor("C", "A") with { OpenToPeace = false };
        var first = WarStrategyCalendar.Bargain(war, h, new(date, [a, b, c], []), date, events);
        Assert.False(first.Accepted);
        var second = WarStrategyCalendar.Bargain(war, h, first, date.AddMonths(1), events);
        Assert.NotEqual(first.Bids[0].Author, second.Bids[1].Author);
        Assert.False(second.Accepted);
        Assert.False(ConflictEvolution.Approved(h with { Strategy = second }));
        var won = a with { Primary = a.Primary with { Progress = 90 } };
        var veto = WarStrategyCalendar.Bargain(war, h, second with { Members = [won, b, c] }, date.AddMonths(2), events);
        Assert.False(veto.Accepted);
        var offer = WarStrategyCalendar.Bargain(war, h, veto with
        { Members = [won, b, c with { OpenToPeace = true }] }, date.AddMonths(3), events);
        Assert.True(offer.Accepted);
        Assert.Equal("B", offer.Bids[^1].Payer);
        Assert.Equal(60, offer.Bids[^1].ReparationsUsd, 5);
        var noGain = WarStrategyCalendar.Bargain(war, h, second with { Members = [a, b, c with { OpenToPeace = true }] }, date.AddMonths(2), events);
        Assert.False(noGain.Accepted);
        var saved = JsonSerializer.Deserialize<WarStrategy>(JsonSerializer.Serialize(offer))!;
        Assert.Equal(offer.Bids[^1], saved.Bids[^1]);
        Assert.Equal(offer.Members[0], saved.Members[0]);
    }

    [Fact]
    public void WarStrategyFrozenMandatesCanReopenWithoutCreatingAPeaceTreaty()
    {
        var date = Scenario.Start;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var h = new ConflictHistory(date, date, "Ceasefire", 40, 40, 0, 100, 80, 80, 80, [], [], QuietDays: 180);
        var a = DelegateFor("A", "A") with { OpenToPeace = false };
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", [], Initiator: "A");
        var frozen = WarStrategyCalendar.Bargain(war, h, new(date, [a, DelegateFor("B", "B")], []), date, events);
        Assert.True(WarStrategyCalendar.Paused(war with { Chronicle = h with { Strategy = frozen } }));
        var reopened = WarStrategyCalendar.Bargain(war, h, frozen, date.AddMonths(4), events, incident: 0);
        Assert.Equal(1, reopened.Reopenings);
        Assert.False(reopened.Accepted);
        Assert.Null(reopened.FrozenSince);
        Assert.False(WarStrategyCalendar.Paused(war with { Chronicle = h with { Strategy = reopened } }));
        Assert.Equal(100, WarStrategyCalendar.Strain(100, 100, 100, 100, 100, 100, 100, 100, 100, 100), 6);
        Assert.Equal(20, WarStrategyCalendar.Strain(100, 0, 0, 0, 0, 0, 0, 0, 0, 0));
    }

    [Fact]
    public void WarStrategySwappingTheTargetChangesRealOrdersButPreservesTheHomeReserve()
    {
        var world = February.Value;
        var network = Scenario.Security!.FormationNetwork!;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var links = network.Links.Where(l => !l.FleetOnly && !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (From: l.To, To: l.From) }).Distinct()
            .Where(l => owners[l.From] == "RUS" && owners[l.To] == "UKR").ToArray();
        var regions = links.Select(x => x.To).Distinct().Take(2).ToArray();
        var home = links.First().From;
        var date = world.Date;
        var input = new DisputeDefinition("test", "", "RUS", "UKR", "", "", 0, 0, null,
            [.. regions.Select(r => new FrontDefinition(r, .15, .15))]);
        var war = new DisputeState("test", "", "RUS", "UKR", "", "", 0, 0, date, null, null, "",
            [.. regions.Select(r => new BattleState(r, r, "UKR", date, 0, 0, 0, 0, []))], Initiator: "RUS");
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "RUS");
        force = force with
        {
            ActivePersonnel = 1000,
            ApprovedMonthlyBudget = 10,
            Composition = ArmyFormations.Apply(force.Composition!, [new("base", home, MilitaryBranch.Land, 1000)], date)
        };
        var deployment = new FormationDeployments(Scenario, network);
        foreach (var target in regions)
        {
            var aim = DelegateFor("RUS", "RUS") with { Primary = new("Territorial control", target, 70, 0) };
            var h = new ConflictHistory(null, null, "Mobilization", 0, 0, 0, 0, 0, 0, 0, [], []) { Strategy = new(date, [aim], []) };
            var current = war with { Chronicle = h };
            var requests = current.Battles.Select(b => new FormationFront(b.Id, b.RegionId, "RUS",
                WarStrategyCalendar.Commitment(current, b, input, "RUS", .15, force, date), false, true,
                Objective: WarStrategyCalendar.Target(current, "RUS") == b.RegionId)).ToArray();
            Assert.Equal(.3, requests.Sum(x => x.Commitment), 6);
            Assert.Equal(.2, requests.Single(x => x.Objective).Commitment, 6);
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
            var after = ArmyFormations.For(deployment.Advance(force, state, requests, true, date, events, traffic, null).Composition!);
            Assert.Equal(1000, after.Sum(g => g.Personnel));
            Assert.Equal(700, after.Where(g => g.Mission == null).Sum(g => g.Personnel));
            Assert.Equal(200, after.Where(g => g.Mission?.RegionId == target).Sum(g => g.Personnel));
            Assert.All(after.Where(g => g.Mission != null), g => Assert.Equal(g.Mission!.RegionId, g.Movement!.DestinationRegionId));
            var paused = current with { Battles = [.. current.Battles.Select(b => b.RegionId == target ? b with { Suspended = true } : b)] };
            Assert.All(paused.Battles, b => Assert.Equal(.15, WarStrategyCalendar.Commitment(paused, b, input, "RUS", .15, force, date)));
        }
    }
}
