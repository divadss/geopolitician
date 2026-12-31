using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public sealed record CareerLink(Guid Branch, string Scenario, string Country, string Role, string Seat,
    DateOnly? AvailableOn, bool Ready, string? Reason);
public sealed record CareerExit(Guid Branch, string Country, string Seat, Guid? Request = null);

public interface IFoundingStore : IInterventionStore
{
    CareerLink? Career(Guid account);
    SeatReceipt? Appointment(Guid account, Guid request);
    void Purchase(Guid account, DateTimeOffset now, RunState updated, SeatReceipt receipt, string name);
    FoundingReceipt? Founding(Guid account, Guid? request = null);
    ImmutableArray<(string NameKey, string Symbol)> HeldIdentities(Guid branch);
    void Report(Guid account, DateTimeOffset submitted, IdentityReport request);
    ImmutableArray<IdentityCase> Reports(Guid branch, Guid? ticket = null);
    void Resolve(Guid reviewer, DateTimeOffset reviewed, IdentityCase issue, string decision, RunState? update);
    void Reserve(Guid account, DateTimeOffset now, RunState updated, FoundingReceipt receipt);
    StateReceipt? Order(Guid account, PlayerOrder order);
    void Record(Guid account, RunState updated, PlayerOrder order, StateReceipt receipt);
}

public sealed partial class WorldRunner
{
    private readonly Lazy<FrozenDictionary<string, RegionPrice>> _stateTariff;

