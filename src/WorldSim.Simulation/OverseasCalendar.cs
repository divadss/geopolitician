using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Off-map campaigns share a roster and a peace process. They never create
// a territorial claim, a synthetic map location or a player movement order.
internal sealed partial class OverseasCalendar(Scenario scenario)
{
    // A first combat lift must be able to field the same squad as a
    // follow-up lift. Loading a booked squad may still take several days.
    private const int MinimumLandingParty = CampaignModel.SquadSize;

    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    // Rank only units that can actually release a viable contingent. Existing
    // detachments are charged to the same parent even on other routes.
    internal static int Embarkable(ArmyFormation unit, long attached, double reserve, bool relief)
    {
        var retained = Math.Ceiling((unit.Personnel + attached) * reserve);
        var tranche = (relief ? 2L : 1L) * unit.Personnel / 5;
        return (int)Math.Clamp(unit.Personnel - retained, 0, tranche);
    }

    private readonly Dictionary<string, int> _capacity = scenario.Countries.Where(Microstates.Includes)
        .SelectMany(c => c.Regions).ToDictionary(r => r.Id, Microstates.Capacity);
    private readonly HashSet<string> _coast = (scenario.Security?.FormationNetwork?.LandingRegions() ?? []).ToHashSet();
    private readonly FormationRoutes? _routes = scenario.Security?.FormationNetwork is { } net ? new(scenario, net) : null;
    private readonly ILookup<string, string> _links = (scenario.Security?.FormationNetwork?.Links ?? [])
        .Where(l => !l.SeaCrossing && !l.FleetOnly).SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
        .ToLookup(x => x.Item1, x => x.Item2);

    private readonly IReadOnlyDictionary<string, CivilTerminal> _terminals = ScenarioIndex.For(scenario).Terminals;
    private readonly ILookup<string, CivilTerminal> _ports = Terminals(scenario);

    private static IEnumerable<CivilTerminal> RankedDepartures(IEnumerable<CivilTerminal> candidates,
        Func<CivilTerminal, (double Cost, int Secondary)> rank) =>
        candidates.OrderBy(rank).ThenBy(t => t.Id, StringComparer.Ordinal);

    // Only use a proven domestic route, not a foreign staging or receiving hub.
    internal string? ReplacementHub(DefenseState force, IReadOnlySet<string> safe)
    {
        if (force.Composition == null) return null;
        return ArmyFormations.For(force.Composition)
            .Where(g => g.Branch == MilitaryBranch.Land && g.Mission?.Lift is { Returning: false, Arrived: true })
            .GroupBy(g => _terminals.GetValueOrDefault(g.Mission!.Lift!.Terminal)?.RegionId)
            .Where(g => g.Key != null && safe.Contains(g.Key) && _owners.GetValueOrDefault(g.Key) == force.CountryId)
            .OrderByDescending(g => g.Sum(unit => unit.Personnel)).ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault()?.Key;
    }

