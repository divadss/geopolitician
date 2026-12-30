using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Until(WorldEngine engine, WorldState world, DateOnly day)
    {
        while (world.Date < day) world = engine.Advance(world, true);
        return world;
    }

    private static readonly Lazy<WorldState> February = new(() =>
        Until(new(Scenario), Start.Value, Start.Value.Date.AddMonths(1).AddDays(1)));

    private static (WorldState World, PlayerState State) Found(WorldEngine engine, StateDraft draft, string id = "PS-TEST")
    {
        var market = Market(Start.Value, draft.Region);
        var quote = market.Quote(draft, 1);
        var terms = market.Ratify(quote, id);
        var world = engine.ReviewPlayerStates(February.Value with { PlayerStates = new([terms]) });
        var state = world.PlayerStates!.Find(id)!;
        Assert.True(state.Status == "Founded", state.Cancellation);
        return (world, state);
    }

    [Fact]
    public void SameDayProclamationsKeepTheCorrectIndexesAfterACancellationAndReload()
    {
        static PlayerState Prepare(StateDraft draft, string id)
        {
            var market = Market(Start.Value, draft.Region);
            return market.Ratify(market.Quote(draft, 1), id);
        }

        var first = Prepare(Prague with { Route = "coup", Form = "personal" }, "PS-FIRST");
        var last = Prepare(Prague with
        {
            Parent = "AUT",
            Region = "AT-9",
            Name = "Dunajský svaz",
            Flag = new("wedge", "F9F4E3", "953E34", "EABE6A")
        }, "PS-LAST");
        // The middle claim has become ineligible before proclamation.
        var blocked = first with { Id = "PS-STALE" };
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        var world = engine.ReviewPlayerStates(opening with { PlayerStates = new([first, blocked, last]) });
        Assert.Equal("Cancelled", world.PlayerStates!.Find(blocked.Id)!.Status);
        Assert.Equal(opening.Countries.Length + 2, world.Countries.Length);
        Assert.Equal(first.Id, world.Countries[^2].Id);
        Assert.Equal(last.Id, world.Countries[^1].Id);
        Assert.Contains(world.PlayerStates.Find(first.Id)!.Diplomacy!.Positions, p => p.Country == last.Id);
        Assert.Contains(world.PlayerStates.Find(last.Id)!.Diplomacy!.Positions, p => p.Country == first.Id);

        var fresh = new WorldEngine(Scenario);
        var next = world.Date.AddMonths(1);
        var continued = Until(engine, world, next);
        var replay = Until(fresh, world, next);
        foreach (var id in new[] { first.Id, last.Id, first.Parent, last.Parent })
            Assert.Equal(fresh.Standing(replay, id), engine.Standing(continued, id));
        Assert.Equal(replay.Regions.Select(r => r.Id), continued.Regions.Select(r => r.Id));
        Assert.True(engine.CanRestore(opening));
        Assert.True(engine.CanRestore(continued));
    }

    [Fact]
    public void PartitionTransfersResidentsBudgetAndTroopsOnceAndRetainsForeignCustody()
    {
        var engine = new WorldEngine(Scenario);
        var before = February.Value;
        var (world, state) = Found(engine, Prague);
        var list = state.Partition!;
        var index = Scenario.At(world);
        Assert.Equal(before.Countries.Length + 1, index.Countries.Length);
        Assert.Equal(before.Regions.Length, world.Regions.Length);
        Assert.Equal(Prague.Region, Assert.Single(index.Countries[^1].Regions).Id);
        Assert.Contains(list.ReplacementSeat, index.CapitalRegions!);
        Assert.Contains(Prague.Region, index.CapitalRegions!);
        Assert.DoesNotContain(index.Countries.Single(c => c.Id == state.Parent).Regions, r => r.Id == state.Region);
        Assert.Equal(before.Regions.OrderBy(x => x.Id), world.Regions.OrderBy(x => x.Id));
        var parent = before.Countries.First(x => x.Id == state.Parent);
        var rest = world.Countries.First(x => x.Id == state.Parent);
        var child = world.Countries[^1];
        Assert.Equal(state.Id, child.Id);
        Assert.Equal(parent.Development!.Observation.Population,
            rest.Development!.Observation.Population + child.Development!.Observation.Population);
        foreach (var measure in new Func<CountryState, double>[]
        {
            c => c.Debt, c => c.Budget!.Cash, c => c.Budget!.StabilizationFund, c => c.Budget!.ForeignFundUsd,
            c => c.Banking!.Balance.Deposits, c => c.Banking!.Balance.Loans, c => c.Budget!.PaymentArrears,
            c => c.Development!.Observation.NominalOutputUsd,
            c => c.InheritedReservesUsd ?? c.EconomyReport!.External.ReservesUsd
        })
            Assert.Equal(measure(parent), measure(rest) + measure(child), 6);
        var original = BondMaturities.Reconcile(parent.Maturities, parent.EconomyReport!.Treasury)!;
        Assert.Equal(original.Due, rest.Maturities!.Due + child.Maturities!.Due, 7);
        Assert.Equal(original.LongTerm[^1], rest.Maturities.LongTerm[^1] + child.Maturities.LongTerm[^1], 7);
        Assert.InRange(list.Share, .11, .12);
        Assert.Equal(0, list.Defectors);
        Assert.Equal(ExecutiveModel.Parliamentary, child.Institutions!.Government!.Charter!.Executive);
        Assert.InRange(child.NextElection, world.Date.AddDays(1), world.Date.AddYears(1));
        Assert.Equal(before.Security!.Defense.Sum(d => d.ActivePersonnel), world.Security!.Defense.Sum(d => d.ActivePersonnel));
        var (coup, revolution) = Found(new(Scenario), Prague with { Route = "coup", Form = "personal" });
        Assert.Equal(RegimeState.Closed, coup.Countries[^1].Institutions!.Government!.Level);
        Assert.True(revolution.Partition!.Defectors > 0);
        Assert.Equal(list.Army + revolution.Partition.Defectors, revolution.Partition.Army);
        Assert.Equal(before.Security.Defense.Sum(d => d.ActivePersonnel), coup.Security!.Defense.Sum(d => d.ActivePersonnel));
        Assert.True(engine.CanRestore(world));
        Assert.Same(world, engine.ReviewPlayerStates(world));
    }

    [Fact]
    public void SuccessfulProclamationDebitsOnceReopensAndClosesFirstSuccessorBudget()
    {
        using var reg = new Registry();
        var account = reg.Account("founder", 12);
        var request = reg.Proposal();
        var reservation = reg.Runner.ReserveState(account, request, []);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        Assert.Equal("Preparing", reg.Store.Founding(account)!.Status);
        reg.Reopen();
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var founded = reg.Runner.Current.World;
        Assert.Equal(request.Effective, founded.Date);
        Assert.Equal("Founded", reg.Store.Founding(account)!.Status);
        Assert.Equal(reservation.StateId, founded.Countries[^1].Id);
        var financial = reg.Accounts.History(account)!;
        Assert.Equal(0, financial.Account.Reserved);
        Assert.Equal(200, financial.Account.Credits);
        Assert.Equal("foundState", Assert.Single(financial.Payments).Receipt.Order.Metric);
        Assert.Equal(2, reg.Store.Consequences(request.Branch, reservation.StateId + "/opening", founded.Date, founded.Revision)
            .Count(e => e.Type is "state_negotiations" or "state_founded"));
        reg.Reopen(corrupt: true);
        var restored = reg.Runner.Current.World;
        Assert.Equal(founded.Countries.Length, restored.Countries.Length);
        Assert.Equal(founded.PlayerStates!.States[0].Partition, restored.PlayerStates!.States[0].Partition);
        Assert.Equal("Founded", reg.Runner.ReserveState(account, request, []).Status);
        Assert.Single(reg.Store.Spending(account, 0));
        reg.Runner.Govern(account, Submit(restored, "prioritize", "Research") with { Branch = request.Branch });
        var beforeBatch = reg.Runner.Current;
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        var batch = reg.Runner.Current.World;
        var replay = new WorldEngine(Scenario);
        var daily = beforeBatch.World;
        while (daily.Date < batch.Date) daily = replay.Advance(daily, beforeBatch.ShockEnabled);
        Assert.Equal(daily.Revision, batch.Revision);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(daily.PlayerStates),
            System.Text.Json.JsonSerializer.Serialize(batch.PlayerStates));
        Assert.Equal(daily.Countries[^1].Debt, batch.Countries[^1].Debt);
        Assert.Equal(BudgetChapter.Research, batch.Countries[^1].CabinetPriority);
        var open = Assert.Single(Office(batch).Agenda, m => m.Action == "supplies");
        Assert.Equal("prioritySet", open.Act);
        Assert.True(open.Review > batch.Date);
        var closed = Calendar(replay, batch, open.Review.DayNumber - batch.Date.DayNumber);
        Assert.Contains(Office(closed).Minutes, m => m.Action == "supplies" && m.Result == "expired" && m.Reason == "prioritySet");
        Assert.Equal(daily.Countries[^1].CabinetPriority, batch.Countries[^1].CabinetPriority);
        var successor = batch.Countries[^1];
        Assert.NotNull(successor.PublicAccounts);
        Assert.NotNull(successor.Politics);
        Assert.NotNull(successor.EconomyReport);
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, request with { Id = Guid.NewGuid() }, []));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Intervene(account,
            new(Guid.NewGuid(), request.Branch, successor.Id, "support", 100, 1, 1), false));
        Assert.Single(reg.Store.Spending(account, 0));
    }
}
