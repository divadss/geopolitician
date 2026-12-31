using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // Keep the commissioning calendar for historical experiments only. The
    // opening catalogue and investments already paid for belong to all saves.
    private bool AutonomousNetwork => !_scenario.ReferenceExperiment;
    private readonly Dictionary<string, CivilTerminal[]> _gasSites;
    private static bool SuitablePort(CivilTerminal t) =>
        t.Mode == "port" && !t.Caspian && !t.SmallLanding &&
        (t.MonthlyCapacity.Energy > 0 || t.MonthlyCapacity.Food > 0);
    private bool HasReceivingTerminal(Book b, DateOnly month) =>
        AutonomousNetwork && b.Old?.LngImportCapacity > 0 ||
        Atlas.Terminals.Any(t => t.Country == b.Id && !t.Export && t.Year <= month.Year);

    private void DevelopTerminals(Dictionary<string, Book> books, WorldState world, MaritimeTrade? shipping,
        Func<string, string, bool> permitted)
    {
        if (world.Power == null) return;
        // Test actual access to an existing counterparty before ordering
        // new capacity. A ceremony at an isolated port cannot create a market.
        CivilTerminal? OpenSite(string id, string? region)
        {
            if (_gasSites.TryGetValue(id, out var ports))
                foreach (var port in ports)
                    if ((region == null || port.RegionId == region) && shipping?.OperatesPort(id, port.Id) != false)
                        return port;
            return null;
        }
        foreach (var b in books.Values)
        {
            if (b.Old is not { } old) continue;
            b.Terminal = old.Terminal;
            if (OpenSite(b.Id, b.Terminal?.Region) is not { } port) continue;
            if (b.Terminal == null)
            {
                var proposal = TerminalOrder(old, b.Finance, b.Gdp, b.Construction.GasAdditions.ContainsKey(b.Id));
                var signal = Math.Sign(proposal);
                if (signal == 0) continue;
                b.TerminalPressure = signal * Math.Min(12, Math.Sign(old.TerminalPressure) == signal
                    ? 1 + Math.Abs(old.TerminalPressure) : 1);
                if (Math.Abs(b.TerminalPressure) < 12) continue;
                var export = signal > 0;
                var volume = 0d;
                foreach (var other in books.Values)
                {
                    if (other == b || other.Old is not { } customer) continue;
                    var market = GasOutlet(customer, export);
                    if (market <= 0 || OpenSite(other.Id, null) == null) continue;
                    if (!permitted(b.Id, other.Id)) continue;
                    volume += market;
                    if (volume >= Math.Abs(proposal)) break;
                }
                var capacity = Math.Min(volume, Math.Abs(proposal));
                if (capacity < (export ? .5 : .25)) continue;
                b.Terminal = new(port.RegionId, export, capacity, 0);
                b.TerminalPressure = 0;
            }
            var inputs = world.Countries[b.Index].Development?.InputCoverage ?? 1;
            b.Investment += b.Construction.ScheduleTerminal(b.Id, b.Terminal, inputs);
        }
    }

    // Only a fraction of established purchases is contestable. The rest
    // already serves domestic demand or honours existing contracts.
    internal static double GasOutlet(PowerAccount partner, bool export)
    {
        var gas = partner.Fuels[1];
        if (export)
        {
            var need = Math.Max(0, gas.Demand - gas.Production);
            var open = Math.Max(0, gas.Demand - gas.Used) + .25 * gas.Imports;
            return Math.Min(partner.LngImportCapacity, Math.Min(open, need));
        }
        var available = Math.Min(gas.Capacity, gas.Deposit / 120) - gas.Demand - gas.Exports;
        return Math.Max(0, Math.Min(partner.LngExportCapacity, available + .25 * partner.LngSent));
    }

    // Positive for liquefaction, negative for regasification. Preserve enough
    // production for local use and the previous month's pipeline deliveries.
    internal static double TerminalOrder(PowerAccount previous, double finance, double gdp, bool dedicated)
    {
        if (finance < .45 || gdp <= 0) return 0;
        var gas = previous.Fuels[1];
        var supply = Math.Min(gas.Capacity, gas.Deposit / 120);
        var pipeline = Math.Max(0, gas.Exports - previous.LngSent);
        var surplus = supply - 1.15 * gas.Demand - pipeline - previous.LngExportCapacity;
        var gap = Math.Max(0, gas.Demand - gas.Used);
        var imports = Math.Max(0, gas.Demand - gas.Production);
        var dependent = imports > .55 * gas.Demand && previous.Concentration > .42;
        var busy = previous.LngImportCapacity > 0 && previous.AtSea > .85 * previous.LngImportCapacity;
        if (imports > 0 && (gap > .03 * gas.Demand || dependent || busy))
        {
            var need = Math.Max(gap, (busy ? 1.1 : .45) * imports) - previous.LngImportCapacity;
            var project = Math.Min(need, gdp * .005 / GasTerminalProject.UnitPayment(false));
            return project >= .25 ? -project : 0;
        }
        if (dedicated || gap > 0 || gas.Production <= 0) return 0;
        var sale = Math.Min(.5 * surplus, gdp * .005 / GasTerminalProject.UnitPayment(true));
        return sale >= .5 ? sale : 0;
    }
}
