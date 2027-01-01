using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class AutomaticAirOperations(Scenario scenario, SecurityDefinition rules)
{
    private readonly IReadOnlyDictionary<string, CivilTerminal> _terminals = ScenarioIndex.For(scenario).Terminals;
    private readonly FormationRoutes? _routes = rules.FormationNetwork is { } network ? new(scenario, network) : null;
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly HashSet<string> _impactRegions = (rules.CivilianImpacts ?? []).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<(string Country, string Region), RegionalAirDefense> _defenses =
        (rules.AirDefenses ?? []).ToDictionary(item => (item.CountryId, item.RegionId));

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var active = state.Disputes.Where(item => item.WarSince is not null && item.PeaceOn is null &&
            item.DomesticOpposition is null && !WarStrategyCalendar.Paused(item) &&
            !CeasefireNegotiations.General(item, state.CeasefireOffers, date) && (item.Battles.Any(CanBomb) ||
                item.Campaign is { Theatre: not null, Engaged.Length: > 0 } && item.Chronicle is { Days: >= 5 })).ToArray();
        if (active.Length == 0) return state;
        var controllers = ArmyFormations.Controllers(state);
        var forces = state.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var history = state.StrategicHistory ?? [];
        var raids = ImmutableArray.CreateBuilder<StrategicIncidentRecord>();
        var modern = scenario.Id == "world-2000";
        var recent = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var item in StrategicIncidentCalendar.NewestFirst(history))
        {
            if (date.DayNumber - item.Incident.On.DayNumber >= 7) break;
            if (item.Mission == null && item.Incident.Kind == StrategicIncidentKind.Bombardment)
                recent.TryAdd(item.Incident.CountryId, item.Incident.On);
        }
        var recentAttackers = new HashSet<string>();
        // A loss creates a new force record. Recompute the apportionment
        // then, but share it across roles and bases of the same inventory.
        Dictionary<DefenseState, AirInventory>? inventories = null;
        AirInventory Aircraft(DefenseState force)
        {
            inventories ??= new(ReferenceEqualityComparer.Instance);
            if (!inventories.TryGetValue(force, out var inventory))
                inventories.Add(force, inventory = new(rules, force, date));
            return inventory;
        }

        InterceptionLayer Supply(string owner, InterceptionLayer layer, int remaining)
        {
            var f = forces[owner];
            if (f.Conventional == null) return layer;
            var kind = layer.Source == InterceptionSource.Fighters ? MissileKind.AirToAir : MissileKind.AirDefense;
            var requested = Math.Min(remaining, layer.Capacity);
            var depot = layer.Shipborne ? null : layer.Region;
            var available = Math.Min(requested, MissileLogistics.Available(f, kind, depot));
            forces[owner] = MissileLogistics.Spend(f, kind, requested, depot);
            return layer with { Capacity = available, TechPower = MissileLogistics.Power(f, kind, layer.TechPower) };
        }

        bool Airfield(string actor, string region) =>
            _routes?.CanUseAirfield(actor, region, date, controllers, state.BufferRegions, state) == true;

        bool Cooling(string id, DisputeState war)
        {
            if (recentAttackers.Contains(id)) return true;
            if (!recent.TryGetValue(id, out var last)) return false;
            var force = forces[id];
            var readiness = force.Readiness / 100 * (force.Stores?.Availability ?? 1);
            var tempo = (.45 + WarEffort.Pressure(war)) * readiness;
            var interval = modern ? Math.Max(1, (int)Math.Ceiling((WarEffort.Level(war) >= .6 ? 1.55 : 2.1) / (.08 + tempo))) : 7;
            return date.DayNumber - last.DayNumber < interval;
        }

        foreach (var dispute in active)
        {
            if (dispute.Campaign is { Theatre: not null, Engaged.Length: > 0 } campaign && dispute.Chronicle is { Days: >= 5 })
                Offshore(dispute, campaign);
            var focus = dispute.Initiator == null ? null : WarStrategyCalendar.Target(dispute, dispute.Initiator);
            foreach (var battle in dispute.Battles.Where(CanBomb).OrderByDescending(b => b.RegionId == focus))
            {
                var defender = controllers.GetValueOrDefault(battle.RegionId, _owners[battle.RegionId]);
                var left = battle.LocalParties?.SideA ?? dispute.SideA;
                var right = battle.LocalParties?.SideB ?? dispute.SideB;
                var attacker = defender == left ? right : left;
                if (battle.Line is { } front && (attacker == left ? front.ControlA : front.ControlB) >= .99 ||
                    defender != left && defender != right ||
                    attacker == dispute.Initiator && dispute.Chronicle?.Operation?.Posture is "Withdraw" or "Defence" or "Embargo" or "Support" ||
                    Cooling(attacker, dispute) ||
                    (DeploymentAuthorization.Restricted(dispute, attacker) || DeploymentAuthorization.DefenceOnly(dispute, attacker)) && _owners[battle.RegionId] != attacker ||
                    !forces.TryGetValue(attacker, out var attackingForce) || attackingForce.Composition is not { } aviation ||
                    attackingForce.Governance?.CanContinue == false ||
                    !GeneralStaff.StrikeAllowed(attackingForce.Council, date, _owners[battle.RegionId] == attacker)) continue;
                var support = attacker == left ? battle.Line?.Left : battle.Line?.Right;
                if (support is { Rest: > 0 } or { Fuel: < .15 } or { Ammunition: < .15 }) continue;
                // A conventional alternative on an already contested front. No strategic
                // launch authorization, nuclear flight or nuclear effects are involved.
                if (support is { Engaged: > 0, Delivery: > .25 } && attackingForce.Governance?.CanAuthorize != false &&
                    attackingForce.Conventional?[MissileKind.Ballistic] is { Quantity: > 0 } rockets &&
                    MissileLogistics.Available(attackingForce, MissileKind.Ballistic, battle.RegionId) > 0 &&
                    RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, "conventional") < .12 * WarEffort.Pressure(dispute))
                {
                    var launch = Math.Min(MissileLogistics.Available(attackingForce, MissileKind.Ballistic, battle.RegionId),
                        1 + support.Engaged / 18000);
                    var key = FormattableString.Invariant($"conventional-{battle.Id}-{attacker}-{date:yyyy-MM-dd}");
                    var attack = new StrategicIncident(key, date, dispute.Id, attacker, battle.RegionId, StrategicIncidentKind.Bombardment);
                    var target = defender == left ? battle.Line?.Left : battle.Line?.Right;
                    var flight = InterceptionModel.Resolve(key, Enumerable.Repeat(rockets.Grade, launch).ToArray(),
                        Defenses(defender, battle.RegionId, target, 0).Where(l => l.Source != InterceptionSource.Fighters),
                        (layer, n) => Supply(defender, layer, n)).Outcome;
                    forces[attacker] = MissileLogistics.Spend(attackingForce, MissileKind.Ballistic, launch, battle.RegionId);
                    raids.Add(new(attack, key, MissileFlight: flight) { ConventionalStrike = MissileKind.Ballistic });
                    events.Add(new(key, "conventional_missile", date, attacker, battle.RegionId,
                        flight.Reached > 0 ? "Conventional missile strike" : "Conventional missiles intercepted", dispute.Name, null,
                        PartnerCountryId: defender));
                    recentAttackers.Add(attacker);
                    continue;
                }
                if (FrontRaid(dispute, battle, attackingForce, aviation, support) is not { } raid) continue;
                var (origin, bombers) = raid;

                var id = FormattableString.Invariant($"air-raid-{battle.Id}-{attacker}-{date:yyyy-MM-dd}");
                var (outcome, lost) = InterceptionModel.Resolve(id, bombers.Select(item => item.TechPower).ToArray(),
                    Defenses(defender, battle.RegionId, defender == left ? battle.Line?.Left : battle.Line?.Right, support?.Jamming ?? 0),
                    (layer, n) => Supply(defender, layer, n));
                if (outcome.Intercepted > 0)
                {
                    var losses = (attackingForce.AircraftLosses ?? []).ToBuilder();
                    foreach (var group in bombers.Where((_, index) => lost[index]).GroupBy(item => (item.Type, item.TechPower, item.Model, item.Purchased)))
                        losses.Add(new(date, origin, group.Key.Type, group.Key.TechPower, group.Key.Model,
                            group.Key.Purchased, group.Count()));
                    forces[attacker] = attackingForce with { AircraftLosses = losses.ToImmutable() };
                }
                var incident = new StrategicIncident(id, date, dispute.Id, attacker, battle.RegionId, StrategicIncidentKind.Bombardment);
                var title = outcome.Reached == 0 ? "Air raid intercepted" : "Air raid";
                var description = FormattableString.Invariant(
                    $"{outcome.Intercepted} of {outcome.Committed} aircraft were shot down. {outcome.Reached} reached the region.");
                raids.Add(new(incident, id, outcome));
                var type = scenario.Map == "fiction" ? "fictional_bombardment" : "air_raid";
                events.Add(new(id, type, date, attacker, battle.RegionId, title, description, null));
                if (modern) forces[attacker] = StrikeOperations.Spend(forces[attacker], date, outcome.Committed, false);
                recentAttackers.Add(attacker);
            }
        }

        return raids.Count == 0 ? state : state with
        {
            StrategicHistory = history.AddRange(raids),
            Defense = [.. state.Defense.Select(item => forces[item.CountryId])]
        };

        (string Origin, List<AircraftGroup> Wave)? FrontRaid(DisputeState war, BattleState battle,
            DefenseState force, MilitaryCompositionState aviation, FieldForce? line)
        {
            if (_routes == null) return null;
            // A grounded or out-of-range squadron must not mask a later
            // detachment assigned to the same battle.
            foreach (var group in ArmyFormations.For(aviation))
            {
                if (group.Mission?.BattleId != battle.Id || !StrikeOperations.ReadyAircrew(group, date) ||
                    !Airfield(force.CountryId, group.RegionId)) continue;
                var region = group.RegionId;
                var capacity = modern ? StrikeOperations.Capacity(force, region, date, WarEffort.Pressure(war),
                    line == null ? 40 : Math.Max(0, line.Aircraft - line.Sorties),
                    (battle.Line?.Weather ?? 1) * Math.Min(1, (line?.Fuel ?? 1) * 2)) : 4;
                if (capacity <= 0) continue;
                var distance = _routes.Distance(region, battle.RegionId);
                var stock = Aircraft(force);
                var ready = stock.At(region);
                var wave = new List<AircraftGroup>();
                var tankers = modern ? stock.Support.Refuelling : 0;
                foreach (var plane in ready.OrderByDescending(p => p.Type == EquipmentType.Bombers)
                    .ThenByDescending(p => p.Type == EquipmentType.Bombers ? p.TechPower : 0))
                {
                    var bomber = plane.Type == EquipmentType.Bombers;
                    if (!bomber && line == null) continue;
                    var count = Math.Min(capacity, bomber ? plane.Count : plane.Count / 3);
                    var role = bomber ? StrikePlatform.Bomber : StrikePlatform.Fighter;
                    if (modern) count = stock.Support.Reachable(role, plane.TechPower, distance, count, ref tankers);
                    else if (distance > AirCapabilities.Range(role, plane.TechPower, false)) continue;
                    for (var i = 0; i < count; i++) wave.Add(plane);
                    capacity -= count;
                    if (capacity == 0) break;
                }
                if (wave.Count > 0) return (region, wave);
            }
            return null;
        }

        void Offshore(DisputeState war, OverseasCampaign campaign)
        {
            if (_routes == null || !campaign.Engaged.Contains(campaign.Defender)) return;

            var effort = WarEffort.Pressure(war);
            var attackers = campaign.Initiators.Where(campaign.Engaged.Contains).ToArray();
            if (attackers.Length == 0) return;
            EquipmentTechGroup[] Combatants(DefenseState navy) =>
                EquipmentRoster.DetailedAt(rules, navy.CountryId, date, navy).Concat(EquipmentRoster.PurchasesAt(navy, date))
                    .Where(e => e.Category == EquipmentCategory.SurfaceShips)
                    .SelectMany(e => e.Groups ?? (e.Type == EquipmentType.SurfaceCombatants && e.Level != null ?
                        new EquipmentTechGroup[] { new(e.Type.Value, e.Count ?? 0, e.Level.Value) } : []))
                    .Where(g => g.Type == EquipmentType.SurfaceCombatants && g.TechPower >= 30 && (g.ReadyCount ?? g.Count) > 0).ToArray();

            var screenUsed = new HashSet<string>();
            IEnumerable<InterceptionLayer> Cover(string country, string region)
            {
                foreach (var layer in Defenses(country, region, null, 0)) yield return layer;
                // Home airfields need not be located in the coastal region. Cover at sea
                // requires an actual escort and can be committed only once per day.
                var navy = forces[country];
                if (screenUsed.Contains(country) || OverseasCalendar.Fleet(navy, date) <= 0 ||
                    !ArmyFormations.For(navy.Composition!).Any(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) &&
                        g.Mission.Lift is { Arrived: true, Mode: "port", LandingBattle: null })) yield break;
                var escorts = Combatants(navy);
                var count = escorts.Sum(g => g.ReadyCount ?? g.Count);
                var crewed = Math.Min(count, StrikeOperations.CrewedCombatants(navy, date));
                if (crewed < 4) yield break;
                screenUsed.Add(country);
                var level = (int)Math.Round(escorts.Sum(g => (g.ReadyCount ?? g.Count) * (double)g.TechPower) / count);
                yield return new(region, InterceptionSource.AirDefense, level, Math.Min(3, crewed / 4), Shipborne: true);
            }

            foreach (var actor in attackers.Append(campaign.Defender))
            {
                var response = actor == campaign.Defender;
                var force = forces[actor];
                if (!GeneralStaff.StrikeAllowed(force.Council, date, false) || Cooling(actor, war) || DeploymentAuthorization.Restricted(war, actor) || DeploymentAuthorization.DefenceOnly(war, actor) ||
                    force.Governance?.CanAuthorize == false ||
                    force.Composition is not { } pool || force.Stores?.Availability < .25) continue;
                double Draw(string key) => RandomEventCalendar.Sample(scenario.EventSeed, date, war.Id + "/" + actor, key);
                if (Draw("raid") >= (.14 + force.Readiness / 450 + .35 * effort) * (response ? 1.25 : 1)) continue;
                var opponent = response ? attackers[(int)(Draw("opponent") * attackers.Length)] : campaign.Defender;
                // Counter-strikes are confined to the other end of an active transport route.
                var region = !response ? campaign.TheatreFor(actor)!.Coast : ArmyFormations.For(forces[opponent].Composition!)
                    .Where(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) && g.Mission.Lift is { Arrived: true })
                    .Select(g => _terminals.GetValueOrDefault(g.Mission!.Lift!.Terminal))
                    .OfType<CivilTerminal>().OrderByDescending(t => t.Mode == "port")
                    .ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault()?.RegionId;
                if (region == null || !_impactRegions.Contains(region) || controllers.GetValueOrDefault(region, _owners[region]) != opponent ||
                    (state.BufferRegions ?? []).Contains(region)) continue;
                var roster = ArmyFormations.For(pool);
                var id = FormattableString.Invariant($"campaign-raid-{war.Id}-{actor}-{date:yyyy-MM-dd}");
                var incident = new StrategicIncident(id, date, war.Id, actor, region, StrategicIncidentKind.Bombardment);
                var sea = roster.Any(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) &&
                    g.Mission.Lift is { Arrived: true, Mode: "port", LandingBattle: null });
                if (sea && OverseasCalendar.Fleet(force, date) > 0 && Draw("naval") < .44 + .15 * effort)
                {
                    // A limited conventional allowance based on ready surface combatants. Nuclear stocks are separate.
                    var ships = Combatants(force);
                    var salvo = StrikeOperations.Capacity(force, region, date, effort,
                        ships.Sum(g => g.ReadyCount ?? g.Count), sea: true);
                    if (salvo > 0)
                    {
                        forces[actor] = StrikeOperations.Spend(force, date, salvo, true);
                        var level = MissileLogistics.Power(force, MissileKind.Cruise, ships.Max(g => g.TechPower));
                        var layers = Cover(opponent, region).ToList();
                        if (_defenses.GetValueOrDefault((opponent, region)) is { MissileDefenseSystems: > 0 } defence)
                            layers.Add(new(region, InterceptionSource.MissileDefense, defence.MissileDefenseLevel, defence.MissileDefenseSystems));
                        else if (scenario.GlobalCalibration && forces[opponent] is { Composition: { } guard } defender &&
                            defender.Governance?.CanContinue != false && ArmyFormations.For(guard).Any(g =>
                                g.RegionId == region && StrikeOperations.OnDuty(g, date) && g.Movement == null &&
                                g.Branch is MilitaryBranch.Navy or MilitaryBranch.Air))
                        {
                            var sensors = EquipmentTechnology.Opening(opponent, rules.EquipmentEstimates?
                                .GetValueOrDefault(opponent)?.TechBaseline ?? 50).Air;
                            var assets = ServiceTechnology.For(defender, EquipmentCategory.Aircraft, sensors, date);
                            var capacity = (int)(4 * assets.Sensors * assets.Availability);
                            if (capacity > 0) layers.Add(new(region, InterceptionSource.MissileDefense,
                                AirSupport.MissileDefence(opponent, date.Year, sensors, false), capacity));
                        }
                        var outcome = InterceptionModel.Resolve(id, Enumerable.Repeat(level, salvo).ToArray(), layers,
                            (layer, n) => Supply(opponent, layer, n)).Outcome;
                        raids.Add(new(incident, id, MissileFlight: outcome) { NavalLaunch = true, ConventionalStrike = MissileKind.Cruise });
                        events.Add(new(id, "naval_missile", date, actor, region, outcome.Reached == 0 ?
                            "Naval missile intercepted" : "Conventional naval strike", war.Name, null, PartnerCountryId: opponent));
                        recentAttackers.Add(actor);
                        continue;
                    }
                }
                var sites = roster.Where(g => g.Mission == null && StrikeOperations.ReadyAircrew(g, date) &&
                    Airfield(actor, g.RegionId))
                    .Select(g => g.RegionId).Distinct().Select(r => (Region: r, Distance: _routes.Distance(r, region)))
                    .Where(x => x.Distance <= 8000).OrderBy(x => x.Distance);
                // Assemble one wave from eligible bases. Preserve the actual origin,
                // aircraft model and owner when resolving intercepted aircraft.
                var wave = new List<(string Region, AircraftGroup Plane)>();
                var inventory = Aircraft(force);
                var support = inventory.Support;
                var tankerSlots = support.Refuelling;
                var stock = (int)StrikeOperations.Stock(force, date).Sorties;
                foreach (var site in sites)
                {
                    if (wave.Count >= stock) break;
                    var ready = inventory.At(site.Region)
                        .OrderByDescending(g => g.TechPower).ThenByDescending(g => g.Type == EquipmentType.Bombers).ToArray();
                    var capacity = Math.Min(stock - wave.Count, StrikeOperations.Capacity(force, site.Region, date,
                        effort, ready.Sum(g => g.Count), 1 - .6 * site.Distance / 8000));
                    if (capacity <= 0) continue;
                    foreach (var plane in ready)
                    {
                        var role = plane.Type == EquipmentType.Bombers ? StrikePlatform.Bomber : StrikePlatform.Fighter;
                        var assign = support.Reachable(role, plane.TechPower, site.Distance,
                            Math.Min(plane.Count, capacity), ref tankerSlots);
                        if (assign == 0) continue;
                        wave.AddRange(Enumerable.Repeat((site.Region, plane), assign));
                        capacity -= assign;
                        if (capacity == 0) break;
                    }
                }
                if (wave.Count == 0) continue;
                var (flight, lost) = InterceptionModel.Resolve(id, wave.Select(a => a.Plane.TechPower).ToArray(),
                    Cover(opponent, region), (layer, n) => Supply(opponent, layer, n));
                if (flight.Intercepted > 0)
                {
                    var losses = (force.AircraftLosses ?? []).ToBuilder();
                    foreach (var group in wave.Where((_, i) => lost[i]).GroupBy(x => (x.Region, x.Plane.Type,
                        x.Plane.TechPower, x.Plane.Model, x.Plane.Purchased)))
                        losses.Add(new(date, group.Key.Region, group.Key.Type, group.Key.TechPower, group.Key.Model,
                            group.Key.Purchased, group.Count()));
                    force = force with { AircraftLosses = losses.ToImmutable() };
                }
                forces[actor] = StrikeOperations.Spend(force, date, flight.Committed, false);
                raids.Add(new(incident, id, flight));
                events.Add(new(id, "air_raid", date, actor, region, flight.Reached == 0 ? "Air raid intercepted" : "Air raid",
                    war.Name, null, PartnerCountryId: opponent));
                recentAttackers.Add(actor);
            }
        }

        bool CanBomb(BattleState battle) => battle is
        { ActiveDays: >= 2, Suspended: false, ClosedOn: null, CeasefireUntil: null } && _impactRegions.Contains(battle.RegionId) &&
            (battle.Line is not { } line || !line.Unopposed && line.Left.Engaged > 0 && line.Right.Engaged > 0 &&
                (!line.LimitedTheatre || line.WidthKm >= 3));

        IEnumerable<InterceptionLayer> Defenses(string owner, string region, FieldForce? line, double jamming)
        {
            var ground = _defenses.GetValueOrDefault((owner, region));
            if (rules.AirDefenses == null && line is { AirDefenceSystems: > 0 })
                ground = new(owner, region, line.AirDefenceSystems, line.AirDefenceLevel);
            if (ground is { Systems: > 0 })
            {
                var available = (int)Math.Round(ground.Systems * (line?.AirDefence ?? 1) * (1 - .5 * jamming));
                if (available > 0) yield return new(region, InterceptionSource.AirDefense, ground.Level, available);
            }
            if (!forces.TryGetValue(owner, out var force) || force.Governance?.CanContinue == false ||
                force.Composition is not { } composition || !Airfield(owner, region)) yield break;
            var committed = line?.Sorties ?? 0;
            var crews = ArmyFormations.For(composition).Where(g => g.RegionId == region && StrikeOperations.ReadyAircrew(g, date))
                .Sum(g => g.Personnel) / 2 - committed;
            if (crews <= 0) yield break;
            foreach (var group in Aircraft(force).At(region).Where(a => a.Type == EquipmentType.Fighters)
                .GroupBy(item => item.TechPower).OrderByDescending(item => item.Key))
            {
                var available = Math.Min(crews, (int)(group.Sum(item => item.Count) *
                    StrikeOperations.Availability(force, region, date)) - committed);
                committed = Math.Max(0, -available);
                if (available <= 0) continue;
                yield return new(region, InterceptionSource.Fighters, group.Key, available);
                crews -= available;
                if (crews == 0) yield break;
            }
        }
    }

    private sealed class AirInventory(SecurityDefinition rules, DefenseState force, DateOnly date)
    {
        private readonly IReadOnlyList<EquipmentInventoryEntry> national =
            EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
        private Func<string, IReadOnlyList<EquipmentInventoryEntry>>? byRegion;
        private AirSupport? support;

        internal AirSupport Support
        {
            get
            {
                if (support is { } available) return available;
                var estimate = rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId);
                var profile = EquipmentTechnology.Opening(force.CountryId, estimate?.TechBaseline ?? 50);
                support = AirSupport.From(force, date, profile.Air, national.Concat(EquipmentRoster.PurchasesAt(force, date)),
                    estimate?.Airframes != null);
                return support.Value;
            }
        }

        internal IEnumerable<AircraftGroup> At(string region)
        {
            byRegion ??= EquipmentRoster.ByRegion(national, force.Composition!, EquipmentCategory.Aircraft);
            foreach (var entry in byRegion(region).Concat(EquipmentRoster.PurchasesAt(force, date, region)))
            {
                if (entry.Category != EquipmentCategory.Aircraft) continue;
                foreach (var group in EquipmentRoster.AircraftGroups(entry))
                    if (group.Type is EquipmentType.Fighters or EquipmentType.Bombers &&
                        EquipmentRoster.Serviceable(group) is > 0 and var count)
                        yield return new(count, group.TechPower, entry.Model, entry.Purchased, group.Type);
            }
        }
    }

    private readonly record struct AircraftGroup(int Count, int TechPower, string? Model, bool Purchased, EquipmentType Type);
}
