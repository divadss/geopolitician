using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public interface IInterventionStore
{
    InterventionPolicy Rules(string world);
    InterventionReceipt? Receipt(Guid account, Guid request);
    void Settle(Guid account, DateTimeOffset now, RunState updated, InterventionReceipt receipt);
}

public sealed partial class WorldRunner
{
    public InterventionReceipt Intervene(Guid account, InterventionOrder order, bool preview) =>
        Intervene(account, order, preview, queued: false);

    private InterventionReceipt Intervene(Guid account, InterventionOrder order, bool preview, bool queued)
    {
        lock (_gate)
        {
            if (_store is not IInterventionStore store || account == Guid.Empty || order.Id == Guid.Empty)
                throw new InvalidOperationException("Neplatný požadavek.");
            if (!preview && store.Receipt(account, order.Id) is { } known)
            {
                if (known.Order != order || known.World != Scenario.Id)
                    throw new InvalidOperationException("Identifikátor už byl použit pro jinou změnu.");
                return known;
            }
            if (_current.BranchId != order.Branch || (_current.Paused && !preview && !queued))
                throw new InvalidOperationException("Změnu lze provést jen v běžícím živém světě.");
            var policy = store.Rules(Scenario.Id);
            var plan = AvailableEngine.Intervene(_current.World, order, policy);
            if (preview) return plan.Receipt;
            if (order.ConfirmWar != plan.Receipt.DeclaresWar)
                throw new InvalidOperationException("Důsledek pro vztahy se změnil. Obnovte náhled.");
            // A previously admitted payment can settle on a manual day step.
            // Recheck its terms and authority exactly as for an immediate payment.
            var next = _current with { World = plan.World };
            store.Settle(account, _clock.GetUtcNow(), next, plan.Receipt);
            _speedSampleRevision++; // A paid revision does not advance the calendar.
            _current = next;
            return plan.Receipt;
        }
    }
}
