using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private ImmutableArray<RegionState> OpeningEnergyCoverage(WorldState world)
    {
        var month = world.Date;
        var flows = _energyRoutes.Select(route => route.Units).ToArray();
        string?[]? routeCauses = null;
        if (world.Security is { } security) SecurityModel!.RestrictEnergy(security, month, flows, out routeCauses);
        if (_scenario.GlobalCalibration)
            ProtectDomesticEnergy(world, month, month, AccountingRegions(world.Security), flows, ref routeCauses,
                ImmutableArray.CreateBuilder<WorldEvent>());
        var terminals = _civilTransport?.Value.Open(month, disruptionEnabled: false, world.Security?.Transport?.Exposure);
        flows = terminals?.Settle(TerminalTraffic.Energy, flows) ?? flows;

        var imports = new double[_regions.Length];
        var exports = new double[_regions.Length];
        for (var index = 0; index < _energyRoutes.Length; index++)
        {
            var route = _energyRoutes[index];
            imports[route.To] += flows[index];
            exports[route.From] += flows[index];
        }
        BalanceDomesticEnergy(world, month, AccountingRegions(world.Security), imports, exports);
        return [.. world.Regions.Select((region, index) => region with
        {
            EnergyCoverage = _economies[index].AllocateEnergy(region, month.Month, imports[index], exports[index])
                .IndustrialCoverage(_economies[index].IndustrialDemand(region)),
        })];
    }

    // Estimate domestic grid capacity from the normal regional imbalance after contracted routes.
    // A cut on an external route cannot increase the capacity available to its importer.
    private double[]? BalanceDomesticEnergy(WorldState world, DateOnly month, int[][]? moved,
        double[] imports, double[] exports)
    {
        if (_domesticEnergy is null) return null;
        // Each region belongs to one accounting set. Use net as scratch until
        // the country loop replaces each balance with its actual transfer.
        var net = new double[_regions.Length];
        for (int i = 0; i < net.Length; i++) net[i] = world.Regions[i].EnergyStock + _regions[i].EnergyProduction;
        NumericBatch.Add(net, imports.AsSpan(0, net.Length));
        NumericBatch.Subtract(net, exports.AsSpan(0, net.Length));
        ForCountries(country =>
        {
            var indexes = moved?[country] ?? _countryRegions[country].RegionIndexes;
            double available = 0, required = 0;
            foreach (var index in indexes)
            {
                var capacity = _domesticEnergy[index];
                if (_regionCountries[index] != country || Math.Abs(capacity) < 1e-9)
                {
                    net[index] = 0;
                    continue;
                }
                var remaining = net[index] - _economies[index].HouseholdEnergyDemand(month.Month) - _economies[index].IndustrialDemand(world.Regions[index]);
                if (capacity > 0)
                {
                    net[index] = -Math.Clamp(remaining, 0, capacity);
                    available -= net[index];
                }
                else
                {
                    net[index] = Math.Clamp(-remaining, 0, -capacity);
                    required += net[index];
                }
            }

            var quantity = Math.Min(available, required);
            foreach (var index in indexes)
            {
                if (net[index] > 0)
                {
                    net[index] *= quantity / required;
                    imports[index] += net[index];
                }
                else if (net[index] < 0)
                {
                    net[index] *= quantity / available;
                    exports[index] -= net[index];
                }
            }
        });
        return net;
    }

    private ImmutableArray<EnergyExportCut>? ProtectDomesticEnergy(WorldState state, DateOnly month, DateOnly date,
        int[][]? accountingRegions, double[] flows, ref string?[]? routeCauses, ImmutableArray<WorldEvent>.Builder events)
    {
        var owners = _regionCountries;
        if (accountingRegions is not null)
        {
            owners = new int[_regions.Length];
            for (var country = 0; country < accountingRegions.Length; country++)
                foreach (var region in accountingRegions[country]) owners[region] = country;
        }
        var contracts = new Dictionary<(int Exporter, int Importer), (double Planned, double Retained)>();
        foreach (var routes in _outboundEnergyRoutes)
        {
            var origin = _energyRoutes[routes[0]].From;
            var exporter = owners[origin];
            var government = state.Countries[exporter];
            double domestic = 0, abroad = 0;
            foreach (var index in routes)
            {
                if (owners[_energyRoutes[index].To] == exporter) domestic += flows[index];
                else abroad += flows[index];
            }
            if (abroad <= 0) continue;

            var allowance = abroad;
            if (government.Institutions is not ({ HasState: false } or { UsesMoney: false }))
            {
                var market = government.Institutions?.Practice.Axes.MarketCoordination ?? 60;
                var reserve = _economies[origin].HouseholdEnergyDemand(month.Month) +
                    _economies[origin].IndustrialDemand(state.Regions[origin]) * (0.65 - market * 0.0025);
                if (government.Directives is { } orders && orders.Term == government.GovernmentTerm &&
                    orders.Safeguards?.Power > state.Date)
                    reserve += .5 * _economies[origin].HouseholdEnergyDemand(month.Month);
                allowance = Math.Clamp(state.Regions[origin].EnergyStock + _regions[origin].EnergyProduction - domestic - reserve,
                    0, abroad);
            }
            var portion = allowance / abroad;
            foreach (var index in routes)
            {
                var importer = owners[_energyRoutes[index].To];
                if (importer == exporter || flows[index] <= 0) continue;
                var contract = contracts.GetValueOrDefault((exporter, importer));
                var retained = flows[index] * (1 - portion);
                contracts[(exporter, importer)] = (contract.Planned + flows[index], contract.Retained + retained);
                if (retained <= 1e-10) continue;
                flows[index] -= retained;
                routeCauses ??= new string?[flows.Length];
                routeCauses[index] ??= CutEventId(date, state.Countries[exporter].Id, state.Countries[importer].Id);
            }
        }

        var previous = (state.Security?.EnergyExportCuts ?? []).ToDictionary(item => (item.Exporter, item.Importer));
        if (previous.Count == 0 && !contracts.Values.Any(item => item.Retained > 1e-10)) return null;
        foreach (var ((exporter, importer), (planned, retained)) in contracts)
        {
            if (retained <= 1e-10) continue;
            var supplier = _scenario.Countries[exporter];
            var buyer = _scenario.Countries[importer];
            var buyerDemand = buyer.Regions.Sum(region =>
            {
                var i = _regionIndex[region.Id];
                return region.EssentialEnergy + _economies[i].IndustrialDemand(state.Regions[i]);
            });
            var coverage = retained / Math.Max(1e-10, buyerDemand);
            var key = (supplier.Id, buyer.Id);
            var oldPressure = previous.GetValueOrDefault(key)?.Pressure ?? 0;
            var pressure = Math.Min(50, oldPressure * 0.65 + 14 * retained / planned + 36 * Math.Min(0.5, coverage));
            previous[key] = new(supplier.Id, buyer.Id, retained, pressure, month);
            var type = "energy_export_restricted";
            events.Add(new(CutEventId(date, supplier.Id, buyer.Id), type, date, supplier.Id, null,
                "Government reserves energy for domestic use", FormattableString.Invariant(
                    $"Commercial deliveries to {buyer.Name} fell by {retained / planned:P0} after the government protected domestic energy use."), null));
        }
        return [.. previous.Values.Select(item => item.Month == month ? item :
            item with { UnitsRetained = 0, Pressure = item.Pressure * 0.65, Month = month }).Where(item => item.Pressure >= 0.1)];
    }

    private static string CutEventId(DateOnly date, string exporter, string importer) =>
        EventId(date, "energy_export_restricted", exporter + "/" + importer);
}
