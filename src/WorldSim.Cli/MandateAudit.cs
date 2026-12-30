using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Only the initial cabinet and the optional peaceful handover are interventions.
// From then on elections, crises, budgets and international reactions use the full engine.
internal static class MandateAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length < 6 || !int.TryParse(args[2], out var seed) || !int.TryParse(args[3], out var months) ||
            months is < 1 or > 360 || args[4] is not ("free" or "centre" or "hard" or "left" or "coalition" or "restore"))
        {
            Console.Error.WriteLine("mandate-audit <scenario> <seed> <months> free|centre|hard|left|coalition|restore <country> ...");
            return 2;
        }
        var scenario = ScenarioCalibration.Apply(ScenarioLoader.Load(args[1]), "free") with
        { ReferenceExperiment = false, EventSeed = seed };
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var sample = args.Skip(5).ToHashSet(StringComparer.Ordinal);
        while (world.Date.Month == 1) world = engine.Advance(world, true);
        if (!sample.IsSubsetOf(world.Countries.Select(c => c.Id))) return 2;
        var start = world.Date;
        Console.WriteLine("case,seed,month,id,term,party,type,power,veto,pressure,capture,polarization,militias,shock,controls,competition,rights,checks,property,public,priority,doctrine,defence,service,regime");
        for (var month = 0; month <= months; month++)
        {
            foreach (var c in world.Countries.Where(c => sample.Contains(c.Id)))
            {
                var ax = c.Institutions!.Practice.Axes;
                var d = c.Politics?.Direction;
                var force = world.Security!.Defense.FirstOrDefault(x => x.CountryId == c.Id);
                Console.WriteLine(FormattableString.Invariant($"{args[4]},{seed},{month},{c.Id},{c.GovernmentTerm},{d?.Party},{d?.Intent.Character},{d?.Power:F3},{d?.Veto},{d?.Pressure:F3},{d?.Capture:F3},{d?.Polarization:F3},{d?.Militias:F3},{d?.MarketShock:F3},{d?.Controls:F3},{ax.Competition:F3},{ax.CivilLiberties:F3},{ax.ExecutiveChecks:F3},{ax.Economic.PropertyRights:F3},{c.Institutions.Practice.Ownership.Industry.Public:F4},{c.Progress?.Course?.Priority},{c.Progress?.Review?.Affairs?.Doctrine},{force?.BudgetHistory?.LastOrDefault()?.Spending:F3},{force?.EffectiveService},{c.Institutions.Government?.Level}"));
                if (month == 0 && args[4] != "free" || month == 24 && args[4] == "restore")
                    world = world with { Countries = world.Countries.Replace(c, Seat(c, world.Date, month == 0 ? args[4] : "restore-rights")) };
            }
            if (month == months) break;
            while (world.Date < start.AddMonths(month + 1)) world = engine.Advance(world, true);
        }
        return 0;
    }

    private static CountryState Seat(CountryState c, DateOnly date, string variant)
    {
        var a = c.Assembly ?? throw new InvalidDataException(c.Id);
        var life = c.Politics!;
        var parties = life.Parties.Where(x => x.Admitted && a.Seats.GetValueOrDefault(x.Id) > 0)
            .OrderByDescending(x => a.Seats[x.Id]).ToArray();
        if (parties.Length < 2) throw new InvalidDataException(c.Id + " requires two parties");
        var restore = variant == "restore-rights";
        var lead = restore ? parties.First(x => x.Id != life.Direction?.Party) : parties[0];
        var partner = parties.First(x => x != lead);
        var coalition = variant == "coalition";
        var seats = a.Seats.ToDictionary();
        var total = seats.Values.Sum();
        var others = total - seats[lead.Id];
        foreach (var key in seats.Keys.Where(k => k != lead.Id).ToArray())
            seats[key] = (int)Math.Round(seats[key] * .30 * total / others);
        seats[lead.Id] = total - seats.Where(p => p.Key != lead.Id).Sum(p => p.Value);
        if (coalition)
        {
            var transfer = (int)(.32 * total);
            seats[lead.Id] -= transfer;
            seats[partner.Id] += transfer;
        }
        var liberal = new Manifesto(50, 50, 50, 50, 50, 50, 50, 50, 50, 90, 50, 50);
        var program = variant switch
        {
            "centre" => liberal with { Liberties = 50 },
            "restore-rights" => liberal,
            "left" => new Manifesto(10, 90, 90, 50, 5, 5, 5, 50, 5, 5, 50, 40),
            _ => new Manifesto(90, 10, 10, 5, 5, 5, 5, 5, 5, 5, 5, 95)
        };
        return c with
        {
            GovernmentTerm = c.GovernmentTerm + 1,
            Assembly = new(date, seats, coalition ? [lead.Id, partner.Id] : [lead.Id]),
            LegislativeWinner = new(null, lead.Id, lead.Name),
            Politics = life with
            {
                Parties = [.. life.Parties.Select(p => p == lead ? p with { Program = program } :
                p == partner && coalition ? p with { Program = liberal } : p)]
            }
        };
    }
}
