using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Off-map campaigns share a roster and a peace process. They never create
// a territorial claim, a synthetic map location or a player movement order.
internal sealed partial class OverseasCalendar(Scenario scenario)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, int> _capacity = scenario.Countries.Where(Microstates.Includes)
        .SelectMany(c => c.Regions).ToDictionary(r => r.Id, Microstates.Capacity);
    private readonly HashSet<string> _coast = (scenario.Security?.FormationNetwork?.LandingRegions() ?? []).ToHashSet();
    private readonly FormationRoutes? _routes = scenario.Security?.FormationNetwork is { } net ? new(scenario, net) : null;
    private readonly ILookup<string, string> _links = (scenario.Security?.FormationNetwork?.Links ?? [])
        .Where(l => !l.SeaCrossing && !l.FleetOnly).SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
        .ToLookup(x => x.Item1, x => x.Item2);

    private readonly Dictionary<string, CivilTerminal> _terminals =
        (scenario.CivilTransport?.Terminals ?? []).ToDictionary(t => t.Id);
    private readonly ILookup<string, CivilTerminal> _ports = Terminals(scenario);

    private static ILookup<string, CivilTerminal> Terminals(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode is "airport" or "port")
            .OrderByDescending(t => t.MonthlyCapacity.Passengers).ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToLookup(t => owners[t.RegionId]);
    }

    public static bool CanLift(Scenario scenario, string country)
    {
        var regions = scenario.Countries.First(c => c.Id == country).Regions;
        return scenario.Id == "world-2000" && scenario.Security?.FormationNetwork != null &&
            scenario.CivilTransport?.Terminals.Any(t => (t.Mode == "port" || t.Mode == "airport" &&
                t.MonthlyCapacity.Passengers > 0) && regions.Any(r => r.Id == t.RegionId)) == true;
    }

    public ImmutableArray<DisputeState> Link(ImmutableArray<DisputeState> disputes, SecurityState security,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        // A named front can also be unreachable. Keep its territorial identity and
        // supply it from a separate transport mission once normal deployment stalls.
        if (disputes.Any(d => d.WarSince != null && d.PeaceOn == null && !d.Battles.IsEmpty &&
            d.DomesticOpposition == null && d.Initiator != null))
        {
            var controllers = ArmyFormations.Controllers(security);
            var busy = disputes.Where(d => d.PeaceOn == null).SelectMany(d => d.Battles)
                .Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet();
            disputes = [.. disputes.Select(d =>
            {
                var advance = PortAdvance(d, security, date, events, busy);
                return advance.Campaign?.PortBattle != null ? advance : Expedition(advance, security, controllers, date, events);
            })];
        }
        disputes = PrepareShores(disputes, security, date);
        if (!disputes.Any(NeedsRoster)) return disputes;
        var result = disputes.ToBuilder();
        // Rebuild shared membership after an exit, keeping any independent mandate in the same campaign.
        foreach (var group in disputes.Index().Where(x => Eligible(x.Item) && x.Item.Campaign != null)
            .GroupBy(x => x.Item.Campaign!.Id))
        {
            if (!group.Any(x => x.Item.Partners?.Any(m => m.LeftOn == date) == true)) continue;
            var initiators = group.SelectMany(x => x.Item.Members().Where(m => m.Ally == x.Item.Initiator)
                .Select(m => m.CountryId).Prepend(x.Item.Initiator!)).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            var defenders = group.SelectMany(x => x.Item.Members().Where(m => m.Ally != x.Item.Initiator)
                .Select(m => m.CountryId)).Except(initiators).Order(StringComparer.Ordinal).ToImmutableArray();
            foreach (var (i, w) in group)
                result[i] = w with { Campaign = w.Campaign! with { Initiators = initiators, Allies = defenders } };
        }
        var relations = BilateralDiplomacy.IndexDisputes(disputes, new HashSet<string>());
        bool Compatible(string a, string b)
        {
            var d = relations.GetValueOrDefault(BilateralDiplomacy.Key(a, b));
            if (disputes.Any(w => w.Opposes(a, b))) return false;
            var opening = scenario.Security!.OpeningRelationships?.GetValueOrDefault(a, []).FirstOrDefault(r => r.PartnerId == b);
            var opinion = BilateralDiplomacy.Score(a, b, opening, d, security.DiplomaticRelations);
            return opinion.FromFirst >= 0 && opinion.FromSecond >= 0;
        }
        foreach (var (index, d) in disputes.Index().Where(x => NeedsRoster(x.Item))
            .OrderBy(x => x.Item.WarSince).ThenBy(x => x.Item.Id, StringComparer.Ordinal))
        {
            var attacker = d.Initiator!;
            var defender = attacker == d.SideA ? d.SideB : d.SideA;
            var members = d.Members().ToArray();
            var attacking = members.Where(m => m.Ally == attacker).Select(m => m.CountryId).Prepend(attacker).ToArray();
            var existing = result[index].Campaign ?? (IsMaritime(d) ? null : result.FirstOrDefault(other => Eligible(other) && other.Campaign is { Destination: null, Operation: null } c &&
                c.Defender == defender && attacking.All(id => !c.Allies.Contains(id) && c.Initiators.All(a => Compatible(a, id))) &&
                !members.Any(m => m.Ally == defender && c.Initiators.Contains(m.CountryId)))?.Campaign);
            var id = existing?.Id ?? d.ActiveWarId ?? d.Id;
            var joined = (existing?.Initiators ?? []).Union(attacking).ToImmutableArray();
            var allies = (existing?.Allies ?? []).Concat(members.Where(m => m.Ally == defender).Select(m => m.CountryId))
                .Except(joined).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            if (existing != null)
            {
                for (var i = 0; i < result.Count; i++)
                    if (result[i] is { PeaceOn: null, Campaign: { } campaign } && campaign.Id == id)
                        result[i] = result[i] with { Campaign = campaign with { Initiators = joined, Allies = allies } };
                if (d.Campaign == null)
                    events.Add(new($"{date:yyyyMMdd}/joined/{id}/{attacker}", "campaign_joined", date, attacker, null,
                        "Joined an existing conflict", string.Join(" + ", joined), null, PartnerCountryId: defender));
            }
            if (d.Campaign == null) result[index] = d with { Campaign = new(id, defender, joined, allies, []) { Operation = IsMaritime(d) ? "Maritime" : null } };
        }
        return result.ToImmutable();

        bool NeedsRoster(DisputeState d) => Eligible(d) && (d.Campaign == null ||
            d.Partners?.Any(m => m.On == date || m.LeftOn == date) == true || d.Councils?.Any(c => c.On == date && c.Activated) == true);
        static bool Eligible(DisputeState d) => d.WarSince != null && d.PeaceOn == null && (d.Battles.IsEmpty || d.Campaign != null) &&
            d.DomesticOpposition == null && d.SideA != d.SideB && (d.Initiator == d.SideA || d.Initiator == d.SideB);
    }

    private DisputeState Expedition(DisputeState d, SecurityState security, Dictionary<string, string> controllers,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (WarStrategyCalendar.Paused(d) || d.Campaign?.Theatre != null || d.Initiator is not { } attacker || d.WarSince is not { } since || d.PeaceOn != null ||
            d.DomesticOpposition != null || d.Battles.IsEmpty || date.DayNumber - since.DayNumber < 7) return d;
        var defender = attacker == d.SideA ? d.SideB : d.SideA;
        var target = WarStrategyCalendar.Target(d, attacker);
        var battle = d.Battles.OrderByDescending(b => b.RegionId == target).FirstOrDefault(b => b.LocalParties == null && b.ClosedOn == null &&
            b.CeasefireUntil == null && controllers.GetValueOrDefault(b.RegionId, _owners[b.RegionId]) == defender);
        if (battle == null)
            return d.Campaign?.Destination != null ? d with { Campaign = null } : d;
        if (d.Campaign == null && (!battle.Suspended || battle.ActiveDays > 0 && d.Chronicle is not { QuietDays: >= 14 })) return d;
        if (d.Campaign == null && FieldOperations.EnRoute(d, security.Defense.FirstOrDefault(f => f.CountryId == attacker), includePresent: true)) return d;
        var staging = (security.Stations?.Agreements ?? []).Where(p => p.Guest == attacker && p.Host != defender &&
            p.Allows(MilitaryBranch.Land, date) && controllers.GetValueOrDefault(p.Region, p.Host) == p.Host &&
            _links[battle.RegionId].Contains(p.Region) &&
            !security.Disputes.Any(w => w.Opposes(p.Host, attacker))).OrderByDescending(p => p.Support).FirstOrDefault();
        // An outlying island may have beaches but no fleet berth in the port graph.
        var island = scenario.Security?.FormationNetwork?.LandingCoasts == null && PopulationScope.Separate(defender, battle.RegionId) && !_links.Contains(battle.RegionId);
        var landing = (_coast.Contains(battle.RegionId) || island) && _ports[attacker].Any(t => t.Mode == "port") &&
            security.Defense.FirstOrDefault(f => f.CountryId == attacker)?.Composition?.Services
                .Any(s => s.Plan.Branch == MilitaryBranch.Navy && s.Plan.SurfaceFleet > 0) == true;
        var mode = staging != null ? "Transit" : landing ? "Amphibious" : "Air and naval";
        if (d.Campaign is { } old && old.Destination == battle.RegionId && old.StagingCountry == staging?.Host && old.StagingRegion == staging?.Region &&
            old.Operation == mode) return d;
        var members = d.Members().ToArray();
        var campaign = new OverseasCampaign((d.ActiveWarId ?? d.Id) + "/expedition/" + battle.Id + "/" + mode,
            defender, [attacker, .. members.Where(m => m.Ally == attacker).Select(m => m.CountryId)],
            [.. members.Where(m => m.Ally == defender).Select(m => m.CountryId)], [])
        {
            LandingBattle = landing || staging != null ? battle.Id : null,
            Destination = battle.RegionId,
            StagingCountry = staging?.Host,
            StagingRegion = staging?.Region,
            Site = mode == "Amphibious" ? ApproachSite(battle.RegionId, security, date, controllers, out _) : null,
            Operation = mode
        };
        events.Add(new($"{date:yyyyMMdd}/expedition/{battle.Id}", "expedition", date, attacker, battle.RegionId,
            "Expedition authorized", mode, null, PartnerCountryId: defender));
        return d with { Campaign = campaign };
    }

    // Release one surplus offshore column a week. It must complete its return
    // voyage and rest before the new theatre can dispatch it from home.
    internal static string? RecallReserve(ForceBudget? budget, IEnumerable<ArmyFormation> groups, DateOnly date)
    {
        if (date.Day is not (1 or 8 or 15 or 22) || budget is not { Theatres.Length: > 1 }) return null;
        foreach (var source in budget.Theatres.Where(t => t.WithoutFront >= 42))
        {
            if (!budget.Theatres.Any(t => t.War != source.War && t.Sectors.Length > 0 &&
                t.Interruption == null && t.Order?.Shortfall > 0)) continue;
            var reserve = groups.Where(g => g.Mission?.BattleId == source.War &&
                g.Mission.Lift is { Equipped: true, Mode: "port", LandingBattle: null }).ToArray();
            if (reserve.Length < 2) continue;
            var surplus = reserve.Sum(g => g.Personnel) - source.Allocated;
            var release = reserve.Where(g => g.Personnel <= surplus)
                .OrderByDescending(g => g.Personnel).ThenBy(g => g.Id, StringComparer.Ordinal).FirstOrDefault();
            if (release != null) return release.Id;
        }
        return null;
    }

    public DefenseState Move(DefenseState force, IEnumerable<OverseasCampaign> commitments, MovementDay day,
        DeploymentLogisticsPolicy? policy, bool authorized, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        IEnumerable<FormationFront>? fronts = null)
    {
        if (force.Composition is not { } composition) return force;
        bool Withdrawing(string? battle) => force.Operations?.Orders.Any(o =>
            o.Battle == battle && o.Phase == "Withdraw") == true;
        var campaigns = commitments.Where(c => c.Destination == null && c.Operation != "Maritime" ||
            c.LandingBattle != null && !Withdrawing(c.LandingBattle) && c.Initiators.Contains(force.CountryId)).ToArray();
        // Assault troops must go through the shared beach roster. The defending
        // country can still fly reinforcements to a runway it controls.
        var activeFronts = (fronts ?? []).Where(f => !Withdrawing(f.BattleId)).ToArray();
        var offshore = campaigns.Where(c => c.Theatre != null && c.LandingBattle != null).ToArray();
        var independent = activeFronts.Where(f => !offshore.Any(c => c.LandingBattle == f.BattleId));
        var relief = activeFronts.Where(f => offshore.Any(c => c.LandingBattle == f.BattleId && c.Defender == force.CountryId));
        var gateways = new Dictionary<string, Gateway>();
        var requested = Bridges(force, independent, day, gateways)
            .Concat(Bridges(force, relief, day, gateways, airOnly: true))
            .Concat(ReliefConvoys(force, independent.Concat(relief), day)).Concat(campaigns)
            .OrderByDescending(c => c.LandingBattle != null).ToArray();
        var returning = (force.ReturningLift ?? []).Where(r => r.Available > date).ToList();
        if (returning.Count != (force.ReturningLift?.Length ?? 0))
            force = force with { ReturningLift = returning.Count == 0 ? null : [.. returning] };
        if (requested.Length == 0 && composition.Formations?.Any(g => g.Mission?.Lift != null) != true) return force;
        var groups = ArmyFormations.For(composition).ToBuilder();
        var landings = new Dictionary<string, int>();
        var surf = requested.Where(c => c.Site != null && c.Initiators.Contains(force.CountryId))
            .DistinctBy(c => c.Id).ToDictionary(c => c.Id, c =>
            {
                var site = c.Site!;
                if (site.Harbour && !_byRegion[site.Region].Any(t => t.Mode == "port" && !t.SmallLanding &&
                    !t.Caspian && day.Open(t))) site = site with { Harbour = false };
                var conditions = Conditions(site, date, c.SeaBalance);
                // Assaulting the waterfront does not confer use of the whole
                // port. Supplies still cross a contested shore until it is held.
                if (site.Harbour && !day.HeldPort(force.CountryId, site.Region) &&
                    _owners[site.Region] != force.CountryId)
                {
                    var shore = Conditions(site with { Harbour = false }, date, c.SeaBalance);
                    conditions = conditions with { SupplyTons = shore.SupplyTons, NominalTons = shore.NominalTons };
                }
                day.RegisterLanding(force.CountryId, c.Id, site.Region, conditions.SupplyTons);
                return conditions;
            });
        var supported = new Dictionary<string, int>();
        foreach (var c in requested)
            if (c.Site is { } site && surf.TryGetValue(c.Id, out var conditions))
                supported[c.Id] = Supported(conditions, day.SupplyCapacity(site.Region), c.Initiators.Length,
                    force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == site.Region));
        // A storm or a damaged road may reduce capacity during a voyage.
        // Count partly unloaded passengers once, even across day boundaries.
        var disembarked = groups.Where(g => g.Mission?.Lift is
        {
            Mode: "port", Returning: false,
            LandingBattle: not null
        } && supported.ContainsKey(g.Mission.BattleId))
            .GroupBy(g => g.Mission!.BattleId).ToDictionary(g => g.Key, g => g.Sum(u =>
                u.Mission!.Lift!.Arrived ? u.Personnel : Math.Min(u.Personnel, u.Mission.Lift.Unloaded)));
        var beaches = campaigns.Where(c => c.Theatre != null && c.LandingBattle != null)
            .DistinctBy(c => c.Id).ToDictionary(c => c.Id, c =>
            {
                var ready = groups.Where(g => g.Mission?.BattleId == c.Id &&
                    g.Mission.Lift is { Arrived: true, Mode: "port" }).ToArray();
                return (Ashore: ready.Where(g => g.Mission!.Lift!.LandingBattle == c.LandingBattle).Sum(g => g.Personnel),
                    Offshore: ready.Where(g => g.Mission!.Lift!.LandingBattle == null).Sum(g => g.Personnel));
            });
        var id = force.CountryId;
        var changed = false;
        var limit = policy == null ? 0d : DeploymentLogistics.MovementLimit(force, policy, date);
        // Freeze yesterday's route development for the whole day's dispatch.
        var established = groups.Where(g => g.Mission?.Lift is { Equipped: true })
            .ToLookup(g => g.Mission!.BattleId, g => g.Mission!.Lift!);
        double Sustainment(OverseasCampaign c)
        {
            var access = c.Theatre is { } location
                ? .75 + (c.Initiators.Contains(id) ? .5 : -.5) * location.SeaBalance : 1;
            var factor = established[c.Id].Select(l => RouteFactor(l.SupplyDays, l.Mode == "airport", access))
                .DefaultIfEmpty(1).Max();
            var sustain = 1d;
            if (c.Theatre is { } zone && force.Sustainment is { } book && _routes != null &&
                c.Initiators.Contains(id) && established[c.Id].Any(l => l.Mode == "port"))
            {
                var origins = groups.Where(g => g.Branch == MilitaryBranch.Navy).Select(g => g.Home).Distinct();
                var km = origins.Select(o => _routes.SailingDistance(o, zone.Coast)).DefaultIfEmpty(15000).Min();
                var fleet = NavalCapabilities.Read(scenario.Security!, force, date);
                sustain = .55 + .45 * ConflictRecoveryCalendar.Reach(km, fleet, book.FuelCoverage);
            }
            return Math.Min(4, BaseCapacity(c) * factor * sustain);
        }
        double BaseCapacity(OverseasCampaign c)
        {
            if (c.Theatre is { } theatre)
                return Math.Clamp(1 + Math.Min(1, (c.MaritimeDays + c.AirDays) / 18d) *
                    (c.Defender == id ? 2 : 1) + (c.Initiators.Contains(id) ? 1 : -1) * theatre.SeaBalance, 1, 3);
            if (c.Operation == "Transit" && c.StagingCountry != null)
                return 1 + Math.Min(2, established[c.Id].Select(l => l.SupplyDays).DefaultIfEmpty().Max() / 30d);
            if (c.Operation is not ("Amphibious" or "Relief")) return 1;
            var front = fronts?.FirstOrDefault(f => f.BattleId == c.LandingBattle) ?? default;
            if (front.Limited || front.Condition is not { Delivery: >= .3, Isolation: 0 } side) return 1;
            return 1 + Math.Min(1, front.ActiveDays / 28d) * side.Delivery;
        }
        var dispatched = DeploymentLogistics.Dispatched(groups, date);
        var allowance = Math.Max(0, limit - dispatched);
        bool Mandate(OverseasCampaign c) => !day.Paused(c) && (force.Governance?.CanAuthorize != false ||
            force.Governance.CanContinue && (c.Theatre?.AuthorizedBy == id ||
                groups.Any(g => g.Mission?.BattleId == c.Id && g.Mission.Lift is { Returning: false }) ||
                c.LandingBattle != null && fronts?.Any(f => f.BattleId == c.LandingBattle && f.ActiveDays > 0) == true));
        var spent = 0d;
        var repatriation = 0d;
        int? seats = null, dailySeats = null;
        int Airlift() => dailySeats ??= AirCapacity(force, date);
        int Occupied(string mode) => returning.Where(t => t.Mode == mode).Sum(t => t.Seats + t.Freight);
        int Seats() => seats ??= Math.Min(Airlift(), Math.Max(0, Airlift() * 6 - Occupied("airport")));
        var charter = _ports[id].Where(t => t.Mode == "port" && !t.Caspian && !t.SmallLanding && Origin(t))
            .Sum(t => (double)day.Available(t)) * (1.5 + DeploymentLogistics.NetworkGain(force));
        var shippingService = StrikeOperations.Shipping(force, date);
        var occupied = Occupied("port");
        var shipping = Math.Max(0, (int)Math.Min(int.MaxValue, (Fleet(force) * 2200 + charter) * shippingService) - occupied);
        double? escort = null;
        int Sealift(OverseasCampaign c)
        {
            if (c.Site == null || !surf.TryGetValue(c.Id, out var coast) || coast.SupplyTons == null) return shipping;
            var protection = escort ??= NavalCapabilities.Read(scenario.Security!, force, date).ConvoyEscort;
            return Math.Min(shipping, AssaultLift(Fleet(force), protection, charter, shippingService,
                occupied, c.Site.WorkDays, c.SeaBalance));
        }
        void Book(CivilTerminal site, int passengers, int freight, int days)
        {
            if (passengers + freight <= 0) return;
            if (site.Mode == "airport") seats -= passengers + freight;
            else
            {
                shipping -= passengers + freight;
                occupied += passengers + freight;
            }
            returning.Add(new(site.Mode, date.AddDays(Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber, 2 * days + 1)), passengers, freight, site.Id));
        }
        double? fleet = null;
        bool Origin(CivilTerminal t) => Controlled(t, id, day) &&
            (t.Mode != "port" || scenario.Security?.FormationNetwork?.InlandPorts?.Contains(t.RegionId) != true);
        var recalled = RecallReserve(force.Deployment, groups, date);
        // A split leaves a new offshore reserve for the next day.
        var morningCount = groups.Count;
        for (var i = 0; i < morningCount; i++)
        {
            var group = groups[i];
            if (group.Mission is not { Lift: { } lift } mission) continue;
            var request = requested.FirstOrDefault(c => c.Id == mission.BattleId);
            // Loss of runway access prevents new flights. It cannot recall
            // an equipped island guard already on the ground during the assault.
            if (request == null && authorized && lift is { Equipped: true, Returning: false, Mode: "airport", LandingBattle: not null } &&
                activeFronts.Any(f => f.BattleId == lift.LandingBattle && f.RegionId == mission.RegionId) &&
                !_links.Contains(mission.RegionId) && _owners.GetValueOrDefault(mission.RegionId) == id &&
                day.Controllers.GetValueOrDefault(mission.RegionId, id) == id) continue;
            var keep = group.Id != recalled && authorized && request != null && !day.Blocked(mission.RegionId) &&
                (request.Theatre == null || lift.LandingBattle == null ||
                    lift.LandingBattle == request.LandingBattle || lift.LandingBattle == request.PortBattle) &&
                (request.PortBattle == null || request.Site is { } siteOfLanding &&
                    (!request.Initiators.Contains(id) || day.Controllers.GetValueOrDefault(siteOfLanding.Region) == id &&
                        !day.Severed(id).Contains(siteOfLanding.Region) && !day.Blocked(siteOfLanding.Region))) &&
                (lift.Loaded >= group.Personnel + (lift.Freight == null ? lift.Cargo : 0) ||
                    _terminals.TryGetValue(lift.Terminal, out var embark) && Origin(embark)) &&
                (lift.Approach == null || lift.Approach.Value.All(r => OpenRear(r, id, day))) &&
                (request.StagingCountry == null || day.Permission(id, request.StagingCountry, false, null) != null) &&
                (lift.ReceivingTerminal == null ? request.Operation is not ("Transit" or "Airlift" or "Sealift") :
                    _terminals.TryGetValue(lift.ReceivingTerminal, out var end) &&
                    end.RegionId == (request.StagingRegion ?? request.Destination) &&
                    Controlled(end, request.StagingCountry ?? request.Defender, day) &&
                    (lift.Onward == null || lift.Onward.Value.All(r =>
                        OpenCorridor(r, id, day)))) &&
                DeploymentLogistics.CanDeploy(force, mission.RegionId, date) && limit > 0;
            if (!keep && !lift.Returning)
            {
                // Charge once on departure. A cancelled, partially loaded journey
                // only incurs expenses for the share that travelled.
                repatriation += Math.Min(lift.Loaded + (lift.Freight?.Loaded ?? 0), group.Personnel + lift.Cargo) *
                    (policy?.DailyCostMillionsPerThousand ?? 0) / 1000 * (lift.Mode == "airport" ? 3 : 1.4);
                lift = lift with { Returning = true, LandingBattle = null, Remaining = lift.Loaded == 0 ? 1 : lift.VoyageDays > 0 ? lift.VoyageDays : Duration(lift.Mode) };
            }
            if (lift.Returning)
            {
                groups[i] = lift.Remaining <= 1
                    ? group with { Mission = null, RestUntil = date.AddDays(2) }
                    : group with { Mission = mission with { Lift = lift with { Remaining = lift.Remaining - 1 } } };
                changed = true;
                continue;
            }
            var campaign = request!;
            var assaultSite = surf.TryGetValue(campaign.Id, out var shore);
            if (lift.Approach is { Length: > 0 } approach)
            {
                if (AdvanceTransfer(approach.Length, approach, group.Personnel + lift.Cargo, day) < approach.Length)
                {
                    lift = lift with { Approach = approach.Length == 1 ? null : approach.RemoveAt(0) };
                    groups[i] = group with { Mission = mission with { Lift = lift } };
                    changed = true;
                }
                continue;
            }
            if (lift.Arrived)
            {
                var coverage = force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == mission.RegionId)?.Coverage ?? 0;
                var open = _terminals.TryGetValue(lift.Terminal, out var dockSite) && Origin(dockSite) &&
                    (lift.Mode == "airport" ? Airlift() > 0 : (fleet ??= Fleet(force)) > 0);
                var days = SupplyDays(lift, coverage, open);
                var factor = Sustainment(campaign);
                if (days != lift.SupplyDays || factor != lift.Sustainment)
                {
                    lift = lift with { SupplyDays = days, Sustainment = factor };
                    mission = mission with { Lift = lift };
                    group = group with { Mission = mission };
                    groups[i] = group;
                    changed = true;
                }
            }
            var portColumn = campaign.PortBattle != null && lift.LandingBattle == campaign.PortBattle;
            if (campaign.Theatre is { } theatre && !portColumn)
            {
                // Share a single daily allowance across columns. Calculate
                // it from the roster before any splits, including the reserve.
                string? landing = null;
                if (campaign.LandingBattle is { } battle && lift.Arrived && lift.Mode == "port" &&
                    (campaign.Initiators.Contains(id) || id == campaign.Defender) &&
                    DeploymentLogistics.CanDeploy(force, theatre.Coast, date) && !day.Blocked(theatre.Coast))
                {
                    var existing = lift.LandingBattle == battle;
                    var beach = beaches[campaign.Id];
                    var coverage = force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == theatre.Coast)?.Coverage ?? 1;
                    var capacity = Perimeter(_beachCapacity[theatre.Coast], campaign.LandingDays - theatre.PriorLandingDays,
                        coverage, id == campaign.Defender ? -theatre.SeaBalance : theatre.SeaBalance, _capacity.ContainsKey(theatre.Coast))
                        / (id == campaign.Defender ? 1 : campaign.Initiators.Length);
                    if (id != campaign.Defender && !_capacity.ContainsKey(theatre.Coast))
                        capacity = ShoreCapacity(capacity, campaign.LandingDays - theatre.PriorLandingDays,
                            coverage, theatre.SeaBalance, day.HeldPort(id, theatre.Coast), supported.GetValueOrDefault(campaign.Id, int.MaxValue));
                    capacity = Math.Min(capacity, supported.GetValueOrDefault(campaign.Id, int.MaxValue));
                    if (!landings.TryGetValue(battle, out var remaining))
                    {
                        remaining = campaign.PortBattle != null || Withdrawing(battle) || !Mandate(campaign) ? 0 :
                            BeachWave(capacity, beach.Ashore, beach.Offshore, beach.Offshore,
                                campaign.LandingDays - theatre.PriorLandingDays,
                                id == campaign.Defender ? -theatre.SeaBalance : theatre.SeaBalance, coverage);
                        landings[battle] = remaining;
                    }
                    var count = existing ? group.Personnel : Math.Min(group.Personnel, remaining);
                    if (!existing && assaultSite)
                    {
                        // The first wave must bring its own essential equipment.
                        // Later waves may use the established staging area.
                        if (beach.Ashore == 0 && lift.Cargo > 0)
                            count = (int)Math.Min(count, Math.Floor(day.UnloadingRoom(theatre.Coast, true, shore.Cargo) *
                                (double)group.Personnel / lift.Cargo));
                        count = day.Unload(theatre.Coast, false, count, shore.People);
                    }
                    if (!existing && count == 0)
                        day.BlockDispatch(id, battle, Withdrawing(battle) ? "Withdrawal" :
                            beach.Ashore >= capacity ? "Perimeter full" : coverage < .6 ? "Shore undersupplied" :
                            assaultSite && (shore.People == 0 || shore.Cargo == 0) ? "Shore closed" :
                            theatre.SeaBalance <= -.5 ? "Blockade" : "Waiting for landing wave");
                    if (count > 0) landing = battle;
                    if (!existing && count > 0)
                    {
                        landings[battle] -= count;
                        force = force with { DeploymentSupply = CampaignFreight.Land(force.DeploymentSupply, mission.RegionId, theatre.Coast, count) };
                    }
                    if (!existing && count > 0 && count < group.Personnel)
                    {
                        var portion = (int)Math.Floor(lift.Cargo * (double)count / group.Personnel);
                        var landingLoad = count + portion;
                        var reserve = lift with { Cargo = lift.Cargo - portion, Loaded = lift.Loaded - landingLoad };
                        groups.Add(group with
                        {
                            Id = $"{group.Id}/reserve/{date:yyyyMMdd}",
                            Personnel = group.Personnel - count,
                            Establishment = group.Establishment - CampaignModel.Establishment(group, count),
                            Mission = mission with { Lift = reserve }
                        });
                        group = group with { Personnel = count, Establishment = CampaignModel.Establishment(group, count) };
                        lift = lift with { Cargo = portion, Loaded = landingLoad };
                    }
                }
                lift = lift with
                {
                    LandingBattle = landing,
                    Sustainment = Sustainment(campaign),
                    Landing = landing == null ? null : lift.Landing
                };
                mission = mission with { RegionId = landing == null ? group.Home : theatre.Coast, Lift = lift };
                if (mission != group.Mission)
                {
                    groups[i] = group with { Mission = mission };
                    changed = true;
                }
            }
            if (assaultSite && lift.Arrived && lift.LandingBattle != null)
            {
                lift = UnloadCargo(lift, campaign.Site!, shore, day);
                if (lift != mission.Lift)
                {
                    mission = mission with { Lift = lift };
                    groups[i] = group with { Mission = mission };
                    changed = true;
                }
            }
            if (lift.Equipped) continue;
            var wasPresent = lift.Arrived;
            var load = group.Personnel + (lift.Freight == null ? lift.Cargo : 0);
            if (!wasPresent && lift.Loaded < load)
            {
                var site = _terminals[lift.Terminal];
                var space = (int)Math.Min(load - lift.Loaded, allowance);
                space = Math.Min(space, lift.Mode == "airport" ? Seats() : Sealift(campaign));
                var receiving = lift.ReceivingTerminal == null ? null : _terminals[lift.ReceivingTerminal];
                if (receiving != null) space = Math.Min(space, day.Available(receiving));
                var amount = day.Load(site, space, mission.BattleId);
                if (amount == 0) continue;
                day.Reserve(receiving, amount, mission.BattleId);
                var passengers = Math.Min(amount, Math.Max(0, group.Personnel - lift.Loaded));
                Book(site, passengers, amount - passengers, lift.Remaining - (lift.Onward?.Length ?? 0));
                allowance -= amount;
                spent += amount * policy!.DailyCostMillionsPerThousand / 1000 * (lift.Mode == "airport" ? 3 : 1.4);
                lift = lift with { Loaded = lift.Loaded + amount, Terminal = site.Id };
            }
            else if (!wasPresent && !portColumn && assaultSite && campaign.Operation is ("Amphibious" or "Relief") && lift.Remaining == 1)
            {
                var region = campaign.Site!.Region;
                var present = disembarked.GetValueOrDefault(campaign.Id);
                var room = Math.Max(0, supported[campaign.Id] - present);
                var landed = campaign.SeaBalance <= -.5 ? 0 :
                    day.Unload(region, false, Math.Min(room, group.Personnel - lift.Unloaded), shore.People);
                disembarked[campaign.Id] = present + landed;
                var unloaded = lift.Unloaded + landed;
                lift = lift with { Unloaded = unloaded, Remaining = unloaded >= group.Personnel ? 0 : 1 };
                if (lift.Arrived) lift = UnloadCargo(lift, campaign.Site, shore, day);
            }
            else if (!wasPresent) lift = lift with
            {
                Remaining = AdvanceTransfer(lift.Remaining, lift.Onward, group.Personnel, day)
            };

            // Once the personnel have embarked, their equipment can follow by
            // another carrier. It has its own clock and competes for actual slots.
            if (lift.Loaded >= load && lift.Freight is { Remaining: > 0 } cargo &&
                _terminals.TryGetValue(cargo.Terminal, out var dock) && Origin(dock) &&
                (dock.Mode != "port" || Fleet(force) > 0))
            {
                var receiving = cargo.ReceivingTerminal == null ? null : _terminals.GetValueOrDefault(cargo.ReceivingTerminal);
                if (cargo.ReceivingTerminal == null || receiving != null &&
                    Controlled(receiving, campaign.StagingCountry ?? campaign.Defender, day))
                {
                    if (cargo.Loaded < lift.Cargo)
                    {
                        var spare = (int)Math.Min(lift.Cargo - cargo.Loaded, allowance);
                        spare = Math.Min(spare, dock.Mode == "airport" ? Seats() : shipping);
                        if (receiving != null) spare = Math.Min(spare, day.Available(receiving));
                        var volume = day.Load(dock, spare, mission.BattleId);
                        day.Reserve(receiving, volume, mission.BattleId);
                        Book(dock, 0, volume, cargo.Remaining - (lift.Onward?.Length ?? 0));
                        spent += volume * policy!.DailyCostMillionsPerThousand / 1000 * (dock.Mode == "airport" ? 3 : 1.4);
                        allowance -= volume;
                        cargo = cargo with { Loaded = cargo.Loaded + volume };
                    }
                    else cargo = cargo with { Remaining = AdvanceTransfer(cargo.Remaining, lift.Onward, lift.Cargo, day) };
                    lift = lift with { Freight = cargo };
                }
            }
            groups[i] = group with { Mission = mission with { Lift = lift } };
            if (lift.Arrived && !wasPresent)
                events.Add(new($"{date:yyyyMMdd}/arrival/{group.Id}", "overseas_arrival", date, id, null,
                    lift.Mode == "airport" ? "Airlift completed" : "Sea transport completed",
                    lift.Equipped ? "Personnel and equipment reached the shared campaign." :
                        "Personnel have arrived ahead of their equipment.", mission.BattleId));
            if (lift.Equipped && wasPresent)
                events.Add(new($"{date:yyyyMMdd}/freight/{group.Id}", "overseas_arrival", date, id, mission.RegionId,
                    "Equipment delivered", "The detachment received its heavy equipment.", mission.BattleId));
            changed = true;
        }

        if (authorized && limit > 0)
        {
            foreach (var campaign in campaigns.Where(c => c.PortBattle != null && c.Initiators.Contains(id)))
            {
                var front = activeFronts.FirstOrDefault(f => f.BattleId == campaign.PortBattle);
                if (front.Commitment > 0 && Mandate(campaign))
                    changed |= MarchToPort(groups, campaign, front, force, day);
            }
            var stations = day.Stations(_owners, id);
            var sustained = requested.Select(Sustainment).DefaultIfEmpty(1).Max();
            var free = Math.Max(0, DeploymentLogistics.FundedCapacity(force, policy!, date, sustained) -
                groups.Where(DeploymentLogistics.IsAway).Sum(g => (double)g.Personnel));
            IEnumerable<CivilTerminal> Departures(OverseasCampaign c)
            {
                if (gateways.TryGetValue(c.Id, out var gateway))
                    return _ports[id].Where(t => t.Mode == gateway.Terminal.Mode && t.RegionId != gateway.Terminal.RegionId &&
                            t.RegionId != c.Destination && Origin(t) && day.Available(t) > 0 &&
                            (t.Mode != "port" || Fleet(force) > 0 && !t.Caspian))
                        .OrderBy(t => TravelDays(t, gateway.Terminal, null) + 1000d / day.Available(t))
                        .ThenBy(t => t.Id, StringComparer.Ordinal).Take(3);
                // The busiest port can be on a detached island. Try other
                // reachable berths before declaring a transport shortage.
                if (c.Theatre is { } location)
                    return _ports[id].Where(t => t.Mode == "port" && !t.Caspian &&
                            t.RegionId != location.Coast && Origin(t) && day.Available(t) > 0)
                        .OrderBy(t => TravelDays(t, null, location.Coast) + Math.Min(12000, limit * .5) / day.Available(t))
                        .ThenBy(t => t.Id, StringComparer.Ordinal);
                if (c.Operation is not ("Amphibious" or "Relief"))
                    return _ports[id].Where(Origin).GroupBy(t => t.Mode).SelectMany(g => g.Where(t => day.Available(t) > 0)
                            .OrderByDescending(day.Available).Take(c.MaritimeDays >= 30 || c.AirDays >= 30 || c.Operation == "Transit" ? 3 : 1));
                // Minimise time to deliver the first echelon, including queues at origin.
                return _ports[id].Where(t => t.Mode == "port" && t.RegionId != c.Destination &&
                        !PopulationScope.Separate(id, t.RegionId) && Origin(t) && day.Available(t) > 0)
                    .OrderBy(t => TravelDays(t, null, c.Destination) +
                        Math.Ceiling(Math.Min(4000, limit * .45) / day.Available(t)))
                    .ThenByDescending(day.Available).ThenBy(t => t.Id, StringComparer.Ordinal).Take(3);
            }
            foreach (var c in requested.Where(c => c.PortBattle == null))
            {
                if (!Mandate(c))
                {
                    day.BlockDispatch(id, c.LandingBattle ?? c.Id, day.Paused(c) ? "Operational pause" : "New mandate required");
                    continue;
                }
                var sites = Departures(c).ToArray();
                if (sites.Length == 0) day.BlockDispatch(id, c.LandingBattle ?? c.Id, "No open departure terminal");
                foreach (var site in sites)
                {
                    void Block(string cause) => day.BlockDispatch(id, c.LandingBattle ?? c.Id, cause);
                    if (c.StagingCountry != null && day.Permission(id, c.StagingCountry, false, null) == null)
                    {
                        Block("Host withheld transit");
                        continue;
                    }
                    if (c.Operation is "Amphibious" or "Relief" &&
                        (site.Mode != "port" || site.RegionId == c.Destination || Fleet(force) <= 0))
                    {
                        Block("No eligible sealift");
                        continue;
                    }
                    if ((site.Mode == "airport" ? Seats() : Sealift(c)) <= 0 || c.Destination != null && day.Blocked(c.Destination))
                    {
                        Block(c.Destination != null && day.Blocked(c.Destination) ? "Destination closed" :
                            site.Mode == "port" ? "Shipping capacity" : "Aircraft capacity");
                        continue;
                    }
                    var gateway = gateways.GetValueOrDefault(c.Id);
                    var receiving = gateway?.Terminal ?? (c.Operation == "Transit" ? ReceivingSite(c, site.Mode, day) : null);
                    if (gateway != null && day.Available(gateway.Terminal) <= 0 ||
                        c.Operation == "Transit" && receiving == null)
                    {
                        Block("No receiving terminal");
                        continue;
                    }
                    var sentByMode = groups.Where(g => g.Mission?.BattleId == c.Id && g.Mission.Lift is { Returning: false } l && l.Mode == site.Mode).ToArray();
                    var berth = sentByMode.Where(g => g.Mission!.Lift!.Terminal == site.Id).ToArray();
                    var wave = limit / (2 * requested.Length);
                    // Reuse a berth once the previous wave and its equipment are
                    // loaded. Sailing columns still count against funding and lift.
                    var bridge = gateway != null;
                    var assault = c.Operation is "Amphibious" or "Relief";
                    var delivered = sentByMode.Sum(g => g.Personnel);
                    if (bridge || assault || c.Operation == "Transit")
                    {
                        if (site.Mode == "port" ? !CanSail(berth, Fleet(force)) :
                            berth.Any(g => g.Mission!.Lift!.Loaded < g.Personnel))
                        {
                            Block("Transfer slots occupied");
                            continue;
                        }
                        var target = bridge || c.Operation == "Transit" ? wave * Sustainment(c) : wave;
                        if (assault && c.Destination != null && !_capacity.ContainsKey(c.Destination))
                        {
                            var front = fronts?.FirstOrDefault(f => f.BattleId == c.LandingBattle) ?? default;
                            var beach = Perimeter(_beachCapacity[c.Destination], front.ActiveDays, front.Condition?.Delivery ?? 0, 0, front.Limited)
                                / Math.Max(1, c.Initiators.Length);
                            beach = ShoreCapacity(beach, front.ActiveDays, front.Condition?.Delivery ?? 0,
                                c.SeaBalance, day.HeldPort(id, c.Destination) ||
                                c.Operation == "Relief" && c.Site == null && _byRegion[c.Destination].Any(t =>
                                    t.Mode == "port" && !t.Caspian && !t.SmallLanding && day.Open(t)),
                                supported.GetValueOrDefault(c.Id, int.MaxValue));
                            var depth = 1 + Math.Min(5, front.ActiveDays / 28d) * (front.Condition?.Delivery ?? 0);
                            target = Math.Min(beach, limit * .9 * depth * Sustainment(c) / Math.Max(1, requested.Count(x => x.Operation is "Amphibious" or "Relief")));
                            if (front.Commitment > 0)
                            {
                                var elsewhere = groups.Where(g => g.Mission is { } m && m.BattleId != c.Id &&
                                    m.Lift?.Returning != true && (m.Lift?.LandingBattle ?? m.BattleId) == c.LandingBattle).Sum(g => g.Personnel);
                                target = Math.Min(target, front.Commitment * (force.ActivePersonnel ?? 0) - elsewhere);
                            }
                        }
                        if (bridge)
                        {
                            var request = fronts!.First(f => f.BattleId == c.LandingBattle);
                            var committed = groups.Where(g => g.Branch == MilitaryBranch.Land &&
                                g.Mission is { } m && m.Lift?.Returning != true &&
                                (m.Lift?.LandingBattle ?? m.BattleId) == request.BattleId).Sum(g => g.Personnel);
                            var deficit = request.Commitment * (force.ActivePersonnel ?? 0) - committed;
                            var pipeline = limit * (site.Mode == "airport" ? 1.5 : 3) * Sustainment(c);
                            target = Math.Min(delivered + deficit, Math.Max(target, pipeline));
                        }
                        // Send a smaller first lift on long routes. Large loading queues
                        // must not delay every soldier until the last berth is free.
                        var tranche = assault ? Math.Min(limit * .5, target / 2) : target;
                        if (assault && c.Destination != null && TravelDays(site, receiving, c.Destination) >= 10)
                            tranche = Math.Min(tranche, Math.Min(4000 + 8000 * Math.Clamp((Fleet(force) - 2) / 10, 0, 1),
                                day.Available(site) * 4d));
                        wave = Math.Min(target - delivered, tranche);
                    }
                    else if (sentByMode.Length > 0 && (c.Theatre == null ||
                        !CanSail(berth, Fleet(force))))
                    {
                        Block(sentByMode.Any(g => !g.Mission!.Lift!.Arrived) ? "Convoy in transit" : "Supported force reached");
                        continue;
                    }
                    if (c.Theatre is { } location)
                    {
                        if (Fleet(force) <= 0) { Block("Fleet unavailable"); break; }
                        // Keep a floating reserve sized for the next waves. A blocked
                        // beach must not absorb the entire land army at sea.
                        var ashore = sentByMode.Where(g => g.Mission!.Lift is { Arrived: true, LandingBattle: not null })
                            .Sum(g => g.Personnel);
                        var coverage = force.DeploymentSupply?.Regions.FirstOrDefault(r => r.RegionId == location.Coast)?.Coverage ?? 1;
                        var opening = Perimeter(_beachCapacity[location.Coast], c.LandingDays - location.PriorLandingDays,
                            coverage, location.SeaBalance, _capacity.ContainsKey(location.Coast)) / Math.Max(1, c.Initiators.Length);
                        var offshoreLimit = Math.Min(opening, limit * (c.LandingBattle == null ? 1 : 1.5));
                        wave = Math.Min(Math.Min(wave, opening - delivered), offshoreLimit - (delivered - ashore));
                    }
                    // Count every column already committed, including transports
                    // in transit. Falling capacity never removes troops ashore.
                    if (site.Mode == "port" && supported.TryGetValue(c.Id, out var sustainable))
                        wave = Math.Min(wave, sustainable - delivered);
                    var staged = groups.FirstOrDefault(g => FormationDeployments.Staged(g) && g.Movement == null &&
                        g.RegionId == site.RegionId && g.Mission!.RegionId == site.RegionId &&
                        (c.Initiators.Contains(id) ? g.Mission.BattleId == "staging/" + c.Defender :
                            c.Initiators.Any(a => g.Mission.BattleId == "staging/" + a)));
                    if (wave < 1)
                    {
                        Block("Route capacity");
                        continue;
                    }
                    var candidates = groups.Where(g => g.Branch == MilitaryBranch.Land && g.RegionId == g.Home &&
                        (!assault || !PopulationScope.Separate(id, g.Home)) &&
                        g.Mission == null && g.Movement == null && g.DetachmentOf == null && g.EquipmentPurchaseId == null &&
                        !day.Blocked(g.Home) && day.Controllers.GetValueOrDefault(g.Home, _owners[g.Home]) == id &&
                        !day.Contested.Contains(g.Home) && !day.Severed(id).Contains(g.Home) &&
                        !(g.RestUntil > date) && DeploymentLogistics.CanDeploy(force, g.Home, date))
                        .Where(g => !bridge || g.RegionId != c.Destination && g.RegionId != receiving!.RegionId)
                        .OrderByDescending(g => g.Personnel / (1 + (_routes?.Distance(g.RegionId, site.RegionId) ?? 0) / 250));
                    var home = staged;
                    ImmutableArray<string> approach = [];
                    if (home == null)
                        foreach (var candidate in candidates)
                        {
                            if (Approach(candidate, site.RegionId, id, day, stations) is not { } path) continue;
                            home = candidate;
                            approach = path;
                            break;
                        }
                    if (home == null)
                    {
                        Block("No ready embarkation unit");
                        continue;
                    }
                    var attached = groups.Where(g => g.DetachmentOf == home.Id).Sum(g => (long)g.Personnel);
                    var keepHome = Math.Ceiling((home.Personnel + attached) * (force.Operations?.Reserve ?? .25));
                    // An island relief force has no parallel land route. Allow a larger
                    // first contingent, still bounded by the reserve, port and ship limits.
                    var trancheLimit = c.Operation == "Relief" && delivered == 0 ? 2L * home.Personnel / 5 : home.Personnel / 5;
                    var count = staged != null ? (int)Math.Min(staged.Personnel, wave) :
                        (int)Math.Min(Math.Min(free, Math.Min(home.Personnel - keepHome, trancheLimit)), wave);
                    if (c.Destination != null && _capacity.TryGetValue(c.Destination, out var capacity))
                    {
                        var sent = groups.Where(g => g.Mission is { } m && (m.BattleId == c.Id ||
                            (m.Lift?.LandingBattle ?? m.BattleId) == c.LandingBattle)).Sum(g => g.Personnel);
                        count = Math.Min(count, capacity / Math.Max(1, c.Initiators.Length) - sent);
                    }
                    var theatre = force.Deployment?.Theatres.FirstOrDefault(t => day.InCampaign(t.War, c.Id) ||
                        t.Sectors.Any(s => s.Battle == c.LandingBattle));
                    if (theatre != null)
                    {
                        var sent = groups.Where(g => g.Mission is { } m && (day.InCampaign(theatre.War, m.BattleId) || m.BattleId == c.Id ||
                            theatre.Sectors.Any(s => s.Battle == (m.Lift?.LandingBattle ?? m.BattleId)))).Sum(g => g.Personnel);
                        count = Math.Min(count, theatre.Allocated - sent);
                    }
                    if (!approach.IsEmpty && day.Marches is { } roads)
                        count = Math.Min(count, (int)(approach.Min(roads.Capacity) / 2));
                    if (gateway != null && day.Marches is { } board && !gateway.Road.IsEmpty)
                        count = Math.Min(count, (int)(gateway.Road.Min(board.Capacity) * .5));
                    if (site.Mode == "port")
                    {
                        var load = home.Mobility == GroundMobility.Mechanized ? 1.5 : 1.25;
                        count = Math.Min(count, (int)(Math.Min(Sealift(c), 4d * day.Available(site)) / load));
                    }
                    if (site.Mode == "airport")
                    {
                        var daily = Math.Min(Seats(), day.Available(site));
                        if (receiving != null) daily = Math.Min(daily, day.Available(receiving));
                        count = Math.Min(count, daily * (bridge && sentByMode.Length == 0 ? 4 : 8));
                    }
                    if (assault && c.Site is { } destinationSite)
                    {
                        // Size the column for ordinary unloading conditions. Today's
                        // storm is not a forecast for the end of a month-long voyage.
                        var normal = Handling(Geography(destinationSite.Region),
                            scenario.History?.Terrain.GetValueOrDefault(destinationSite.Region)?.RuggedShare ?? .2,
                            destinationSite, 1, c.SeaBalance);
                        count = Math.Min(count, Math.Max(100, 2 * normal.People));
                    }
                    if (count < 1 || c.Theatre != null && count < Math.Min(500, wave * .1) ||
                        sentByMode.Length > 0 && (bridge || assault ? count < 10 : count < Math.Min(1000, wave * .25)))
                    {
                        Block(free < 1 ? "Sustainment limit" : home.Personnel <= keepHome ? "Base reserve" :
                            wave < 1 ? "Route capacity" : "Minimum convoy size");
                        continue;
                    }
                    var road = gateway?.Road;
                    if (road == null && receiving != null && c.Operation == "Transit" && receiving.RegionId != c.Destination && _routes != null)
                    {
                        var days = Math.Max(1, (int)Math.Ceiling(_routes.Distance(receiving.RegionId, c.Destination!) / 120));
                        road = [.. Enumerable.Repeat(receiving.RegionId, days)];
                    }
                    int Journey(CivilTerminal from, CivilTerminal? to) =>
                        TravelDays(from, to, road == null ? c.Destination ?? c.Theatre?.Coast : null) + (road?.Length ?? 0);
                    var cargo = Math.Max(1, count / (home.Mobility == GroundMobility.Mechanized ? 2 : 4));
                    EquipmentConvoy? freight = null;
                    if (c.Theatre == null && c.LandingBattle != null && c.Site == null)
                    {
                        var carrier = site;
                        var destination = receiving;
                        if (site.Mode == "airport" && Fleet(force) > 0 &&
                            _ports[id].FirstOrDefault(t => t.Mode == "port" && (t.RegionId == site.RegionId ||
                                t.RegionId == home.RegionId) && t.RegionId != c.Destination && Origin(t) && !t.Caspian &&
                                day.Available(t) > 0) is { } departure &&
                            (gateway == null ? ReceivingSite(c, "port", day) : _byRegion[gateway.Terminal.RegionId]
                                .FirstOrDefault(t => t.Mode == "port" && Controlled(t, gateway.Host, day) &&
                                    !t.Caspian && day.Available(t) > 0)) is { } arrival && _coast.Contains(arrival.RegionId))
                        {
                            carrier = departure;
                            destination = arrival;
                        }
                        freight = new(carrier.Id, destination?.Id, 0, Journey(carrier, destination) + 1);
                    }
                    var duration = Journey(site, receiving);
                    var lift = new OverseasLift(site.Mode, site.Id, cargo, 0, duration)
                    {
                        VoyageDays = duration,
                        Approach = approach.IsEmpty ? null : approach,
                        Onward = road,
                        Freight = freight,
                        ReceivingTerminal = receiving?.Id,
                        LandingBattle = c.Theatre == null ? c.LandingBattle : null,
                        Sustainment = Sustainment(c)
                    };
                    if (home.Personnel == count) groups.Remove(home);
                    else groups[groups.IndexOf(home)] = home with
                    {
                        Personnel = home.Personnel - count,
                        Establishment = home.Establishment - CampaignModel.Establishment(home, count)
                    };
                    groups.Add(home with
                    {
                        Id = $"{home.Id}/lift/{c.Id}/{site.Mode}/{site.Id}/{date:yyyyMMdd}",
                        DetachmentOf = staged?.DetachmentOf ?? home.Id,
                        Personnel = count,
                        Establishment = CampaignModel.Establishment(home, count),
                        HomeRegionId = home.Home,
                        Mission = new(c.Id, c.Destination ?? (lift.LandingBattle != null ? c.Theatre?.Coast : null) ?? home.Home, !c.Initiators.Contains(id), lift)
                    });
                    if (staged == null) free -= count;
                    changed = true;
                    if (c.Theatre != null || c.Operation == "Relief" && !established.Contains(c.Id)) break;
                }
            }
        }
        if (force.Deployment != null)
            force = force with { Deployment = force.Deployment with { MovementUsed = (int)(limit - allowance) } };
        if (returning.Count > 0) force = force with { ReturningLift = [.. returning] };
        if (!changed) return force;
        var travel = force.Travel ?? new(new(), new());
        return force with
        {
            Composition = ArmyFormations.Apply(composition, groups, date),
            Travel = travel with { Accrued = travel.Accrued.Add(new(Transport: spent, Repatriation: repatriation)) }
        };

        static int Duration(string mode) => mode == "airport" ? 3 : 12;
    }

    internal static bool IsMaritime(DisputeState d) => ConflictArea.ByPair[BilateralDiplomacy.Key(d.SideA, d.SideB)]
        .Any(a => a.Maritime);

    public ImmutableArray<DisputeState> Contact(ImmutableArray<DisputeState> disputes,
        Dictionary<string, DefenseState> forces, DateOnly date, HashSet<string> active,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (!disputes.Any(d => d.Campaign != null && (d.PeaceOn == null || d.PeaceOn == date))) return disputes;
        var result = disputes.ToBuilder();
        var occupied = new HashSet<string>(active);
        double Balance(IEnumerable<string> attackers, string actor, IEnumerable<string> defenders, string defender)
        {
            double Power(IEnumerable<string> side, string lead) => side.Sum(id =>
            {
                var fleet = NavalCapabilities.Read(scenario.Security!, forces[id], date);
                return (.4 * Fleet(forces[id]) + .6 * fleet.Control(lead == defender)) * (id == lead ? 1 : .22);
            });
            var attack = Power(attackers, actor);
            var defence = Power(defenders, defender);
            return (attack - defence) / Math.Max(1, attack + defence);
        }

        var offshore = new HashSet<string>();
        foreach (var group in disputes.Index().Where(x => x.Item.Campaign != null &&
            (x.Item.PeaceOn == null || x.Item.PeaceOn == date)).GroupBy(x => x.Item.Campaign!.Id))
        {
            var c = group.First().Item.Campaign!;
            if (c.Destination != null || group.Any(x => IsMaritime(x.Item)))
            {
                foreach (var (index, d) in group)
                {
                    if (d.PeaceOn != null || WarStrategyCalendar.Paused(d)) { result[index] = d with { Campaign = d.Campaign! with { Engaged = [] } }; continue; }
                    var landed = d.Battles.Any(b => b.Id == c.LandingBattle && !b.Suspended && b.ActiveDays > 0 &&
                        b.ClosedOn == null && b.CeasefireUntil == null) &&
                        c.Initiators.Any(id => forces[id].Composition is { } roster && ArmyFormations.For(roster)
                            .Any(g => g.Mission?.Lift is { Arrived: true } lift && lift.LandingBattle == c.LandingBattle));
                    var actor = d.Initiator!;
                    bool Ready(string id, MilitaryBranch branch) => !(landed ? offshore : occupied).Contains(id) &&
                        forces[id].Governance?.CanContinue != false && forces[id].Composition is { } pool &&
                        ArmyFormations.For(pool).Any(g => g.Branch == branch && g.Movement == null && g.Personnel > 0 &&
                            (g.Mission == null || d.Battles.Any(b => b.Id == g.Mission.BattleId)));
                    bool sea = (c.Destination == null || _coast.Contains(c.Destination)) && Ready(actor, MilitaryBranch.Navy) && Ready(c.Defender, MilitaryBranch.Navy) &&
                        Fleet(forces[actor]) > 0 && Fleet(forces[c.Defender]) > 0;
                    bool air = c.Destination != null && !_capacity.ContainsKey(c.Destination) && !IsMaritime(d) && Ready(actor, MilitaryBranch.Air) &&
                        ArmyFormations.For(forces[actor].Composition!).Any(g => g.Branch == MilitaryBranch.Air &&
                            g.Personnel > 0 && g.Movement == null && _routes?.Distance(g.RegionId, c.Destination) <= 2400) &&
                        (Ready(c.Defender, MilitaryBranch.Air) || Ready(c.Defender, MilitaryBranch.Land));
                    var engagement = RandomEventCalendar.Sample(scenario.EventSeed, date, "remote-engagement", c.Id);
                    var seaDay = sea && engagement < .09;
                    var airDay = air && !seaDay && engagement > .88;
                    ImmutableArray<string> engaged = seaDay || airDay ? [actor, c.Defender] : [];
                    if (landed && c.LandingDays == 0 || airDay && c.AirDays == 0 || seaDay && c.MaritimeDays == 0)
                        events.Add(new($"{date:yyyyMMdd}/contact/{c.Id}", "expedition_contact", date, actor, c.Destination,
                            landed ? "Expedition joined the front" : seaDay ? "Maritime encounter" : "Air engagement",
                            d.Name, null, PartnerCountryId: c.Defender));
                    active.UnionWith(engaged);
                    occupied.UnionWith(engaged);
                    offshore.UnionWith(engaged);
                    result[index] = d with
                    {
                        Campaign = d.Campaign! with
                        {
                            Engaged = engaged,
                            ExpeditionBalance = seaDay && c.Operation == "Amphibious"
                                ? .8 * c.ExpeditionBalance + .2 * Balance([actor], actor, [c.Defender], c.Defender)
                                : c.ExpeditionBalance,
                            MaritimeDays = c.MaritimeDays + (seaDay ? 1 : 0),
                            AirDays = c.AirDays + (airDay ? 1 : 0),
                            LandingDays = c.LandingDays + (landed ? 1 : 0)
                        }
                    };
                }
                continue;
            }
            // Field units and expeditionary contingents have separate rosters.
            var busy = c.Theatre == null ? occupied : offshore;
            var available = new Dictionary<string, bool>();
            foreach (var id in c.Initiators.Concat(c.Allies).Append(c.Defender))
            {
                if (forces.GetValueOrDefault(id) is not { Composition: { } roster } force ||
                    force.Governance?.CanContinue == false) continue;
                var present = ArmyFormations.For(roster).Where(g => g.Mission is { } mission && c.Owns(mission.BattleId) &&
                    g.Mission.Lift is { Arrived: true, LandingBattle: null } && DeploymentLogistics.EffectivePersonnel(g, force) >= 1).ToArray();
                if (present.Length > 0) available[id] = present.Any(g => g.Mission!.Lift!.Mode == "port") &&
                    (c.Theatre == null || Fleet(force) > 0);
            }
            var defending = c.Allies.Append(c.Defender).Where(available.ContainsKey).Where(id => !busy.Contains(id)).ToArray();
            var candidates = group.Where(x => x.Item.PeaceOn == null && !WarStrategyCalendar.Paused(x.Item) &&
                !((x.Item.Campaign?.Theatre != null || x.Item.Chronicle?.Strategy?.Accepted == true) && x.Item.Chronicle is { } process &&
                  ConflictEvolution.Approved(process) && CoalitionSettlement.Approved(x.Item))).Select(x => (x.Index,
                Present: x.Item.Members().Where(p => p.Ally == x.Item.Initiator).Select(p => p.CountryId)
                    .Prepend(x.Item.Initiator!).Where(id => available.ContainsKey(id) && !busy.Contains(id)).ToArray()))
                .Where(x => x.Present.Length > 0).ToArray();
            // Presence does not imply simultaneous participation by every government.
            if (available.Count > 4)
            {
                bool Participates(string id) => RandomEventCalendar.Sample(scenario.EventSeed, date,
                    "campaign-participation", c.Id + "/" + id) < .55;
                defending = defending.Where(id => id == c.Defender || Participates(id)).ToArray();
                candidates = candidates.Select(x => (x.Index, Present: x.Present.Where(id =>
                    id == disputes[x.Index].Initiator || Participates(id)).ToArray())).Where(x => x.Present.Length > 0).ToArray();
            }
            var roll = RandomEventCalendar.Sample(scenario.EventSeed, date, "overseas-contact", c.Id);
            var frequency = c.Theatre == null ? .16 : .16 + Math.Min(.24, available.Count * .02);
            var selected = candidates.Length > 0 && defending.Length > 0 && roll < frequency
                ? candidates[(int)(roll / frequency * candidates.Length)] : (Index: -1, Present: Array.Empty<string>());
            foreach (var (index, d) in group)
            {
                var old = d.Campaign!;
                ImmutableArray<string> engaged = index == selected.Index ? [.. selected.Present, .. defending] : [];
                var sea = index == selected.Index && selected.Present.Any(id => available[id]) && defending.Any(id => available[id]);
                var theatre = old.Theatre;
                var air = false;
                if (theatre != null && !engaged.IsEmpty)
                {
                    bool Aviation(string id) => forces[id].Composition!.Services.Any(s => s.Plan.Branch == MilitaryBranch.Air &&
                        s.Plan.Aircraft > 0) && ArmyFormations.For(forces[id].Composition!).Any(g => g.Branch == MilitaryBranch.Air &&
                            g.Personnel > 0 && g.Movement == null && g.Mission == null);
                    air = selected.Present.Any(Aviation) && defending.Any(Aviation) &&
                        (!sea || RandomEventCalendar.Sample(scenario.EventSeed, date, "air-contact", c.Id) < .38);
                    if (air) sea = false;
                    if (sea)
                    {
                        var resultAtSea = Balance(selected.Present.Where(id => available[id]), d.Initiator!,
                            defending.Where(id => available[id]), c.Defender);
                        theatre = theatre with { SeaBalance = .8 * theatre.SeaBalance + .2 * resultAtSea };
                    }
                }
                var landed = old.LandingBattle != null && d.Battles.Any(b => b.Id == old.LandingBattle && b.Line?.On == date) &&
                    old.Initiators.Any(id => forces[id].Composition?.Formations?.Any(g =>
                        g.Mission?.Lift is { Arrived: true } lift && lift.LandingBattle == old.LandingBattle) == true);
                if (sea && old.MaritimeDays == 0)
                    events.Add(new($"{date:yyyyMMdd}/offshore/{d.ActiveWarId ?? d.Id}", "offshore_contact", date,
                        d.Initiator!, null, "First offshore conflict encounter", "Both sides have completed sea transport.",
                        null, PartnerCountryId: c.Defender));
                active.UnionWith(engaged);
                occupied.UnionWith(engaged);
                offshore.UnionWith(engaged);
                result[index] = d with
                {
                    Campaign = old with
                    {
                        Engaged = engaged,
                        Theatre = theatre,
                        Commands = old.Commands == null ? null : [.. old.Commands.Value.Select(order =>
                        {
                            var battle = d.Battles.FirstOrDefault(b => b.Id == order.Battle && b.Line?.On == date);
                            var supplied = battle?.Line?.Side(d.Initiator == d.SideA ? ConflictSide.A : ConflictSide.B);
                            var present = battle != null && forces[order.Country].Composition?.Formations?.Any(g =>
                                g.Mission?.Lift is { Arrived: true } l && l.LandingBattle == order.Battle) == true;
                            var balance = sea && engaged.Contains(order.Country) ? theatre!.SeaBalance : order.Theatre.SeaBalance;
                            return order with
                            {
                                Theatre = order.Theatre with { SeaBalance = balance },
                                Days = order.Days + (present ? 1 : 0),
                                Site = !present ? order.Site : Develop(order.Site, Conditions(order.Site, date, balance),
                                    supplied is { Delivery: >= .2, Isolation: 0 }, balance)
                            };
                        })],
                        // The engagement draw selected opposing contingents that have arrived.
                        // Air transport by itself does not make their fight an air operation.
                        ExpeditionGroundDays = old.ExpeditionGroundDays + (!engaged.IsEmpty && !sea && !air ? 1 : 0),
                        AirDays = old.AirDays + (air ? 1 : 0),
                        LandingDays = old.LandingDays + (landed ? 1 : 0),
                        MaritimeDays = old.MaritimeDays + (sea ? 1 : 0)
                    },
                    AllQuietSince = engaged.IsEmpty ? d.AllQuietSince : null
                };
            }
        }
        return result.ToImmutable();
    }
}
