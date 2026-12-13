using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum TerminalTraffic { Passengers, Energy, Food }

internal sealed class CivilTransportNetwork
{
    private readonly CivilTransportDefinition _definition;
    private readonly bool _physicalFuel;
    private readonly Binding[][] _bindings;
    private readonly string[] _countryIds;
    private readonly int _disruptedTerminal;

    public CivilTransportNetwork(Scenario scenario, CivilTransportDefinition definition)
    {
        var owners = scenario.Countries.SelectMany(country => country.Regions.Select(region => (Region: region.Id, country.Id)))
            .ToDictionary(item => item.Region, item => item.Id, StringComparer.Ordinal);
        _physicalFuel = scenario.EnergyOrigins.Count > 0;
        _definition = definition with { Terminals = [.. definition.Terminals.Where(terminal => owners.ContainsKey(terminal.RegionId))] };
        var terminalIndex = _definition.Terminals.Select((terminal, index) => (terminal.Id, index)).ToDictionary();
        _countryIds = [.. _definition.Terminals.Select(terminal => owners[terminal.RegionId])];
        _disruptedTerminal = definition.Disruption is { } disruption ? terminalIndex.GetValueOrDefault(disruption.TerminalId, -1) : -1;
        var groups = new[] { new List<Binding>(), new List<Binding>(), new List<Binding>() };
        foreach (var connection in definition.Connections)
        {
            if (!terminalIndex.TryGetValue(connection.FromTerminalId, out var from) ||
                !terminalIndex.TryGetValue(connection.ToTerminalId, out var to)) continue;
            var traffic = connection.Traffic switch
            {
                "passengers" => TerminalTraffic.Passengers,
                "energy" => TerminalTraffic.Energy,
                "food" => TerminalTraffic.Food,
                _ => throw new InvalidDataException("Unknown terminal traffic.")
            };
            var route = FindRoute(scenario, traffic, _definition.Terminals[from].RegionId, _definition.Terminals[to].RegionId);
            if (route < 0) continue;
            var price = traffic switch
            {
                TerminalTraffic.Energy => RegionalEconomy.EnergyPriceUsd,
                TerminalTraffic.Food => scenario.FoodMarket!.ReferencePriceUsd,
                TerminalTraffic.Passengers => scenario.Tourism!.Links[route].FareUsd / 1_000_000,
                _ => 0
            };
            var contractedEnergy = traffic == TerminalTraffic.Energy ? scenario.EnergyLinks[route].MonthlyUnits : 0;
            groups[(int)traffic].Add(new(route, from, to, connection, price, contractedEnergy));
        }
        _bindings = [.. groups.Select(group => group.ToArray())];
    }

    public TerminalMonth Open(DateOnly month, bool disruptionEnabled, ImmutableArray<ConflictTerminalExposure>? conflict = null,
        PublicInvestmentModel.Month? investment = null) =>
        new(this, month, disruptionEnabled && _disruptedTerminal >= 0 && _definition.Disruption?.Month == month
            ? _definition.Disruption : null, conflict, investment);

    private static int FindRoute(Scenario scenario, TerminalTraffic traffic, string from, string to)
    {
        IEnumerable<(string From, string To)> routes = traffic switch
        {
            TerminalTraffic.Passengers => scenario.Tourism!.Links.Select(link => (link.FromRegionId, link.ToRegionId)),
            TerminalTraffic.Energy => scenario.EnergyLinks.Select(link => (link.FromRegionId, link.ToRegionId)),
            TerminalTraffic.Food => scenario.FoodMarket!.Links.Select(link => (link.FromRegionId, link.ToRegionId)),
            _ => throw new ArgumentOutOfRangeException(nameof(traffic))
        };
        return routes.Select((route, index) => (route, index)).Where(item => item.route == (from, to))
            .Select(item => item.index).DefaultIfEmpty(-1).Single();
    }

    private readonly record struct Binding(int Route, int From, int To, TerminalConnection Connection,
        double ReferencePriceMillionsUsd, double ContractedEnergy);
    private readonly record struct CapacityLoss(double LostShare, double EquivalentDelayDays, string? CauseId, bool Conflict = false);

    internal sealed class TerminalMonth
    {
        private readonly CivilTransportNetwork _network;
        private readonly DateOnly _date;
        private readonly CapacityLoss[] _losses;
        private readonly CapacityLoss _strongestLoss;
        private readonly ImmutableArray<TerminalMovement>.Builder _movements = ImmutableArray.CreateBuilder<TerminalMovement>();
        private readonly ImmutableArray<WorldEvent>.Builder _events = ImmutableArray.CreateBuilder<WorldEvent>();
        private readonly Dictionary<(TerminalTraffic Traffic, string Region), (string Id, double Shortfall)> _importerCauses = [];
        private readonly Dictionary<int, int> _energyMovements = [];
        private readonly double[,] _handled;
        private readonly PublicInvestmentModel.Month? _investment;

