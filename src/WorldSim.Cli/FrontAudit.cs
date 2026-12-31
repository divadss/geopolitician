using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Controlled changes are confined to this process. No commands are exposed by the game server.
internal static class FrontAudit
{
    private static readonly (string A, string B)[] Cases =
    [
        ("RUS", "UKR"), ("IND", "PAK"), ("IRN", "IRQ"), ("ETH", "ERI"), ("FIN", "RUS"),
        ("CHN", "TWN"), ("USA", "IRQ"), ("ARG", "GBR"), ("FJI", "TON"),
        ("USA", "AFG"), ("ISR", "LBN"), ("COD", "UGA"), ("SDN", "SDN"), ("SRB", "KOS"), ("RUS", "USA")
    ];

    private static readonly (string A, string B)[] Microstates =
    [
        ("ITA", "VAT"), ("ITA", "SMR"), ("FRA", "MCO"), ("ESP", "AND"), ("AUT", "LIE")
    ];

    internal static int Run(string[] args)
    {
        if (args is [_, "--historical", var inputPath]) return HistoricalCampaigns.Run(inputPath);
        if (args is [_, "--exposure"]) return HistoricalExposure.Run();
        var airYear = 2000;
        var terrain = args is [_, _, _, _, "--losses", _, _, "--terrain", "open" or "broken"] ? args[8] : null;
        var losses = args.Length is 7 or 9 && args[4] == "--losses";
        if (losses && args.Length == 9 && terrain == null && (args[7] != "--air-year" ||
            !int.TryParse(args[8], CultureInfo.InvariantCulture, out airYear) || airYear is < 2000 or > 2100)) return 2;
        if ((!losses && args.Length != 4 && (args.Length != 5 || args[4] is not ("--trace" or "--multi" or "--micro" or "--joint" or "--strategy"))) || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var days) ||
            days is < 1 or > 3650 || !int.TryParse(args[3], CultureInfo.InvariantCulture, out var seed))
        {
            Console.Error.WriteLine("front-audit <world-2000.json> <days> <seed> [--trace|--multi|--micro|--joint|--strategy|--losses AAA BBB [--air-year YYYY|--terrain open|broken]]");
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (scenario.Id != "world-2000") return 2;
        var geography = new RegionalOperations(scenario);
        var joint = args.Length == 5 && args[4] == "--joint" || losses && args[5] == "RUS" && args[6] == "USA";
        if (losses && (args[5] == args[6] || !scenario.Countries.Any(c => c.Id == args[5]) ||
            !scenario.Countries.Any(c => c.Id == args[6]))) return 2;
        var micro = args.Length == 5 && args[4] == "--micro";
        var strategy = args.Length == 5 && args[4] == "--strategy";
        (string A, string B)[] calibration = [("ITA", "VAT"), ("THA", "KHM"), ("CHN", "PHL"), ("IRN", "IRQ"), ("IND", "PAK")];
        var selected = losses ? [(args[5], args[6])] : strategy ? calibration : micro ? Microstates : Cases;
        foreach (var (a, b) in selected)
        {
            if (joint && (a, b) != ("RUS", "USA")) continue;
            var multiple = args.Length == 5 && args[4] == "--multi";
            if (multiple && (a, b) is not (("RUS", "UKR") or ("IND", "PAK"))) continue;
            var engine = new WorldEngine(scenario, useSimd: false,
                CalibrationParameters.Default with { AirTechnologyYearOffset = airYear - scenario.Start.Year, TerrainTrial = terrain });
            var world = engine.Create();
            if (a == b)
            {
                var old = world.Security!.Disputes.Single(d => d.SideA == a && d.DomesticOpposition != null);
                var site = scenario.Security!.Disputes.Single(d => d.Id == old.Id).Fronts[0].RegionId;
                var opened = old with { WarSince = world.Date, Battles = [new(old.Id + "-" + site, site, a, world.Date, 0, 0, 0, 0, [0])] };
                world = world with { Security = world.Security with { Disputes = world.Security.Disputes.Replace(old, opened) } };
            }
            else if (!losses || WorldEngine.Pair(scenario, world.Security!, a, b)?.WarSince == null)
                world = engine.Declare(world, a, b, null);
            DisputeState War() => a == b ? world.Security!.Disputes.Single(d => d.SideA == a && d.DomesticOpposition != null) :
                WorldEngine.Pair(scenario, world.Security!, a, b)!;
            var id = War().Id;
            var material = new MaterialAudit();
            int peakFronts = 0, simultaneousDays = 0;
            var frontDays = new List<object>();
            var rejected = new SortedDictionary<string, int>();
            int peakActive = 0, peakInactive = 0, simultaneousActive = 0, peakOpposedRegions = 0, multiRegionDays = 0;
            int peakLandings = 0, parallelLandingDays = 0, peakSea = 0;
            double peakKm = 0;
            int lowIntensity = 0, offensiveDays = 0, peakDaily = 0, landDays = 0;
            var monthlyForces = new List<object>();
            var deployment = new List<object>();
            var peakTheatre = new SortedDictionary<string, int>();
            var peakGround = new SortedDictionary<string, int>();
            var peakReserve = new SortedDictionary<string, int>();
            var peakBeach = new SortedDictionary<string, int>();
            var firstBeach = new SortedDictionary<string, int>();
            long reinforcements = 0, reinforcementColumns = 0;
            long personDays = 0, opposedPersonDays = 0;
            int expiredWithoutMandate = 0;
            int opposedDays = 0, streak = 0, longestContact = 0, episodes = 0;
            DateOnly? lastGroundContact = null;
            var interruptions = new SortedDictionary<string, int>();
            DateOnly? firstMarch = null, firstAirlift = null, firstSealift = null;
            int peakOpenShore = 0, peakAwaitingUnload = 0;
            double shoreTons = 0, peakDailyShoreTons = 0, peakShoreQueueTons = 0;
            int shoreDeliveryDays = 0, shoreQueueDays = 0, shoreBlockedDays = 0;
            var piers = new SortedSet<string>(StringComparer.Ordinal);
            var portObjectives = new SortedSet<string>(StringComparer.Ordinal);
            int peakAirlift = 0, peakSealift = 0, peakViaHub = 0, peakViaAlly = 0;
            var hostByRegion = ArmyFormations.RegionOwners(scenario);
            var terminalHosts = (scenario.CivilTransport?.Terminals ?? []).ToDictionary(t => t.Id, t => hostByRegion[t.RegionId]);
            long airReinforcements = 0, seaReinforcements = 0;
            int reviews = 0, peakOrders = 0, withdrawals = 0;
            long waitingForEquipment = 0, queuedPersonnelDays = 0;
            if (multiple)
            {
                var old = War();
                var owners = ArmyFormations.RegionOwners(scenario);
                var targets = scenario.Security!.FormationNetwork!.Links.Where(l => !l.SeaCrossing && !l.FleetOnly)
                    .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
                    .Where(x => owners[x.Item1] == a && owners[x.Item2] == b)
                    .Select(x => x.Item2).Distinct().Order(StringComparer.Ordinal)
                    .Where(r => !old.Battles.Any(t => t.RegionId == r)).Take(3);
                var extra = targets.Select(r => new BattleState(id + "-audit-" + r, r, b, world.Date, 0, 0, 0, 0, [0]) { Dynamic = true });
                var opened = old with { Battles = old.Battles.AddRange(extra) };
                world = world with { Security = world.Security! with { Disputes = world.Security.Disputes.Replace(old, opened) } };
            }
            var phases = new SortedDictionary<string, int>();
            int contacts = 0, peak = 0, isolated = 0, pocketDays = 0, longestPocket = 0, contactsWithoutOpposition = 0, quiet = 0;
            int blockedDays = 0, congestedDays = 0, restoreDays = 0;
            double peakCongestion = 0;
            double delivery = 0, maxAdvance = 0, peakDamage = 0;
            DateOnly? first = null;
            DateOnly? occupation = null, withdrawal = null, restored = null, consultations = null;
            var operationalEvents = new SortedDictionary<string, int>();
            var lowStockDays = new SortedDictionary<string, int>();
            int peakAssigned = 0, peakDefenders = 0;
            for (int i = 0; i < days && (losses ? War().PeaceOn == null || War().PeaceOn!.Value.DayNumber + 7 > world.Date.DayNumber :
                micro || joint || War().PeaceOn == null); i++)
            {
                if (a == "RUS" && b == "USA" && i == (joint ? 0 : 30))
                {
                    var war = War();
                    if ((war.Partners ?? []).All(p => p.CountryId != "CHN"))
                    {
                        var changed = war with
                        {
                            Partners = (war.Partners ?? []).Add(new("CHN", "RUS", "RUS", world.Date,
                                joint ? "Diplomatic agreement" : "Controlled coalition entry", joint)),
                            Refusals = war.Refusals?.Where(p => p.CountryId != "CHN").ToImmutableArray()
                        };
                        var security = world.Security! with { Disputes = world.Security.Disputes.Replace(war, changed) };
                        world = world with { Security = joint ? IntelligenceCalendar.OnDeclaration(security, world.Date) : security };
                    }
                }
                var previousSecurity = world.Security!;
                world = engine.Advance(world, true);
                if (micro)
                {
                    var zone = world.Security!.Occupations?.FirstOrDefault(o => o.DisputeId == id);
                    occupation ??= zone?.Since;
                    withdrawal ??= zone?.WithdrawalOn;
                    if (occupation != null && zone == null) restored ??= world.Date;
                    consultations ??= world.Organizations?.Actions.FirstOrDefault(x =>
                        x.Country == a && x.Partner == b && x.Decision == "Emergency consultations")?.On;
                    var deployed = world.Security.Defense.First(f => f.CountryId == a).Composition?.Formations ?? [];
                    peakAssigned = Math.Max(peakAssigned, deployed.Where(g => g.Mission is { } m &&
                        War().Battles.Any(x => x.Id == m.BattleId || x.Id == m.Lift?.LandingBattle)).Sum(g => g.Personnel));
                }
                if (losses)
                {
                    var war = War();
                    foreach (var e in world.Events.Where(e => e.Date == world.Date && e.Type is "arms_delivery" or
                        "nuclear_alert" or "peace_guarantee" or "unit_mutiny" or "border_incident" or "naval_patrol" or
                        "separate_armistice" or "war_withdrawal" && (war.Involves(e.CountryId) || e.CountryId == a ||
                        e.CountryId == b || e.PartnerCountryId == a || e.PartnerCountryId == b)))
                    {
                        var label = e.Type == "naval_patrol" ? e.Title + "/" + e.Explanation : e.Type;
                        operationalEvents[label] = operationalEvents.GetValueOrDefault(label) + 1;
                    }
                    foreach (var f in world.Security!.Defense.Where(f => f.Sustainment != null && war.Involves(f.CountryId)))
                    {
                        var w = f.Sustainment!;
                        if (Math.Min(w.PartsCoverage, Math.Min(w.RifleCoverage, Math.Min(w.ShellCoverage, Math.Min(w.AirCoverage, w.FuelCoverage)))) < .75)
                            lowStockDays[f.CountryId] = lowStockDays.GetValueOrDefault(f.CountryId) + 1;
                    }
                    double landedTons = 0, queuedTons = 0;
                    int air = 0, sea = 0, viaHub = 0, viaAlly = 0, unloaded = 0, waiting = 0;
                    if (war.Campaign?.Site is { } site)
                    {
                        if (site.Pier) piers.Add(site.Region);
                        if (war.Campaign.PortBattle != null && site.PortObjective != null) portObjectives.Add(site.PortObjective);
                    }
                    foreach (var force in world.Security!.Defense.Where(f => war.Involves(f.CountryId)))
                    {
                        foreach (var operation in war.Campaign?.Operations(force.CountryId) ?? [])
                            if (war.PeaceOn == null && operation.Site is { } coast && operation.Initiators.Contains(force.CountryId))
                            {
                                foreach (var region in force.DeploymentSupply?.Regions ?? [])
                                {
                                    if (region.Warehouse is not { } depot ||
                                        region.RegionId != coast.Region && region.RegionId != coast.PortObjective) continue;
                                    landedTons += depot.ShoreTons;
                                    queuedTons += depot.OnRoute.Where(p => p.Due <= world.Date && p.Shore == coast.Region)
                                        .Sum(p => p.Cargo.Tons);
                                }
                            }
                        if (force.Operations is { } plan && plan.Reviewed == world.Date)
                        {
                            var orders = plan.Orders.Where(o => war.Battles.Any(battle => battle.Id == o.Battle)).ToArray();
                            if (orders.Length > 0)
                            {
                                reviews++;
                                peakOrders = Math.Max(peakOrders, orders.Length);
                                withdrawals += orders.Count(o => o.Phase == "Withdraw");
                                if (plan.Reserve is < .25 or > .4 || plan.Orders.Count(o => o.Main) != 1 ||
                                    plan.Orders.Any(o => o.Share is < 0 or > 1) || plan.Orders.Sum(o => o.Share) > 1.0000001)
                                    throw new InvalidDataException(id + " operation plan");
                            }
                        }
                        var roster = force.Composition?.Formations ?? [];
                        if (war.PeaceOn == null)
                        {
                            var ground = 0;
                            var theatre = 0;
                            var beach = 0;
                            foreach (var g in roster)
                            {
                                if (g.Mission is not { } m || g.Movement != null || m.Lift is { Arrived: false }) continue;
                                var local = war.Battles.Any(t => t.Id == (m.Lift?.LandingBattle ?? m.BattleId) &&
                                    (t.ClosedOn == null || t.ClosedOn == world.Date));
                                if (!local && war.Campaign?.Owns(m.BattleId) != true) continue;
                                theatre += g.Personnel;
                                if (!local || g.Branch != MilitaryBranch.Land) continue;
                                ground += g.Personnel;
                                if (m.Lift?.Mode == "port") beach += g.Personnel;
                            }
                            var country = force.CountryId;
                            if (force.Deployment is { } budget &&
                                budget.Theatres.FirstOrDefault(t => t.War == ForcePlanning.Key(war)) is { } target)
                            {
                                if (target.Assigned != target.Front + target.Second + target.Reserve + target.Rear +
                                    target.Travelling + target.Waiting || target.Assigned < 0 ||
                                    budget.Theatres.Sum(t => t.Allocated) > budget.CommandLimit)
                                    throw new InvalidDataException(id + " force accounting");
                                if (country == a || country == b || war.Partners?.Any(m => m.CountryId == country && m.JointDeclaration) == true || target.Assigned > 0)
                                    deployment.Add(new
                                    {
                                        world.Date,
                                        country,
                                        force.ActivePersonnel,
                                        target.Scale,
                                        target.Requested,
                                        target.Allocated,
                                        target.Assigned,
                                        target.Waiting,
                                        target.Travelling,
                                        target.Front,
                                        target.Second,
                                        target.Reserve,
                                        target.Rear,
                                        target.Constraint,
                                        target.Interruption,
                                        target.Order,
                                        target.Blocks,
                                        target.LogisticsDays,
                                        target.Commands,
                                        budget.SharedMovement,
                                        additional = war.Campaign?.Commands?.Where(o => o.Country == country && o.Dispatch != null),
                                        force.Governance?.CanAuthorize,
                                        force.Governance?.Reason,
                                        operationPlan = war.Campaign?.Initiators.Contains(country) == true ?
                                            war.Campaign.TheatreFor(country) : null,
                                        target.WithoutFront,
                                        budget.MovementCapacity,
                                        budget.MovementUsed,
                                        unused = Math.Max(0, budget.MovementCapacity - budget.MovementUsed),
                                        theatre,
                                        ground,
                                        beach
                                    });
                            }
                            peakTheatre[country] = Math.Max(peakTheatre.GetValueOrDefault(country), theatre);
                            peakGround[country] = Math.Max(peakGround.GetValueOrDefault(country), ground);
                            if (beach > 0) firstBeach.TryAdd(country, beach);
                            peakBeach[country] = Math.Max(peakBeach.GetValueOrDefault(country), beach);
                            peakReserve[country] = Math.Max(peakReserve.GetValueOrDefault(country), force.MobilizedPersonnel);
                        }
                        if (world.Date.Day == 1 && war.PeaceOn == null &&
                            (force.CountryId == a || force.CountryId == b || war.Battles.Any(t =>
                                t.LocalParties?.SideA == force.CountryId || t.LocalParties?.SideB == force.CountryId)))
                        {
                            var land = roster.Where(g => g.Branch == MilitaryBranch.Land).ToArray();
                            monthlyForces.Add(new
                            {
                                world.Date,
                                force.CountryId,
                                force.ActivePersonnel,
                                force.MobilizedPersonnel,
                                character = war.Chronicle?.Strategy?.Character.ToString(),
                                mandate = war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == force.CountryId),
                                force.LastCallups,
                                force.LastReleases,
                                force.Governance?.CanAuthorize,
                                trained = (force.ReserveCohorts ?? []).Sum(c => c.Assigned),
                                unposted = force.Composition?.UnassignedPersonnel,
                                land = land.Sum(g => g.Personnel),
                                home = land.Where(g => g.RegionId == g.Home && g.Mission == null && g.Movement == null)
                                    .Sum(g => g.Personnel),
                                orders = force.Operations?.Orders.Select(o => new { o.Region, o.Phase }).ToArray(),
                                fronts = war.Battles.Where(t => t.ClosedOn == null).Select(t => new
                                {
                                    t.RegionId,
                                    t.PauseReason,
                                    t.CeasefireUntil,
                                    arrived = land.Where(g => (g.Mission?.Lift?.LandingBattle ?? g.Mission?.BattleId) == t.Id &&
                                        g.Movement == null && g.Mission?.Lift is not { Arrived: false }).Sum(g => g.Personnel),
                                    marching = land.Where(g => g.Mission?.BattleId == t.Id && g.Movement != null).Sum(g => g.Personnel),
                                    supply = force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == t.RegionId)?.Coverage
                                }).ToArray()
                            });
                        }
                        foreach (var g in roster)
                        {
                            if (g.Branch != MilitaryBranch.Land || g.Mission is not { } mission ||
                                !war.Battles.Any(t => t.Id == (mission.Lift?.LandingBattle ?? mission.BattleId) &&
                                    t.ClosedOn == null)) continue;
                            if (g.Movement?.Purpose == MarchPurpose.Deployment) firstMarch ??= world.Date;
                            if (g.Movement == null && mission.Lift == null && g.RegionId == mission.RegionId &&
                                war.Battles.Any(t => t.Id == mission.BattleId && t.ActiveDays > 1) &&
                                previousSecurity.Defense.FirstOrDefault(p => p.CountryId == force.CountryId)?.Composition?
                                    .Formations?.Any(p => p.Id == g.Id && p.Movement?.Purpose == MarchPurpose.Deployment &&
                                        p.Mission?.BattleId == mission.BattleId) == true)
                            {
                                reinforcements += g.Personnel;
                                reinforcementColumns++;
                            }
                            if (g.Movement?.Waiting == "Corridor at capacity") queuedPersonnelDays += g.Personnel;
                            if (mission.Lift is not { Arrived: true } lift) continue;
                            if (lift.LandingBattle is { } landed && war.Battles.Any(t => t.Id == landed && t.ActiveDays > 1) &&
                                previousSecurity.Defense.FirstOrDefault(p => p.CountryId == force.CountryId)?.Composition?
                                    .Formations?.Any(p => p.Id == g.Id &&
                                        (p.Mission?.Lift is not { Arrived: true } prior || prior.LandingBattle != landed)) == true)
                            {
                                if (lift.Mode == "airport") airReinforcements += g.Personnel;
                                else if (lift.Mode == "port") seaReinforcements += g.Personnel;
                            }
                            if (lift.Landing is { } landing)
                            {
                                if (landing.CargoPending > 0) waiting += g.Personnel;
                                if (war.Campaign?.Operations(force.CountryId).Any(op => op.Site is { Harbour: false } beachSite && mission.RegionId == beachSite.Region) == true)
                                    unloaded += g.Personnel;
                            }
                            if (!lift.Equipped) waitingForEquipment += g.Personnel;
                            if (lift.Onward is { Length: > 0 }) viaHub += g.Personnel;
                            if (lift.ReceivingTerminal is { } terminal && terminalHosts.TryGetValue(terminal, out var host)
                                && host != force.CountryId) viaAlly += g.Personnel;
                            if (lift.Mode == "airport") air += g.Personnel;
                            else if (lift.Mode == "port") sea += g.Personnel;
                        }
                    }
                    if (air > 0) firstAirlift ??= world.Date;
                    if (sea > 0) firstSealift ??= world.Date;
                    shoreTons += landedTons;
                    peakDailyShoreTons = Math.Max(peakDailyShoreTons, landedTons);
                    peakShoreQueueTons = Math.Max(peakShoreQueueTons, queuedTons);
                    if (landedTons > .001) shoreDeliveryDays++;
                    if (queuedTons > .001)
                    {
                        shoreQueueDays++;
                        if (landedTons <= .001) shoreBlockedDays++;
                    }
                    peakOpenShore = Math.Max(peakOpenShore, unloaded);
                    peakAwaitingUnload = Math.Max(peakAwaitingUnload, waiting);
                    peakAirlift = Math.Max(peakAirlift, air);
                    peakSealift = Math.Max(peakSealift, sea);
                    peakViaHub = Math.Max(peakViaHub, viaHub);
                    peakViaAlly = Math.Max(peakViaAlly, viaAlly);
                }
                if (losses) material.Observe(world.Security!, world.Date, War(), scenario.Security!, previousSecurity);
                var lines = War().Battles.Where(x => x.Line?.On == world.Date).ToArray();
                if (War().PeaceOn == null && War().Chronicle?.LastContact != world.Date) quiet++;
                // Count a calendar day once, even when several regions fight concurrently.
                var opposed = lines.Where(x => x.Line!.Sectors.Any(s => s.Hours > 0)).ToArray();
                if (losses)
                {
                    var current = War();
                    var axes = geography.Map(current.Battles.Where(x => x.Line?.On == world.Date ||
                        x.ClosedOn == null && current.PeaceOn == null), world.Date).ToArray();
                    var active = axes.Count(x => x.Active);
                    var km = axes.Sum(x => x.Km);
                    peakKm = Math.Max(peakKm, km);
                    peakActive = Math.Max(peakActive, active);
                    peakInactive = Math.Max(peakInactive, axes.Length - active);
                    peakOpposedRegions = Math.Max(peakOpposedRegions, opposed.Length);
                    if (active > 1) simultaneousActive++;
                    if (opposed.Length > 1) multiRegionDays++;
                    if (world.Date.Day == 1)
                        foreach (var block in current.FrontReview ?? [])
                            rejected[block.Reason] = rejected.GetValueOrDefault(block.Reason) + 1;
                    int landings = 0;
                    var sea = new HashSet<string>();
                    if (current.Campaign is { } campaign)
                    {
                        foreach (var actor in campaign.Initiators)
                        {
                            var units = world.Security!.Defense.First(f => f.CountryId == actor).Composition?.Formations ?? [];
                            var landed = 0;
                            foreach (var op in campaign.Operations(actor))
                            {
                                if (op.Theatre == null) continue;
                                if (op.LandingBattle != null && lines.Any(b => b.Id == op.LandingBattle) &&
                                    units.Any(g => g.Mission?.Lift is { Arrived: true, Returning: false } l &&
                                        l.LandingBattle == op.LandingBattle)) landed++;
                                if (campaign.Engaged.Contains(actor) && campaign.MaritimeDays >
                                    (previousSecurity.Disputes.First(d => d.Id == id).Campaign?.MaritimeDays ?? 0) &&
                                    units.Any(g => g.Mission?.BattleId == op.Id &&
                                        g.Mission.Lift is { Mode: "port", Arrived: true, LandingBattle: null, Returning: false }))
                                    sea.Add(op.Theatre.Coast);
                                if (op.Theatre.Reviewed == world.Date && op.Theatre.Constraint is { } reason)
                                    rejected[reason] = rejected.GetValueOrDefault(reason) + 1;
                            }
                            landings = Math.Max(landings, landed);
                        }
                    }
                    peakSea = Math.Max(peakSea, sea.Count);
                    peakLandings = Math.Max(peakLandings, landings);
                    if (landings > 1) parallelLandingDays++;
                    if (axes.Length > 0 || sea.Count > 0)
                        frontDays.Add(new
                        {
                            world.Date,
                            active,
                            inactive = axes.Length - active,
                            opposedRegions = opposed.Length,
                            km,
                            landings,
                            sea,
                            fronts = axes.Select(x => new { x.Theatre, x.Active, x.Km, x.Density, x.Sections }).ToArray()
                        });
                }
                if (opposed.Length > 0)
                {
                    if (streak == 0) episodes++;
                    longestContact = Math.Max(longestContact, ++streak);
                    opposedDays++;
                    lastGroundContact = world.Date;
                    opposedPersonDays += opposed.Sum(x => x.Line!.Sectors.Where(s => s.Hours > 0)
                        .Sum(s => (long)s.EngagedA + s.EngagedB));
                }
                else if (War().PeaceOn == null)
                {
                    streak = 0;
                    var open = War().Battles.Where(x => x.ClosedOn == null).ToArray();
                    var cause = lines.Length > 0 ? "Unopposed or silent" : open.Length == 0 ? "No open front" :
                        open.All(x => x.CeasefireUntil != null) ? "Ceasefire" :
                        open.First(x => x.CeasefireUntil == null).PauseReason ?? "Awaiting contact";
                    interruptions[cause] = interruptions.GetValueOrDefault(cause) + 1;
                    if (cause == "Ceasefire" && open.All(t => t.CeasefireUntil <= world.Date) &&
                        world.Security!.Defense.Any(f => (f.CountryId == a || f.CountryId == b) &&
                            f.Governance?.CanAuthorize == false)) expiredWithoutMandate++;
                }
                if (lines.Length > 1) simultaneousDays++;
                peakFronts = Math.Max(peakFronts, lines.Length);
                if (lines.Length > 0) landDays++;
                var people = lines.Sum(x => x.Line!.Left.Engaged + x.Line.Right.Engaged);
                personDays += people;
                peakDaily = Math.Max(peakDaily, people);
                foreach (var battle in lines)
                {
                    var f = battle.Line!;
                    if (f.Intensity <= .34) lowIntensity++;
                    if (f.Left.OffensiveDays + f.Right.OffensiveDays > 0) offensiveDays++;
                    if (losses && (f.Sectors.Sum(s => s.EngagedA) != f.Left.Engaged ||
                        f.Sectors.Sum(s => s.EngagedB) != f.Right.Engaged ||
                        f.Sectors.Any(s => s.Hours is < 0 or > 24 || s.Intensity is < 0 or > 1)))
                        throw new InvalidDataException(battle.Id + " sector totals");
                    if (!double.IsFinite(f.ControlA + f.ControlB) || f.Sectors.Any(s => s.A < 0 || s.B < 0 || s.A + s.B > 1.0000001) ||
                        f.Left.Engaged > f.Left.Committed || f.Right.Engaged > f.Right.Committed)
                        throw new InvalidDataException(battle.Id);
                    if (args.Length == 5 && args[4] == "--trace")
                    {
                        var update = world.Security!.BattleUpdates.Single(u => u.BattleId == battle.Id);
                        var calc = update.Calculation!;
                        Console.Error.WriteLine(JsonSerializer.Serialize(new
                        {
                            id,
                            battle.RegionId,
                            world.Date,
                            battle.ActiveDays,
                            battle.Score,
                            homeA = battle.Administrator == (battle.LocalParties?.SideA ?? War().SideA),
                            calc.Difference,
                            calc.Participation,
                            calc.Readiness,
                            calc.Morale,
                            calc.EquipmentAdjustment,
                            calc.FieldAdjustment,
                            calc.Noise,
                            calc.Availability,
                            f.Intensity,
                            f.Weather,
                            f.Left,
                            f.Right,
                            f.ControlA,
                            f.ControlB,
                            f.Phase,
                            f.Sectors
                        }));
                    }
                    first ??= world.Date;
                    phases[f.Phase] = phases.GetValueOrDefault(f.Phase) + 1;
                    if (f.Unopposed) contactsWithoutOpposition++;
                    if (f.Left.Isolation >= 7 || f.Right.Isolation >= 7) isolated++;
                    var congestion = Math.Max(f.Left.Congestion, f.Right.Congestion);
                    if (congestion > 0) congestedDays++;
                    if (f.Left.CutOffDays > 0 || f.Right.CutOffDays > 0) blockedDays++;
                    if (f.Phase == "Land access restored") restoreDays++;
                    peakCongestion = Math.Max(peakCongestion, congestion);
                    var duration = f.Sectors.Max(s => Math.Max(s.PocketA, s.PocketB));
                    if (duration > 0) pocketDays++;
                    longestPocket = Math.Max(longestPocket, duration);
                    contacts++;
                    peakDefenders = Math.Max(peakDefenders, (b == War().SideA ? f.Left : f.Right).Engaged);
                    peak = Math.Max(peak, f.Left.Engaged + f.Right.Engaged);
                    peakDamage = Math.Max(peakDamage, f.Damage);
                    maxAdvance = Math.Max(maxAdvance, battle.Administrator == (battle.LocalParties?.SideA ?? War().SideA) ? f.ControlB : f.ControlA);
                    delivery += (f.Left.Delivery + f.Right.Delivery) / 2;
                }
            }
            var result = War();
            var reports = result.Chronicle?.FrontMonths ?? [];
            if (losses && result.Chronicle?.Strategy is { } strategyReport &&
                (strategyReport.Members.Sum(m => m.Killed) != result.Chronicle.ServiceDeaths ||
                reports.Any(m => m.Minor + m.Critical > m.Wounded ||
                    m.ShellingDeaths + m.CrewDeaths + m.DiedOfWounds > m.Killed)))
                throw new InvalidDataException(id + " casualty totals");
            var raids = (world.Security!.StrategicHistory ?? []).Where(r => r.Incident.DisputeId == id &&
                r.Incident.Kind == StrategicIncidentKind.Bombardment).ToArray();
            if (raids.Any(r => r.Mission?.Platform == StrikePlatform.ArmedDrone &&
                r.Incident.On.AddYears(airYear - scenario.Start.Year) < (r.Incident.CountryId == "USA" ?
                    new DateOnly(2001, 10, 7) : new DateOnly(2008, 1, 1))))
                throw new InvalidDataException(id + " armed drone before introduction");
            var missions = raids.Where(r => r.Mission != null).Select(r => r.Mission!).ToArray();
            var debited = world.Security.Defense.SelectMany(f => f.AircraftLosses ?? [])
                .Where(l => l.IncidentId != null).ToLookup(l => l.IncidentId);
            if (raids.Any(r => r.Mission is { } mission && debited[r.EventId].Sum(l => l.Count) !=
                mission.InterceptorsLost + (mission.Platform is StrikePlatform.ArmedDrone or StrikePlatform.Loitering ?
                    0 : r.AirRaid?.Intercepted ?? 0)))
                throw new InvalidDataException(id + " aircraft ledger");
            if (raids.Select(r => r.EventId).Distinct().Count() != raids.Length ||
                raids.Any(r => r.Mission is { } m && (m.Hits > (r.AirRaid ?? r.MissileFlight)!.Reached ||
                    m.Killed > m.Personnel || m.Supplies.Tons < 0 || m.Contact.Seen > r.Incident.On)))
                throw new InvalidDataException(id + " mission totals");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                a,
                b,
                seed,
                days,
                airYear,
                material,
                terrain,
                through = world.Date,
                operationalEvents,
                lowStockDays,
                warCapacity = world.Security!.Defense.Where(f => f.Sustainment != null).Select(f => new
                {
                    f.CountryId,
                    f.Sustainment,
                    f.Command,
                    f.Approaches,
                    f.AirDistricts
                }),
                assistance = world.Security.WarRelations,
                id,
                first,
                firstMarch,
                firstAirlift,
                firstSealift,
                peakAirlift,
                peakSealift,
                peakViaHub,
                peakViaAlly,
                peakOpenShore,
                peakAwaitingUnload,
                shoreTons,
                peakDailyShoreTons,
                peakShoreQueueTons,
                shoreDeliveryDays,
                shoreQueueDays,
                shoreBlockedDays,
                piers,
                portObjectives,
                peakTheatre,
                peakGround,
                peakBeach,
                firstBeach,
                peakReserve,
                reviews,
                peakOrders,
                withdrawals,
                waitingForEquipment,
                queuedPersonnelDays,
                reinforcements,
                reinforcementColumns,
                airReinforcements,
                seaReinforcements,
                monthlyForces,
                deployment,
                regional = new
                {
                    peakActive,
                    peakInactive,
                    simultaneousActive,
                    peakOpposedRegions,
                    multiRegionDays,
                    peakKm,
                    peakLandings,
                    parallelLandingDays,
                    peakSea,
                    rejected,
                    frontDays,
                    air = raids.Where(r => r.AirRaid != null).GroupBy(r => r.Incident.On)
                        .Select(g => new
                        {
                            date = g.Key,
                            regions = g.Select(r => r.Incident.RegionId).Distinct().ToArray(),
                            theatres = geography.Components(g.Select(r => r.Incident.RegionId)).ToArray()
                        })
                },
                peakFronts,
                simultaneousDays,
                landDays,
                opposedDays,
                opposedPersonDays,
                lastGroundContact,
                episodes,
                longestContact,
                interruptions,
                expiredWithoutMandate,
                lowIntensity,
                offensiveDays,
                personDays,
                peakDaily,
                groundDeaths = reports.Sum(m => m.Killed),
                result.Chronicle?.FrontMonths,
                result.Surrender,
                microstate = micro ? new
                {
                    occupation,
                    withdrawal,
                    restored,
                    consultations,
                    peakAssigned,
                    peakDefenders,
                    result.Chronicle?.Agreement
                } : null,
                contacts,
                quiet,
                contactsWithoutOpposition,
                isolated,
                pocketDays,
                longestPocket,
                blockedDays,
                restoreDays,
                congestedDays,
                peakCongestion,
                peak,
                supply = contacts > 0 ? (double?)Math.Round(delivery / contacts, 3) : null,
                maxAdvance,
                peakDamage,
                phases,
                result.PeaceOn,
                result.Chronicle?.Strategy,
                result.Chronicle?.CostUsd,
                result.Chronicle?.FirstContact,
                result.Chronicle?.ServiceDeaths,
                result.Chronicle?.Injured,
                result.Chronicle?.CivilDeaths,
                result.Chronicle?.IndirectDeaths,
                captured = reports.Sum(m => m.Captured),
                result.Chronicle?.Displaced,
                result.Campaign?.AirDays,
                result.Campaign?.MaritimeDays,
                result.Chronicle?.SeaContactDays,
                result.Campaign?.LandingDays,
                raids = raids.Length,
                strikeDays = raids.Select(r => r.Incident.On).Distinct().Count(),
                airCampaign = new
                {
                    targeted = missions.Length,
                    flyingLosses = raids.Where(r => r.Mission?.Platform is not (StrikePlatform.Loitering or StrikePlatform.ArmedDrone))
                        .Sum(r => r.AirRaid?.Intercepted ?? 0),
                    groundedLosses = missions.Sum(m => m.Aircraft),
                    interceptionLosses = missions.Sum(m => m.InterceptorsLost),
                    directDeaths = missions.Sum(m => m.Killed),
                    equipment = missions.Where(m => m.Equipment != null).GroupBy(m => m.Equipment)
                        .ToDictionary(g => g.Key!.Value.ToString(), g => g.Sum(m => m.Vehicles)),
                    hits = missions.Sum(m => m.Hits),
                    strikeSorties = raids.Where(r => r.Mission?.Platform is not (StrikePlatform.Loitering or StrikePlatform.ArmedDrone))
                        .Sum(r => r.AirRaid?.Committed ?? 0),
                    stagedSorties = raids.Where(r => r.Mission is { } m && r.AirRaid != null &&
                        hostByRegion.TryGetValue(m.Origin, out var owner) && owner != r.Incident.CountryId
                        && m.Platform is StrikePlatform.Fighter or StrikePlatform.Bomber or StrikePlatform.Multirole)
                        .Sum(r => r.AirRaid!.Committed),
                    escorts = missions.Sum(m => m.Escort),
                    shared = raids.Count(r => r.Mission is { } m && m.Contact.Source != r.Incident.CountryId),
                    stale = raids.Count(r => r.Mission is { } m && m.Contact.Seen < r.Incident.On),
                    assessed = missions.Count(m => m.Assessed),
                    night = missions.Count(m => m.Night),
                    tanker = missions.Count(m => m.Refuelled),
                    platforms = missions.GroupBy(m => m.Platform).ToDictionary(g => g.Key.ToString(), g => g.Count()),
                    targets = missions.GroupBy(m => m.Contact.Target).ToDictionary(g => g.Key.ToString(), g => new
                    {
                        raids = g.Count(),
                        hits = g.Sum(m => m.Hits),
                        killed = g.Sum(m => m.Killed),
                        ships = g.Sum(m => m.Ships),
                        disabled = g.Sum(m => m.DisabledShips),
                        vehicles = g.Sum(m => m.Vehicles),
                        supplies = g.Sum(m => m.Supplies.Tons)
                    })
                },
                airRaids = raids.Count(r => r.AirRaid != null),
                navalMissiles = raids.Count(r => r.MissileFlight != null && r.Incident.Flight == null &&
                    r.ConventionalStrike != MissileKind.Ballistic),
                ballisticMissiles = raids.Count(r => r.ConventionalStrike == MissileKind.Ballistic),
                combatDays = result.Chronicle?.Days,
                result.Chronicle?.Agreement,
                regions = result.Battles.Select(x => new { x.Id, x.RegionId, x.LocalParties, x.OpenedOn, x.ClosedOn, x.ActiveDays, x.Outcome, x.Line?.Axes, x.Line?.WidthKm }),
                coalition = result.Partners?.Select(p => p.CountryId)
            }));
        }
        return 0;
    }
}
