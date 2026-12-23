using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Controlled disturbances exist only in this CLI. Every branch runs the same
// daily engine. Compare month t to the control at month t with the same seed.
internal static class EconomicStress
{
    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[3], out var seed) ||
            args[2] is not ("control" or "oil" or "bank" or "tariffs" or "port" or "prices" or "world"))
            return 2;
        var mode = args[2];
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (scenario.Id != "world-2000" || scenario.Countries.Length != 198 || !scenario.GlobalCalibration)
            throw new InvalidDataException("Expected full World 2000");
        var month = scenario.Start.AddMonths(2);
        if (mode == "bank")
            scenario = scenario with
            {
                Banking = [.. scenario.Banking!.Value.Select(b => b with
                {
                    Shocks = [new(month, .12, .055), .. (b.Shocks ?? []).Where(x => x.Month != month)]
                })]
            };
        string? blocked = null;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        if (mode == "world") world = WarSeries.WorldConflict(scenario, engine, world);
        var end = scenario.Start.AddMonths(mode is "control" or "world" ? 24 : 12);
        while (world.Date < end)
        {
            if (world.Date == month)
            {
                if (mode == "oil")
                {
                    var power = world.Power!;
                    var prices = (double[])power.Prices.Clone();
                    prices[0] *= 2.5;
                    prices[3] *= 2;
                    world = world with { Power = power with { Prices = prices } };
                }
                if (mode == "tariffs")
                {
                    var dispute = new TariffDispute("USA", "CHN", "Electronics", "Machinery", "Retaliation",
                        2, .4, .4, month, month, "stress-duty", "Reciprocal duties");
                    var c = world.Countries.Single(x => x.Id == dispute.Initiator);
                    var r = c.EconomyReport!;
                    var changed = r with { Customs = r.Customs! with { Disputes = [dispute, .. r.Customs.Disputes] } };
                    world = world with { Countries = world.Countries.Replace(c, c with { EconomyReport = changed }) };
                }
                if (mode == "prices")
                {
                    var c = world.Countries.Single(x => x.Id == "ARG");
                    var r = c.EconomyReport!;
                    var before = r.Crisis ?? new FinancialCrisis(0, 0, 0, r.Links!.Fx.Quote, 0, false, 0, 0, 0, 1, 0);
                    var changed = r with { Crisis = before with { PriceImpulse = .65 } };
                    world = world with { Countries = world.Countries.Replace(c, c with { EconomyReport = changed }) };
                }
            }
            // Inject one month of lost port capacity into the same exposure
            // ledger that a naval blockade would have accumulated by the close.
            if (mode == "port" && world.Date == month.AddMonths(1).AddDays(-1))
            {
                var ports = world.CivilTransport!.Maritime!.Ports;
                blocked = ports.GroupBy(p => p.CountryId).OrderByDescending(g => g.Sum(p => p.Handled))
                    .ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
                var security = world.Security!;
                var transport = security.Transport ?? new([], []);
                var losses = transport.Exposure.ToDictionary(e => e.TerminalId, StringComparer.Ordinal);
                int days = world.Date.Day;
                foreach (var port in ports.Where(p => p.CountryId == blocked))
                    losses[port.TerminalId] = new(port.TerminalId, days, days, "stress-blockade", 1);
                world = world with
                {
                    Security = security with
                    {
                        Transport = transport with { Exposure = [.. losses.Values] }
                    }
                };
            }
            world = engine.Advance(world, true);
            if (world.Date.Day != 1) continue;
            var reports = world.Countries.Select(c => c.EconomyReport).OfType<EconomicReport>().ToArray();
            if (reports.Length == 0 || reports.Any(r => r.Links == null || !double.IsFinite(r.History[^1].Real) ||
                r.External.ReservesUsd < 0 || r.Links.Fx.LiquidUsd < 0 || r.Links.Producers.Any(p => p.Inputs < 0)))
                throw new InvalidDataException("Invalid settlement");
            var argentina = world.Countries.Single(c => c.Id == "ARG").EconomyReport!;
            var history = argentina.History;
            var traffic = world.CivilTransport!.Maritime!.Ports.Where(p => p.CountryId == blocked).ToArray();
            if (mode == "port" && world.Date == month.AddMonths(1) &&
                (blocked == null || traffic.Any(p => p.Handled > 1e-8)))
                throw new InvalidDataException("Port closure was ineffective");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                mode,
                seed,
                world.Date,
                countries = reports.Length,
                output = reports.Sum(r => r.History[^1].Real),
                imports = reports.Sum(r => r.External.ImportsUsd),
                exports = reports.Sum(r => r.External.ExportsUsd),
                reserves = reports.Sum(r => r.External.ReservesUsd),
                oil = world.Power!.Prices[0],
                banks = reports.Average(r => r.Links!.Banks.Average(g => g.Stress)),
                distressed = world.Countries.Count(c => c.Banking?.LiquidityConstrained == true),
                tariffs = reports.Sum(r => r.Customs?.IndustrialDutyUsd ?? 0),
                losses = world.Events.Count(e => e.Type == "terminal_route_shortfall"),
                blocked,
                portThroughput = traffic.Sum(p => p.Handled),
                inflation = history.Length > 1 ? history[^1].Prices / history[^2].Prices - 1 : 0,
                wars = reports.Count(r => !r.Links!.Defence.Wars.IsEmpty),
                converted = reports.Max(r => r.Links!.Defence.Conversion),
                rationing = reports.Max(r => r.Links!.Defence.Rationing),
                mobilized = reports.Sum(r => r.Links!.Defence.Mobilized)
            }, ScenarioLoader.JsonOptions));
        }
        return 0;
    }
}