        public TerminalMonth(CivilTransportNetwork network, DateOnly month, TerminalDisruption? disruption,
            ImmutableArray<ConflictTerminalExposure>? conflict, PublicInvestmentModel.Month? investment)
        {
            _network = network;
            _investment = investment;
            _date = month.AddMonths(1);
            var days = DateTime.DaysInMonth(month.Year, month.Month);
            var exposure = (conflict ?? []).ToDictionary(item => item.TerminalId, StringComparer.Ordinal);
            _handled = new double[network._definition.Terminals.Length, 3];
            _losses = [.. network._definition.Terminals.Select(terminal =>
            {
                var effect = exposure.GetValueOrDefault(terminal.Id);
                var lostDays = Math.Clamp(effect?.LostCapacityDays ?? 0, 0, days);
                return new CapacityLoss(lostDays / days, lostDays, effect?.CauseId, Conflict: lostDays > 0);
            })];
            if (disruption is not null)
            {
                var terminal = network._definition.Terminals[network._disruptedTerminal];
                var cause = FormattableString.Invariant($"{_date:yyyy-MM-dd}/civil_terminal_restriction/{terminal.Id}");
                _events.Add(new(cause, "civil_terminal_restriction", _date, network._countryIds[network._disruptedTerminal],
                    terminal.RegionId, "Civil terminal capacity reduced",
                    FormattableString.Invariant($"{terminal.Name} lost {disruption.LostShare:P0} of its available handling capacity this month."),
                    null));
                if (disruption.LostShare >= _losses[network._disruptedTerminal].LostShare)
                    _losses[network._disruptedTerminal] = new(disruption.LostShare, days * disruption.LostShare, cause);
            }
            _strongestLoss = _losses.MaxBy(item => item.LostShare);
        }

        public MaritimeTrade? Shipping { get; private set; }

        public void StartShipping(Scenario scenario, WorldState world, DateOnly month, IReadOnlyDictionary<string, Shipyard> yards)
        {
            var capacity = _network._definition.Terminals.Select((t, i) => (t.Id, Share: 1 - _losses[i].LostShare))
                .ToDictionary(p => p.Id, p => p.Share);
            Shipping = new(scenario, world, month, yards, id => capacity.GetValueOrDefault(id));
        }

        public void ExcludeTerminalRoutes(TerminalTraffic traffic, CapacitatedLink[] routes)
        {
            foreach (var binding in _network._bindings[(int)traffic])
                routes[binding.Route] = routes[binding.Route] with { Capacity = 0 };
        }

