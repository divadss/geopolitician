using System.Collections.Immutable;
using System.Diagnostics.Metrics;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Only the initial declarations and objectives are interventions. Keep the
// ordinary daily world step running even after the last settlement.
internal static class WarSeries
{
    internal sealed record Case(string Name, string Actor, string Enemy, int Days, string[]? Attack = null, string[]? Defence = null);
    private static readonly Case[] Cases =
    [
        new("micro", "ITA", "VAT", 30), new("remote", "FJI", "CZE", 365),
        new("border", "IND", "PAK", 365), new("ukraine", "RUS", "UKR", 730),
        new("strait", "CHN", "TWN", 365), new("islands", "ARG", "GBR", 365),
        new("alliance", "RUS", "POL", 365), new("pacific", "RUS", "USA", 730, ["CHN"]),
        new("world", "RUS", "USA", 730, ["CHN", "PRK", "IND", "BRA", "IRN", "MEX", "EGY", "ZAF"],
            ["POL", "KOR", "JPN", "AUS", "ARG"]), new("global", "*", "USA", 730),
        new("outward", "USA", "*", 730), new("coalition", "RUS", "USA", 365),
        new("korea", "PRK", "KOR", 365), new("gulf", "IRN", "IRQ", 365),
        new("central", "CZE", "SVK", 365), new("indochina", "CHN", "VNM", 365),
        new("limited", "IND", "PAK", 365), new("general", "IND", "PAK", 365), new("horn", "ETH", "ERI", 365),
        new("iraq", "USA", "IRQ", 365), new("afghan", "USA", "AFG", 365),
        new("israel", "ISR", "IRN", 365),
        new("kurils", "JPN", "RUS", 365)
    ];

