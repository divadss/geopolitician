using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// All interventions are opening conditions. The world, diplomacy, supply and casualty ledgers
// then advance together. No reference outcome enters a tick.
internal static class CampaignTrials
{
    private sealed record Trial(string Name, string A, string B, int Year, int Days, string? Region = null,
        string[]? Allies = null, string[]? Defenders = null);
    private static readonly string[] KuwaitCorridor = ["KW-AH", "KW-JA"];
    private static readonly Trial[] Cases =
    [
        new("kargil", "IND", "PAK", 1999, 71, "PK-JK"),
        new("falklands", "ARG", "GBR", 1982, 83, "FLK"),
        new("iraq", "USA", "IRQ", 2003, 45, "IQ-BA", Allies: ["GBR"]),
        new("horn", "ETH", "ERI", 1998, 90),
        new("ukraine", "RUS", "UKR", 2022, 90),
        new("kashmir", "IND", "PAK", 2000, 90),
        new("taiwan", "CHN", "TWN", 2000, 90),
        new("korea", "PRK", "KOR", 2000, 90),
        new("pacific", "RUS", "USA", 2000, 90, Allies: ["CHN"]),
        new("world", "RUS", "USA", 2000, 45, Allies: ["CHN", "PRK", "IND", "BRA", "IRN", "MEX", "EGY", "ZAF"],
            Defenders: ["POL", "KOR", "JPN", "AUS", "ARG"])
    ];

