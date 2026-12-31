using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Start only the requested episode. Daily supply, war duration and diplomacy
// use the same world engine and random events as an unattended game.
internal static class MissileAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var months) ||
            months is < 1 or > 600 || !int.TryParse(args[3], CultureInfo.InvariantCulture, out var seed) ||
            args[4] is not ("world" or "land" or "island" or "coalition"))
        {
            Console.Error.WriteLine("missile-audit <world-2000.json> <months> <seed> world|land|island|coalition");
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var (actor, target) = args[4] switch
        {
            "land" => ("IND", "PAK"),
            "island" => ("CHN", "TWN"),
            "coalition" => ("RUS", "USA"),
            _ => ("", "")
        };
        if (actor.Length > 0) world = engine.Declare(world, actor, target, null);
        var war = actor.Length > 0 ? WorldEngine.Pair(scenario, world.Security!, actor, target) : null;
        if (actor.Length > 0 && war?.WarSince == null) throw new InvalidDataException("Declaration failed");
        if (args[4] == "coalition" && war != null && (war.Partners ?? []).All(p => p.CountryId != "CHN"))
        {
            var combined = war with
            {
                Partners = (war.Partners ?? []).Add(new("CHN", "RUS", "RUS", world.Date, "Diplomatic agreement", true)),
                Refusals = war.Refusals?.Where(p => p.CountryId != "CHN").ToImmutableArray()
            };
            var security = world.Security! with { Disputes = world.Security!.Disputes.Replace(war, combined) };
            world = world with { Security = IntelligenceCalendar.OnDeclaration(security, world.Date) };
        }

        Console.WriteLine("month,id,kind,opening,quantity,made,licensed,exported,imported,transit,lost,used,expired,shortfall,transfers,grade,queued,warDays");
        var warDays = 0;
        for (int month = 1; month <= months; month++)
        {
            var through = scenario.Start.AddMonths(month);
            while (world.Date < through)
            {
                if (war != null && world.Security!.Disputes.Any(w => w.Id == war.Id && w.WarSince <= world.Date && w.PeaceOn == null))
                    warDays++;
                world = engine.Advance(world, true);
            }
            var flows = new long[MissileLogistics.Kinds.Length];
            var split = new long[flows.Length];
            var balance = 0d;
            foreach (var force in world.Security!.Defense)
            {
                var id = force.CountryId;
                var plan = force.Armaments;
                if (plan?.Lines.Any(l => !double.IsFinite(l.Used) || l.Used < 0 || l.Used > l.Capacity) == true)
                    throw new InvalidDataException($"Capacity {month} {id}");
                balance += (force.Industry?.Exports ?? 0) - (force.Industry?.Imports ?? 0);
                if (force.Conventional is not { } book || book.Stocks.Length != flows.Length)
                    throw new InvalidDataException($"Missing stocks {month} {id}");
                foreach (var m in book.Stocks)
                {
                    if (!m.Balances() || m.Order is { } o && (o.Remaining <= 0 || o.Credit < 0 ||
                        o.Credit >= o.UnitPrice || !double.IsFinite(o.Credit)) || m.Incoming?.Quantity <= 0)
                        throw new InvalidDataException($"Inventory {month} {id} {m.Kind}");
                    var transit = m.Incoming?.Quantity ?? 0;
                    flows[(int)m.Kind] += m.Exported - m.Imported - transit - m.LostInTransit;
                    split[(int)m.Kind] += m.NetTransfers;
                    Console.WriteLine(string.Join(',', month, id, m.Kind, m.Opening, m.Quantity, m.Made, m.Licensed,
                        m.Exported, m.Imported, transit, m.LostInTransit, m.Used, m.Expired, m.Shortfall, m.NetTransfers,
                        m.Grade, m.Order?.Remaining ?? 0, warDays));
                }
            }
            if (flows.Any(v => v != 0) || split.Any(v => v != 0) || Math.Abs(balance) > .00001)
                throw new InvalidDataException($"Trade {month} {string.Join(',', flows)} {string.Join(',', split)} {balance}");
            if (month % 6 == 0) Console.Error.WriteLine($"{DateTime.UtcNow:T} {args[4]} {seed} {world.Date:yyyy-MM-dd} {warDays}");
        }
        return 0;
    }
}
