using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Optional one-time shock, confined to this diagnostic. Keep an unmodified
// baseline and use the same daily world loop for both parts of the run.
internal static class UnrestAudit
{
    internal static int Run(string[] args)
    {
        if (args.Length is < 4 or > 5 || !int.TryParse(args[2], out var seed) ||
            !int.TryParse(args[3], out var months) || months < 1) return 2;
        var shock = -1;
        if (args.Length == 5 && (!int.TryParse(args[4], out shock) || shock < 1 || shock > months)) return 2;
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (!scenario.GlobalCalibration || scenario.Security == null || scenario.Start.Day != 1)
            throw new InvalidDataException("Expected full world with security");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var cohort = new Dictionary<string, string>();
        Console.WriteLine("seed,month,state,cohort,protest,mobilized,local,response,constraint,settled,curfews,arrests,held,injuries,deaths,memory,radicalization,sanction,active,period,democracy,liberties,armyLoyalty,securityLoyalty,organized,organization,stability,support,corruption,legitimacy,trust,competition,regions");
        for (var month = 1; month <= months; month++)
        {
            if (month == shock)
            {
                string[] choices = ["dialogue", "concessions", "policing", "militaryAid"];
                var countries = world.Countries.ToBuilder();
                var army = world.Security!.Defense.Where(f => f.ActivePersonnel > 0).Select(f => f.CountryId).ToHashSet();
                foreach (var democracy in new[] { false, true })
                {
                    var n = 0;
                    foreach (var (index, c) in world.Countries.Index())
                    {
                        if (c.Politics == null || c.Institutions is not { HasState: true, Government: { Suspended: false, Cooldown: 0 } g } ||
                            !army.Contains(c.Id) || g.Democracy != democracy || !democracy && c.Institutions.Practice.Axes.CivilLiberties >= 45) continue;
                        var option = choices[n++ % choices.Length];
                        cohort.Add(c.Id, option);
                        countries[index] = c with
                        {
                            Directives = new DomesticOrders(c.GovernmentTerm) { UnrestStrategy = option, Curfew = "allowCurfew" },
                            Institutions = c.Institutions with { Government = g with { Protest = 98, MobilizedMonths = 4, Organization = 92 } }
                        };
                        if (n == 12) break;
                    }
                }
                world = world with { Countries = countries.ToImmutable() };
            }
            var date = scenario.Start.AddMonths(month);
            while (world.Date < date) world = engine.Advance(world, true);
            var ledger = world.Security!.CivilianCasualties?.ToDictionary(x => x.RegionId);
            foreach (var c in world.Countries)
            {
                if (c.Institutions?.Government is not { } g) continue;
                var order = c.PublicOrder;
                var r = order?.Last?.On == date ? order.Last : null;
                if (r != null)
                    foreach (var x in r.Impacts)
                    {
                        var booked = ledger?.GetValueOrDefault(x.Region);
                        if (x.Deaths > (booked?.DeathsThisMonth ?? 0) || x.Injuries > (booked?.InjuriesThisMonth ?? 0))
                            throw new InvalidDataException("Unbooked casualties in " + x.Region);
                    }
                if (order is { Memory: < 0 or > 100 } or { Radicalization: < 0 or > 100 } ||
                    order?.Districts.Any(x => x.Detained < 0 || x.Disruption is < 0 or > 1 || x.CurfewUntil <= date) == true)
                    throw new InvalidDataException(c.Id);
                Console.WriteLine(FormattableString.Invariant($"{seed},{month},{c.Id},{cohort.GetValueOrDefault(c.Id)},{g.Protest:F2},{g.MobilizedMonths},{r?.Local},{r?.Response},{r?.Constraint},{r?.Settled},{r?.Impacts.Count(x => x.Curfew) ?? 0},{r?.Impacts.Sum(x => x.Arrests) ?? 0},{order?.Districts.Sum(x => x.Detained) ?? 0},{r?.Impacts.Sum(x => x.Injuries) ?? 0},{r?.Impacts.Sum(x => x.Deaths) ?? 0},{order?.Memory ?? 0:F2},{order?.Radicalization ?? 0:F2},{r?.Sanctions},{order?.SanctionsUntil > date},{date.AddMonths(-1):yyyy-MM},{g.Democracy},{c.Institutions.Practice.Axes.CivilLiberties:F1},{g.ArmyLoyalty:F1},{g.SecurityLoyalty:F1},{c.PublicAffairs?.Campaign?.Organized},{g.Organization:F2},{c.Politics?.Power.Stability:F1},{c.GovernmentSupport:F1},{c.Politics?.Power.Corruption:F1},{c.Politics?.Power.Legitimacy:F1},{c.Safety?.PoliceTrust:F1},{c.Institutions.Practice.Axes.Competition:F1},{r?.Impacts.Length ?? 0}"));
            }
            Console.Error.WriteLine($"{date:yyyy-MM-dd} countries={world.Countries.Length} cohort={cohort.Count}");
        }
        if (!engine.CanRestore(world)) throw new InvalidDataException("Incompatible world after audit");
        return 0;
    }
}