    private sealed record Profile(int[] Ground, int[] Air, int[]? Fleet)
    {
        internal EquipmentEstimate Apply(EquipmentEstimate e)
        {
            var g = Ground;
            var f = Fleet;
            if (g.Length != 8 || Air.Length != 13 || f != null && f.Length != 16 ||
                g.Concat(Air).Concat(f ?? []).Any(x => x < 0)) throw new InvalidDataException();
            var result = e with
            {
                Tanks = g[0] + g[1],
                ArmoredVehicles = g[2] + g[3] + g[4],
                Artillery = g[5] + g[6] + g[7],
                Ground = new(g[0], g[1], g[2], g[3], g[4], g[5], g[6], g[7]),
                Aircraft = Air.Sum(),
                AttackHelicopters = Air[1],
                CombatAircraft = Air[0] + Air[2],
                Airframes = new([.. Air]),
                BomberShare = 100 * Air[2] / Math.Max(1, Air[0] + Air[2])
            };
            return f == null ? result : result with
            {
                Fleet = new(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14]),
                AircraftCarriers = f[15],
                SurfaceFleet = f.Take(9).Sum() + f[15],
                Warships = f.Take(4).Sum() + f[15],
                Submarines = f.Skip(9).Take(4).Sum()
            };
        }
    }

    internal static int Run(string[] args)
    {
        if (args.Length != 6 || !int.TryParse(args[3], out var first) || !int.TryParse(args[4], out var count) ||
            !int.TryParse(args[5], out var days) || count < 1 || days < 0)
        {
            Console.Error.WriteLine("campaign-trials <world.json> <case[,case] or all> <first seed> <count> <days or 0 for defaults>");
            return 2;
        }
        var names = args[2].Split(',');
        if (args[2] != "all" && (names.Distinct().Count() != names.Length || names.Any(n => !Cases.Any(t => t.Name == n))))
        {
            Console.Error.WriteLine("Expected unique cases from " + string.Join(", ", Cases.Select(t => t.Name)));
            return 2;
        }
        var selected = args[2] == "all" ? Cases : names.Select(name => Cases.Single(t => t.Name == name)).ToArray();
        var template = ScenarioLoader.Load(args[1]);
        // Territorial transitions can change the number of countries before the last observation.
        if (template.Id != "world-2000" || !template.GlobalCalibration || template.Countries.Length != 198)
            throw new InvalidDataException("Campaign trials require the full opening World 2000 scenario.");
        var profiles = JsonSerializer.Deserialize<Dictionary<int, Dictionary<string, Profile>>>(
            File.ReadAllText("docs/calibration/campaign-profiles.json"))!;
        for (var index = 0; index < count; index++)
            foreach (var t in selected)
            {
                var equipment = template.Security!.EquipmentEstimates!.ToDictionary();
                foreach (var (id, p) in profiles.GetValueOrDefault(t.Year) ?? []) equipment[id] = p.Apply(equipment[id]);
                var scenario = template with { EventSeed = first + index, Security = template.Security with { EquipmentEstimates = equipment } };
                Simulate(scenario, t, days == 0 ? t.Days : days);
            }
        return 0;
    }

    // Start at first ground contact for a prepared invasion. Draw from existing formations,
    // preserving national totals, equipment orders and each formation's home station.
    private static DefenseState Stage(DefenseState force, string region, string battle, DateOnly on, int contingent)
    {
        if (force.Composition == null) return force;
        var groups = ArmyFormations.For(force.Composition).ToBuilder();
        var remaining = contingent;
        for (var i = 0; i < groups.Count && remaining > 0; i++)
        {
            var g = groups[i];
            if (g.Branch != MilitaryBranch.Land || g.Mission != null || g.Movement != null || g.Personnel <= 0 ||
                g.EquipmentPurchaseId != null || g.DetachmentOf != null) continue;
            var count = Math.Min(remaining, g.Personnel);
            var staged = g with
            {
                RegionId = region,
                Mission = new(battle, region, false),
                Personnel = count,
                HomeRegionId = g.HomeRegionId ?? g.RegionId
            };
            if (count == g.Personnel) groups[i] = staged;
            else
            {
                groups[i] = g with { Personnel = g.Personnel - count };
                groups.Add(staged with { Id = g.Id + "-trial", DetachmentOf = g.Id });
            }
            remaining -= count;
        }
        return force with { Composition = ArmyFormations.Apply(force.Composition, groups, on) };
    }

    private static void Simulate(Scenario scenario, Trial t, int days)
    {
        // The prepared coalition also negotiated use of the Kuwaiti port and the overland approach.
        if (t.Name == "iraq")
        {
            var permits = from id in (t.Allies ?? []).Append(t.A)
                          from region in KuwaitCorridor
                          select new BasingPermit(id, region, scenario.Start, scenario.Start.AddYears(1), "Coalition staging");
            scenario = scenario with
            {
                Security = scenario.Security! with
                { BasingPermits = [.. scenario.Security.BasingPermits ?? [], .. permits] }
            };
        }
        var engine = new WorldEngine(scenario, false, CalibrationParameters.Default with { AirTechnologyYearOffset = t.Year - scenario.Start.Year });
        var world = engine.Create();
        DisputeState War() => WorldEngine.Pair(scenario, world.Security!, t.A, t.B)!;
        if (War()?.WarSince == null) world = engine.Declare(world, t.A, t.B, null);
        var original = War();
        if (t.Name == "iraq")
        {
            var defence = world.Security!.Defense.Select(f => f.CountryId switch
            {
                "USA" => Stage(f, t.Region!, original.Id + "-opening", world.Date, 110000),
                "GBR" => Stage(f, t.Region!, original.Id + "-opening", world.Date, 25000),
                _ => f
            });
            world = world with { Security = world.Security with { Defense = [.. defence] } };
        }
        var start = original;
        if (t.Allies != null)
        {
            var partners = t.Allies.Select(id => new WarPartner(id, t.A, t.A, world.Date, "Diplomatic agreement", true))
                .Concat((t.Defenders ?? []).Select(id => new WarPartner(id, t.B, t.B, world.Date, "Diplomatic agreement", true)));
            start = start with { Partners = [.. partners] };
        }
        if (t.Region != null && start.Chronicle?.Strategy is { } council)
        {
            var objective = t.Name switch
            {
                "iraq" => new WarObjective("Regime change", null, 78, 0),
                "kargil" => new WarObjective("Limited action", t.Region, 45, 0),
                _ => new WarObjective("Territorial control", t.Region, 60, 0)
            };
            start = start with
            {
                Chronicle = start.Chronicle with
                {
                    Strategy = council with
                    {
                        Members = [.. council.Members.Select(m => m.Country == t.A ? m with { Primary = objective } : m)],
                        Character = t.Name == "kargil" ? WarCharacter.Border : WarCharacter.Territorial
                    }
                }
            };
            if (t.Name == "iraq")
                start = start with { Battles = [new(start.Id + "-opening", t.Region, t.B, world.Date, 0, 0, 0, 0, [0], MandatedIntensity: BattleIntensity.High)] };
            if (t.Name == "kargil")
                start = start with { Battles = [new(start.Id + "-" + t.Region, t.Region, t.B, world.Date, 0, 0, 0, 0, [0], MandatedIntensity: BattleIntensity.Low)] };
        }
        if (start != original)
            world = world with
            {
                Security = IntelligenceCalendar.OnDeclaration(world.Security! with
                { Disputes = world.Security.Disputes.Replace(original, start) }, world.Date)
            };
        int contact = 0, peak = 0, deployed = 0, fronts = 0, breaches = 0, targetDays = 0;
        int mobilizedPeak = 0, assignedPeak = 0, reserveDeployedPeak = 0, reserveArrivedPeak = 0, reserveBreaches = 0;
        int? firstArrival = null;
        long personDays = 0;
        double ammunition = 0;
        var trace = Environment.GetEnvironmentVariable("CAMPAIGN_TRACE") == "1";
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        for (var day = 0; day < days; day++)
        {
            world = engine.Advance(world, true);
            var active = 0;
            var present = 0;
            var fighting = 0;
            foreach (var battle in War().Battles)
            {
                if (battle.Line is not { } l || l.On != world.Date) continue;
                present += l.Left.Committed + l.Right.Committed;
                if (l.Unopposed || l.Left.Engaged == 0 || l.Right.Engaged == 0 || !l.Sectors.Any(s => s.Hours > 0)) continue;
                if (t.Region == battle.RegionId) targetDays++;
                seen.Add(battle.RegionId);
                active++;
                fighting += l.Left.Engaged + l.Right.Engaged;
            }
            var w = War();
            var membersToday = WarProduction.Participants(w).ToHashSet();
            var byBattle = w.Battles.Where(b => b.ClosedOn == null).ToDictionary(b => b.Id);
            int called = 0, assigned = 0, sent = 0, arrived = 0;
            foreach (var f in world.Security!.Defense.Where(f => membersToday.Contains(f.CountryId)))
            {
                called += f.MobilizedPersonnel;
                var trained = f.ReserveCohorts?.Sum(c => c.Assigned) ?? 0;
                assigned += trained;
                var tagged = 0;
                foreach (var g in f.Composition?.Formations ?? [])
                {
                    if (!MilitaryAccounting.Reservist(g)) continue;
                    tagged += g.Personnel;
                    if (g.Mission is not { } m || m.Lift?.Returning == true ||
                        !byBattle.TryGetValue(m.Lift?.LandingBattle ?? m.BattleId, out var battle)) continue;
                    sent += g.Personnel;
                    if (OverseasCalendar.DefendedRegion(g) == battle.RegionId)
                        arrived += g.Personnel;
                }
                if (trained != tagged || trained > f.MobilizedPersonnel ||
                    f.MobilizedPersonnel != (f.ReserveCohorts?.Sum(c => c.Personnel) ?? 0)) reserveBreaches++;
            }
            mobilizedPeak = Math.Max(mobilizedPeak, called);
            assignedPeak = Math.Max(assignedPeak, assigned);
            reserveDeployedPeak = Math.Max(reserveDeployedPeak, sent);
            reserveArrivedPeak = Math.Max(reserveArrivedPeak, arrived);
            if (arrived > 0) firstArrival ??= day + 1;
            if (trace && (w.PeaceOn == null || w.PeaceOn == world.Date))
            {
                var battles = string.Join(" ", byBattle.Values.Select(b =>
                    $"{b.RegionId}={b.Score:F1}({b.Line?.Left.Engaged}/{b.Line?.Right.Engaged}:{b.ActiveDays},{b.PauseReason})"));
                var mandates = string.Join(" ", (w.Chronicle?.Strategy?.Members ?? []).Select(m =>
                    $"{m.Country}/{m.Primary.Goal}={m.Primary.Progress:F0}/{m.Position}/ex{m.Exhaustion:F0}/s{m.Support:F0}/o{m.OpenToPeace}"));
                Console.Error.WriteLine($"{day + 1} {world.Date:yyyyMMdd} {active} {fighting} {w.Chronicle?.ServiceDeaths} " +
                    $"{w.Decision} {w.Chronicle?.Phase} q{w.Chronicle?.QuietDays} {w.Chronicle?.Strategy?.Accepted} " +
                    $"| {battles} | {mandates} | mobilized {called}/{assigned}/{sent}/{arrived}");
            }
            if (active > 0) contact++;
            peak = Math.Max(peak, fighting);
            deployed = Math.Max(deployed, present);
            fronts = Math.Max(fronts, active);
            personDays += fighting;
            foreach (var f in world.Security!.Defense)
            {
                if (f.Sustainment is not { Capacity: { } c } b) continue;
                if (c.Engaged > c.Deployed || !double.IsFinite(c.Magazine.Total) ||
                    Math.Abs(c.Magazine.Total - b.Stock.Shells) > .001 || c.Magazine is { Tank: < 0 } or { Tube: < 0 } or { Rocket: < 0 }) breaches++;
                if (f.CountryId == t.A || f.CountryId == t.B) ammunition += c.Expended.Total;
            }
        }
        var war = War();
        var h = war.Chronicle;
        var members = h?.Strategy?.Members ?? [];
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            t.Name,
            t.Year,
            scenario.EventSeed,
            days,
            countries = world.Countries.Length,
            contact,
            peak,
            deployed,
            fronts,
            personDays,
            targetDays,
            mobilizedPeak,
            assignedPeak,
            reserveDeployedPeak,
            reserveArrivedPeak,
            firstArrival,
            reserveBreaches,
            regions = string.Join(",", seen),
            breaches,
            ammunition = Math.Round(ammunition, 1),
            military = h?.ServiceDeaths ?? 0,
            civilian = h?.CivilDeaths ?? 0,
            wounded = members.Length > 0 ? members.Sum(m => m.Wounded) : h?.FrontMonths?.Sum(m => m.Wounded),
            ships = members.Sum(m => m.ShipsSunk),
            aircraft = members.Sum(m => m.AircraftLost),
            peace = war.PeaceOn,
            seaDays = h?.SeaContactDays ?? 0,
            participants = string.Join(",", WarProduction.Participants(war).Order())
        }));
    }
}
