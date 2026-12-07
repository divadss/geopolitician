using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum TerminalTraffic { Passengers, Energy, Food }

internal sealed class CivilTransportNetwork
{
    private readonly CivilTransportDefinition _definition;
    private readonly Binding[][] _bindings;
    private readonly string[] _countryIds;
    private readonly int _disruptedTerminal;

    public CivilTransportNetwork(Scenario scenario, CivilTransportDefinition definition)
    {
        _definition = definition;
        var terminalIndex = definition.Terminals.Select((terminal, index) => (terminal.Id, index)).ToDictionary();
        var owners = scenario.Countries.SelectMany(country => country.Regions.Select(region => (Region: region.Id, country.Id)))
            .ToDictionary(item => item.Region, item => item.Id, StringComparer.Ordinal);
        _countryIds = [.. definition.Terminals.Select(terminal => owners[terminal.RegionId])];
        _disruptedTerminal = definition.Disruption is { } disruption ? terminalIndex[disruption.TerminalId] : -1;
        var groups = new[] { new List<Binding>(), new List<Binding>(), new List<Binding>() };
        foreach (var connection in definition.Connections)
        {
            var traffic = connection.Traffic switch
            {
                "passengers" => TerminalTraffic.Passengers,
                "energy" => TerminalTraffic.Energy,
                "food" => TerminalTraffic.Food,
                _ => throw new InvalidDataException("Unknown terminal traffic.")
            };
            var from = terminalIndex[connection.FromTerminalId];
            var to = terminalIndex[connection.ToTerminalId];
            var route = FindRoute(scenario, traffic, definition.Terminals[from].RegionId, definition.Terminals[to].RegionId);
            groups[(int)traffic].Add(new(route, from, to, connection));
        }
        _bindings = [.. groups.Select(group => group.ToArray())];
    }

    public TerminalMonth Open(DateOnly month, bool disruptionEnabled) =>
        new(this, month, disruptionEnabled && _definition.Disruption?.Month == month ? _definition.Disruption : null);

    private static int FindRoute(Scenario scenario, TerminalTraffic traffic, string from, string to)
    {
        IEnumerable<(string From, string To)> routes = traffic switch
        {
            TerminalTraffic.Passengers => scenario.Tourism!.Links.Select(link => (link.FromRegionId, link.ToRegionId)),
            TerminalTraffic.Energy => scenario.EnergyLinks.Select(link => (link.FromRegionId, link.ToRegionId)),
            TerminalTraffic.Food => scenario.FoodMarket!.Links.Select(link => (link.FromRegionId, link.ToRegionId)),
            _ => throw new ArgumentOutOfRangeException(nameof(traffic))
        };
        return routes.Select((route, index) => (route, index)).Single(item => item.route == (from, to)).index;
    }

    private static double Capacity(CivilTerminal terminal, TerminalTraffic traffic) => traffic switch
    {
        TerminalTraffic.Passengers => terminal.MonthlyCapacity.Passengers,
        TerminalTraffic.Energy => terminal.MonthlyCapacity.Energy,
        TerminalTraffic.Food => terminal.MonthlyCapacity.Food,
        _ => throw new ArgumentOutOfRangeException(nameof(traffic))
    };

    private readonly record struct Binding(int Route, int From, int To, TerminalConnection Connection);

    internal sealed class TerminalMonth
    {
        private readonly CivilTransportNetwork _network;
        private readonly DateOnly _date;
        private readonly TerminalDisruption? _disruption;
        private readonly string? _rootCause;
        private readonly ImmutableArray<TerminalMovement>.Builder _movements = ImmutableArray.CreateBuilder<TerminalMovement>();
        private readonly ImmutableArray<WorldEvent>.Builder _events = ImmutableArray.CreateBuilder<WorldEvent>();
        private readonly double[,] _handled;

        public TerminalMonth(CivilTransportNetwork network, DateOnly month, TerminalDisruption? disruption)
        {
            _network = network;
            _date = month.AddMonths(1);
            _disruption = disruption;
            _handled = new double[network._definition.Terminals.Length, 3];
            if (disruption is not null)
            {
                var terminal = network._definition.Terminals[network._disruptedTerminal];
                _rootCause = FormattableString.Invariant($"{_date:yyyy-MM-dd}/civil_terminal_restriction/{terminal.Id}");
                _events.Add(new(_rootCause, "civil_terminal_restriction", _date, network._countryIds[network._disruptedTerminal],
                    terminal.RegionId, "Civil terminal capacity reduced",
                    FormattableString.Invariant($"{terminal.Name} lost {disruption.LostShare:P0} of its available handling capacity this month."),
                    null));
            }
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

            var normal = _rootCause is null ? null : Allocate(traffic, requested, bindings, restricted: false);
            var ordinal = (int)traffic;
            foreach (var binding in bindings)
            {
                var amount = delivered[binding.Route];
                string? cause = null;
                if (normal is not null && normal[binding.Route] - amount > CapacityAllocator.QuantityTolerance)
                {
                    var terminal = _network._definition.Terminals[binding.To];
                    var connection = binding.Connection;
                    cause = FormattableString.Invariant($"{_date:yyyy-MM-dd}/terminal_route_shortfall/{connection.Traffic}/{connection.FromTerminalId}/{connection.ToTerminalId}");
                    _events.Add(new(cause, "terminal_route_shortfall", _date, _network._countryIds[binding.To],
                        terminal.RegionId, "Terminal restriction cuts route throughput",
                        FormattableString.Invariant($"The connection handled {amount:N2} instead of {normal[binding.Route]:N2} {Unit(traffic)} under its usual terminal limits."),
                        _rootCause));
                }

                _handled[binding.From, ordinal] += amount;
                _handled[binding.To, ordinal] += amount;
                _movements.Add(new(binding.Connection.Traffic, binding.Connection.FromTerminalId, binding.Connection.ToTerminalId,
                    requested[binding.Route], amount, cause));
            }
            return delivered;
        }

        public CivilTransportState Finish() => new(
            [.. _network._definition.Terminals.Select((terminal, index) => new TerminalActivity(terminal.Id,
                new(Available(index, TerminalTraffic.Passengers, true), Available(index, TerminalTraffic.Energy, true),
                    Available(index, TerminalTraffic.Food, true)),
                new(_handled[index, 0], _handled[index, 1], _handled[index, 2]),
                index == _network._disruptedTerminal ? _rootCause : null))],
            _movements.ToImmutable());

        public ImmutableArray<WorldEvent> Events => _events.ToImmutable();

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
            var capacity = Capacity(_network._definition.Terminals[index], traffic);
            if (restricted && _disruption is not null && index == _network._disruptedTerminal)
            {
                capacity -= capacity * _disruption.LostShare;
            }
            return traffic == TerminalTraffic.Passengers ? Math.Floor(Math.BitIncrement(capacity)) : capacity;
        }

        private static string Unit(TerminalTraffic traffic) => traffic switch
        {
            TerminalTraffic.Passengers => "passenger trips",
            TerminalTraffic.Energy => "energy units",
            TerminalTraffic.Food => "staple-food units",
            _ => throw new ArgumentOutOfRangeException(nameof(traffic))
        };
    }
}
