using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Application;

public interface IFoundingPlaces
{
    ImmutableArray<string> CitiesFor(string map, string? region);
    IEnumerable<string> Names { get; }
}

// Account and day always come from the server. Only the five concrete command
// types are accepted at the API boundary, never the persisted envelope.
public sealed record PendingOrder(Guid Account, Guid Branch, Guid Id, DateOnly Submitted,
    PlayerOrder? Policy = null, InterventionOrder? Paid = null, SeatOrder? Seat = null,
    FoundingOrder? State = null, CareerExit? Exit = null)
{
    [JsonIgnore]
    public long Credits => Paid?.Credits ?? Seat?.Credits ?? State?.Credits ?? 0;
}

public sealed record QueueStatus(Guid Request, DateOnly Submitted, JsonElement? Receipt = null, string? Failure = null);

public interface IPendingOrderStore
{
    IReadOnlyList<PendingOrder> Waiting(Guid branch);
    QueueStatus? Status(Guid branch, Guid account, Guid id, PendingOrder? retry = null);
    void Enqueue(PendingOrder order);
    void Reject(PendingOrder order, string message);
    void CloseSeat(RunState stateToCommit, PendingOrder order);
}

public sealed partial class WorldRunner
{
    private readonly Queue<PendingOrder> _inbox = new();
    private readonly IFoundingPlaces? _places;
    private bool HasPending => _inbox.Count != 0;

    public QueueStatus? Status(Guid account, Guid request) =>
        (_store as IPendingOrderStore)?.Status(Current.BranchId, account, request);

    // Check admission, including mandate, credit quote and confirmation against
    // the published world. The simulation never consults an unpublished date.
    public object Submit(Guid account, object decision)
    {
        lock (_gate)
        {
            DrainOrders();
            var today = _current.World.Date;
            var order = decision switch
            {
                PlayerOrder p => new PendingOrder(account, p.Branch, p.Id, today, Policy: p),
                InterventionOrder i => new PendingOrder(account, i.Branch, i.Id, today, Paid: i),
                SeatOrder s => new PendingOrder(account, s.Branch, s.Id, today, Seat: s),
                FoundingOrder f => new PendingOrder(account, f.Branch, f.Id, today, State: f),
                CareerExit e => new PendingOrder(account, e.Branch, e.Request ?? Guid.NewGuid(), today, Exit: e),
                _ => throw new InvalidOperationException("Neznámý pokyn.")
            };
            if (order.Id == Guid.Empty || account == Guid.Empty || order.Branch != _current.BranchId)
                throw new InvalidOperationException("Pokyn nepatří do této hry.");
            if (_store is IPendingOrderStore queue)
            {
                if (queue.Status(order.Branch, account, order.Id, order) is { } known) return known;
                if (Sealed || HasPending)
                {
                    if (_current.Paused) throw new InvalidOperationException("Počkejte na obnovení hry.");
                    // A retry can straddle the cutoff. Look up completed synchronous
                    // requests before making a second reservation.
                    if (_store is IFoundingStore store)
                    {
                        if (order.Policy is { } p && store.Order(account, p) is { } filed) return filed;
                        if (order.Paid is { } paid && store.Receipt(account, paid.Id) is not null)
                            return Intervene(account, paid, false);
                        if (order.Seat is { } seat && store.Appointment(account, seat.Id) is not null)
                            return Appoint(account, seat);
                        if (order.State is { } state && store.Founding(account, state.Id) is not null)
                            return Apply(order, false);
                    }
                    Apply(order, true);
                    queue.Enqueue(order);
                    _inbox.Enqueue(order);
                    return new QueueStatus(order.Id, today);
                }
            }
            return Apply(order, false);
        }
    }

    private object Apply(PendingOrder order, bool validate, bool queued = false)
    {
        var account = order.Account;
        if (order.Policy is { } policy)
            return Govern(account, policy, validate, queued ? order.Submitted : null);
        if (order.Paid is { } paid)
        {
            var receipt = Intervene(account, paid, validate, queued);
            if (validate && paid.ConfirmWar != receipt.DeclaresWar)
                throw new InvalidOperationException("Důsledek pro vztahy se změnil. Obnovte náhled.");
            return receipt;
        }
        if (order.Seat is { } seat) return Appoint(account, seat, validate, queued);
        if (order.State is { } founding)
        {
            if (_places == null) throw new InvalidOperationException("Mapa sídel není dostupná.");
            return ReserveState(account, founding, _places.CitiesFor(Scenario.Map, founding.Draft?.Region), _places.Names, validate, queued);
        }
        if (order.Exit is not { } exit) throw new InvalidDataException("Missing order.");
        Retire(account, exit, validate, queued ? order : null);
        return new { Closed = true };
    }

    private bool DrainOrders()
    {
        var changed = false;
        while (_inbox.TryPeek(out var order) && order.Submitted < _current.World.Date)
        {
            // Terminal receipts and the world commit share a transaction. An I/O
            // failure keeps the head in place, including across process restarts.
            try
            {
                Apply(order, false, queued: true);
                changed = true;
            }
            catch (InvalidOperationException failure)
            {
                ((IPendingOrderStore)_store).Reject(order, failure.Message);
            }
            _inbox.Dequeue();
        }
        return changed;
    }
}