    internal static int Seed(string[] args)
    {
        if (args.Length != 6 || !int.TryParse(args[3], out var seed) || !int.TryParse(args[4], out var days) ||
            days < 0 || (args[2] != "control" && !Cases.Any(x => x.Name == args[2])))
        {
            Console.Error.WriteLine("seed-war <world.json> <control|case> <seed> <days> <new.db>");
            return 2;
        }
        var database = Path.GetFullPath(args[5]);
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        if (args[2] != "control") state = Declare(scenario, engine, state, Cases.Single(x => x.Name == args[2]), []);
        for (var i = 0; i < days; i++) state = engine.Advance(state, true);
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        // Reserve a new file atomically. Never replace a live or archived world.
        using (File.Open(database, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        using var store = new SqliteRunStore(database);
        var run = new RunState(Guid.NewGuid(), Guid.NewGuid(), scenario.Id, true, state, 1, true, 0, scenario.SaveGeneration);
        store.Commit(run, [run], []);
        Console.WriteLine($"{args[2]} {state.Date:yyyy-MM-dd} active wars {state.Security?.Disputes.Count(w => w.WarSince != null && w.PeaceOn == null)}");
        return 0;
    }

    internal static int Profile(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[3], out var seed) ||
            !int.TryParse(args[4], out var days) || days < 1 ||
            (args[2] != "control" && !Cases.Any(x => x.Name == args[2])))
        {
            Console.Error.WriteLine("profile-war <world.json> <control|" + string.Join('|', Cases.Select(x => x.Name)) + "> <seed> <days>");
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var ids = new HashSet<string>();
        if (args[2] != "control") state = Declare(scenario, engine, state, Cases.Single(x => x.Name == args[2]), ids);
        SimulationProfile.Run(engine, days, state, scenario, args[2] == "coalition" ? ids.Single() : null);
        return 0;
    }

    internal static int Run(string[] args)
    {
        var horizon = 0;
        if (args.Length is not (4 or 5) || args.Length == 5 &&
            (!int.TryParse(args[4], out horizon) || horizon is < 1 or > 3650) || !int.TryParse(args[3], out var seed) ||
            Cases.FirstOrDefault(x => x.Name == args[2]) is not { } c)
        {
            Console.Error.WriteLine("war-series <world.json> <" + string.Join('|', Cases.Select(x => x.Name)) + "> <seed> [days]");
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (scenario.Id != "world-2000" || !scenario.GlobalCalibration || scenario.Countries.Length != 198)
            throw new InvalidDataException("Expected full World 2000");
        var engine = new WorldEngine(scenario, NumericBatch.Automatic, CalibrationParameters.Default);
        if (args.Length == 5) c = c with { Days = horizon };
        var ids = new HashSet<string>();
        var world = engine.Create();
        world = Declare(scenario, engine, world, c, ids);
        var owners = ArmyFormations.RegionOwners(scenario);
        bool Defender(string id) => c.Enemy == "*" ? id != c.Actor : id == c.Enemy;
        var times = new Dictionary<string, double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == "worldsim.military.phase") l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((_, ms, tags, _) =>
        {
            var key = (string)tags[0].Value!;
            times[key] = times.GetValueOrDefault(key) + ms;
        });
        listener.Start();
        var prior = new Dictionary<string, int>();
        var units = new Dictionary<string, List<ArmyFormation>>();
        var quiet = new Dictionary<string, int>();
        var inTransit = new Dictionary<string, AmmunitionLoad>(StringComparer.Ordinal);
        for (var day = 0; day <= c.Days; day++)
        {
            if (day > 0) world = engine.Advance(world, true);
            var s = world.Security!;
            var wars = s.Disputes.Where(w => ids.Contains(w.Id)).ToArray();
            if (wars.Length != ids.Count) throw new InvalidDataException("Missing war history");
            var participants = wars.SelectMany(WarProduction.Participants).ToHashSet();
            var active = wars.Where(w => w.PeaceOn == null).ToArray();
            var fights = wars.SelectMany(w => w.Battles).Where(b => b.Line is { } l && l.On == world.Date && !l.Unopposed &&
                l.Left.Engaged > 0 && l.Right.Engaged > 0 && l.Sectors.Any(x => x.Hours > 0)).ToArray();
            var battles = wars.SelectMany(w => w.Battles).Select(b => b.Id).ToHashSet();
            var campaigns = wars.Select(w => w.Campaign).OfType<OverseasCampaign>().DistinctBy(x => x.Id).ToArray();
            var blocks = new Dictionary<string, int>();
            var flags = new List<string>();
            AuditReserves(scenario.Security!, s, world.Date, flags, inTransit);
            var drops = new List<string>();
            var transitions = new Dictionary<string, Dictionary<string, int>>();
            var arrived = new List<string>();
            long present = 0, personnel = 0, assigned = 0, reserves = 0;
            foreach (var f in s.Defense.Where(f => participants.Contains(f.CountryId)))
            {
                var id = f.CountryId;
                if (!f.Depots.IsDefaultOrEmpty)
                {
                    if (f.Depots.Any(d => d.Rounds.Any(n => n < 0) || d.Rounds.Sum() > d.Capacity))
                        flags.Add("depotCapacity/" + id);
                    if (f.Conventional is { } arsenal)
                        foreach (var bin in arsenal.Stocks)
                            if (f.Depots.Sum(d => (long)d.Rounds[(int)bin.Kind]) > bin.Quantity)
                                flags.Add("forwardStock/" + id + "/" + bin.Kind);
                }
                personnel += f.ActivePersonnel ?? 0;
                var roster = f.Composition?.Formations ?? [];
                var trained = f.ReserveCohorts?.Sum(r => r.Assigned) ?? 0;
                if (f.MobilizedPersonnel != (f.ReserveCohorts?.Sum(r => r.Personnel) ?? 0) ||
                    trained != roster.Where(MilitaryAccounting.Reservist).Sum(g => g.Personnel) ||
                    trained > f.MobilizedPersonnel || roster.Any(g => g.Personnel < 0)) flags.Add("personnel/" + id);
                if (f.Stores is { } stock && (stock.Closing < 0 || !double.IsFinite(stock.Closing) ||
                    stock.Availability is < 0 or > 1)) flags.Add("stock/" + id);
                if (f.SupportWork?.Any(l => l.Missing < 0 || l.Repairs < 0 || l.Breakdowns < 0) == true)
                    flags.Add("workshop/" + id);
                var assignedUnits = new List<ArmyFormation>();
                var deployed = 0;
                foreach (var g in roster)
                {
                    if (g.Branch != MilitaryBranch.Land || g.Mission is not { } m || m.Lift?.Returning == true ||
                        !(battles.Contains(m.Lift?.LandingBattle ?? m.BattleId) || battles.Contains(m.BattleId) ||
                          campaigns.Any(x => x.Owns(m.BattleId)))) continue;
                    assignedUnits.Add(g);
                    deployed += g.Personnel;
                    if (Defender(id) || OverseasCalendar.DefendedRegion(g) is not { } region ||
                        !owners.TryGetValue(region, out var host) || !Defender(host) ||
                        !wars.Any(w => w.Opposes(id, host))) continue;
                    present += g.Personnel;
                    if (MilitaryAccounting.Reservist(g)) reserves += g.Personnel;
                    if (!arrived.Contains(id)) arrived.Add(id);
                }
                assigned += deployed;
                if (prior.GetValueOrDefault(id) is >= 5000 and var previous && deployed < previous * .4 &&
                    active.Any(w => w.Involves(id)))
                {
                    drops.Add($"{id}/{previous}/{deployed}");
                    var now = roster.ToDictionary(g => g.Id);
                    var stillAssigned = assignedUnits.Select(g => g.Id).ToHashSet();
                    string Status(ArmyFormation g)
                    {
                        if (!now.TryGetValue(g.Id, out var current)) return "Merged or removed";
                        if (current.Mission?.Lift?.Returning == true || current.Movement?.Purpose == MarchPurpose.Return)
                            return "Returning";
                        if (current.Mission != null) return "Changed theatre";
                        if (current.RegionId == current.Home) return "At home";
                        return current.RestUntil >= world.Date ? "Resting" : "Off mission";
                    }
                    // Report yesterday's strength by today's disposition.
                    // A formation may split or merge, so these are not casualties.
                    transitions[id] = units[id].Where(g => !stillAssigned.Contains(g.Id))
                        .GroupBy(Status).ToDictionary(g => g.Key, g => g.Sum(x => x.Personnel));
                }
                units[id] = assignedUnits;
                prior[id] = deployed;
                foreach (var t in f.Deployment?.Theatres ?? [])
                    if (t.Constraint is { } reason) blocks[reason] = blocks.GetValueOrDefault(reason) + 1;
            }
            foreach (var b in fights)
                foreach (var side in new[] { b.Line!.Left, b.Line.Right })
                    if (side.Report is { } r && (r.Lots.Any(l => l.Ready < 0 || l.Transit < 0 || l.Reserve < 0) ||
                        r.Ammunition.Any(a => a.Balance < 0 || !double.IsFinite(a.Balance)))) flags.Add("inventory/" + b.Id);
            foreach (var w in wars)
            {
                if (w.Chronicle is { Strategy: { } council } h && h.ServiceDeaths != council.Members.Sum(m => (long)m.Killed))
                    flags.Add("deaths/" + w.Id);
                quiet[w.Id] = w.PeaceOn == null && w.Chronicle?.Operation?.Phase == "Talks" ?
                    quiet.GetValueOrDefault(w.Id) + 1 : 0;
            }
            var outcomes = NuclearOutcome.On(s, world.Date).ToArray();
            var depots = s.DepotReports?.Where(r => r.On == world.Date).ToArray() ?? [];
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                c.Name,
                seed,
                day,
                world.Date,
                open = active.Length,
                idle = active.Count(w => w.Chronicle?.FirstContact == null),
                phases = active.GroupBy(w => w.Chronicle?.Operation?.Phase ?? w.Chronicle?.Phase ?? "Opening")
                    .ToDictionary(g => g.Key, g => g.Count()),
                stalled = quiet.Count(kv => kv.Value >= 90),
                participants = participants.Count,
                fronts = fights.Length,
                assigned,
                personnel,
                present,
                reserves,
                arrived,
                pending = day % 30 == 0 || day == c.Days ? active.Where(w => w.Chronicle?.FirstContact == null &&
                    w.Chronicle?.Operation?.IdleDays >= 90).Select(w => new
                    {
                        w.Id,
                        w.Initiator,
                        w.Chronicle!.Operation!.Phase,
                        w.Chronicle.Operation.IdleDays,
                        w.Chronicle.Operation.SettlementBarrier,
                        w.Chronicle.Operation.Obstacle,
                        w.Chronicle.Strategy?.Accepted,
                        w.Chronicle.Strategy?.FrozenSince
                    }).ToArray() : null,
                divided = fights.Count(b => b.Line!.DividedDays >= 30),
                disrupted = fights.Count(b => b.Line!.Left.Intelligence?.Blackout == true || b.Line!.Right.Intelligence?.Blackout == true),
                congested = fights.Count(b => Math.Max(b.Line!.Left.Congestion, b.Line!.Right.Congestion) > .65),
                contact = wars.Count(w => w.Chronicle?.LastContact == world.Date),
                blocks,
                drops,
                transitions,
                flags,
                killed = wars.Sum(w => w.Chronicle?.ServiceDeaths ?? 0),
                civil = wars.Sum(w => w.Chronicle?.CivilDeaths ?? 0),
                defenderDeaths = wars.Sum(w => w.Chronicle?.Strategy?.Members.FirstOrDefault(m =>
                    m.Country == (c.Enemy != "*" ? c.Enemy : w.SideA == c.Actor ? w.SideB : w.SideA))?.Killed ?? 0),
                occupied = ArmyFormations.Controllers(s).Where(kv => owners.TryGetValue(kv.Key, out var host) &&
                    Defender(host) && kv.Value != host).ToDictionary(),
                nuclear = outcomes.Count(x => x.Confirmed),
                nuclearStopped = outcomes.Count(x => !x.Confirmed),
                nuclearPartial = outcomes.Count(x => x.Confirmed && x.Stopped > 0),
                nuclearBreaches = outcomes.Count(x => x.Breach),
                ammunitionLost = s.Defense.Sum(f => f.Sustainment?.LostToday.Tons ?? 0),
                ammunitionEvacuated = depots.Sum(r => r.Stage is null or "Evacuation" ? r.Evacuated.Tons : 0),
                ammunitionDispatched = depots.Sum(r => r.Stage == "Supply" ? r.Evacuated.Tons : 0),
                ammunitionDelivered = depots.Sum(r => r.Stage is "Delivered" or "Supplied" or "Returned" ? r.Evacuated.Tons : 0),
                ammunitionInTransit = s.Defense.Sum(f => f.DeploymentSupply?.Transfers?.Sum(t => t.Rounds.Tons) ?? 0),
                ammunitionPending = s.Salvage?.Sum(x => x.Pending.Tons) ?? 0,
                ammunitionRecovered = depots.Sum(r => r.Recovered.Tons),
                ammunitionExpired = depots.Sum(r => r.Stage == "Expired" ? r.Destroyed.Tons : 0),
                ammunitionCaptured = depots.Sum(r => r.Captured.Tons),
                ammunitionDestroyedAtDepot = depots.Sum(r => r.Stage == "Expired" ? 0 : r.Destroyed.Tons),
                ammunitionAbandoned = depots.Sum(r => r.Abandoned.Tons),
                warheadsEvacuated = depots.Sum(r => r.Stage is null or "Evacuation" ? r.Moved : 0),
                warheadsInTransit = s.NuclearAffairs?.Countries.Values.Sum(c => c.Doctrine?.InTransit ?? 0) ?? 0,
                warheadsReturnDispatched = s.NuclearAffairs?.Countries.Values.Sum(c =>
                    c.Doctrine?.Inventory?.Transfers?.Sum(t => t.Supervised && t.Departed == world.Date ? t.Count : 0) ?? 0) ?? 0,
                warheadsDiverted = depots.Sum(r => r.Stage == "Diverted" ? r.Moved : 0),
                warheadsReceived = depots.Sum(r => r.Stage is "Returned" or "Delivered" ? r.Moved : 0),
                warheadsDisabled = depots.Sum(r => r.Disabled),
                warheadsBlockedAtDepot = depots.Sum(r => r.Blocked),
                times = day == c.Days ? times : null
            }));
        }
        return 0;
    }

    private static void AuditReserves(SecurityDefinition rules, SecurityState state, DateOnly day, List<string> flags,
        Dictionary<string, AmmunitionLoad> inTransit)
    {
        static bool Valid(AmmunitionLoad x) => double.IsFinite(x.Tons) && x is
        { SmallArms: >= -1e-8, Tank: >= -1e-8, Tube: >= -1e-8, Rocket: >= -1e-8, Aviation: >= -1e-8 };
        static bool Classified(FieldCargo x) => Valid(x.Rounds) && Math.Abs(x.Ammunition - x.Rounds.Tons) <= 1e-6;
        var lost = new Dictionary<string, AmmunitionLoad>();
        foreach (var record in StrategicIncidentCalendar.On(state.StrategicHistory, day))
            if (record.Mission is { Hits: > 0, Supplies.Rounds.Tons: > 0 } strike)
            {
                var owner = strike.Contact.Enemy;
                lost[owner] = lost.GetValueOrDefault(owner).Add(strike.Supplies.Rounds);
            }
        foreach (var report in state.DepotReports ?? [])
        {
            if (report.On != day) continue;
            if (!Valid(report.Evacuated) || !Valid(report.Destroyed) || !Valid(report.Captured) || !Valid(report.Abandoned) ||
                !Valid(report.Pending) || !Valid(report.Recovered))
                flags.Add("ammunition-report/" + report.EventId);
            var taken = report.Destroyed.Add(report.Pending).Add(report.Abandoned);
            if (report.Stage == null) taken = taken.Add(report.Captured);
            if (taken.Tons > 0) lost[report.Owner] = lost.GetValueOrDefault(report.Owner).Add(taken);
            if (report.Evacuated.Tons <= 0) continue;
            var balance = inTransit.GetValueOrDefault(report.Owner);
            if (report.Stage is "Supply" or "Evacuation") balance = balance.Add(report.Evacuated);
            if (report.Stage is "Delivered" or "Supplied" or "Returned")
                balance = balance.Add(report.Evacuated.Scale(-1));
            inTransit[report.Owner] = balance;
        }
        foreach (var force in state.Defense)
        {
            var id = force.CountryId;
            if (state.NuclearAffairs?.Countries.GetValueOrDefault(id)?.Doctrine is { } policy &&
                (policy.Reserve < 0 || policy.Sealed < 0 || policy.Sealed > policy.Reserve ||
                    !double.IsFinite(policy.Credibility) || policy.Credibility is < 0 or > 1 ||
                    policy.Inventory?.Balances(policy) != true))
                flags.Add("reserve/" + id);
            var cargo = default(AmmunitionLoad);
            foreach (var transfer in force.DeploymentSupply?.Transfers ?? [])
            {
                cargo = cargo.Add(transfer.Rounds);
                if (!Valid(transfer.Rounds) || transfer.Rounds.Tons <= 0 || transfer.DurationDays < 1 ||
                    transfer.RemainingDays < (transfer.Status == "Waiting" ? 0 : 1) || transfer.RemainingDays > transfer.DurationDays ||
                    transfer.Departed > transfer.Updated || transfer.Updated > day)
                    flags.Add("ammunition-transfer/" + transfer.Id);
            }
            inTransit.Remove(id, out var expected);
            if (expected.Minus(cargo).Tons + cargo.Minus(expected).Tons > 1e-6) flags.Add("freight-balance/" + id);
            if (cargo.Tons > 0) inTransit[id] = cargo;
            if (force.Sustainment is not { } book) continue;
            var plan = CampaignCapacityModel.Requirements(rules.EquipmentEstimates?.GetValueOrDefault(id));
            var stock = AmmunitionLedger.National(book, plan);
            var held = AmmunitionLedger.Reserved(force.DeploymentSupply);
            if (!Valid(stock) || !Valid(held) || held.Minus(stock).Tons > 1e-6 ||
                !Valid(book.LostToday) || !Valid(book.TotalLost)) flags.Add("ammunition/" + id);
            if (force.DeploymentSupply is { } supply && supply.IssuedOn == day)
            {
                var issued = default(AmmunitionLoad);
                foreach (var row in supply.Regions)
                {
                    if (row.Warehouse is not { } depot) continue;
                    if (!Classified(depot.Stock) || !Classified(depot.Used) ||
                        depot.OnRoute.Any(shipment => !Classified(shipment.Cargo)) ||
                        depot.Used.Rounds.Minus(depot.Demand.Rounds).Tons > 1e-6)
                        flags.Add("ammunition-cargo/" + id + "/" + row.RegionId);
                    issued = issued.Add(depot.Used.Rounds);
                }
                var expended = AmmunitionLedger.Load(book.Used, book.Capacity?.Expended ?? default);
                if (!Valid(expended) || issued.Minus(expended).Tons > 1e-6)
                    flags.Add("ammunition-issue/" + id);
            }
            lost.Remove(id, out var reports);
            if (reports.Minus(book.LostToday).Tons + book.LostToday.Minus(reports).Tons > 1e-6)
                flags.Add("ammunition-loss/" + id);
        }
        foreach (var id in lost.Keys) flags.Add("ammunition-unaccounted/" + id);
    }

    internal static WorldState WorldConflict(Scenario scenario, WorldEngine engine, WorldState world) =>
        Declare(scenario, engine, world, Cases.Single(x => x.Name == "world"), []);

    private static WorldState Declare(Scenario scenario, WorldEngine engine, WorldState world, Case c, HashSet<string> ids)
    {
        // A single large conflict exercises joint planning and intelligence
        // sharing differently from the separate declarations in "global".
        if (c.Name == "coalition")
        {
            var partners = scenario.Countries.Select(x => x.Id).Where(id => id != c.Actor && id != c.Enemy)
                .Order(StringComparer.Ordinal).ToArray();
            c = c with
            {
                Attack = [.. partners.Where((_, i) => i % 2 == 0)],
                Defence = [.. partners.Where((_, i) => i % 2 != 0)]
            };
        }
        var network = scenario.Security!.FormationNetwork!;
        var routes = new FormationRoutes(scenario, network);
        var coast = network.LandingRegions().ToHashSet();
        var owners = ArmyFormations.RegionOwners(scenario);
        var excluded = 0;
        foreach (var actor in scenario.Countries.Where(x => c.Actor == "*" || x.Id == c.Actor).OrderBy(x => x.Id, StringComparer.Ordinal))
        foreach (var opponent in scenario.Countries.Where(x => x.Id != actor.Id && (c.Enemy == "*" || x.Id == c.Enemy))
            .OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            var enemy = opponent.Id;
            // An inherited war already has a front and may not have a recorded initiator.
            // Keep its opening ledger intact instead of asking for a second declaration.
            if (WorldEngine.Pair(scenario, world.Security!, actor.Id, enemy) is { WarSince: not null, PeaceOn: null } existing)
            {
                if (!ids.Add(existing.Id)) throw new InvalidDataException(existing.Id);
                continue;
            }
            // The reverse stress test can only recruit governments with authority
            // over their external defence. Never override a protectorate's mandate.
            if (c.Actor == "*" && CampaignAims.Restricted(world.Countries.Single(x => x.Id == actor.Id), enemy))
            {
                excluded++;
                continue;
            }
            var regions = opponent.Regions.Select(r => r.Id).ToHashSet();
            world = engine.Declare(world, actor.Id, enemy, null);
            var original = WorldEngine.Pair(scenario, world.Security!, actor.Id, enemy)
                ?? throw new InvalidDataException($"No declaration from {actor.Id} against {enemy}");
            if (original.Initiator != actor.Id || original.WarSince == null || !ids.Add(original.Id))
                throw new InvalidDataException(actor.Id);
            var w = original;
            if (c.Attack != null)
            {
                var joint = c.Attack.Select(id => new WarPartner(id, actor.Id, actor.Id, world.Date, "Diplomatic agreement", true))
                    .Concat((c.Defence ?? []).Select(id => new WarPartner(id, enemy, enemy, world.Date, "Diplomatic agreement", true)));
                w = w with { Partners = [.. joint.Concat(w.Partners ?? []).DistinctBy(m => m.CountryId)] };
            }
            if (c.Name == "limited")
            {
                var policy = w.Chronicle!.Strategy!;
                w = w with { Chronicle = w.Chronicle with { Strategy = policy with
                {
                    Character = WarCharacter.Border, Scale = "Limited war",
                    Members = [.. policy.Members.Select(m => m.Country == actor.Id ?
                        m with { Primary = new("Limited action", null, 36, 0) } : m)]
                } } };
            }
            var individual = c.Name is "global" or "outward";
            if (individual || c.Name is "general" or "islands")
            {
                var origin = actor.Regions.MaxBy(r => r.Population)!.Id;
                var adjacent = network.Links.Where(l => !l.FleetOnly && !l.SeaCrossing)
                    .Select(l => owners.GetValueOrDefault(l.From) == actor.Id ? l.To :
                        owners.GetValueOrDefault(l.To) == actor.Id ? l.From : "").Where(regions.Contains).ToHashSet();
                var goal = c.Name == "islands" ? "FLK" : regions
                    .OrderByDescending(r => adjacent.Count > 0 ? adjacent.Contains(r) : coast.Contains(r))
                    .ThenBy(r => routes.Distance(origin, r)).ThenBy(r => r, StringComparer.Ordinal).First();
                if (!regions.Contains(goal)) throw new InvalidDataException(goal);
                var strategy = w.Chronicle!.Strategy!;
                var members = strategy.Members.Where(m => !individual || m.Country == actor.Id || m.Country == enemy);
                w = w with
                {
                    Partners = individual ? null : w.Partners,
                    Chronicle = w.Chronicle with
                    {
                        Strategy = strategy with
                        {
                            Character = strategy.Character | WarCharacter.Territorial |
                                (c.Name == "general" ? WarCharacter.Total : WarCharacter.None),
                            Members = [.. members.Select(m => m.Country == actor.Id ? m with { Primary = new("Territorial control", goal, 75, 0)
                                { Targets = c.Name == "general" ? [.. regions.Order(StringComparer.Ordinal)] : null } } : m)]
                        }
                    }
                };
            }
            var security = world.Security! with { Disputes = world.Security!.Disputes.Replace(original, w) };
            world = world with { Security = c.Attack != null ? IntelligenceCalendar.OnDeclaration(security, world.Date) : security };
        }
        if (ids.Count == 0 || ids.Count + excluded != (c.Actor == "*" || c.Enemy == "*" ? scenario.Countries.Length - 1 : 1)) throw new InvalidDataException("Missing declaration");
        return world;
    }
}
