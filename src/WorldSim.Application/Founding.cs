using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public interface IFoundingStore : IInterventionStore
{
    FoundingReceipt? Founding(Guid account, Guid? request = null);
    void Reserve(Guid account, DateTimeOffset now, RunState updated, FoundingReceipt receipt);
}

public sealed partial class WorldRunner
{
    private readonly Lazy<FrozenDictionary<string, RegionPrice>> _stateTariff;

    // A resumed world may already contain player effects. Prepare the tariff
    // from a pristine engine once, not from visited, paid or occupied regions.
    private Lazy<FrozenDictionary<string, RegionPrice>> Tariff(WorldState? fresh)
    {
        if (fresh == null) return new(() => StatePrices.Prepare(Scenario, new WorldEngine(Scenario).Create()));
        var prices = StatePrices.Prepare(Scenario, fresh);
        return new(() => prices);
    }

    public IReadOnlyDictionary<string, RegionPrice> StateTariff => _stateTariff.Value;

    public FoundingMarket FoundingMarketFor(RunState run, string region, ImmutableArray<string> places)
    {
        if (string.IsNullOrEmpty(region) || Scenario.StatePriceReference == null ||
            !StateTariff.TryGetValue(region, out var price))
            throw new InvalidOperationException("V tomto regionu nelze založit stát.");
        return new FoundingMarket(Scenario, run.World, price, places);
    }

    public FoundingReceipt ReserveState(Guid account, FoundingOrder order, ImmutableArray<string> places,
        IEnumerable<string>? aliases = null)
    {
        if (account == Guid.Empty || order == null || order.Id == Guid.Empty || order.Draft == null ||
            _store is not IFoundingStore store || Scenario.StatePriceReference == null)
            throw new InvalidOperationException("Neplatná žádost o založení státu.");
        _ = StateTariff;
        lock (_gate)
        {
            if (store.Founding(account, order.Id) is { } known)
            {
                if (known.Order != order || known.World != Scenario.Id)
                    throw new InvalidOperationException("Identifikátor už byl použit pro jinou žádost.");
                return known;
            }
            if (_current.BranchId != order.Branch || _current.Paused)
                throw new InvalidOperationException("Žádost lze potvrdit jen v běžícím živém světě.");
            var policy = store.Rules(Scenario.Id);
            if (!policy.Enabled || policy.Version != order.Version)
                throw new InvalidOperationException("Kreditní zásahy jsou vypnuté nebo se změnil ceník.");
            if (store.Founding(account) is { Status: not "Cancelled" })
                throw new InvalidOperationException("Tento účet už využil možnost založit vlastní stát.");
            var market = FoundingMarketFor(_current, order.Draft.Region, places);
            var id = "PS-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
            var world = market.Reserve(order, id, aliases);
            var next = _current with { World = world };
            var receipt = new FoundingReceipt(Scenario.Id, order, id, world.Date, "Preparing");
            store.Reserve(account, _clock.GetUtcNow(), next, receipt);
            _speedSampleRevision++;
            _current = next;
            return receipt;
        }
    }
}
