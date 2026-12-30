using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Offline comparisons only. Both branches start from exactly the same state and
// pass through the usual monthly settlement, including trade and political events.
internal static class InterventionAudit
{
    private static readonly InterventionPolicy Rules = new(true, 1, []);
    private const long Credits = 100;
    private const long SetupCredits = 250;

    internal static int Run(string[] args)
    {
        if (args.Length < 4 || !int.TryParse(args[2], out var seed) ||
            args.Skip(4).Any(metric => !InterventionMarket.Catalog.ContainsKey(metric)))
        {
            Console.Error.WriteLine("intervention-audit <scenario> <seed> <country[,fallback,...]> [metric ...]");
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        var sample = args[3].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (sample.Length == 0 || sample.Except(scenario.Countries.Select(c => c.Id)).Any())
        {
            Console.Error.WriteLine("Specify valid country identifiers in order of preference.");
            return 2;
        }

        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var last = new DateOnly(world.Date.Year, world.Date.Month, 1).AddMonths(2).AddDays(-1);
        while (world.Date < last) world = engine.Advance(world, true);
        var baseline = engine.Advance(world, true);
        var metrics = args.Length == 4 ? InterventionMarket.Catalog.Keys.Order(StringComparer.Ordinal) :
            args.Skip(4).Distinct(StringComparer.Ordinal);
        var flagged = 0;
        var count = 0;
        Console.WriteLine("date,seed,metric,country,direction,setupCredits,before,after,control,settled,retained,status");
        foreach (var metric in metrics)
        {
            foreach (var direction in new[] { 1, -1 })
            {
                count++;
                var trial = Trial(scenario, engine, world, sample, metric, direction);
                if (trial == null)
                {
                    Console.WriteLine(FormattableString.Invariant($"{last:yyyy-MM-dd},{seed},{metric},,{direction},,,,,,,unavailable"));
                    flagged++;
                    continue;
                }

                var (order, plan, prepared) = trial.Value;
                var change = plan.Receipt.Changes.First(x => x.Metric == metric);
                var control = Read(engine, prepared == null ? baseline : engine.Advance(prepared, true), order);
                var settled = Read(engine, engine.Advance(plan.World, true), order);
                var delta = change.After - change.Before;
                var retained = (settled - control) / delta;
                var status = !double.IsFinite(retained) ? "unmeasurable" : direction * delta <= 0 ? "wrong-direction" :
                    retained < 0 ? "reversed" : retained == 0 ? "absorbed" : "retained";
                if (status != "retained") flagged++;
                Console.WriteLine(FormattableString.Invariant($"{last:yyyy-MM-dd},{seed},{metric},{order.Country},{direction},{(prepared == null ? 0 : SetupCredits)},{change.Before:R},{change.After:R},{Number(control)},{Number(settled)},{Number(retained)},{status}"));
            }
        }
        Console.Error.WriteLine($"{count} comparisons, {flagged} to review.");
        return flagged == 0 ? 0 : 1;
    }

    private static string Number(double n) => double.IsFinite(n) ? n.ToString("R", CultureInfo.InvariantCulture) : "";

    private static (InterventionOrder Order, InterventionPlan Plan, WorldState? Prepared)? Trial(Scenario scenario,
        WorldEngine engine, WorldState world, string[] sample, string metric, int direction)
    {
        // Prefer a natural starting value in any requested country. Only if none
        // qualifies, move a bounded metric off its limit in BOTH branches.
        foreach (var setup in new[] { false, true })
        {
            foreach (var code in sample)
            {
                var country = world.Countries.FirstOrDefault(c => c.Id == code);
                if (country == null) continue;
                var order = new InterventionOrder(Guid.NewGuid(), Guid.NewGuid(), code, metric, Credits, direction, Rules.Version,
                    Partner: metric is "trust" or "opinion" ? world.Countries.FirstOrDefault(c => c.Id != code)?.Id : null,
                    Party: metric is "party" or "activists" ? country.Politics?.Parties.FirstOrDefault()?.Id : null,
                    Target: metric is "seats" or "portFood"
                        ? InterventionMarket.TransportTargets(scenario, world, code).FirstOrDefault(t => t.Metric == metric)?.Id : null);
                WorldState? prepared = null;
                if (setup)
                {
                    var reverse = order with { Id = Guid.NewGuid(), Direction = -direction, Credits = SetupCredits };
                    prepared = TryChange(engine, world, reverse)?.World;
                    if (prepared == null) continue;
                }
                if (TryChange(engine, prepared ?? world, order) is { } plan) return (order, plan, prepared);
            }
        }
        return null;
    }

    // Reading the quote's starting value uses the same units, party, transport
    // link and partner as the intervention. Never advance the throwaway quote.
    private static double Read(WorldEngine engine, WorldState world, InterventionOrder order)
    {
        foreach (var d in new[] { 1, -1 })
        {
            var quote = TryChange(engine, world, order with { Id = Guid.NewGuid(), Direction = d });
            if (quote != null) return quote.Receipt.Changes.First(c => c.Metric == order.Metric).Before;
        }
        return double.NaN;
    }

    private static InterventionPlan? TryChange(WorldEngine engine, WorldState world, InterventionOrder order)
    {
        try { return engine.Intervene(world, order, Rules); }
        catch (InvalidOperationException) { return null; }
    }
}
