using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum TerminalTraffic { Passengers, Energy, Food }

internal sealed class CivilTransportNetwork
{
    private readonly CivilTransportDefinition _definition;
    private readonly bool _physicalFuel;
    private readonly Binding[][] _bindings;
    private readonly List<int> _unreachableFood = [];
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
        var passengerRoutes = (scenario.Tourism?.Links ?? []).Index()
            .Where(item => item.Item.Mode is "air" or "sea")
            .ToLookup(item => (item.Item.Mode, item.Item.DepartureRegionId ?? item.Item.FromRegionId,
                item.Item.GatewayRegionId ?? item.Item.ToRegionId));

        // Most market links have no terminal connection. Only collect
        // routes that can actually bind to this part of the network.
        Dictionary<(string, string), int> Routes<T>(string traffic, ImmutableArray<T> links,
            Func<T, (string From, string To)> endpoints)
        {
            var routes = new Dictionary<(string, string), int>();
            foreach (var connection in definition.Connections)
            {
                if (connection.Traffic != traffic ||
                    !terminalIndex.TryGetValue(connection.FromTerminalId, out var from) ||
                    !terminalIndex.TryGetValue(connection.ToTerminalId, out var to)) continue;
                routes[(_definition.Terminals[from].RegionId, _definition.Terminals[to].RegionId)] = -1;
            }
            for (var index = 0; index < links.Length; index++)
            {
                var pair = endpoints(links[index]);
                if (!routes.TryGetValue(pair, out var prior)) continue;
                if (prior >= 0)
                    throw new InvalidOperationException($"Ambiguous {traffic} route from {pair.From} to {pair.To}.");
                routes[pair] = index;
            }
            return routes;
        }