        public double[] Settle(TerminalTraffic traffic, double[] requested, bool record = true)
        {
            var bindings = _network._bindings[(int)traffic];
            if (bindings.Length == 0)
            {
                return requested;
            }

            var delivered = Allocate(traffic, requested, bindings, restricted: true);
            if (!record)
            {
                return delivered;
            }

            // Allocate may return the input array itself. Keep original orders intact.
            if (Shipping != null && traffic != TerminalTraffic.Passengers && (traffic != TerminalTraffic.Energy || !_network._physicalFuel) && ReferenceEquals(delivered, requested))
                delivered = (double[])requested.Clone();
            var normal = _strongestLoss.LostShare <= 0 ? null : Allocate(traffic, requested, bindings, restricted: false);
            var ordinal = (int)traffic;
            foreach (var binding in bindings)
            {
                var amount = delivered[binding.Route];
                string? cause = null;
                double? usual = null;
                double delay = 0, foregoneReceipts = 0, deferred = 0;
                if (normal is not null && normal[binding.Route] - amount > CapacityAllocator.QuantityTolerance)
                {
                    var terminal = _network._definition.Terminals[binding.To];
                    var connection = binding.Connection;
                    var constraint = _losses[binding.From].LostShare >= _losses[binding.To].LostShare
                        ? _losses[binding.From] : _losses[binding.To];
                    if (constraint.LostShare == 0) constraint = _strongestLoss;
                    usual = normal[binding.Route];
                    delay = constraint.EquivalentDelayDays;
                    foregoneReceipts = (usual.Value - amount) * binding.ReferencePriceMillionsUsd;
                    cause = FormattableString.Invariant($"{_date:yyyy-MM-dd}/terminal_route_shortfall/{connection.Traffic}/{connection.FromTerminalId}/{connection.ToTerminalId}");
                    _events.Add(new(cause, "terminal_route_shortfall", _date, _network._countryIds[binding.To],
                        terminal.RegionId, "Terminal restriction cuts route throughput",
                        FormattableString.Invariant($"The connection handled {amount:N2} instead of {normal[binding.Route]:N2} {Unit(traffic)} under its usual terminal limits."),
                        constraint.CauseId));
                    var key = (traffic, terminal.RegionId);
                    var shortfall = usual.Value - amount;
                    if (traffic == TerminalTraffic.Energy && constraint.Conflict) deferred = shortfall;
                    if (shortfall > _importerCauses.GetValueOrDefault(key).Shortfall)
                        _importerCauses[key] = (cause, shortfall);
                }

                if (Shipping != null && traffic != TerminalTraffic.Passengers && (traffic != TerminalTraffic.Energy || !_network._physicalFuel))
                {
                    amount = Shipping.Primary(binding.Connection.FromTerminalId, binding.Connection.ToTerminalId,
                        binding.Connection.Traffic, amount, binding.ReferencePriceMillionsUsd);
                    delivered[binding.Route] = amount;
                }
                _handled[binding.From, ordinal] += amount;
                _handled[binding.To, ordinal] += amount;
                if (traffic == TerminalTraffic.Energy) _energyMovements.Add(binding.Route, _movements.Count);
                _movements.Add(new(binding.Connection.Traffic, binding.Connection.FromTerminalId, binding.Connection.ToTerminalId,
                    requested[binding.Route], amount, cause, usual, delay, foregoneReceipts, deferred,
                    DeferredCauseId: deferred > 0 ? cause : null));
            }
            return delivered;
        }

        public void RecoverDeferredEnergy(ImmutableArray<TerminalMovement> previous, double[] delivered,
            Dictionary<string, double> exporterSurplus, Func<int, bool> eligible)
        {
            var outstanding = previous.Where(item => item.Traffic == "energy" && item.DeferredEnergy > 0)
                .ToDictionary(item => (item.FromTerminalId, item.ToTerminalId));
            var ordinal = (int)TerminalTraffic.Energy;
            foreach (var binding in _network._bindings[ordinal])
            {
                var connection = binding.Connection;
                if (!outstanding.TryGetValue((connection.FromTerminalId, connection.ToTerminalId), out var prior)) continue;
                var index = _energyMovements[binding.Route];
                var movement = _movements[index];
                var provider = _network._definition.Terminals[binding.From].RegionId;
                var recovered = 0d;
                if (eligible(binding.Route) && movement.CauseId is null &&
                    _losses[binding.From].LostShare == 0 && _losses[binding.To].LostShare == 0)
                {
                    var portSpace = Math.Min(Available(binding.From, TerminalTraffic.Energy, true) - _handled[binding.From, ordinal],
                        Available(binding.To, TerminalTraffic.Energy, true) - _handled[binding.To, ordinal]);
                    recovered = Math.Max(0, Math.Min(prior.DeferredEnergy, Math.Min(portSpace, exporterSurplus[provider])));
                }
                if (recovered > CapacityAllocator.QuantityTolerance && Shipping != null && !_network._physicalFuel)
                    recovered = Shipping.Primary(connection.FromTerminalId, connection.ToTerminalId, "energy",
                        recovered, binding.ReferencePriceMillionsUsd);
                if (recovered <= CapacityAllocator.QuantityTolerance) recovered = 0;
                if (recovered > 0)
                {
                    exporterSurplus[provider] -= recovered;
                    delivered[binding.Route] += recovered;
                    _handled[binding.From, ordinal] += recovered;
                    _handled[binding.To, ordinal] += recovered;
                    var terminal = _network._definition.Terminals[binding.To];
                    var id = FormattableString.Invariant($"{_date:yyyy-MM-dd}/deferred_energy_delivered/{connection.FromTerminalId}/{connection.ToTerminalId}");
                    _events.Add(new(id, "deferred_energy_delivered", _date, _network._countryIds[binding.To], terminal.RegionId,
                        "Deferred energy shipment arrives", FormattableString.Invariant($"The route delivered {recovered:N2} energy units from outstanding contracts."),
                        prior.DeferredCauseId));
                    movement = movement with { Requested = movement.Requested + recovered, Delivered = delivered[binding.Route], RecoveredEnergy = recovered };
                }
                var deferred = Math.Min(binding.ContractedEnergy, movement.DeferredEnergy + Math.Max(0, prior.DeferredEnergy - recovered));
                _movements[index] = movement with
                {
                    DeferredEnergy = deferred,
                    DeferredCauseId = deferred > CapacityAllocator.QuantityTolerance ? movement.DeferredCauseId ?? prior.DeferredCauseId : null
                };
            }
        }

