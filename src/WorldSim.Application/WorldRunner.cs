using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public sealed partial class WorldRunner
{
    private readonly Lock _gate = new();
    private readonly IRunStore _store;
    private WorldEngine _engine;
    private readonly Lazy<WorldEngine> _alternate;
    private readonly TimeProvider _clock;
    private volatile RunState _current;
    private long _origin;
    private long _lastElapsedTicks;
    private double _achievedSpeed;
    private long _speedSampleTimestamp;
    private long _speedSampleRevision;

    public WorldRunner(Scenario scenario, IRunStore store, TimeProvider clock, IFoundingPlaces? places = null, bool prepareDays = true)
    {
        _store = store;
        _places = places;
        _prepareDays = prepareDays;
        _clock = clock;
        var (existing, discardedBranch) = store.Load(scenario.Id, scenario.SaveGeneration);
        Scenario = existing is null ? scenario :
            RestoreOpeningOutput(RestoreRialBasis(scenario, existing), existing.OpeningRegionalOutput);
        _engine = new WorldEngine(Scenario);
        if (existing is not null && _engine.CanRestore(existing.World))
        {
            var restored = RestoreElections(existing);
            _current = restored with
            {
                World = _engine.RestoreStapleStocks(_engine.RestoreEnergyRoutes(
                    _engine.RestoreOpeningBanking(_engine.RestoreSecurity(restored.World, openingDisputes: true))))
            };
            _current = _current with { World = _engine.ReviewSeats(_current.World) };
            if (!ReferenceEquals(_current.World, restored.World))
                _store.Commit(_current, [], []);
        }
        else
        {
            if (!ReferenceEquals(Scenario, scenario))
            {
                Scenario = scenario;
                _engine = new WorldEngine(scenario);
            }

            var openingOutput = scenario.OriginalRegionalOutput is { } original
                ? scenario.Countries.SelectMany(country => country.Regions
                    .Where(region => original.ContainsKey(region.Id) || country.CurrencyId == "IRR"))
                    .ToDictionary(region => region.Id, region => region.MonthlyOutputMillions, StringComparer.Ordinal)
                : null;
            _current = new(Guid.NewGuid(), Guid.NewGuid(), scenario.Id, true, _engine.Create(), SimulationClock.Quarter, true, 0,
                scenario.SaveGeneration, openingOutput);
            _store.Commit(_current, IsAnnualCheckpoint(scenario.Start) ? [_current] : [], [],
                discardedBranch: discardedBranch ?? existing?.BranchId);
        }
        // The API and archive must see the same enacted electoral rules
        // as the engine, including when restoring a saved campaign.
        Scenario = _engine.PlayableScenario;
        _alternate = new(() => new WorldEngine(Scenario));
        _stateTariff = Tariff(existing == null ? _current.World : null);
        if (store is IPendingOrderStore queue)
            foreach (var order in queue.Waiting(_current.BranchId)) _inbox.Enqueue(order);
        ResetClock();
    }

    // Before the statistical rebase, World 2000 stored the rial accounts at
    // the preferential rate. Preserve that unit for the lifetime of those runs.
    private static Scenario RestoreRialBasis(Scenario scenario, RunState run)
    {
        if (scenario.Id != "world-2000" || run.OpeningRegionalOutput is not { } saved ||
            scenario.Countries.FirstOrDefault(c => c.Id == "IRN") is not { } iran ||
            iran.Regions.Any(r => saved.ContainsKey(r.Id)) ||
            scenario.History?.Currencies.GetValueOrDefault(iran.Id)?.UnitsPerDollar is not { } prior ||
            scenario.Currencies.FirstOrDefault(c => c.Id == iran.CurrencyId) is not { } currency ||
            currency.UnitsPerDollar == prior) return scenario;
        var factor = prior / currency.UnitsPerDollar;
        return scenario with
        {
            Currencies = [.. scenario.Currencies.Select(c => c.Id == iran.CurrencyId ? c with { UnitsPerDollar = prior } : c)],
            Countries = [.. scenario.Countries.Select(c => c.Id != iran.Id ? c : c with
            {
                OpeningDebtMillions = c.OpeningDebtMillions * factor,
                Regions = [.. c.Regions.Select(r => r with { MonthlyOutputMillions = r.MonthlyOutputMillions * factor })]
            })],
            Pensions = scenario.Pensions is { } pensions ? [.. pensions.Select(p => p.CountryId == iran.Id
                ? p with { AnnualSpendingMillions = p.AnnualSpendingMillions * factor } : p)] : null
        };
    }

    private static Scenario RestoreOpeningOutput(Scenario scenario, IReadOnlyDictionary<string, double>? saved)
    {
        if (saved is null && scenario.OriginalRegionalOutput is null) return scenario;

        // Older runs used the original output. Newer runs carry their own calibrated values.
        double Output(RegionDefinition region) => saved is not null && saved.TryGetValue(region.Id, out var output)
            ? output
            : scenario.OriginalRegionalOutput?.GetValueOrDefault(region.Id, region.MonthlyOutputMillions) ??
                region.MonthlyOutputMillions;

        return scenario with
        {
            Countries = [.. scenario.Countries.Select(country =>
                country.Regions.Any(region => region.MonthlyOutputMillions != Output(region))
                    ? country with
                    {
                        Regions = [.. country.Regions.Select(region => region with { MonthlyOutputMillions = Output(region) })]
                    }
                    : country)]
        };
    }

    public Scenario Scenario { get; }

    // Writers remain serialized. Readers can use the last published immutable
    // world while its successor is being computed, compressed or committed.
    public RunState Current => _current;

    public (RunState State, double AchievedSpeed) Observe() => (_current, Volatile.Read(ref _achievedSpeed));

    private readonly Lock _archiveGate = new();
    private readonly LinkedList<RunState> _archives = new();
    private (Guid Branch, long Revision, DateOnly Day)? _lastArchiveMiss;

    public RunState? Checkpoint(DateOnly date)
    {
        // At most two restored worlds per scenario. An archive is independent
        // of subsequent live interventions on the same calendar day.
        var live = Current;
        var branch = live.BranchId;
        lock (_archiveGate)
        {
            // Front replays often request the same ordinary day from many
            // observers. Avoid reopening the store for each of them. Never
            // remember a future date or assume old saves are annual only.
            var lookup = (branch, live.World.Revision, date);
            if (_lastArchiveMiss == lookup) return null;
            for (var node = _archives.First; node != null; node = node.Next)
            {
                if (node.Value.BranchId != branch || node.Value.World.Date != date) continue;
                _archives.Remove(node);
                _archives.AddFirst(node);
                return VisibleIdentity(node.Value, live);
            }
            using var timing = new RuntimeTiming("archive");
            if (_store.Checkpoint(branch, date) is not { } stored)
            {
                if (date < live.World.Date) _lastArchiveMiss = lookup;
                return null;
            }
            var restored = RestoreArchive(stored);
            _archives.AddFirst(restored);
            if (_archives.Count > 2) _archives.RemoveLast();
            return VisibleIdentity(restored, live);
        }
    }

    private RunState RestoreArchive(RunState stored)
    {
        var archive = RestoreElections(stored);
        // Reconcile the archived state's own opening catalog. Replacing the
        // checkpoint with today's state could expose later payments on that day.
        var restored = AvailableEngine.RestoreSecurity(archive.World, openingDisputes: true);
        return archive with { World = AvailableEngine.RestoreStapleStocks(AvailableEngine.RestoreEnergyRoutes(AvailableEngine.RestoreOpeningBanking(restored))) };
    }

    private RunState RestoreElections(RunState run) => run with
    {
        World = AvailableEngine.RestoreElections(run.World, eventId => _store.ReadEvent(run.BranchId, eventId, run.World.Revision)),
    };

    public IReadOnlyList<DateOnly> Checkpoints() => _store.CheckpointDates(Current.BranchId);
    public IReadOnlyList<CountryObservation> Observations(string country, DateOnly through, bool fullHistory = false) =>
        _store.Observations(Current.BranchId, country, through, fullHistory);
    public IReadOnlyList<CountryObservation> PublishedBetween(DateOnly first, DateOnly through) =>
        _store.PublishedBetween(Current.BranchId, first, through);

    public IReadOnlyList<WorldEvent> Edition(DateOnly from, DateOnly through, long maxRevision = long.MaxValue,
        IReadOnlyCollection<string>? members = null) => PublishedNames(members == null
        ? _store.ReadEvents(Current.BranchId, through, int.MaxValue, from, maxRevision)
        : _store.ReadCountryEvents(Current.BranchId, from, through, maxRevision, members));
    public IReadOnlyList<WorldEvent> Events(DateOnly through, long maxRevision = long.MaxValue) =>
        PublishedNames(_store.ReadEvents(Current.BranchId, through, 50, maxRevision: maxRevision));
    public long EventDayVersion(DateOnly day, long maxRevision) =>
        _store.EventDayVersion(Current.BranchId, day, maxRevision);
    public WorldEvent? Event(string id, long maxRevision = long.MaxValue) =>
        _store.ReadEvent(Current.BranchId, id, maxRevision) is { } item ? PublishedName(item, Current.World.PlayerStates) : null;

    public static bool IsValid(WorldCommand command) => command.Id != Guid.Empty &&
        (command.Equipment is not null) == (command.Kind == "equipment-buy") && command.Kind switch
        {
            "speed" => command is { Army: null, Peace: null, Trade: null, Ceasefire: null, Speed: { } speed } &&
                SimulationClock.IsValidSpeed(speed),
            "play" or "pause" or "step" or "month" => command is { Speed: null, Army: null, Peace: null, Trade: null, Ceasefire: null },
            "peace-propose" or "peace-accept" or "peace-decline" =>
                command is { Speed: null, Army: null, Trade: null, Ceasefire: null } && ValidPeaceOrder(command),
            "trade-request" or "trade-reply" or "trade-talk" or "trade-agree" or "trade-panel" or "trade-appeal"
                or "trade-implement" or "trade-review" =>
                command is { Speed: null, Army: null, Peace: null, Ceasefire: null, Trade: { ExpectedRevision: >= 0 } order } &&
                !string.IsNullOrWhiteSpace(order.CountryId) && !string.IsNullOrWhiteSpace(order.CaseId),
            "ceasefire-propose" or "ceasefire-accept" or "ceasefire-decline" or
                "conference-propose" or "conference-accept" or "conference-decline" => ValidCeasefireOrder(command),
            "army-split" or "army-merge" => ValidArmyOrder(command),
            "equipment-buy" => command is
            {
                Speed: null, Army: null, Peace: null, Trade: null, Ceasefire: null,
                Equipment: { ExpectedRevision: >= 0, Quantity: > 0, TechPower: >= 0 and <= 100 } purchase
            } &&
                !string.IsNullOrWhiteSpace(purchase.CountryId) && !string.IsNullOrWhiteSpace(purchase.RegionId) &&
                Enum.IsDefined(purchase.Type) && Enum.IsDefined(purchase.CrewSource),
            _ => false
        };

    private static bool ValidArmyOrder(WorldCommand command) =>
        command is { Speed: null, Peace: null, Trade: null, Ceasefire: null, Army: { ExpectedRevision: >= 0 } order } &&
        !string.IsNullOrWhiteSpace(order.CountryId) && !string.IsNullOrWhiteSpace(order.FormationId) && command.Kind switch
        {
            "army-split" => order is { Personnel: > 0, DestinationRegionId: null, MergeWith: null },
            "army-merge" => order is { Personnel: null, DestinationRegionId: null } && !string.IsNullOrWhiteSpace(order.MergeWith),
            _ => false
        };

    private static bool ValidCeasefireOrder(WorldCommand command) =>
        command is { Speed: null, Army: null, Peace: null, Trade: null, Ceasefire: { ExpectedRevision: >= 0 } order } &&
        !string.IsNullOrWhiteSpace(order.CountryId) && !string.IsNullOrWhiteSpace(order.DisputeId) &&
        (command.Kind == "conference-propose" ? order is { Days: null, RegionId: null, OfferId: null } :
            command.Kind == "ceasefire-propose"
            ? CeasefireOrder.IsDuration(order.Days) && order.OfferId is null &&
                (order.RegionId is null || !string.IsNullOrWhiteSpace(order.RegionId))
            : order.Days is null && order.RegionId is null && order.OfferId is { } id && id != Guid.Empty);

    private static bool ValidPeaceOrder(WorldCommand command) =>
        command.Peace is { } order && order.ExpectedRevision >= 0 &&
        !string.IsNullOrWhiteSpace(order.CountryId) && !string.IsNullOrWhiteSpace(order.RegionId) &&
        (command.Kind == "peace-propose"
            ? order.Term is { } term && Enum.IsDefined(term) && order.OfferId is null
            : order.Term is null && order.OfferId is { } id && id != Guid.Empty);

    public CommandResult Execute(WorldCommand command) => Execute(command, null);

    public CommandResult ExecuteAsAdministrator(Guid account, WorldCommand command) => Execute(command, account);

    private CommandResult Execute(WorldCommand command, Guid? administrator)
    {
        if (!IsValid(command))
        {
            throw new ArgumentException("Invalid world command.", nameof(command));
        }

        lock (_gate)
        {
            DrainOrders();
            // A mandate can change between displaying the form and submitting it, even on a retry.
            if (administrator is { } account && !CanExecute(account, command))
                throw new UnauthorizedAccessException("Za tento stát nemáte oprávnění vydat tento příkaz.");

            var stored = _store.ReadCommand(_current.BranchId, command.Id);
            if (stored is { } entry)
            {
                if (entry.Command != command)
                {
                    throw new InvalidOperationException("The command identifier is already in use.");
                }
                return entry.Result;
            }

            if (command.Peace is not null || command.Trade is not null || command.Ceasefire is not null || command.Equipment is not null ||
                command.Army is not null)
            {
                if (!_current.Paused && command.Equipment is null)
                    throw new InvalidOperationException("Pause the world before issuing this order.");
                var ordered = command switch
                {
                    { Peace: not null } => AvailableEngine.NegotiatePeace(_current.World, command),
                    { Ceasefire: not null } => AvailableEngine.NegotiateCeasefire(_current.World, command),
                    { Equipment: not null } => AvailableEngine.OrderEquipment(_current.World, command),
                    { Army: not null } => AvailableEngine.OrderArmy(_current.World, command),
                    _ => AvailableEngine.OrderTrade(_current.World, command)
                };
                var next = _current with { World = ordered };
                _store.Commit(next, [], ordered.Events, command);
                _current = next;
                return new(command.Id, ordered.Revision, ordered.Date);
            }

            if (!_current.Paused && command.Kind is "step" or "month")
            {
                throw new InvalidOperationException("Pause the world before stepping.");
            }

            UpdateClock();
            // The phase is measured using the original speed before applying a control command.
            var result = command.Kind switch
            {
                "speed" => _current with { Speed = command.Speed!.Value },
                "play" => _current with { Paused = _current.World.Date == DateOnly.MaxValue },
                "pause" => _current with { Paused = true },
                _ => _current
            };
            var days = command.Kind switch
            {
                "step" => 1,
                "month" when result.World.Date.Year < 9999 || result.World.Date.Month < 12 =>
                    DateTime.DaysInMonth(result.World.Date.Year, result.World.Date.Month) - result.World.Date.Day + 1,
                _ => 0
            };
            Advance(result, days, command);
            // The stored control receipt identifies its own commit, before any
            // queued player orders that become eligible on a manual step.
            var receipt = new CommandResult(command.Id, _current.World.Revision, _current.World.Date);
            DrainOrders();
            ResetClock();
            return receipt;
        }
    }

    public bool Tick()
    {
        // A slow close can overrun its lead. Wait without holding the command gate.
        while (true)
        {
            Task work;
            lock (_gate)
            {
                var delivered = DrainOrders();
                if (UpdateClock(schedule: true) || delivered) return true;
                if (_current.Paused || !Sealed || !_overdue) return false;
                work = _preparation!.Work;
            }
            work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
        }
    }

    public void Flush()
    {
        lock (_gate)
        {
            DrainOrders();
            UpdateClock();
            DrainOrders();
            _store.Commit(_current, [], []);
        }
    }

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareEnergy() =>
        Compare(Scenario.Start, (Scenario.Shock?.End ?? Scenario.Start.AddMonths(3)).AddMonths(1),
            state => AvailableEngine.Advance(state, shockEnabled: false));

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareHarvest()
    {
        var months = (Scenario.SeasonalHarvestShortfalls ?? []).Select(item => item.Month).ToList();
        if (Scenario.FoodMarket?.Shortfall is { } shortfall) months.Add(shortfall.Month);
        return months.Count > 0 ? Compare(months.Min(), months.Max().AddMonths(3),
            state => AvailableEngine.Advance(state, shockEnabled: true, harvestShortfallEnabled: false)) : [];
    }

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareTourism() =>
        Scenario.Tourism?.Restriction is { } restriction
            ? Compare(restriction.Month, restriction.Month.AddMonths(2),
                state => AvailableEngine.Advance(state, shockEnabled: true, transportRestrictionEnabled: false)) : [];

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareSchoolStaffing() =>
        Scenario.PublicServices?.SchoolStaffShortage is { } shortage
            ? Compare(shortage.Month.AddMonths(1), shortage.Month.AddMonths(1),
                state => AvailableEngine.Advance(state, shockEnabled: true, schoolStaffShortageEnabled: false)) : [];

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareHealthcareAccess() =>
        Scenario.PublicServices?.HealthcareRestriction is { } restriction
            ? Compare(restriction.Month.AddMonths(1), restriction.Month.AddMonths(1),
                state => AvailableEngine.Advance(state, shockEnabled: true, healthcareRestrictionEnabled: false)) : [];

    public IReadOnlyList<(WorldState Observed, WorldState Baseline)> CompareTerminals() =>
        Scenario.CivilTransport?.Disruption is { } disruption
            ? Compare(disruption.Month.AddMonths(1), disruption.Month.AddMonths(1),
                state => AvailableEngine.Advance(state, shockEnabled: true, terminalDisruptionEnabled: false)) : [];

    private List<(WorldState Observed, WorldState Baseline)> Compare(DateOnly first, DateOnly last,
        Func<WorldState, WorldState> advanceBaseline)
    {
        var observed = AvailableEngine.Create();
        var baseline = observed;
        var rows = new List<(WorldState, WorldState)>();
        while (observed.Date < last)
        {
            observed = AvailableEngine.Advance(observed, true);
            baseline = advanceBaseline(baseline);
            if (observed.Date.Day == 1 && observed.Date >= first)
            {
                rows.Add((observed, baseline));
            }
        }

        return rows;
    }

    private bool UpdateClock(bool schedule = false)
    {
        _overdue = false;
        if (_preparation is { Work.IsCompleted: true } && !Sealed)
            TakePrepared(_current.World, _current.ShockEnabled);
        if (_current.Paused)
        {
            return false;
        }

        var elapsed = _clock.GetElapsedTime(_origin);
        var remainder = SimulationClock.Accumulate(_current.ClockRemainder, elapsed.Ticks - _lastElapsedTicks, _current.Speed, _lastElapsedTicks);
        var days = (int)(remainder / SimulationClock.Day);
        if (days > 0 && Sealed && !_preparation!.Work.IsCompleted)
        {
            // The tick thread must stay available for submissions and clock controls.
            // Retain elapsed time until the worker completes, even after a slow month close.
            if (schedule) { _overdue = true; return false; }
            _lastElapsedTicks = elapsed.Ticks;
            _current = _current with { ClockRemainder = SimulationClock.Day - 1 };
            return false;
        }
        // Publish an already encoded day on its own. Leave wall time after
        // that boundary for the next catch-up tick instead of encoding twice.
        if (schedule && days > 1 && days < SimulationClock.MaximumBatch && (Sealed || HasPending))
        {
            long left = SimulationClock.Day - _current.ClockRemainder;
            long wait = _current.Speed == SimulationClock.Quarter
                ? (left * 5760 - _lastElapsedTicks % 5760 * 365 % 5760 + 364) / 365
                : (left + _current.Speed - 1) / _current.Speed;
            elapsed = TimeSpan.FromTicks(_lastElapsedTicks + wait);
            remainder = SimulationClock.Accumulate(_current.ClockRemainder, wait, _current.Speed, _lastElapsedTicks);
            days = 1;
        }
        var next = _current with { ClockRemainder = remainder - days * SimulationClock.Day };
        if (days > 0)
        {
            Advance(next, days);
            var sampled = _clock.GetElapsedTime(_speedSampleTimestamp);
            if (sampled >= TimeSpan.FromSeconds(1))
            {
                _achievedSpeed = (_current.World.Revision - _speedSampleRevision) / sampled.TotalMinutes;
                _speedSampleTimestamp = _clock.GetTimestamp();
                _speedSampleRevision = _current.World.Revision;
            }
        }
        else
        {
            _current = next;
        }
        _lastElapsedTicks = elapsed.Ticks;
        if (schedule && !HasPending && days == 0) Schedule(_current);
        return days > 0;
    }

    private void Advance(RunState next, int days, WorldCommand? command = null)
    {
        // A catch-up batch cannot skip the injection point of a durable order.
        if (days > 1 && HasPending)
        {
            Advance(next, 1);
            DrainOrders();
            next = _current;
            days--;
        }
        using var timing = new RuntimeTiming("advance");
        var prepared = days > 0 ? TakePrepared(next.World, next.ShockEnabled) : null;
        var observations = new List<CountryObservation>();
        var checkpoints = new List<RunState>();
        var events = new List<WorldEvent>();
        var eventRevisions = new List<long>();
        List<BattleDay>? battleDays = null;
        for (var index = 0; index < days && next.World.Date < DateOnly.MaxValue; index++)
        {
            try
            {
                if (index == 0 && prepared != null)
                    next = next with { World = prepared.World };
                else
                {
                    var closing = next.World.Date.Day == DateTime.DaysInMonth(next.World.Date.Year, next.World.Date.Month);
                    using var step = new RuntimeTiming(closing ? "advance.month" : "advance.day");
                    next = next with { World = AvailableEngine.Advance(next.World, next.ShockEnabled) };
                }
            }
            catch (InvalidDataException) when (!_current.Paused)
            {
                // Keep the last confirmed state. Retrying the same invalid
                // monthly close every clock tick would also block recovery.
                _current = _current with { Paused = true };
                _store.Commit(_current, [], []);
                throw;
            }
            foreach (var item in next.World.Events)
            {
                events.Add(item);
                eventRevisions.Add(next.World.Revision);
            }
            if (next.World.Date.Day == 1)
                foreach (var country in next.World.Countries)
                    if (country.Development?.Observation is { } data && data.Published == next.World.Date)
                        observations.Add(country.Politics is { } politics ? data with
                        {
                            Parties = [.. politics.Parties.Select(p => new PublishedParty(p.Id, p.Name, p.Support))]
                        } : data);
            if (next.World.Security is { BattleUpdates.IsDefaultOrEmpty: false } security)
                (battleDays ??= []).AddRange(security.BattleUpdates);
            if (IsAnnualCheckpoint(next.World.Date))
            {
                checkpoints.Add(next);
            }
        }

        if (next.World.Date == DateOnly.MaxValue)
        {
            next = next with { Paused = true };
        }
        if (days == 1 && command == null && prepared?.Save is { } staged)
            staged.Commit(next, checkpoints, events, battleDays, observations, eventRevisions);
        else
            _store.Commit(next, checkpoints, events, command, battleDays: battleDays, observations: observations, eventRevisions: eventRevisions);
        if (checkpoints.Count != 0)
            lock (_archiveGate) _archives.Clear();
        _current = next;
    }

    public IReadOnlyList<BattleDay> BattleHistory(Guid branchId, string battleId, DateOnly through, int limit) =>
        _store.ReadBattleHistory(branchId, battleId, through, limit);

    public IReadOnlyList<BattleTimelineEntry> BattleTimeline(Guid branchId, string battleId, DateOnly through, int limit) =>
        _store.ReadBattleTimeline(branchId, battleId, through, limit);

    public IReadOnlyDictionary<string, BattleOverview> BattleOverviews(Guid branchId, IReadOnlyCollection<string> battles,
        DateOnly through) => _store.ReadBattleOverviews(branchId, battles, through);

    private static bool IsAnnualCheckpoint(DateOnly date) => date is { Month: 1, Day: 1 };

    private void ResetClock()
    {
        _origin = _clock.GetTimestamp();
        _lastElapsedTicks = 0;
        _speedSampleTimestamp = _origin;
        _speedSampleRevision = _current.World.Revision;
        _achievedSpeed = 0;
    }
}