    public CabinetOptions CabinetChoices(WorldState world, PlayerState state) => AvailableEngine.CabinetChoices(world, state);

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
        // The visible placeholder never releases the original identity.
        // Only a branch with a moderated state needs the additional lookup.
        var held = run.World.PlayerStates?.States.Any(p => p.NameHidden || p.FlagHidden) == true &&
            _store is IFoundingStore registry ? registry.HeldIdentities(run.BranchId) : [];
        return new FoundingMarket(Scenario, run.World, price, places, held);
    }

    public StateReceipt Govern(Guid account, PlayerOrder order) => Govern(account, order, false, null);

    private StateReceipt Govern(Guid account, PlayerOrder order, bool validate, DateOnly? submitted)
    {
        if (account == Guid.Empty || order == null || order.Id == Guid.Empty ||
            _store is not IFoundingStore store || string.IsNullOrEmpty(order.StateId))
            throw new InvalidOperationException("Neplatná žádost kanceláře.");
        lock (_gate)
        {
            if (_current.BranchId != order.Branch || store.Career(account) is not { AvailableOn: null } link ||
                link.Country != order.StateId || link.Branch != order.Branch || link.Scenario != Scenario.Id ||
                (order.Seat?.ToString("D") ?? order.StateId) != link.Seat)
                throw new InvalidOperationException("Tento účet není spojen s daným státem v živé hře.");
            if (store.Order(account, order) is { } known) return known;
            var (world, receipt) = AvailableEngine.Govern(_current.World, order, submitted);
            if (validate) return receipt;
            if (submitted != null) receipt = receipt with { Submitted = submitted.Value };
            var next = _current with { World = world };
            store.Record(account, next, order, receipt);
            _speedSampleRevision++;
            _current = next;
            return receipt;
        }
    }

    public (RunState Run, FoundingReceipt? Claim, OfficeCheckpoint? Today) Government(Guid account) =>
        Government(account, out _);

    public (RunState Run, FoundingReceipt? Claim, OfficeCheckpoint? Today) Government(Guid account, out CareerLink? career)
    {
        if (account == Guid.Empty || _store is not IFoundingStore store)
            throw new InvalidOperationException("Kancelář vyžaduje přihlášení.");
        lock (_gate)
        {
            career = store.Career(account);
            if (career is { AvailableOn: null, Role: GovernmentMarket.Executive, Seat: var seat } && career.Branch == _current.BranchId &&
                _current.World.PlayerStates?.Find(career.Country) is { Office: not null } elected &&
                elected.Seats?.Any(s => s.Role == GovernmentMarket.Executive && s.Id.ToString("D") == seat) == true)
                return (_current, null, AvailableEngine.Standing(_current.World, elected.Id));
            var claim = store.Founding(account);
            if (career is not { Role: "founder", AvailableOn: null } && claim?.Status != "Cancelled")
                return (_current, null, null);
            if (claim == null || claim.Status != "Founded" || claim.Order.Branch != _current.BranchId ||
                claim.World != Scenario.Id || _current.World.PlayerStates?.Find(claim.StateId)?.Office == null)
                return (_current, claim, null);
            return (_current, claim, AvailableEngine.Standing(_current.World, claim.StateId));
        }
    }

    public FoundingReceipt ReserveState(Guid account, FoundingOrder order, ImmutableArray<string> places,
        IEnumerable<string>? aliases = null) => ReserveState(account, order, places, aliases, false, false);

    private FoundingReceipt ReserveState(Guid account, FoundingOrder order, ImmutableArray<string> places,
        IEnumerable<string>? aliases, bool validate, bool queued)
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
            if (_current.BranchId != order.Branch || (_current.Paused && !queued))
                throw new InvalidOperationException("Žádost lze potvrdit jen v běžícím živém světě.");
            var policy = store.Rules(Scenario.Id);
            if (!policy.Enabled || policy.Version != order.Version)
                throw new InvalidOperationException("Kreditní zásahy jsou vypnuté nebo se změnil ceník.");
            CheckFree(store, account);
            var market = FoundingMarketFor(_current, order.Draft.Region, places);
            var id = "PS-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
            var world = market.Reserve(order, id, aliases);
            var next = _current with { World = world };
            var receipt = new FoundingReceipt(Scenario.Id, order, id, world.Date, "Preparing")
            {
                Effective = market.Offer.Effective
            };
            if (validate) return receipt;
            store.Reserve(account, _clock.GetUtcNow(), next, receipt);
            _speedSampleRevision++;
            _current = next;
            return receipt;
        }
    }

    private static void CheckFree(IFoundingStore store, Guid account)
    {
        if (store.Career(account) is { Ready: false } career)
            throw new InvalidOperationException(career.AvailableOn is { } day
                ? $"Další kariéru lze zahájit od {day:d. M. yyyy} podle pražského času."
                : "Tento účet už má aktivní postavu nebo připravuje vznik státu.");
    }

    public SeatReceipt Appoint(Guid account, SeatOrder order) => Appoint(account, order, false, false);

    private SeatReceipt Appoint(Guid account, SeatOrder order, bool validate, bool queued)
    {
        if (account == Guid.Empty || order == null || order.Id == Guid.Empty || string.IsNullOrEmpty(order.Country) ||
            _store is not IFoundingStore store || Scenario.StatePriceReference == null)
            throw new InvalidOperationException("Neplatná žádost o funkci.");
        lock (_gate)
        {
            if (store.Appointment(account, order.Id) is { } known)
                return known.Order == order ? known : throw new InvalidOperationException("Identifikátor už byl použit.");
            if (order.Branch != _current.BranchId || (_current.Paused && !queued))
                throw new InvalidOperationException("Do funkce lze vstoupit jen v běžícím živém světě.");
            CheckFree(store, account);
            var offer = GovernmentMarket.Offers(Scenario, _current.World, StateTariff, order.Country).SingleOrDefault();
            if (offer == null || !NationalTransition.Matches(offer, order))
                throw new InvalidOperationException("Funkce není volná nebo se nabídka změnila.");
            var receipt = new SeatReceipt(order, Guid.NewGuid(), _current.World.Date);
            var next = _current with { World = AvailableEngine.Appoint(_current.World, receipt) };
            if (validate)
            {
                var rules = store.Rules(Scenario.Id);
                if (!rules.Enabled || rules.Version != order.Version)
                    throw new InvalidOperationException("Pravidla se změnila. Obnovte nabídku.");
                return receipt;
            }
            store.Purchase(account, _clock.GetUtcNow(), next, receipt, offer.Name);
            _speedSampleRevision++;
            _current = next;
            return receipt;
        }
    }

    public void Retire(Guid account, CareerExit exit) => Retire(account, exit, false, null);

    private void Retire(Guid account, CareerExit exit, bool validate, PendingOrder? queued)
    {
        lock (_gate)
        {
            if (exit == null || _store is not IFoundingStore store ||
                store.Career(account) is not { AvailableOn: null } current || current.Branch != _current.BranchId ||
                current.Branch != exit.Branch || current.Country != exit.Country || current.Seat != exit.Seat)
                throw new InvalidOperationException("Tato kariéra už není aktivní.");
            var world = WorldEngine.Retire(_current.World, current.Country,
                current.Role == "founder" ? null : Guid.Parse(current.Seat));
            var next = _current with { World = world };
            if (validate) return;
            if (queued != null) ((IPendingOrderStore)_store).CloseSeat(next, queued);
            else _store.Commit(next, [], []);
            _speedSampleRevision++;
            _current = next;
        }
    }
}