        public CivilTransportState Finish() => new(
            [.. _network._definition.Terminals.Select((terminal, index) => new TerminalActivity(terminal.Id,
                new(Available(index, TerminalTraffic.Passengers, true), Available(index, TerminalTraffic.Energy, true),
                    Available(index, TerminalTraffic.Food, true)),
                new(_handled[index, 0], _handled[index, 1], _handled[index, 2]),
                _losses[index].CauseId))],
            _movements.ToImmutable(), Shipping?.Finish());

        public ImmutableArray<WorldEvent> Events => _events.ToImmutable();

        public string? ImporterCause(TerminalTraffic traffic, string region) =>
            _importerCauses.TryGetValue((traffic, region), out var cause) ? cause.Id : null;

        private double[] Allocate(TerminalTraffic traffic, double[] requested, Binding[] bindings, bool restricted)
        {
            var terminalCount = _network._definition.Terminals.Length;
            var demand = new double[terminalCount];
            foreach (var binding in bindings)
            {
                demand[binding.From] += requested[binding.Route];
                demand[binding.To] += requested[binding.Route];
            }

            var limited = false;
            for (var index = 0; index < terminalCount; index++)
            {
                if (demand[index] > Available(index, traffic, restricted))
                {
                    limited = true;
                    break;
                }
            }
            if (!limited)
            {
                return requested;
            }

            var delivered = (double[])requested.Clone();
            var remaining = new double[terminalCount];
            for (var index = 0; index < terminalCount; index++)
            {
                remaining[index] = Available(index, traffic, restricted);
            }
            foreach (var binding in bindings)
            {
                delivered[binding.Route] = 0;
            }
            var proposals = new double[bindings.Length];
            // Reoffer spare capacity after tighter endpoints have filled.
            while (true)
            {
                Array.Clear(demand);
                for (var index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    if (remaining[binding.From] <= CapacityAllocator.QuantityTolerance || remaining[binding.To] <= CapacityAllocator.QuantityTolerance)
                    {
                        proposals[index] = 0;
                        continue;
                    }
                    var volume = Math.Max(0, requested[binding.Route] - delivered[binding.Route]);
                    proposals[index] = volume;
                    demand[binding.From] += volume;
                    demand[binding.To] += volume;
                }

                for (var index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    if (proposals[index] > 0)
                    {
                        proposals[index] *= Math.Min(1, Math.Min(remaining[binding.From] / demand[binding.From],
                            remaining[binding.To] / demand[binding.To]));
                    }
                }

                double progress = 0;
                for (var index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    var volume = Math.Min(proposals[index], Math.Min(remaining[binding.From], remaining[binding.To]));
                    remaining[binding.From] -= volume;
                    remaining[binding.To] -= volume;
                    delivered[binding.Route] += volume;
                    progress += volume;
                }

                if (progress <= CapacityAllocator.QuantityTolerance)
                {
                    break;
                }
            }

            if (traffic == TerminalTraffic.Passengers)
            {
                foreach (var binding in bindings)
                {
                    delivered[binding.Route] = Math.Floor(Math.BitIncrement(delivered[binding.Route]));
                }
            }
            return delivered;
        }

        private double Available(int index, TerminalTraffic traffic, bool restricted)
        {
            var terminal = _network._definition.Terminals[index];
            var kind = traffic switch
            {
                TerminalTraffic.Passengers => PublicCapacityKind.Passengers,
                TerminalTraffic.Energy => PublicCapacityKind.Energy,
                _ => PublicCapacityKind.Food
            };
            var capacity = terminal.CapacityFor(kind) + (_investment?.AddedCapacity(terminal.Id, kind) ?? 0);
            capacity *= _investment?.Condition(terminal.Id, kind) ?? 1;
            if (restricted) capacity *= 1 - _losses[index].LostShare;
            return traffic == TerminalTraffic.Passengers ? Math.Floor(Math.BitIncrement(capacity)) : capacity;
        }

        private static string Unit(TerminalTraffic traffic) => traffic switch
        {
            TerminalTraffic.Passengers => "passenger trips",
            TerminalTraffic.Energy => "energy units",
            TerminalTraffic.Food => "food units",
            _ => throw new ArgumentOutOfRangeException(nameof(traffic))
        };
    }
}