        Dictionary<(string, string), int>? energyRoutes = null, foodRoutes = null;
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
            var origin = _definition.Terminals[from];
            var destination = _definition.Terminals[to];
            if (traffic == TerminalTraffic.Passengers)
            {
                var mode = origin.Mode == "airport" ? "air" : "sea";
                foreach (var (index, link) in passengerRoutes[(mode, origin.RegionId, destination.RegionId)])
                    groups[(int)traffic].Add(new(index, from, to, connection, link.FareUsd / 1_000_000, 0,
                        link.DepartureRegionId != null || link.GatewayRegionId != null ? link.ToRegionId : null));
                continue;
            }
            var routes = traffic == TerminalTraffic.Energy
                ? energyRoutes ??= Routes(connection.Traffic, scenario.EnergyLinks, static x => (x.FromRegionId, x.ToRegionId))
                : foodRoutes ??= Routes(connection.Traffic, scenario.FoodMarket!.Links, static x => (x.FromRegionId, x.ToRegionId));
            var route = routes[(origin.RegionId, destination.RegionId)];
            if (route < 0) continue;
            var price = traffic switch
            {
                TerminalTraffic.Energy => RegionalEconomy.EnergyPriceUsd,
                TerminalTraffic.Food => scenario.FoodMarket!.ReferencePriceUsd,
                _ => 0
            };
            var contractedEnergy = traffic == TerminalTraffic.Energy ? scenario.EnergyLinks[route].MonthlyUnits : 0;
            groups[(int)traffic].Add(new(route, from, to, connection, price, contractedEnergy, Order:
                new(connection.Traffic, owners[origin.RegionId], owners[destination.RegionId], destination.RegionId)));
        }
        // The food contract may start inland. Its sea leg uses two actual
        // terminals and shares their limits with all other food contracts.
        if (scenario.FoodMarket is { } food)
        {
            var group = groups[(int)TerminalTraffic.Food];
            var bound = group.Select(b => b.Route).ToHashSet();
            foreach (var (index, link) in food.Links.Index())
            {
                if (link.Shipping is not { } crossing || bound.Contains(index)) continue;
                if (crossing.FromPort is not { } origin || crossing.ToPort is not { } destination ||
                    !terminalIndex.TryGetValue(origin, out var from) || !terminalIndex.TryGetValue(destination, out var to))
                {
                    _unreachableFood.Add(index);
                    continue;
                }
                group.Add(new(index, from, to, new("food", origin, destination), food.ReferencePriceUsd, 0,
                    link.ToRegionId, new("food", owners[link.FromRegionId], owners[link.ToRegionId], link.ToRegionId)));
            }
        }
        _bindings = [.. groups.Select(group => group.ToArray())];
    }

    public TerminalMonth Open(DateOnly month, bool disruptionEnabled, ImmutableArray<ConflictTerminalExposure>? conflict = null,
        PublicInvestmentModel.Month? investment = null, ImmutableDictionary<string, RegionalEffect>? effects = null) =>
        new(this, month, disruptionEnabled && _disruptedTerminal >= 0 && _definition.Disruption?.Month == month
            ? _definition.Disruption : null, conflict, investment, effects);

    private readonly record struct Binding(int Route, int From, int To, TerminalConnection Connection,
        double ReferencePriceMillionsUsd, double ContractedEnergy, string? InlandBuyer = null, CargoOrder? Order = null);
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
        private Dictionary<string, double>? _militaryDemand;
        private Dictionary<string, double>? _portWorks;
        private readonly ImmutableDictionary<string, RegionalEffect>? _effects;

        public TerminalMonth(CivilTransportNetwork network, DateOnly month, TerminalDisruption? disruption,
            ImmutableArray<ConflictTerminalExposure>? conflict, PublicInvestmentModel.Month? investment,
            ImmutableDictionary<string, RegionalEffect>? effects = null)
        {
            _network = network;
            _investment = investment;
            _effects = effects;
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
        private MaritimeTrade? _beforeFood;
        private MaritimeTrade? _comparisonFood;
        private int _foodStart;
        private int _reserveRound;

        internal double OpeningFood(string region) =>
            (_beforeFood ?? Shipping)?.Transit("food", region).Landed(0) ?? 0;

        internal double FoodReceipts(string region, double orders, bool record) =>
            (record ? Shipping : _comparisonFood ?? Shipping)?.Transit("food", region).Landed(orders) ?? orders;

        public void StartShipping(Scenario scenario, WorldState world, DateOnly month, IReadOnlyDictionary<string, Shipyard> yards, IReadOnlyDictionary<string, double>? restrictions = null)
        {
            var owners = ArmyFormations.RegionOwners(scenario);
            _portWorks = world.Regions.Where(r => r.Transport?.PortImprovement > 0)
                .ToDictionary(r => r.Id, r => r.Transport!.PortImprovement / 100);
            var shares = (world.Security?.Defense ?? []).Where(f => f.Sustainment != null)
                .ToDictionary(f => f.CountryId, f => Math.Min(.24, .12 * f.Sustainment!.TransportLoad +
                    .08 * (1 - f.Sustainment.FuelCoverage) + .04 * f.Sustainment.Conversion));
            _militaryDemand = _network._definition.Terminals.ToDictionary(t => t.Id,
                t => owners.TryGetValue(t.RegionId, out var owner) ? shares.GetValueOrDefault(owner) : 0);
            var capacity = _network._definition.Terminals.Select((t, i) => (t.Id, Share: 1 - _losses[i].LostShare))
                .ToDictionary(p => p.Id, p => p.Share);
            var food = _network._definition.Terminals.Select((t, i) => (t.Id, Space: Available(i, TerminalTraffic.Food, true)))
                .ToDictionary(p => p.Id, p => p.Space);
            Shipping = new(scenario, world, month, yards, id => capacity.GetValueOrDefault(id), restrictions, foodCapacity: food);
        }

        private double[] FoodHandling(double[] delivered)
        {
            var used = new double[_network._definition.Terminals.Length];
            foreach (var binding in _network._bindings[(int)TerminalTraffic.Food])
            {
                used[binding.From] += delivered[binding.Route];
                used[binding.To] += delivered[binding.Route];
            }
            return used;
        }

        public CapacitatedLink[]? SeparateSeaRoutes(CapacitatedLink[] inland, double[] delivered, bool record)
        {
            foreach (var i in _network._unreachableFood) inland[i] = inland[i] with { Capacity = 0 };
            var bindings = _network._bindings[(int)TerminalTraffic.Food];
            if (bindings.Length == 0) return null;
            var used = FoodHandling(delivered);
            var shipping = record ? Shipping : _comparisonFood;
            double Free(int i) => shipping?.HasSpace(_network._definition.Terminals[i].Id) == false ? 0 :
                Math.Max(0, Available(i, TerminalTraffic.Food, true) - used[i]);
            var sea = new CapacitatedLink[inland.Length];
            foreach (var binding in bindings)
            {
                var route = inland[binding.Route];
                // A partially available terminal still receives the full order.
                // Its actual throughput and any loss are settled together below.
                if (Math.Min(Free(binding.From), Free(binding.To)) > CapacityAllocator.QuantityTolerance)
                    sea[binding.Route] = route;
                inland[binding.Route] = route with { Capacity = 0 };
            }
            return sea;
        }

        // Donations use the same physical units and capacity as paid food.
        // Keep their beneficiary and delivery separate from market purchases.
        public (double Sent, double Landed) Relief(int route, string region, double[] requested, double[] handled,
            IReadOnlyList<(string Region, double Share)>? recipients = null)
        {
            var relief = new FreightManifest.ReliefDelivery(region, recipients);
            var sent = Settle(TerminalTraffic.Food, requested, priorFood: handled, relief: relief)[route];
            return (sent, Math.Clamp(sent - relief.Pending, 0, sent));
        }

        public double[] Settle(TerminalTraffic traffic, double[] requested, bool record = true,
            double[]? priorFood = null, FreightManifest.ReliefDelivery? relief = null)
        {
            var bindings = _network._bindings[(int)traffic];
            if (traffic == TerminalTraffic.Food && _network._unreachableFood.Count > 0)
            {
                requested = (double[])requested.Clone();
                foreach (var i in _network._unreachableFood) requested[i] = 0;
            }
            if (bindings.Length == 0)
            {
                return requested;
            }

            // Seasonal orders use only the space left by this run's actual
            // consumption deliveries, including in the comparison without tariffs.
            var delivered = Allocate(traffic, requested, bindings, restricted: true, priorFood);
            if (record && traffic == TerminalTraffic.Food && priorFood == null) _foodStart = _movements.Count;
            if (traffic == TerminalTraffic.Food && Shipping != null)
            {
                if (record && priorFood == null) _beforeFood = new(Shipping);
                if (!record)
                {
                    if (priorFood == null) _comparisonFood = new(_beforeFood ?? Shipping);
                    var comparison = _comparisonFood!;
                    if (ReferenceEquals(delivered, requested)) delivered = (double[])requested.Clone();
                    foreach (var binding in bindings)
                        delivered[binding.Route] = comparison.Primary(binding.Connection.FromTerminalId,
                            binding.Connection.ToTerminalId, binding.Connection.Traffic, delivered[binding.Route],
                            binding.ReferencePriceMillionsUsd, binding.Order);
                }
            }
            if (!record) return delivered;
            if (priorFood != null) _reserveRound++;

            // Allocate may return the input array itself. Keep original orders intact.
            if (Shipping != null && traffic != TerminalTraffic.Passengers && (traffic != TerminalTraffic.Energy || !_network._physicalFuel) && ReferenceEquals(delivered, requested))
                delivered = (double[])requested.Clone();
            var normal = _strongestLoss.LostShare <= 0 ? null : Allocate(traffic, requested, bindings, restricted: false, priorFood);
            var ordinal = (int)traffic;
            foreach (var (index, binding) in bindings.Index())
            {
                if (priorFood != null && requested[binding.Route] <= 0) continue;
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
                    if (binding.InlandBuyer != null) cause += "/" + binding.Route;
                    if (priorFood != null)
                        cause += _reserveRound == 1 ? "/reserve" : FormattableString.Invariant($"/reserve/{_reserveRound}");
                    _events.Add(new(cause, "terminal_route_shortfall", _date, _network._countryIds[binding.To],
                        terminal.RegionId, "Terminal restriction cuts route throughput",
                        FormattableString.Invariant($"The connection handled {amount:N2} instead of {normal[binding.Route]:N2} {Unit(traffic)} under its usual terminal limits."),
                        constraint.CauseId));
                    var key = (traffic, binding.InlandBuyer ?? terminal.RegionId);
                    var shortfall = usual.Value - amount;
                    if (traffic == TerminalTraffic.Energy && constraint.Conflict) deferred = shortfall;
                    if (shortfall > _importerCauses.GetValueOrDefault(key).Shortfall)
                        _importerCauses[key] = (cause, shortfall);
                }

                if (Shipping != null && traffic != TerminalTraffic.Passengers && (traffic != TerminalTraffic.Energy || !_network._physicalFuel))
                {
                    amount = Shipping.Primary(binding.Connection.FromTerminalId, binding.Connection.ToTerminalId,
                        binding.Connection.Traffic, amount, binding.ReferencePriceMillionsUsd,
                        relief != null && binding.Order is { } order
                            ? order with { Relief = true, Region = relief.Region } : binding.Order, relief);
                    delivered[binding.Route] = amount;
                }
                _handled[binding.From, ordinal] += amount;
                _handled[binding.To, ordinal] += amount;
                if (priorFood != null)
                {
                    var first = _movements[_foodStart + index];
                    _movements[_foodStart + index] = first with
                    {
                        Requested = first.Requested + requested[binding.Route],
                        Delivered = first.Delivered + amount,
                        CauseId = cause ?? first.CauseId,
                        WithoutRestriction = first.WithoutRestriction == null && usual == null ? null :
                            (first.WithoutRestriction ?? first.Delivered) + (usual ?? amount),
                        EquivalentDelayDays = Math.Max(first.EquivalentDelayDays, delay),
                        ForegoneReceiptsMillionsUsd = first.ForegoneReceiptsMillionsUsd + foregoneReceipts
                    };
                    continue;
                }
                if (traffic == TerminalTraffic.Energy) _energyMovements.Add(binding.Route, _movements.Count);
                var movement = new TerminalMovement(binding.Connection.Traffic, binding.Connection.FromTerminalId, binding.Connection.ToTerminalId,
                    requested[binding.Route], amount, cause, usual, delay, foregoneReceipts, deferred,
                    DeferredCauseId: deferred > 0 ? cause : null);
                // Bindings for one physical flight are consecutive. Keep separate visitor
                // flows but one manifest for the shared departure/arrival terminal pair.
                if (traffic == TerminalTraffic.Passengers && index > 0 && bindings[index - 1].Connection == binding.Connection)
                {
                    var first = _movements[^1];
                    _movements[^1] = first with
                    {
                        Requested = first.Requested + movement.Requested,
                        Delivered = first.Delivered + amount,
                        CauseId = first.CauseId ?? cause,
                        WithoutRestriction = first.WithoutRestriction == null && usual == null ? null :
                            (first.WithoutRestriction ?? first.Delivered) + (usual ?? amount),
                        EquivalentDelayDays = Math.Max(first.EquivalentDelayDays, delay),
                        ForegoneReceiptsMillionsUsd = first.ForegoneReceiptsMillionsUsd + foregoneReceipts
                    };
                }
                else _movements.Add(movement);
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

        private double PriorFood(int i) => Shipping?.PriorFood(_network._definition.Terminals[i].Id) ?? 0;

        public CivilTransportState Finish() => new(
            [.. _network._definition.Terminals.Select((terminal, index) => new TerminalActivity(terminal.Id,
                new(Available(index, TerminalTraffic.Passengers, true), Available(index, TerminalTraffic.Energy, true),
                    Available(index, TerminalTraffic.Food, true)),
                new(_handled[index, 0], _handled[index, 1], Math.Max(0, _handled[index, 2] +
                    PriorFood(index) - (Shipping?.PendingFood(terminal.Id) ?? 0))),
                _losses[index].CauseId))],
            _movements.ToImmutable(), Shipping?.Finish());

        public ImmutableArray<WorldEvent> Events => _events.ToImmutable();

        public string? ImporterCause(TerminalTraffic traffic, string region) =>
            _importerCauses.TryGetValue((traffic, region), out var cause) ? cause.Id : null;

        private double[] Allocate(TerminalTraffic traffic, double[] requested, Binding[] bindings, bool restricted,
            double[]? prior = null)
        {
            var terminalCount = _network._definition.Terminals.Length;
            var demand = new double[terminalCount];
            var used = prior == null ? null : FoodHandling(prior);
            // This allocates new contract space. Actual quay work, including
            // earlier arrivals, is separately limited at loading and discharge.
            double Free(int index) => Math.Max(0, Available(index, traffic, restricted) - (used?[index] ?? 0));
            foreach (var binding in bindings)
            {
                demand[binding.From] += requested[binding.Route];
                demand[binding.To] += requested[binding.Route];
            }

            var limited = false;
            for (var index = 0; index < terminalCount; index++)
            {
                if (demand[index] > Free(index))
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
                remaining[index] = Free(index);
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
            if (traffic != TerminalTraffic.Passengers && terminal.Mode == "port")
                capacity *= 1 + (_portWorks?.GetValueOrDefault(terminal.RegionId) ?? 0);
            if (traffic == TerminalTraffic.Food)
                capacity *= _effects?.GetValueOrDefault(terminal.RegionId)?.PortFood?.GetValueOrDefault(terminal.Id, 1) ?? 1;
            capacity *= _investment?.Condition(terminal.Id, kind) ?? 1;
            if (restricted) capacity *= (1 - _losses[index].LostShare) * (1 - (_militaryDemand?.GetValueOrDefault(terminal.Id) ?? 0));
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