    private static ILookup<string, CivilTerminal> Terminals(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode is "airport" or "port")
            .OrderByDescending(t => t.MonthlyCapacity.Passengers).ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToLookup(t => owners[t.RegionId]);
    }

    public static bool CanLift(Scenario scenario, string country)
    {
        var regions = ScenarioIndex.For(scenario).Countries[country].Regions;
        return scenario.Id == "world-2000" && scenario.Security?.FormationNetwork != null &&
            scenario.CivilTransport?.Terminals.Any(t => (t.Mode == "port" || t.Mode == "airport" &&
                t.MonthlyCapacity.Passengers > 0) && regions.Any(r => r.Id == t.RegionId)) == true;
    }

    public ImmutableArray<DisputeState> Link(ImmutableArray<DisputeState> disputes, SecurityState security,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (disputes.Any(d => d.WarSince >= date.AddDays(-1) && d.PeaceOn == null))
            disputes = [.. disputes.Select(d => OpeningOrder(d, security, date))];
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
                if (CeasefireNegotiations.General(d, security.CeasefireOffers, date)) return d;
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
            var initiators = group.SelectMany(x => x.Item.Members().Where(m => m.On <= date && m.Ally == x.Item.Initiator)
                .Select(m => m.CountryId).Prepend(x.Item.Initiator!)).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            var defenders = group.SelectMany(x => x.Item.Members().Where(m => m.On <= date && m.Ally != x.Item.Initiator)
                .Select(m => m.CountryId)).Except(initiators).Order(StringComparer.Ordinal).ToImmutableArray();
            foreach (var (i, w) in group)
                result[i] = w with { Campaign = w.Campaign! with { Initiators = initiators, Allies = defenders } };
        }
        var relations = BilateralDiplomacy.IndexDisputes(disputes, new HashSet<string>());
        var forces = security.Defense.ToDictionary(f => f.CountryId);
        bool SeaLead(string id) => forces.TryGetValue(id, out var f) && Fleet(f, date) > 0 &&
            f.Governance?.CanAuthorize != false && _ports[id].Any(p => p.Mode == "port" && !p.Caspian);
        bool Independent(DisputeState war) => IsMaritime(war) ||
            WarStrategyCalendar.Target(war, war.Initiator!) != null;
        bool Compatible(string a, string b)
        {
            var d = relations.GetValueOrDefault(BilateralDiplomacy.Key(a, b));
            if (disputes.Any(w => w.Opposes(a, b, date))) return false;
            var opening = BilateralDiplomacy.Opening(scenario.Security, a, b);
            var opinion = BilateralDiplomacy.Score(a, b, opening, d, security.DiplomaticRelations);
            return opinion.FromFirst >= 0 && opinion.FromSecond >= 0;
        }
        foreach (var (index, d) in disputes.Index().Where(x => NeedsRoster(x.Item))
            .OrderBy(x => x.Item.WarSince).ThenByDescending(x => SeaLead(x.Item.Initiator!))
            .ThenBy(x => x.Item.Id, StringComparer.Ordinal))
        {
            var attacker = d.Initiator!;
            var defender = attacker == d.SideA ? d.SideB : d.SideA;
            var members = d.Members().Where(m => m.On <= date).ToArray();
            var attacking = members.Where(m => m.Ally == attacker).Select(m => m.CountryId).Prepend(attacker).ToArray();
            var existing = result[index].Campaign ?? (Independent(d) ? null : result.FirstOrDefault(other => Eligible(other) && !Independent(other) &&
                (!SeaLead(attacker) || SeaLead(other.Initiator!)) && other.Campaign is { Destination: null, Operation: null } c &&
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

        bool NeedsRoster(DisputeState d) => Eligible(d) && (!DeploymentAuthorization.Restricted(d, d.Initiator!) &&
            d.Campaign == null ||
            d.Partners?.Any(m => m.On == date || m.LeftOn == date) == true || d.Councils?.Any(c => c.On == date && c.Activated) == true);
        bool Eligible(DisputeState d) => d.WarSince <= date && d.PeaceOn == null && (d.Battles.IsEmpty || d.Campaign != null) &&
            d.DomesticOpposition == null && d.SideA != d.SideB && (d.Initiator == d.SideA || d.Initiator == d.SideB);
    }

    private DisputeState Expedition(DisputeState d, SecurityState security, Dictionary<string, string> controllers,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (WarStrategyCalendar.Paused(d) || d.Campaign?.Theatre != null || d.Initiator is not { } attacker || d.WarSince is not { } since || d.PeaceOn != null ||
            d.DomesticOpposition != null || d.Battles.IsEmpty || date.DayNumber - since.DayNumber < 7 ||
            DeploymentAuthorization.Restricted(d, attacker) || DeploymentAuthorization.DefenceOnly(d, attacker) ||
            GeneralStaff.Holding(security.Defense.FirstOrDefault(f => f.CountryId == attacker)?.Council, date)) return d;
        var defender = attacker == d.SideA ? d.SideB : d.SideA;
        var target = WarStrategyCalendar.Target(d, attacker);
        var battle = d.Battles.OrderByDescending(b => b.RegionId == target).FirstOrDefault(b => b.LocalParties == null && b.ClosedOn == null &&
            b.CeasefireUntil == null && controllers.GetValueOrDefault(b.RegionId, _owners[b.RegionId]) == defender);
        if (battle == null)
            return d.Campaign?.Destination != null ? d with { Campaign = null } : d;
        if (d.Campaign == null && (!battle.Suspended || battle.ActiveDays > 0 && d.Chronicle is not { QuietDays: >= 14 })) return d;
        if (d.Campaign == null && FieldOperations.EnRoute(d, security.Defense.FirstOrDefault(f => f.CountryId == attacker), includePresent: true)) return d;
        var staging = (security.Stations?.Agreements ?? []).Where(p => p.Guest == attacker && p.Host != defender &&
            _links[battle.RegionId].Contains(p.Region) && p.Usable(MilitaryBranch.Land, date, security, controllers))
            .OrderByDescending(p => p.Support).FirstOrDefault();
        // An outlying island may have beaches but no fleet berth in the port graph.
        var island = scenario.Security?.FormationNetwork?.LandingCoasts == null && PopulationScope.Separate(defender, battle.RegionId) && !_links.Contains(battle.RegionId);
        var landing = (_coast.Contains(battle.RegionId) || island) && _ports[attacker].Any(t => t.Mode == "port") &&
            security.Defense.FirstOrDefault(f => f.CountryId == attacker)?.Composition?.Services
                .Any(s => s.Plan.Branch == MilitaryBranch.Navy && s.Plan.SurfaceFleet > 0) == true;
        var mode = staging != null ? "Transit" : landing ? "Amphibious" : "Air and naval";
        if (d.Campaign is { } old && old.Destination == battle.RegionId && old.StagingCountry == staging?.Host && old.StagingRegion == staging?.Region &&
            old.Operation == mode) return d;
        var members = d.Members().Where(m => m.On <= date).ToArray();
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
        // Most countries have no overseas work on a peaceful day. A lift or
        // returning transport still needs processing after its front closes.
        if ((fronts == null || fronts.TryGetNonEnumeratedCount(out var n) && n == 0) &&
            commitments.TryGetNonEnumeratedCount(out var count) && count == 0 &&
            force.ReturningLift is not { Length: > 0 } &&
            composition.Formations?.Any(g => g.Mission?.Lift != null) != true) return force;
        return MoveActive(force, composition, commitments, day, policy, authorized, date, events, fronts);
    }

    private DefenseState MoveActive(DefenseState force, MilitaryCompositionState composition, IEnumerable<OverseasCampaign> commitments,
        MovementDay day, DeploymentLogisticsPolicy? policy, bool authorized, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, IEnumerable<FormationFront>? fronts)
    {
        var profile = SettlementTimer.Detailed();
        HashSet<string>? withdrawals = null;
        foreach (var order in force.Operations?.Orders ?? [])
            if (order.Phase == "Withdraw") (withdrawals ??= []).Add(order.Battle);
        bool Withdrawing(string battle) => withdrawals?.Contains(battle) == true;
        var campaigns = commitments.Where(c => c.Destination == null && c.Operation != "Maritime" ||
            c.LandingBattle != null && !Withdrawing(c.LandingBattle) && c.Initiators.Contains(force.CountryId)).ToArray();
        // Assault troops must go through the shared beach roster. The defending
        // country can still fly reinforcements to a runway it controls.
        var allFronts = fronts as FormationFront[] ?? fronts?.ToArray() ?? [];
        var activeFronts = withdrawals == null ? allFronts : allFronts.Where(f => !Withdrawing(f.BattleId)).ToArray();
        var offshore = campaigns.Where(c => c.Theatre != null && c.LandingBattle != null).ToArray();
        var independent = offshore.Length == 0 ? activeFronts :
            activeFronts.Where(f => !offshore.Any(c => c.LandingBattle == f.BattleId)).ToArray();
        var relief = offshore.Length == 0 ? [] :
            activeFronts.Where(f => offshore.Any(c => c.LandingBattle == f.BattleId && c.Defender == force.CountryId)).ToArray();
        var gateways = new Dictionary<string, Gateway>();
        // All bridges and relief convoys have a landing battle. Only the
        // following commitments need partitioning to keep those without a
        // landing last, in their original dispatch order.
        var requested = new List<OverseasCampaign>(campaigns.Length);
        if (independent.Length > 0) requested.AddRange(Bridges(force, independent, day, gateways));
        if (relief.Length > 0) requested.AddRange(Bridges(force, relief, day, gateways, airOnly: true));
        if (independent.Length + relief.Length > 0)
            requested.AddRange(ReliefConvoys(force, relief.Length == 0 ? independent : independent.Concat(relief), day));
        foreach (var c in campaigns)
            if (c.LandingBattle != null) requested.Add(c);
        foreach (var c in campaigns)
            if (c.LandingBattle == null) requested.Add(c);
        var returning = new ReturnRoster(force.ReturningLift, date);
        profile.Next("overseas.gateways");
        if (requested.Count == 0 && composition.Formations?.Any(g => g.Mission?.Lift != null) != true) return returning.Close(force);
        // A guard may precede the regular request for the same battle.
        // Keep the original first occurrence for both rosters.
        Dictionary<string, int>? frontSlots = null;
        FormationFront Front(string? battle)
        {
            if (battle == null) return default;
            if (frontSlots == null && allFronts.Length >= 16)
            {
                frontSlots = new(allFronts.Length);
                for (int i = 0; i < allFronts.Length; i++) frontSlots.TryAdd(allFronts[i].BattleId, i);
            }
            if (frontSlots != null) return frontSlots.TryGetValue(battle, out var slot) ? allFronts[slot] : default;
            foreach (var f in allFronts)
                if (f.BattleId == battle) return f;
            return default;
        }
        Dictionary<string, OverseasCampaign>? byRequest = null;
        OverseasCampaign? Request(string key)
        {
            if (byRequest == null && requested.Count >= 16)
            {
                byRequest = new(requested.Count);
                foreach (var c in requested) byRequest.TryAdd(c.Id, c);
            }
            if (byRequest != null) return byRequest.GetValueOrDefault(key);
            foreach (var c in requested)
                if (c.Id == key) return c;
            return null;
        }
        RegionalOccupation? OccupationAt(string region)
        {
            foreach (var zone in day.Security.Occupations ?? [])
                if (zone.RegionId == region && zone.Controller == force.CountryId &&
                    !(zone.WithdrawalOn <= date || zone.CessionOn <= date)) return zone;
            return null;
        }
        string? CounterAt(string region)
        {
            foreach (var front in activeFronts)
                if (front.RegionId == region) return front.BattleId;
            return null;
        }
        bool ActiveLanding(string battle, string region)
        {
            foreach (var front in activeFronts)
                if (front.BattleId == battle && front.RegionId == region) return true;
            return false;
        }
        bool HasLine(string? battle)
        {
            foreach (var front in activeFronts)
                if (front.BattleId == battle && front.Condition != null) return true;
            return false;
        }

        CivilTerminal? DeparturePort(string site, string home, string? destination)
        {
            foreach (var t in _ports[force.CountryId])
                if (t.Mode == "port" && (t.RegionId == site || t.RegionId == home) &&
                    t.RegionId != destination && !t.Caspian && day.Available(t) > 0) return t;
            return null;
        }
        CivilTerminal? ReceivingPort(Gateway gateway)
        {
            foreach (var t in _byRegion[gateway.Terminal.RegionId])
                if (t.Mode == "port" && Controlled(t, gateway.Host, day) &&
                    !t.Caspian && day.Available(t) > 0) return t;
            return null;
        }

        var morning = ArmyFormations.For(composition);
        var groups = morning.ToBuilder();
        var landings = new Dictionary<string, int>();
        var surf = new Dictionary<string, Surf>();
        foreach (var c in requested)
        {
            if (c.Site == null || !c.Initiators.Contains(force.CountryId) || surf.ContainsKey(c.Id)) continue;
            var site = c.Site;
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
            surf.Add(c.Id, conditions);
        }
        var supported = new Dictionary<string, int>();
        foreach (var c in requested)
            if (c.Site is { } site && surf.TryGetValue(c.Id, out var conditions))
                supported[c.Id] = Supported(conditions, day.SupplyCapacity(site.Region), c.Initiators.Length,
                    force.DeploymentSupply?.At(site.Region));
        var manifest = LandingRoster.Capture(morning.AsSpan(), offshore, supported);
        var id = force.CountryId;
        var changed = false;
        var limit = policy == null ? 0d : DeploymentLogistics.MovementLimit(force, policy, date);
        var transport = NavalCapabilities.Read(scenario.Security!, force, date);
        var fleet = Fleet(force, date);
        var sustainment = new Dictionary<OverseasCampaign, double>(ReferenceEqualityComparer.Instance);
        double Sustainment(OverseasCampaign c)
        {
            // Most candidate bridges have never carried any equipment.
            // They have no theatre or route development to apply.
            var route = manifest.GetValueOrDefault(c.Id);
            if (c.Theatre == null && c.Operation is "Airlift" or "Sealift" && route?.Equipped != true) return 1;
            if (sustainment.TryGetValue(c, out var previous)) return previous;
            var access = c.Theatre is { } location
                ? .75 + (c.Initiators.Contains(id) ? .5 : -.5) * location.SeaBalance : 1;
            var factor = route?.Factor(access) ?? 1;
            var sustain = 1d;
            if (c.Theatre is { } zone && force.Sustainment is { } book && _routes != null &&
                c.Initiators.Contains(id) && route?.HasPort == true)
            {
                var km = PatrolDistance(id, zone.Coast, day);
                var reach = double.IsFinite(km) ? ConflictRecoveryCalendar.Reach(km, transport, book.FuelCoverage) : 0;
                sustain = (.12 + .88 * reach) * (1 - .35 * book.TransportLoad);
            }
            return sustainment[c] = Math.Min(4, BaseCapacity(c, route?.SupplyDays ?? 0) * factor * sustain);
        }
        double BaseCapacity(OverseasCampaign c, int supplyDays)
        {
            if (c.Theatre is { } theatre)
                return Math.Clamp(1 + Math.Min(1, (c.MaritimeDays + c.AirDays) / 18d) *
                    (c.Defender == id ? 2 : 1) + (c.Initiators.Contains(id) ? 1 : -1) * theatre.SeaBalance, 1, 3);
            if (c.Operation == "Transit" && c.StagingCountry != null)
                return 1 + Math.Min(2, supplyDays / 30d);
            if (c.Operation is not ("Amphibious" or "Relief")) return 1;
            var front = Front(c.LandingBattle);
            if (front.Limited || front.Condition is not { Delivery: >= .3, Isolation: 0 } side) return 1;
            return 1 + Math.Min(1, front.ActiveDays / 28d) * side.Delivery;
        }
        var dispatched = DeploymentLogistics.Dispatched(groups, date);
        var allowance = Math.Max(0, limit - dispatched);
        var foreignRoom = CampaignPolicy.AbroadRoom(day.Security, force, groups, _owners);
        bool Mandate(OverseasCampaign c) => day.CanDispatch(c, id) && (force.Governance?.CanAuthorize != false ||
            force.Governance.CanContinue && (c.Theatre?.AuthorizedBy == id ||
                groups.Any(g => g.Mission?.BattleId == c.Id && g.Mission.Lift is { Returning: false }) ||
                c.LandingBattle != null && fronts?.Any(f => f.BattleId == c.LandingBattle && f.ActiveDays > 0) == true));
        var spent = 0d;
        var repatriation = 0d;
        var local = day.Joint.Own(id, Aircraft(force, date, day));
        var aircraft = new AirliftPool(local, day.Joint.Leases(id), returning.Aircraft);
        AirLeg Flight(CivilTerminal from, CivilTerminal? to, string? region, bool cargo) =>
            new(from.Mode == "airport" && _routes != null && (to?.RegionId ?? region) is { } target
                ? AirDistance(from.RegionId, target) : 4500, cargo);
        double FlightCost(OverseasLift lift) =>
            _terminals.TryGetValue(lift.Terminal, out var from) && lift.ReceivingTerminal != null &&
            _terminals.TryGetValue(lift.ReceivingTerminal, out var to)
                ? aircraft.Cost(Flight(from, to, null, true)) : double.PositiveInfinity;
        var forward = ForwardBases(id, day);
        var departures = _ports[id].Concat(forward.Keys.SelectMany(region => _byRegion[region])).ToArray();
        var charter = _ports[id].Where(t => t.Mode == "port" && !t.Caspian && !t.SmallLanding && Origin(t))
            .Sum(t => (double)day.Available(t)) * (1.5 + DeploymentLogistics.NetworkGain(force));
        var merchant = force.Sustainment?.Capacity;
        charter *= merchant == null ? 1 : .22 + .78 * merchant.MerchantShare;
        if (day.Country(id) is { } treasury && force.ApprovedMonthlyBudget > 0)
        {
            var deficit = Math.Clamp(-treasury.BudgetBalance / (12 * force.ApprovedMonthlyBudget.Value), 0, 1);
            charter *= (1 - .2 * deficit) * (1 - .18 * (force.Sustainment?.TransportLoad ?? 0));
        }
        var sailing = morning.Where(g => g.Mission?.Lift is { Mode: "port", Returning: false }).ToArray();
        var wear = sailing.Length == 0 ? 0 : sailing.Average(g => Math.Clamp(g.Fatigue / 100, 0, 1));
        var navalRisk = force.Approaches?.Ports?.Select(MaritimeTrade.Insurance).DefaultIfEmpty().Max() ?? 0;
        var seaCost = 1.4 + navalRisk * (2 + 3 * transport.ConvoyEscort);
        var shippingService = (1 - .2 * force.FleetWear) * (1 - .14 * wear) * (1 - navalRisk * (1 - transport.ConvoyEscort)) *
            StrikeOperations.Shipping(force, date) * (.7 + .3 * (merchant?.FleetTraining ?? 1));
        var naval = Projection.For(transport, force.Sustainment, 1).Tons;
        var occupied = returning.Ships;
        var shipping = new SealiftCapacity(naval, charter, shippingService, occupied, returning.Charters);
        // Escort and turnaround constrain the share of civilian shipping
        // available for a sustained supply service through friendly terminals.
        var convoySpace = Math.Max(0, (naval + Math.Min(charter, naval)) * shippingService - occupied);
        var bridgeLift = new BridgeTransport(aircraft.Rotations * BridgeTransport.AirPayload, convoySpace * BridgeTransport.SeaPayload, FlightCost);
        foreach (var group in groups)
        {
            // Once troops are ashore, replacement cargo still needs the
            // entire route, including the port and road behind the column.
            if (group.Mission is not { Lift: { Arrived: true } lift } mission || Request(mission.BattleId) is not { } campaign)
            {
                bridgeLift.Reserve(group);
                continue;
            }
            var ready = _terminals.TryGetValue(lift.Terminal, out var dockSite) && Origin(dockSite) &&
                (lift.Mode == "airport" ? aircraft.Seats > 0 : fleet > 0);
            var route = ready ? ResupplyRoute(id, campaign, lift, day,
                gateways.TryGetValue(mission.BattleId, out var gateway) ? gateway : null) : null;
            bridgeLift.Reserve(group, route);
        }
        day.Bridges[id] = bridgeLift;
        aircraft.ReserveSupply((int)Math.Ceiling(bridgeLift.AirReserved / BridgeTransport.AirPayload));
        var reserved = (int)Math.Ceiling(bridgeLift.SeaReserved / BridgeTransport.SeaPayload);
        shipping.Book(reserved, portTransfer: true);
        Projection? projection = null;
        Dictionary<(string Port, string Target), Passage>? itineraries = null;
        var parallel = requested.Count(c => c.Initiators.Contains(id) && (c.Theatre != null || c.Operation == "Amphibious"));
        Projection ProjectionToday() => projection ??= Projection.For(transport, force.Sustainment, parallel);
        Passage? Itinerary(OverseasCampaign c, CivilTerminal port)
        {
            if (_routes == null || port.Mode != "port" ||
                (c.Theatre?.Coast ?? (c.Operation == "Amphibious" ? c.Destination : null)) is not { } target ||
                !c.Initiators.Contains(id)) return null;
            var key = (port.RegionId, target);
            itineraries ??= [];
            if (itineraries.TryGetValue(key, out var route)) return route;
            return itineraries[key] = Voyage(port.RegionId, target, ProjectionToday(), day.NavalSites(day.Security.Stations, id, date), day.Security, id);
        }
        double Sailing(CivilTerminal from, CivilTerminal to) =>
            _routes == null ? 0 : SeaPassages.Sailing(scenario, _routes, day.Security, id, from.RegionId, to.RegionId);
        int CrossingDays(CivilTerminal from, CivilTerminal? to, string? destination) =>
            to != null && from.Mode == "port" && _routes != null ? SailingDays(Sailing(from, to)) : TravelDays(from, to, destination);
        int Outbound(OverseasCampaign c, CivilTerminal from, CivilTerminal? to = null) =>
            to == null && Itinerary(c, from) is { } route ? route.Days : CrossingDays(from, to, c.Destination ?? c.Theatre?.Coast);
        double Deck(OverseasCampaign c, CivilTerminal port)
        {
            if (Itinerary(c, port) is not { } route) return shipping.Available;
            var km = route.Longest;
            // Short crossings can supplement military decks with local ferries,
            // but civilian terminals cannot provide unlimited assault capacity.
            var deck = ProjectionToday();
            var coastal = Math.Clamp(1 - km / 800, 0, 1) * Math.Min(shipping.FreeCharter, 800 + deck.Tons * .08);
            return Math.Max(0, deck.Capacity(km, c.SeaBalance) + coastal - shipping.NavalUsed);
        }
        int Sealift(OverseasCampaign c)
        {
            if (c.Site == null || !surf.TryGetValue(c.Id, out var coast) || coast.SupplyTons == null) return shipping.Available;
            var protection = transport.ConvoyEscort;
            return Math.Min(shipping.Available, AssaultLift(fleet, protection, shipping.FreeCharter, shippingService,
                shipping.NavalUsed, c.Site.WorkDays, c.SeaBalance));
        }
        void Book(CivilTerminal site, CivilTerminal? receiving, int passengers, int freight, int days, AirLeg flight)
        {
            if (passengers + freight <= 0) return;
            var arrival = date.AddDays(Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber, 2 * days + 1));
            if (site.Mode == "airport")
            {
                var booking = aircraft.Book(flight, new(site.Mode, arrival, passengers, freight, site.Id), day.Joint);
                if (booking.Domestic != null) returning.Book(booking.Domestic);
                if (booking.PaidSlots > 0 && policy != null)
                    spent += booking.PaidSlots * policy.DailyCostMillionsPerThousand / 1000;
                return;
            }
            returning.Book(new(site.Mode, arrival, passengers, freight, site.Id)
            { CharteredSlots = shipping.Book(passengers + freight, portTransfer: receiving?.Mode == "port") });
        }

        bool Origin(CivilTerminal t) => (Controlled(t, id, day) || forward.TryGetValue(t.RegionId, out var host) && Controlled(t, host, day)) &&
            (t.Mode != "port" || scenario.Security?.FormationNetwork?.InlandPorts?.Contains(t.RegionId) != true);
        var recalled = RecallReserve(force.Deployment, groups, date);
        // Evacuate one exhausted detachment at a time through the ordinary
        // return process. Neither a blocked beach nor an island garrison can
        // be teleported into the reserve.
        if (recalled == null && shipping.Available > 0)
        {
            var evacuate = sailing.Where(g => g.Mission!.Lift!.Arrived && g.Fatigue > 72 &&
                _owners.GetValueOrDefault(g.Mission.RegionId) != id && !day.Blocked(g.Mission.RegionId) &&
                force.DeploymentSupply?.At(g.Mission.RegionId) is { ConsecutiveShortfallDays: >= 14, Coverage: < .25 } &&
                g.Personnel + g.Mission.Lift.Cargo <= shipping.Available).MaxBy(g => g.Fatigue);
            if (evacuate?.Mission?.Lift is { } evacuation && _terminals.TryGetValue(evacuation.Terminal, out var homeDock) &&
                day.Open(homeDock) && day.Available(homeDock) >= evacuate.Personnel + evacuation.Cargo)
            {
                recalled = evacuate.Id;
                var days = Math.Max(1, evacuation.VoyageDays);
                var count = evacuate.Personnel + evacuation.Cargo;
                day.Reserve(homeDock, count, evacuate.Mission.BattleId);
                returning.Book(new("port", date.AddDays(2 * days), evacuate.Personnel, evacuation.Cargo, homeDock.Id)
                { CharteredSlots = shipping.Book(count, portTransfer: true) });
            }
        }
        // A split leaves a new offshore reserve for the next day.
        var retained = new Dictionary<string, int>();
        var morningCount = groups.Count;
        var indexed = morningCount;
        Dictionary<string, Berth>? loading = null;
        void ObserveLoad(ArmyFormation unit, int delta)
        {
            if (unit.Mission?.Lift is not { Returning: false, Arrived: false, Loaded: > 0 } current) return;
            if (!loading!.TryGetValue(current.Terminal, out var dock)) loading[current.Terminal] = dock = new();
            dock.Change(unit, delta);
        }
        bool HullAvailable(string terminal)
        {
            if (loading == null)
            {
                loading = [];
                foreach (var unit in groups) ObserveLoad(unit, 1);
                indexed = groups.Count;
            }
            return loading.TryGetValue(terminal, out var dock) ? dock.CanSail(fleet) : fleet > 0;
        }
        ArmyFormation? priorLoad = null;
        profile.Next("overseas.prepare");
        for (var i = 0; i < morningCount; i++)
        {
            if (loading != null)
            {
                if (priorLoad != null && !ReferenceEquals(priorLoad, groups[i - 1]))
                {
                    ObserveLoad(priorLoad, -1);
                    ObserveLoad(groups[i - 1], 1);
                }
                while (indexed < groups.Count) ObserveLoad(groups[indexed++], 1);
            }
            else indexed = groups.Count;
            var group = priorLoad = groups[i];
            if (group.Mission is not { Lift: { } lift } mission) continue;
            // The control ledger is posted after movements. Keep arriving troops in
            // place over that boundary, then release surplus by whole detachments.
            if (authorized && lift is { Arrived: true, LandingBattle: { } securedBattle } &&
                _owners.GetValueOrDefault(mission.RegionId) != id)
            {
                var zone = OccupationAt(mission.RegionId);
                var victory = zone == null && day.Yesterday(day.Security, date).Won.Contains((securedBattle, id));
                if (victory) continue;
                if (zone != null)
                {
                    var area = ScenarioIndex.For(scenario).Regions[zone.RegionId];
                    var needed = OccupationSecurity.Required(area, zone.Resistance);
                    var held = retained.GetValueOrDefault(zone.RegionId);
                    var counter = CounterAt(zone.RegionId);
                    if (held < needed || counter != null)
                    {
                        retained[zone.RegionId] = held + group.Personnel;
                        var supply = force.DeploymentSupply?.At(area.Id)?.Coverage ?? .25;
                        groups[i] = group with
                        {
                            Mission = mission with
                            {
                                Defending = true,
                                Lift = lift with
                                {
                                    LandingBattle = counter ?? zone.BattleId,
                                    Sustainment = Math.Clamp(supply * (zone.Disrupted ? .65 : 1), .05, 1)
                                }
                            }
                        };
                        changed = true;
                        continue;
                    }
                }
            }
            var request = Request(mission.BattleId);
            // A convoy still on its sea/air leg can divert to a new authorised hub.
            // Never move a column already on the ground back aboard for free.
            if (request != null && !lift.Returning && lift.Loaded > 0 && lift.Remaining > (lift.Onward?.Length ?? 0) &&
                lift.ReceivingTerminal is { } lost && gateways.TryGetValue(request.Id, out var diversion) &&
                (diversion.Terminal.Id != lost || !diversion.Road.SequenceEqual(lift.Onward ?? [])) &&
                _terminals.TryGetValue(lift.Terminal, out var start) && start.Mode == diversion.Terminal.Mode &&
                (start.Mode != "airport" || aircraft.CanReach(Flight(start, diversion.Terminal, null, false))) && day.Available(diversion.Terminal) > 0)
            {
                CivilTerminal? dockTo = null;
                if (lift.Freight is { } freight && _terminals.TryGetValue(freight.Terminal, out var source))
                    foreach (var t in _byRegion[diversion.Terminal.RegionId])
                    {
                        if (t.Mode != source.Mode || t.Caspian || !Controlled(t, diversion.Host, day) || day.Available(t) <= 0 ||
                            source.Mode == "airport" && !aircraft.CanReach(Flight(source, t, null, true))) continue;
                        dockTo = t;
                        break;
                    }
                var diverted = Divert(lift, diversion, dockTo, date);
                if (!ReferenceEquals(diverted, lift))
                {
                    lift = diverted;
                    groups[i] = group with { Mission = mission with { Lift = lift } };
                    changed = true;
                }
            }
            // Loss of runway access prevents new flights. It cannot recall
            // an equipped island guard already on the ground during the assault.
            if (request == null && authorized && lift is { Equipped: true, Returning: false, Mode: "airport", LandingBattle: not null } &&
                ActiveLanding(lift.LandingBattle, mission.RegionId) &&
                !_links.Contains(mission.RegionId) && _owners.GetValueOrDefault(mission.RegionId) == id &&
                day.Controllers.GetValueOrDefault(mission.RegionId, id) == id) continue;
            var keep = !lift.Returning && !CampaignViability.Stuck(lift, date) && group.Id != recalled && authorized && request != null && !day.Blocked(mission.RegionId) &&
                (request.Theatre == null || lift.LandingBattle == null ||
                    lift.LandingBattle == request.LandingBattle || lift.LandingBattle == request.PortBattle) &&
                (request.PortBattle == null || request.Site is { } siteOfLanding &&
                    (!request.Initiators.Contains(id) || day.Controllers.GetValueOrDefault(siteOfLanding.Region) == id &&
                        !day.Severed(id).Contains(siteOfLanding.Region) && !day.Blocked(siteOfLanding.Region))) &&
                (lift.Loaded >= lift.RequiredLoad(group.Personnel) ||
                    _terminals.TryGetValue(lift.Terminal, out var embark) && Origin(embark)) &&
                (lift.Approach == null || OpenRoad(lift.Approach.Value, 0, id, day, lift.LandingBattle)) &&
                Reception(id, request, lift, day) &&
                (DeploymentLogistics.CanDeploy(force, mission.RegionId, date) && limit > 0 ||
                    lift.Arrived && HasLine(lift.LandingBattle));
            if (!keep && !lift.Returning)
            {
                // Charge once on departure. A cancelled, partially loaded journey
                // only incurs expenses for the share that travelled.
                repatriation += Math.Min(lift.Loaded + (lift.Freight?.Loaded ?? 0), group.Personnel + lift.Cargo) *
                    (policy?.DailyCostMillionsPerThousand ?? 0) / 1000 * (lift.Mode == "airport" ? 3 : seaCost);
                lift = Recall(lift);
            }
            if (lift.Returning)
            {
                groups[i] = lift.Remaining <= 1
                    ? group with { Mission = null, RestUntil = ArmyFormationOperations.RecoveryUntil(group, date) }
                    : group with { Mission = mission with { Lift = lift with { Remaining = lift.Remaining - 1 } } };
                changed = true;
                continue;
            }
            var campaign = request!;
            var assaultSite = surf.TryGetValue(campaign.Id, out var shore);
            // The column regroups on land. Ships already at sea and separately
            // booked equipment can still make progress while its troops recover.
            var regrouping = StrikeOperations.RestingOrSuppressed(group, date);
            if (lift.Approach is { Length: > 0 } approach)
            {
                if (regrouping) continue;
                var (remaining, progress) = AdvanceTransfer(approach.Length, approach, group.Personnel + lift.Cargo, day,
                    lift.RoadProgress, lift.AdvancedOn ?? lift.OrderedOn);
                if (remaining < approach.Length || progress > lift.RoadProgress)
                {
                    lift = lift with
                    {
                        AdvancedOn = date,
                        RoadProgress = progress,
                        MarchedDays = lift.MarchedDays + approach.Length - remaining,
                        Approach = remaining == 0 ? null : remaining < approach.Length ? approach.RemoveAt(0) : approach
                    };
                    groups[i] = group with { Mission = mission with { Lift = lift } };
                    changed = true;
                }
                continue;
            }
            if (lift.Arrived)
            {
                var coverage = force.DeploymentSupply?.At(mission.RegionId)?.Coverage ?? 0;
                var days = SupplyDays(lift, coverage, bridgeLift.SupplyRoute(group) != null);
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
                    var beach = manifest[campaign.Id];
                    var coverage = force.DeploymentSupply?.At(theatre.Coast)?.Coverage ?? 1;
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
            var load = lift.RequiredLoad(group.Personnel);
            if (!wasPresent && lift.Loaded < load)
            {
                if (regrouping) continue;
                var site = _terminals[lift.Terminal];
                // Marches can converge after dispatch. Only the column starting
                // to load claims a hull, and it must wait for partial loads.
                if (site.Mode == "port" && lift.Loaded == 0 &&
                    !HullAvailable(site.Id)) continue;
                var space = (int)Math.Min(load - lift.Loaded, allowance);
                var receiving = lift.ReceivingTerminal == null ? null : _terminals[lift.ReceivingTerminal];
                var cargoOnly = lift.Loaded >= group.Personnel;
                var flight = Flight(site, receiving, campaign.Destination, cargoOnly);
                if (site.Mode == "airport" && !cargoOnly) space = Math.Min(space, group.Personnel - lift.Loaded);
                space = Math.Min(space, site.Mode == "airport" ? aircraft.Room(flight) : Sealift(campaign));
                if (receiving != null) space = Math.Min(space, day.Available(receiving));
                var amount = day.Load(site, space, mission.BattleId);
                if (amount == 0) continue;
                day.Reserve(receiving, amount, mission.BattleId);
                var passengers = Math.Min(amount, Math.Max(0, group.Personnel - lift.Loaded));
                Book(site, receiving, passengers, amount - passengers, lift.Remaining - (lift.Onward?.Length ?? 0), flight);
                allowance -= amount;
                spent += amount * policy!.DailyCostMillionsPerThousand / 1000 * (lift.Mode == "airport" ? 3 : seaCost);
                lift = lift with { Loaded = lift.Loaded + amount, Terminal = site.Id };
            }
            else if (!wasPresent && !portColumn && assaultSite && campaign.Operation is ("Amphibious" or "Relief") && lift.Remaining == 1)
            {
                var region = campaign.Site!.Region;
                var present = manifest[campaign.Id].Disembarked;
                var room = Math.Max(0, supported[campaign.Id] - present);
                var landed = campaign.SeaBalance <= -.5 ? 0 :
                    day.Unload(region, false, Math.Min(room, group.Personnel - lift.Unloaded), shore.People);
                manifest[campaign.Id].Disembarked = present + landed;
                var unloaded = lift.Unloaded + landed;
                lift = lift with { Unloaded = unloaded, Remaining = unloaded >= group.Personnel ? 0 : 1 };
                if (lift.Arrived) lift = UnloadCargo(lift, campaign.Site, shore, day);
            }
            else if (!wasPresent && (!regrouping || lift.RoadRegion == null))
            {
                var leg = AdvanceTransfer(lift.Remaining, lift.Onward, load, day,
                    lift.RoadProgress, lift.AdvancedOn ?? lift.OrderedOn);
                lift = lift with { Remaining = leg.Remaining, RoadProgress = leg.Progress };
            }

            // Once the personnel have embarked, their equipment can follow by
            // another carrier. It has its own clock and competes for actual slots.
            if (lift.Loaded >= load && lift.Freight is { Remaining: > 0 } cargo &&
                Reception(id, campaign, lift, day, cargo))
            {
                if (cargo.Loaded >= lift.Cargo)
                {
                    var leg = AdvanceTransfer(cargo.Remaining, lift.Onward, lift.Cargo, day,
                        cargo.RoadProgress, lift.AdvancedOn ?? lift.OrderedOn);
                    cargo = cargo with { Remaining = leg.Remaining, RoadProgress = leg.Progress };
                }
                // A column already on the line can outlive its deployment
                // budget. Keep cargo in transit moving, but do not load or
                // charge another shipment without funded transport.
                else if (policy != null && allowance >= 1 && _terminals.TryGetValue(cargo.Terminal, out var dock) && Origin(dock) &&
                    (dock.Mode != "port" || fleet > 0))
                {
                    var receiving = cargo.ReceivingTerminal == null ? null : _terminals.GetValueOrDefault(cargo.ReceivingTerminal);
                    var spare = (int)Math.Min(lift.Cargo - cargo.Loaded, allowance);
                    var flight = Flight(dock, receiving, campaign.Destination, true);
                    spare = Math.Min(spare, dock.Mode == "airport" ? aircraft.Room(flight) : shipping.Available);
                    if (receiving != null) spare = Math.Min(spare, day.Available(receiving));
                    var volume = day.Load(dock, spare, mission.BattleId);
                    day.Reserve(receiving, volume, mission.BattleId);
                    Book(dock, receiving, 0, volume, cargo.Remaining - (lift.Onward?.Length ?? 0), flight);
                    spent += volume * policy.DailyCostMillionsPerThousand / 1000 * (dock.Mode == "airport" ? 3 : seaCost);
                    allowance -= volume;
                    cargo = cargo with { Loaded = cargo.Loaded + volume };
                }
                lift = lift with { Freight = cargo };
            }
            if (lift.Loaded > mission.Lift!.Loaded || lift.Remaining < mission.Lift.Remaining ||
                lift.Unloaded > mission.Lift.Unloaded || lift.RoadProgress > mission.Lift.RoadProgress ||
                lift.Freight?.Loaded > mission.Lift.Freight?.Loaded || lift.Freight?.Remaining < mission.Lift.Freight?.Remaining ||
                lift.Freight?.RoadProgress > mission.Lift.Freight?.RoadProgress)
                lift = lift with { AdvancedOn = date };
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

        profile.Next("overseas.transfer");
        if (authorized && limit > 0)
        {
            foreach (var campaign in campaigns.Where(c => c.PortBattle != null && c.Initiators.Contains(id)))
            {
                var front = activeFronts.FirstOrDefault(f => f.BattleId == campaign.PortBattle);
                if (front.Commitment > 0 && Mandate(campaign))
                    changed |= MarchToPort(groups, campaign, front, force, day);
            }
            var stations = day.Stations(_owners, id);
            foreach (var staging in forward.Keys)
                if (departures.Any(t => t.RegionId == staging && Origin(t))) stations.Add(staging);
            var approachTo = Approaches(id, day, stations);
            var support = DeploymentLogistics.Remaining(force, policy!, date, groups, allFronts, 1);
            var ranks = new Dictionary<string, int>();
            day.RankTerminals(departures, ranks);
            var usable = departures.Where(Origin).ToArray();
            var origins = gateways.Count > 1 ? usable.Select(t => t.RegionId).ToHashSet() : null;
            var ranked = new Dictionary<(string Terminal, string? Exclude), CivilTerminal[]>();
            var busiest = usable.GroupBy(t => t.Mode).Select(g =>
                g.Where(t => CapacityAt(t) > 0).OrderByDescending(CapacityAt).Take(3).ToArray()).ToArray();
            var assaults = Math.Max(1, requested.Count(x => x.Operation is "Amphibious" or "Relief"));
            int CapacityAt(CivilTerminal t) => ranks[t.Id];
            int DeliveryDays(CivilTerminal port, OverseasCampaign campaign) =>
                Outbound(campaign, port) + (int)Math.Ceiling(Math.Min(4000, limit * .45) / CapacityAt(port));
            IEnumerable<CivilTerminal> Departures(OverseasCampaign c)
            {
                // Loading and reservation updates finish before this pass.
                // A front can exclude its own region from the departure list.
                // Different inland fronts otherwise share a hub's ranking.
                if (gateways.TryGetValue(c.Id, out var gateway))
                {
                    var key = (gateway.Terminal.Id, c.Destination != null && origins?.Contains(c.Destination) == false
                        ? null : c.Destination);
                    if (ranked.TryGetValue(key, out var choices)) return choices;
                    return ranked[key] = [.. RankedDepartures(usable.Where(t => t.Mode == gateway.Terminal.Mode && t.RegionId != gateway.Terminal.RegionId &&
                            t.RegionId != c.Destination && CapacityAt(t) > 0 &&
                            (t.Mode != "airport" || aircraft.Room(Flight(t, gateway.Terminal, null, false)) > 0) &&
                            (t.Mode != "port" || fleet > 0 && !t.Caspian && double.IsFinite(Sailing(t, gateway.Terminal)))),
                        t => (CrossingDays(t, gateway.Terminal, null) + 1000d / CapacityAt(t), 0))];
                }
                // The busiest port can be on a detached island. Try other
                // reachable berths before declaring a transport shortage.
                if (c.Theatre is { } location)
                    return usable.Where(t => t.Mode == "port" && !t.Caspian &&
                            t.RegionId != location.Coast && CapacityAt(t) > 0)
                        .OrderBy(t => Outbound(c, t) + Math.Min(12000, limit * .5) / CapacityAt(t))
                        .ThenBy(t => t.Id, StringComparer.Ordinal);
                if (c.Operation is not ("Amphibious" or "Relief"))
                    return busiest.SelectMany(g => g.Take(c.MaritimeDays >= 30 || c.AirDays >= 30 || c.Operation == "Transit" ? 3 : 1));
                // Minimise time to deliver the first echelon, including queues at origin.
                return RankedDepartures(usable.Where(t => t.Mode == "port" && t.RegionId != c.Destination &&
                        !PopulationScope.Separate(id, t.RegionId) && CapacityAt(t) > 0),
                    t => (DeliveryDays(t, c), -CapacityAt(t)));
            }
            var detached = new Dictionary<string, long>();
            var reserves = new EmbarkationRanks(_routes);
            var convoys = new Convoys(day);
            var assembly = new Dictionary<string, List<ArmyFormation>>();
            var failedSites = new HashSet<(string Battle, string Site)>();
            void Track(ArmyFormation g)
            {
                convoys.Track(g);
                if (g.Mission?.Lift is { Returning: true } lift) failedSites.Add((g.Mission.BattleId, lift.Terminal));
            }
            foreach (var g in groups)
            {
                Track(g);
                if (FormationDeployments.Staged(g) && g.Movement == null && g.RegionId == g.Mission!.RegionId &&
                    StrikeOperations.OnDuty(g, date))
                {
                    if (!assembly.TryGetValue(g.RegionId, out var waiting)) assembly[g.RegionId] = waiting = [];
                    waiting.Add(g);
                }
                if (g.DetachmentOf is { } parent) detached[parent] = detached.GetValueOrDefault(parent) + g.Personnel;
                else if (FieldOperations.AvailableReserve(g, date, minimum: 1) && !day.Blocked(g.Home) &&
                    day.Controllers.GetValueOrDefault(g.Home, _owners[g.Home]) == id && !day.Contested.Contains(g.Home) &&
                    !day.Severed(id).Contains(g.Home) && DeploymentLogistics.CanDeploy(force, g.Home, date))
                    reserves.Add(g);
            }
            profile.Next("overseas.rank");
            foreach (var c in requested)
            {
                if (c.PortBattle != null) continue;
                if (!Mandate(c))
                {
                    day.BlockDispatch(id, c.LandingBattle ?? c.Id, day.Paused(c) ? "Operational pause" : "New mandate required");
                    continue;
                }
                var candidates = Departures(c);
                var sites = failedSites.Count == 0 ? candidates as CivilTerminal[] ?? candidates.ToArray() :
                    candidates.OrderBy(site => failedSites.Contains((c.Id, site.Id))).ToArray();
                if (sites.Length > 1 && force.AssemblyFor(c.Defender) is { LiftReady: > 0 } preparedLift)
                    sites = sites.OrderBy(site => failedSites.Contains((c.Id, site.Id)))
                        .ThenByDescending(site => preparedLift.Sites.Contains(site.RegionId)).ToArray();
                if (sites.Length == 0) day.BlockDispatch(id, c.LandingBattle ?? c.Id, "No open departure terminal");
                var reserve = force.Operations?.Reserve ?? .25;
                // Replacements can use follow-up waves. Evaluate readiness against
                // the deliveries for this route, including the previous departure.
                int Available(ArmyFormation unit, long attached, int delivered) => Embarkable(unit, attached,
                    ExpeditionReserve(unit, reserve), c.Operation == "Relief" && delivered == 0 ||
                    delivered > 0 && MilitaryAccounting.Reservist(unit));
                Dictionary<string, ArmyFormation> AtPort(int delivered) =>
                    reserves.AtPort(unit => PopulationScope.Separate(id, unit.Home) ? 0 :
                        Available(unit, detached.GetValueOrDefault(unit.Id), delivered));
                Dictionary<string, ArmyFormation>? ready = null;
                // Keep the normal three choices. If none can load a column,
                // look beyond disconnected ports and airfields for one viable
                // route. Every fallback faces the same capacity and access checks.
                var fallback = c.Theatre == null && (gateways.ContainsKey(c.Id) || c.Operation is "Amphibious" or "Relief");
                var departed = false;
                for (var siteIndex = 0; siteIndex < sites.Length; siteIndex++)
                {
                    if (siteIndex >= 3 && fallback && departed) break;
                    var site = sites[siteIndex];
                    void Block(string cause) => day.BlockDispatch(id, c.LandingBattle ?? c.Id, cause);
                    if (c.StagingCountry != null && day.Permission(id, c.StagingCountry, false, null, c.LandingBattle) == null)
                    {
                        Block("Host withheld transit");
                        continue;
                    }
                    if (c.Operation is "Amphibious" or "Relief" &&
                        (site.Mode != "port" || site.RegionId == c.Destination || fleet <= 0))
                    {
                        Block("No eligible sealift");
                        continue;
                    }
                    var bridge = gateways.TryGetValue(c.Id, out var gateway);
                    var receiving = bridge ? gateway.Terminal : c.Operation == "Transit" ? ReceivingSite(c, site.Mode, day) : null;
                    var flight = Flight(site, receiving, c.Destination, false);
                    var deckSpace = site.Mode == "port" ? Deck(c, site) : 0;
                    if ((site.Mode == "airport" ? aircraft.Room(flight) : Math.Min(Sealift(c), deckSpace)) <= 0 || c.Destination != null && day.Blocked(c.Destination))
                    {
                        Block(c.Destination != null && day.Blocked(c.Destination) ? "Destination closed" :
                            site.Mode == "port" ? "Shipping capacity" : "Aircraft capacity");
                        continue;
                    }
                    if (bridge && day.Available(gateway.Terminal) <= 0 ||
                        c.Operation == "Transit" && receiving == null)
                    {
                        Block("No receiving terminal");
                        continue;
                    }
                    var sentByMode = convoys.Route(c.Id, site.Mode);
                    var berth = convoys.Site(c.Id, site.Mode, site.Id);
                    var wave = limit / (2 * requested.Count);
                    // Reuse a berth once the previous wave and its equipment are
                    // loaded. Sailing columns still count against funding and lift.
                    var assault = c.Operation is "Amphibious" or "Relief";
                    var delivered = sentByMode.People;
                    if (bridge || assault || c.Operation == "Transit")
                    {
                        if (site.Mode == "port" ? !berth.CanSail(fleet) :
                            !berth.CanBoard)
                        {
                            Block("Transfer slots occupied");
                            continue;
                        }
                        var target = bridge || c.Operation == "Transit" ? wave * Sustainment(c) : wave;
                        if (assault && c.Destination != null && !_capacity.ContainsKey(c.Destination))
                        {
                            var front = Front(c.LandingBattle);
                            var beach = Perimeter(_beachCapacity[c.Destination], front.ActiveDays, front.Condition?.Delivery ?? 0, 0, front.Limited)
                                / Math.Max(1, c.Initiators.Length);
                            beach = ShoreCapacity(beach, front.ActiveDays, front.Condition?.Delivery ?? 0,
                                c.SeaBalance, day.HeldPort(id, c.Destination) ||
                                c.Operation == "Relief" && c.Site == null && _byRegion[c.Destination].Any(t =>
                                    t.Mode == "port" && !t.Caspian && !t.SmallLanding && day.Open(t)),
                                supported.GetValueOrDefault(c.Id, int.MaxValue));
                            var depth = 1 + Math.Min(5, front.ActiveDays / 28d) * (front.Condition?.Delivery ?? 0);
                            target = Math.Min(beach, limit * .9 * depth * Sustainment(c) / assaults);
                            if (front.Commitment > 0)
                            {
                                var elsewhere = convoys.Elsewhere(c.Id, c.LandingBattle);
                                target = Math.Min(target, front.Commitment * (force.ActivePersonnel ?? 0) - elsewhere);
                            }
                        }
                        if (bridge)
                        {
                            var request = Front(c.LandingBattle);
                            var committed = convoys.Committed(request.BattleId);
                            var deficit = request.Commitment * (force.ActivePersonnel ?? 0) - committed;
                            var pipeline = limit * (site.Mode == "airport" ? 1.5 : 3) * Sustainment(c);
                            target = Math.Min(delivered + deficit, Math.Max(target, pipeline));
                        }
                        // Send a smaller first lift on long routes. Large loading queues
                        // must not delay every soldier until the last berth is free.
                        var tranche = assault ? Math.Min(limit * .5, target / 2) : target;
                        if (assault && c.Destination != null && Outbound(c, site, receiving) >= 10)
                            tranche = Math.Min(tranche, Math.Min(4000 + 8000 * Math.Clamp((fleet - 2) / 10, 0, 1),
                                day.Available(site) * 4d));
                        wave = Math.Min(target - delivered, tranche);
                    }
                    else if (sentByMode.Count > 0 && (c.Theatre == null ||
                        !berth.CanSail(fleet)))
                    {
                        Block(sentByMode.Moving > 0 ? "Convoy in transit" : "Supported force reached");
                        continue;
                    }
                    if (c.Theatre is { } location)
                    {
                        if (fleet <= 0) { Block("Fleet unavailable"); break; }
                        // Keep a floating reserve sized for the next waves. A blocked
                        // beach must not absorb the entire land army at sea.
                        var ashore = sentByMode.Ashore;
                        var coverage = force.DeploymentSupply?.At(location.Coast)?.Coverage ?? 1;
                        var opening = Perimeter(_beachCapacity[location.Coast], c.LandingDays - location.PriorLandingDays,
                            coverage, location.SeaBalance, _capacity.ContainsKey(location.Coast)) / Math.Max(1, c.Initiators.Length);
                        var offshoreLimit = Math.Min(opening, limit * (c.LandingBattle == null ? 1 : 1.5));
                        wave = Math.Min(Math.Min(wave, opening - delivered), offshoreLimit - (delivered - ashore));
                    }
                    // Count every column already committed, including transports
                    // in transit. Falling capacity never removes troops ashore.
                    if (site.Mode == "port" && supported.TryGetValue(c.Id, out var sustainable))
                        wave = Math.Min(wave, sustainable - delivered);
                    var abroad = c.Initiators.Contains(id) || c.Destination != null && _owners.GetValueOrDefault(c.Destination) != id;
                    if (abroad) wave = Math.Min(wave, foreignRoom);
                    var staged = assembly.GetValueOrDefault(site.RegionId)?.FirstOrDefault(g =>
                        c.Initiators.Contains(id) ? g.Mission!.BattleId == "staging/" + c.Defender :
                            c.Initiators.Any(a => g.Mission!.BattleId == "staging/" + a));
                    if (wave < 1)
                    {
                        Block("Route capacity");
                        continue;
                    }
                    var reliefWave = c.Operation == "Relief" && delivered == 0;
                    var minimum = Math.Max(c.Theatre == null ? 1 : Math.Min(500, wave * .1),
                        bridge || assault ? MinimumLandingParty : sentByMode.Count == 0 ? 1 : Math.Min(1000, wave * .25));
                    if (wave < minimum)
                    {
                        Block("Minimum convoy size");
                        continue;
                    }
                    var theatre = convoys.Theatre(force.Deployment, c.Id, c.LandingBattle);
                    var available = theatre == null ? int.MaxValue :
                        theatre.Allocated - convoys.Sent(c.Id, c.LandingBattle, theatre);
                    if (available < minimum)
                    {
                        Block("National allocation");
                        continue;
                    }
                    // Staged detachments already draw daily supplies away
                    // from home. A fresh departure needs room on this route.
                    var rate = Sustainment(c);
                    var free = support.People(rate);
                    if (staged == null && free < minimum)
                    {
                        Block("Sustainment limit");
                        continue;
                    }
                    var home = staged;
                    ImmutableArray<string> approach = [];
                    if (home == null && c.Operation == "Relief")
                    {
                        // Every wave has to reach the port, even when another
                        // column is already sailing. Keep the tranche and home
                        // reserve limits specific to this wave.
                        ready ??= AtPort(delivered);
                        home = ready.GetValueOrDefault(site.RegionId);
                    }
                    if (home == null)
                        foreach (var candidate in reserves.Ranked(site.RegionId, reliefWave || delivered > 0))
                        {
                            if (assault && PopulationScope.Separate(id, candidate.Home) ||
                                bridge && (candidate.RegionId == c.Destination || candidate.RegionId == receiving!.RegionId)) continue;
                            var away = detached.GetValueOrDefault(candidate.Id);
                            if (Available(candidate, away, delivered) < minimum ||
                                approachTo(candidate, site.RegionId) is not { } path) continue;
                            home = candidate;
                            approach = path;
                            break;
                        }
                    if (home == null)
                    {
                        Block("No ready embarkation unit");
                        continue;
                    }
                    if (ready != null && !approach.IsEmpty &&
                        EarlierRelief(sites, siteIndex, approach.Length, ready, port =>
                            failedSites.Contains((c.Id, port.Id)) ? int.MaxValue : DeliveryDays(port, c)))
                    {
                        siteIndex--;
                        continue;
                    }
                    var attached = detached.GetValueOrDefault(home.Id);
                    var count = staged != null ? (int)Math.Min(staged.Personnel, wave) :
                        (int)Math.Min(Math.Min(free, Available(home, attached, delivered)), wave);
                    if (c.Destination != null && _capacity.TryGetValue(c.Destination, out var capacity))
                    {
                        var sent = convoys.Sent(c.Id, c.LandingBattle, null);
                        count = Math.Min(count, capacity / Math.Max(1, c.Initiators.Length) - sent);
                    }
                    count = Math.Min(count, available);
                    if (!approach.IsEmpty && day.Marches is { } roads)
                        count = Math.Min(count, (int)(approach.Min(roads.Capacity) / 2));
                    if (bridge && day.Marches is { } board && !gateway.Road.IsEmpty)
                        count = Math.Min(count, (int)(gateway.Road.Min(board.Capacity) * .5));
                    // A unit already on the quay can use a ship that will be
                    // back before a distant inland column can reach the port.
                    var horizon = site.Mode == "port" && approach.IsEmpty
                        ? 2 * Outbound(c, site, receiving) : int.MaxValue;
                    var approaching = berth.Approaching(horizon);
                    if (site.Mode == "port")
                    {
                        var load = home.Mobility == GroundMobility.Mechanized ? 1.5 : 1.25;
                        count = Math.Min(count, (int)(Math.Min(Math.Min(deckSpace, Sealift(c)) - approaching, 4d * day.Available(site)) / load));
                    }
                    if (site.Mode == "airport")
                    {
                        var daily = Math.Min(aircraft.Room(flight), day.Available(site));
                        if (receiving != null) daily = Math.Min(daily, day.Available(receiving));
                        count = Math.Min(count, (int)Math.Max(0, daily * (bridge && sentByMode.Count == 0 ? 4L : 8L) - approaching));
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
                    var flying = site.Mode == "airport";
                    var routeLoad = 0d;
                    if (bridge)
                    {
                        routeLoad = BridgeTransport.Load(home.Mobility, CrossingDays(site, receiving, null), 0) *
                            (flying ? aircraft.Cost(Flight(site, receiving, null, true)) : 1);
                        count = Math.Min(count, bridgeLift.Room(flying, routeLoad));
                        if (count < 1)
                        {
                            Block("Supply convoy capacity");
                            continue;
                        }
                    }
                    if (count < minimum)
                    {
                        Block("Minimum convoy size");
                        continue;
                    }
                    if (bridge) bridgeLift.Book(flying, count * routeLoad);
                    ImmutableArray<string>? road = bridge ? gateway.Road : null;
                    if (road == null && receiving != null && c.Operation == "Transit" && receiving.RegionId != c.Destination && _routes != null)
                    {
                        var days = Math.Max(1, (int)Math.Ceiling(_routes.Distance(receiving.RegionId, c.Destination!) / 120));
                        road = [.. Enumerable.Repeat(receiving.RegionId, days)];
                    }
                    int Journey(CivilTerminal from, CivilTerminal? to) =>
                        road == null ? Outbound(c, from, to) : CrossingDays(from, to, null) + road.Value.Length;
                    var cargo = Math.Max(1, count / (home.Mobility == GroundMobility.Mechanized ? 2 : 4));
                    EquipmentConvoy? freight = null;
                    if (c.Theatre == null && c.LandingBattle != null && c.Site == null)
                    {
                        var carrier = site;
                        var destination = receiving;
                        if (site.Mode == "airport" && fleet > 0 &&
                            DeparturePort(site.RegionId, home.RegionId, c.Destination) is { } departure &&
                            (!bridge ? ReceivingSite(c, "port", day) : ReceivingPort(gateway)) is { } arrival && _coast.Contains(arrival.RegionId))
                        {
                            carrier = departure;
                            destination = arrival;
                        }
                        freight = new(carrier.Id, destination?.Id, 0, Journey(carrier, destination) + 1);
                    }
                    var duration = Journey(site, receiving);
                    var lift = new OverseasLift(site.Mode, site.Id, cargo, 0, duration)
                    {
                        OrderedOn = date,
                        VoyageDays = duration,
                        Refuelling = road == null && receiving == null && Itinerary(c, site) is { Stop: { } stop } voyage
                            ? new(stop, voyage.DepartureDay) : null,
                        Approach = approach.IsEmpty ? null : approach,
                        Onward = road,
                        Freight = freight,
                        ReceivingTerminal = receiving?.Id,
                        LandingBattle = c.Theatre == null ? c.LandingBattle : null,
                        Sustainment = rate
                    };
                    if (staged != null) convoys.Track(staged, -count);
                    if (abroad) foreignRoom -= count;
                    if (home.Personnel == count)
                    {
                        groups.Remove(home);
                        if (staged == null) reserves.Update(home, null);
                        else assembly[home.RegionId].Remove(home);
                    }
                    else
                    {
                        var remainder = home with
                        {
                            Personnel = home.Personnel - count,
                            Establishment = home.Establishment - CampaignModel.Establishment(home, count)
                        };
                        groups[groups.IndexOf(home)] = remainder;
                        if (staged == null) reserves.Update(home, remainder);
                        else
                        {
                            var waiting = assembly[home.RegionId];
                            waiting[waiting.IndexOf(home)] = remainder;
                        }
                    }
                    if (staged?.DetachmentOf == null) detached[home.Id] = attached + count;
                    groups.Add(home with
                    {
                        Id = $"{home.Id}/lift/{c.Id}/{site.Mode}/{site.Id}/{date:yyyyMMdd}",
                        DetachmentOf = staged?.DetachmentOf ?? home.Id,
                        Personnel = count,
                        Establishment = CampaignModel.Establishment(home, count),
                        HomeRegionId = home.Home,
                        Mission = new(c.Id, c.Destination ?? (lift.LandingBattle != null ? c.Theatre?.Coast : null) ?? home.Home, !c.Initiators.Contains(id), lift)
                    });
                    Track(groups[^1]);
                    // A second berth must see the remaining units and detachments.
                    ready = null;
                    if (staged == null) support = support.Spend(count, rate);
                    changed = true;
                    departed = true;
                    if (c.Theatre != null || c.Operation == "Relief" && manifest.GetValueOrDefault(c.Id)?.Equipped != true) break;
                }
            }
        }
        if (force.Deployment != null)
            force = force with { Deployment = force.Deployment with { MovementUsed = (int)(limit - allowance) } };
        force = returning.Close(force);
        profile.Next("overseas.dispatch");
        if (!changed) return force;
        var travel = force.Travel ?? new(new(), new());
        return force with
        {
            Composition = ArmyFormations.Apply(composition, groups, date),
            Travel = travel with { Accrued = travel.Accrued.Add(new(Transport: spent, Repatriation: repatriation)) }
        };
    }

    internal static bool IsMaritime(DisputeState d) => ConflictArea.ByPair[BilateralDiplomacy.Key(d.SideA, d.SideB)]
        .Any(a => a.Maritime);

    public ImmutableArray<DisputeState> Contact(ImmutableArray<DisputeState> disputes,
        Dictionary<string, DefenseState> forces, DateOnly date, HashSet<string> active,
        ImmutableArray<WorldEvent>.Builder events, ImmutableArray<CeasefireOffer>? ceasefires = null, MovementDay? day = null)
    {
        if (!disputes.Any(d => d.Campaign != null && (d.PeaceOn == null || d.PeaceOn == date))) return disputes;
        var result = disputes.ToBuilder();
        var occupied = new HashSet<string>(active);
        var fleets = new Dictionary<string, NavalCapabilities>();
        bool CanFly(string country, string? target) =>
            ExpeditionAir.Prepare(scenario.Security!, _routes, forces[country], date, target,
                day?.Controllers, security: day?.Security) != null;
        NavalCapabilities Navy(string id)
        {
            if (!fleets.TryGetValue(id, out var fleet))
                fleets[id] = fleet = NavalCapabilities.Read(scenario.Security!, forces[id], date);
            return fleet;
        }
        double Balance(IEnumerable<string> attackers, string actor, IEnumerable<string> defenders, string defender)
        {
            double Power(IEnumerable<string> side, string lead) => side.Sum(id =>
            {
                var ships = Fleet(forces[id], date);
                if (ships <= 0) return 0;
                var fleet = Navy(id);
                return (.4 * ships + .6 * fleet.Control(lead == defender)) * (id == lead ? 1 : .22);
            });
            var attack = Power(attackers, actor);
            var defence = Power(defenders, defender);
            return (attack - defence) / Math.Max(1, attack + defence);
        }

        var offshore = new HashSet<string>();
        var patrols = new Dictionary<string, int>();
        var airMissions = new HashSet<string>();
        foreach (var group in disputes.Index().Where(x => x.Item.Campaign != null &&
            (x.Item.PeaceOn == null || x.Item.PeaceOn == date)).GroupBy(x => x.Item.Campaign!.Id)
            .OrderBy(g => RandomEventCalendar.Sample(scenario.EventSeed, date, "patrol-priority", g.Key)))
        {
            var c = Command(group.Select(x => x.Item)).Campaign!;
            if (c.Destination != null || group.Any(x => IsMaritime(x.Item)))
            {
                foreach (var (index, d) in group)
                {
                    if (d.PeaceOn != null || WarStrategyCalendar.Paused(d) || CeasefireNegotiations.General(d, ceasefires, date))
                    {
                        result[index] = d with { Campaign = d.Campaign! with { Engaged = [] } };
                        continue;
                    }
                    var landed = d.Battles.Any(b => b.Id == c.LandingBattle && !b.Suspended && b.ActiveDays > 0 &&
                        b.ClosedOn == null && b.CeasefireUntil == null) &&
                        c.Initiators.Any(id => forces[id].Composition is { } roster && ArmyFormations.For(roster)
                            .Any(g => g.Mission?.Lift is { Arrived: true } lift && lift.LandingBattle == c.LandingBattle));
                    var actor = d.Initiator!;
                    bool Ready(string id, MilitaryBranch branch) => (branch == MilitaryBranch.Navy
                        ? patrols.GetValueOrDefault(id) < Patrols(Fleet(forces[id], date))
                        : !airMissions.Contains(id)) &&
                        forces[id].Governance?.CanContinue != false && forces[id].Composition is { } pool &&
                        ArmyFormations.For(pool).Any(g => g.Branch == branch && g.Movement == null && StrikeOperations.OnDuty(g, date) &&
                            (g.Mission == null || d.Battles.Any(b => b.Id == g.Mission.BattleId)));
                    bool sea = (c.Destination == null || _coast.Contains(c.Destination)) && Ready(actor, MilitaryBranch.Navy) && Ready(c.Defender, MilitaryBranch.Navy) &&
                        Fleet(forces[actor], date) > 0 && Fleet(forces[c.Defender], date) > 0;
                    var engagement = RandomEventCalendar.Sample(scenario.EventSeed, date, "remote-engagement", c.Id);
                    var convoy = sea && c.LandingBattle != null && forces[actor].Composition?.Formations?.Any(g =>
                        g.Mission?.Lift is { Mode: "port", Returning: false } lift && lift.LandingBattle == c.LandingBattle &&
                        (lift.Arrived || lift.Loaded >= g.Personnel)) == true;
                    var inRange = sea && (convoy || c.Destination == null ||
                        PatrolDistance(actor, c.Destination, day) <= Projection.For(Navy(actor), forces[actor].Sustainment, 1).RangeKm);
                    var posture = d.Chronicle?.Operation?.Posture;
                    var standDown = posture is "Withdraw" or "Defence" or "Embargo" or "Support";
                    var seaDay = !standDown && inRange && engagement < (convoy ? .24 : posture == "Naval" ? .16 : .09);
                    var airDay = !standDown && !seaDay && engagement > (posture == "Air" ? .80 : .88) && c.Destination != null &&
                        !_capacity.ContainsKey(c.Destination) && !IsMaritime(d) && Ready(actor, MilitaryBranch.Air) &&
                        Ready(c.Defender, MilitaryBranch.Air) &&
                        CanFly(actor, c.Destination) && CanFly(c.Defender, c.Destination);
                    ImmutableArray<string> engaged = seaDay || airDay ? [actor, c.Defender] : [];
                    if (landed && c.LandingDays == 0 || airDay && c.AirDays == 0 || seaDay && c.MaritimeDays == 0)
                        events.Add(new($"{date:yyyyMMdd}/contact/{c.Id}", "expedition_contact", date, actor, c.Destination,
                            landed ? "Expedition joined the front" : seaDay ? "Maritime encounter" : "Air engagement",
                            d.Name, null, PartnerCountryId: c.Defender));
                    foreach (var id in engaged)
                        if (seaDay) patrols[id] = patrols.GetValueOrDefault(id) + 1;
                        else airMissions.Add(id);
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
                var present = false;
                var seaborne = false;
                foreach (var groupAtFront in ArmyFormations.For(roster))
                {
                    if (groupAtFront.Mission is not { Lift: { Arrived: true, LandingBattle: null } lift } mission ||
                        !c.Owns(mission.BattleId) || DeploymentLogistics.EffectivePersonnel(groupAtFront, force) < 1) continue;
                    present = true;
                    if (lift.Mode != "port") continue;
                    seaborne = true;
                    break;
                }
                if (present) available[id] = seaborne && Fleet(force, date) > 0;
            }
            var defending = c.Allies.Append(c.Defender).Where(available.ContainsKey).Where(id => !busy.Contains(id)).ToArray();
            var candidates = group.Where(x => x.Item.PeaceOn == null && !WarStrategyCalendar.Paused(x.Item) &&
                !CeasefireNegotiations.General(x.Item, ceasefires, date) &&
                !((x.Item.Campaign?.Theatre != null || x.Item.Chronicle?.Strategy?.Accepted == true) && x.Item.Chronicle is { } process &&
                  ConflictEvolution.Approved(process) && CoalitionSettlement.Approved(x.Item))).Select(x => (x.Index,
                Present: x.Item.Members().Where(p => p.On <= date && p.Ally == x.Item.Initiator).Select(p => p.CountryId)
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
                double LocalBalance(string lead, OverseasTheatre area)
                {
                    var screen = Navy(lead);
                    var routes = 1 + (old.Commands?.Count(o => o.Country == lead && o.Dispatch != null) ?? 0);
                    var km = PatrolDistance(lead, area.Coast, day);
                    var reach = double.IsFinite(km)
                        ? ConflictRecoveryCalendar.Reach(km, screen, forces[lead].Sustainment?.FuelCoverage ?? 1) : 0;
                    var attack = screen.Control(false) * reach / Math.Sqrt(routes);
                    var defence = defending.Where(id => available[id]).Sum(id => Navy(id).Control(id == c.Defender) *
                        (id == c.Defender ? 1 : .15)) / Math.Sqrt(1 + (old.Commands?.Length ?? 0));
                    var local = forces[c.Defender].Composition?.Formations?.Where(g => g.RegionId == area.Coast &&
                        g.Movement == null && g.Mission == null).Sum(g => g.Personnel) ?? 0;
                    defence += Math.Min(4, Math.Sqrt(local / 2000d));
                    return .8 * area.SeaBalance + .2 * (attack - defence) / Math.Max(1, attack + defence);
                }
                if (theatre != null && !engaged.IsEmpty)
                {
                    if (!sea || RandomEventCalendar.Sample(scenario.EventSeed, date, "air-contact", c.Id) < .38)
                    {
                        var local = engaged.Where(id => !airMissions.Contains(id) &&
                            CanFly(id, theatre.Coast)).ToImmutableArray();
                        air = local.Any(selected.Present.Contains) && local.Any(defending.Contains);
                        if (air) { sea = false; engaged = local; }
                    }
                    if (sea)
                    {
                        if (engaged.Contains(d.Initiator!) && available[d.Initiator!])
                            theatre = theatre with { SeaBalance = LocalBalance(d.Initiator!, theatre) };
                    }
                }
                var landed = old.LandingBattle != null && d.Battles.Any(b => b.Id == old.LandingBattle && b.Line?.On == date) &&
                    old.Initiators.Any(id => forces[id].Composition?.Formations?.Any(g =>
                        g.Mission?.Lift is { Arrived: true } lift && lift.LandingBattle == old.LandingBattle) == true);
                // Airlifted troops may join a land action, but do not put their
                // country's fleet at sea. Only a sortie uses the air mission.
                if (sea) engaged = [.. engaged.Where(id => available[id])];
                if (sea && old.MaritimeDays == 0)
                    events.Add(new($"{date:yyyyMMdd}/offshore/{d.ActiveWarId ?? d.Id}", "offshore_contact", date,
                        d.Initiator!, null, "First offshore conflict encounter", "Both sides have completed sea transport.",
                        null, PartnerCountryId: c.Defender));
                foreach (var id in engaged)
                    if (sea) patrols[id] = patrols.GetValueOrDefault(id) + 1;
                    else if (air) airMissions.Add(id);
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
                            var balance = sea && engaged.Contains(order.Country) && available[order.Country]
                                ? LocalBalance(order.Country, order.Theatre) : order.Theatre.SeaBalance;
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
