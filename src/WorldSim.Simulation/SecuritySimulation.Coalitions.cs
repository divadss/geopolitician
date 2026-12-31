using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SecuritySimulation
{
    private readonly RegionalOperations regionalOperations = new(scenario);
    private readonly (string Left, string Right, string From, string To)[] borders = LandBorders(scenario);
    private readonly ILookup<string, string> adjacent = (scenario.Security?.FormationNetwork?.Links ?? [])
        .Where(l => !l.FleetOnly && !l.SeaCrossing)
        .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).ToLookup(x => x.Item1, x => x.Item2);

    private static bool ApproachingFront(DefenseState force, BattleState battle, OverseasCampaign? campaign)
    {
        foreach (var unit in force.Composition?.Formations ?? [])
        {
            if (unit.Branch != MilitaryBranch.Land || unit.Personnel <= 0 ||
                DeploymentLogistics.CommittedMission(unit) is not { } mission) continue;
            if ((mission.Lift?.LandingBattle ?? mission.BattleId) == battle.Id &&
                (DeploymentLogistics.PresentAt(unit, battle.Id, battle.RegionId) ||
                    DeploymentLogistics.Approaching(unit.Movement, battle.RegionId) ||
                    mission.Lift is { Arrived: false })) return true;
            // Until disembarkation, the lift carries the dispatch key.
            // A convoy for another coast cannot keep this one active.
            if (mission.Lift is { LandingBattle: null } && campaign?.Owns(mission.BattleId) == true &&
                campaign.Operations(force.CountryId).Any(c => c.Id == mission.BattleId && c.LandingBattle == battle.Id)) return true;
        }
        return false;
    }

    // Keep the sovereign's guard but wait for an approaching opponent or
    // a recent warning before calling in partners. The local attacker can
    // belong to either side of the original declaration.
    internal static bool AwaitingThreat(DisputeState war, BattleState battle, string control,
        ReadOnlySpan<ParticipationRequest> participants, IReadOnlyDictionary<string, DefenseState> forces, DateOnly date)
    {
        if (battle.ActiveDays != 0 || war.Initiator == null || war.DomesticOpposition != null) return false;
        if (battle.LocalParties is { } local)
        {
            if (!war.Opposes(control, local.SideA, date) && !war.Opposes(control, local.SideB, date)) return false;
        }
        else if (!war.Opposes(control, war.Initiator, date)) return false;
        foreach (ref readonly var p in participants)
            if (war.Opposes(p.CountryId, control, date) && forces.TryGetValue(p.CountryId, out var force) &&
                ApproachingFront(force, battle, war.Campaign)) return false;
        foreach (var c in forces.GetValueOrDefault(control)?.AirCampaign?.Contacts ?? [])
            if (c.Region == battle.RegionId && c.Target is StrikeTarget.Transport or StrikeTarget.Column or StrikeTarget.Landing &&
                AirCapabilities.Warns(war, control, c, date)) return false;
        return true;
    }

    // Allow four weekly reviews for a rotation, as for a renewed landing.
    // A defender holding the coast alone cannot keep an invasion open forever.
    internal static bool VacatedLanding(DisputeState war, BattleState battle, string? sovereign,
        IReadOnlyDictionary<string, DefenseState> forces, SecurityState state, DateOnly date)
    {
        if (war.Campaign is not { Theatre: not null } campaign || !WarEffort.Regrouping(battle) ||
            date.DayNumber - battle.Line!.On.DayNumber < 28 || !battle.Dynamic ||
            campaign.Defender != sovereign || battle.Administrator != sovereign ||
            campaign.LandingBattle != battle.Id && !(campaign.Commands ?? []).Any(o => o.Battle == battle.Id) ||
            CeasefireNegotiations.General(war, state.CeasefireOffers, date) ||
            CeasefireNegotiations.Between(war, battle.LocalParties?.SideA ?? war.SideA, battle.LocalParties?.SideB ?? war.SideB) ||
            ArmyFormations.Controllers(state).GetValueOrDefault(battle.RegionId, sovereign) != sovereign ||
            (state.ContestedControl ?? []).Any(c => c.RegionId == battle.RegionId)) return false;
        foreach (var country in campaign.Initiators)
            if (forces.TryGetValue(country, out var force) && ApproachingFront(force, battle, campaign)) return false;
        return true;
    }

    // Rebuild local crossings after an occupation. A new line is possible
    // both for a counterattack from home and for a supplied advance inland.
    private IEnumerable<(string Left, string Right, string From, string To)> Crossings(
        DisputeState war, SecurityState state, DateOnly date)
    {
        foreach (var border in borders) yield return border;
        foreach (var o in state.Occupations ?? [])
        {
            if (o.DisputeId != war.Id || o.WarId != (war.ActiveWarId ?? war.Id) ||
                o.WithdrawalOn != null || o.CessionOn != null || !war.Opposes(o.Controller, o.Sovereign) ||
                !war.Battles.Any(b => b.Id == o.BattleId && b.LocalParties != null)) continue;
            foreach (var next in adjacent[o.RegionId].Order(StringComparer.Ordinal))
            {
                if (_administrators.GetValueOrDefault(next) != o.Sovereign ||
                    (state.Occupations ?? []).Any(zone => zone.RegionId == next)) continue;
                yield return (o.Sovereign, o.Controller, next, o.RegionId);
                if (!o.Disrupted && o.ControlLoss < .25 && date.DayNumber - o.Since.DayNumber >= 21)
                    yield return (o.Controller, o.Sovereign, o.RegionId, next);
            }
        }
    }

    internal static (string Left, string Right, string From, string To)[] LandBorders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing && !l.FleetOnly &&
            owners.ContainsKey(l.From) && owners.ContainsKey(l.To) && owners[l.From] != owners[l.To])
            .SelectMany(l => new[] { (owners[l.From], owners[l.To], l.From, l.To), (owners[l.To], owners[l.From], l.To, l.From) })
            .OrderBy(x => x.Item3, StringComparer.Ordinal).ThenBy(x => x.Item4, StringComparer.Ordinal).ToArray();
    }

    // The conflict ledger counts days of combat. Waiting for that counter to
    // advance can prevent the first ground contact of a new coalition entirely.
    internal static bool OpeningBorderReview(DisputeState war, DateOnly date)
    {
        if (war.WarSince is not { } since || war.PeaceOn != null || war.Initiator == null ||
            war.DomesticOpposition != null) return false;
        var days = date.DayNumber - since.DayNumber;
        return days is >= 3 and < 30 && (days - 3) % 7 == 0 && !WarStrategyCalendar.Paused(war) &&
            war.Members().Any(m => m.On <= date) && (WarEffort.Pressure(war) >= .6 || WarEffort.JointMobilization(war, date));
    }

    // A regional truce binds the two local opponents, including attempts to
    // bypass it via the next province. A naval dispute between the principals
    // similarly grants neither of them a new land claim. Other coalition
    // members can still act at their own borders in an escalated conflict.
    // Null means that no expansion at all is authorised.
    internal static HashSet<string>? RestrictedBorders(DisputeState war, bool regional, bool maritime)
    {
        if (war.PeaceOn != null || war.Surrender != null || WarStrategyCalendar.Paused(war) ||
            war.Chronicle is { } history && ConflictEvolution.Approved(history)) return null;
        var borders = new HashSet<string>(StringComparer.Ordinal);
        if (maritime) borders.Add(BilateralDiplomacy.Key(war.SideA, war.SideB));
        foreach (var front in war.Battles)
            if (front.ClosedOn == null && front.CeasefireUntil != null)
                borders.Add(BilateralDiplomacy.Key(front.LocalParties?.SideA ?? war.SideA,
                    front.LocalParties?.SideB ?? war.SideB));
        return regional || borders.Count == 0 ? borders : null;
    }

    internal readonly record struct BorderTarget(string Region, string Host, bool Reclaim, int Past, bool Staged);

    // A crossing from the original map can now lead into friendly territory.
    // Defensive authority extends only to recovering a lost province.
    internal static string? BorderRestriction(string actor, string controller, bool reclaim, bool offensive) =>
        controller == actor ? "Already controlled" : !offensive && !reclaim ? "Home defence only" : null;

    // Keep the authorised objective and the recovery of home territory first.
    // For other coalition operations favour an uncovered neighbour over an
    // additional axis against the same opponent. Only actual openings change
    // coverage. An unsuccessful attempt need not exhaust a country's options.
    internal static int PrioritizeBorders(List<BorderTarget> choices, int start, string? objective,
        IReadOnlyDictionary<string, int>? coverage)
    {
        (int Goal, int Fronts, int Ready, int History) Rank(BorderTarget t) =>
            (t.Region == objective ? 0 : coverage != null && t.Reclaim ? 1 : 2,
                coverage?.GetValueOrDefault(t.Host) ?? 0, t.Staged ? 0 : 1, t.Past);
        choices.Sort(start, choices.Count - start, Comparer<BorderTarget>.Create((a, b) =>
        {
            var order = Rank(a).CompareTo(Rank(b));
            return order != 0 ? order : string.CompareOrdinal(a.Region, b.Region);
        }));
        // A first front competes with the other viable first fronts. Provinces
        // on an existing line or behind a truce cannot dilute that decision.
        var uncovered = 0;
        if (coverage != null)
            for (var i = start; i < choices.Count; i++)
                if (coverage.GetValueOrDefault(choices[i].Host) == 0) uncovered++;
        return uncovered;
    }

    // A linked local dispute shares the episode and ledger, never the principals' territorial claims.
    private ImmutableArray<DisputeState> RegionalConflicts(ImmutableArray<DisputeState> disputes,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, SecurityState state, CivilTransportState? civil)
    {
        if (scenario.Id != "world-2000" || _field == null || date.Day is not (1 or 15) &&
            !disputes.Any(w => OpeningBorderReview(w, date))) return disputes;
        const int reservePerFront = 3000;
        MovementDay? rear = null;
        MovementDay Rear() => rear ??= new MovementDay(scenario, state with { Disputes = disputes }, countries,
            date, civil, _transport?.RegionalLosses(state));
        var used = disputes.Where(d => d.WarSince != null && d.PeaceOn == null)
            .SelectMany(d => d.Battles).Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
        var pools = new Dictionary<string, FieldOperations.BorderReserve>();
        FieldOperations.BorderReserve Reserve(string actor)
        {
            if (!pools.TryGetValue(actor, out var pool))
                pools[actor] = pool = new(_field, forces[actor], Rear(), used, _defense.GetValueOrDefault(actor)?.Logistics);
            return pool;
        }
        var result = disputes.ToBuilder();
        foreach (var (index, war) in disputes.Index())
        {
            var opening = OpeningBorderReview(war, date);
            if (!opening && date.Day is not (1 or 15)) continue;
            if (war.DomesticOpposition != null || war.WarSince == null || war.PeaceOn != null ||
                war.Chronicle == null || !opening && war.Chronicle.Days < 3 || war.Chronicle.QuietDays >= 30 && !Review(war) ||
                !war.Members().Any() && WarEffort.Level(war) < .6 || WarStrategyCalendar.Secured(war)) continue;
            var effort = WarEffort.Pressure(war);
            var sustained = effort >= .6 && war.Chronicle.Days >= 30 && war.Members().Any();
            if (date.Day != 1 && !sustained && !opening) continue;
            var members = war.Members().Where(p => p.On <= date).DistinctBy(p => p.CountryId)
                .ToDictionary(p => p.CountryId, p => p.Ally);
            members[war.SideA] = war.SideA;
            members[war.SideB] = war.SideB;
            var regional = effort >= .6 && members.Count > 2;
            var restrictions = RestrictedBorders(war, regional, OverseasCalendar.IsMaritime(war));
            if (restrictions == null || CeasefireNegotiations.General(war, state.CeasefireOffers, date)) continue;
            var planned = _disputes[war.Id].Fronts.Select(f => f.RegionId).ToHashSet(StringComparer.Ordinal);
            var prior = war.Battles.Where(b => b.LocalParties != null)
                .Select(b => BilateralDiplomacy.Key(b.LocalParties!.SideA, b.LocalParties.SideB)).ToHashSet();
            var episode = war.ActiveWarId ?? war.Id;
            var additions = war.Battles.ToBuilder();
            var review = ImmutableArray.CreateBuilder<DeploymentBlock>();
            var historyByRegion = war.Battles.ToLookup(b => b.RegionId, StringComparer.Ordinal);

            BattleState[] Active(string actor) => additions.Where(b => b.ClosedOn == null &&
                (members[actor] == war.SideA ? b.LocalParties?.SideA ?? war.SideA : b.LocalParties?.SideB ?? war.SideB) == actor).ToArray();

            int Slots(string actor, BattleState[] active, int free, int targets, WarMandate? policy)
            {
                var flank = members[actor] == war.SideA ? ConflictSide.A : ConflictSide.B;
                var deployed = active.Sum(b => ForcePlanning.OnLine(b.Line?.Side(flank), actor).Personnel);
                var size = Math.Min(forces[actor].ActivePersonnel ?? 0, free + deployed);
                return CampaignModel.FrontLimit(size, effort, targets + active.Length,
                    policy?.OfficerShortage ?? 0) - active.Length;
            }

            bool Offensive(string actor, WarMandate? policy, bool defending) =>
                CanFight(actor) && policy is not { Support: < 25 } &&
                DeploymentAuthorization.CanOpenAbroad(war, countries[actor], _countries[actor].Charter,
                    _defense.GetValueOrDefault(actor)?.ProtectiveGuard == true) &&
                (members[actor] == war.Initiator || effort >= .6 && war.Chronicle.Days >= 35 &&
                    (Authorized(actor) || defending && countries[actor].GovernmentSupport >= 30));

            foreach (var pair in date.Day == 1 ? disputes : ImmutableArray<DisputeState>.Empty)
            {
                if (pair.Id == war.Id || pair.DomesticOpposition != null || pair.WarSince != null ||
                    !members.TryGetValue(pair.SideA, out var a) || !members.TryGetValue(pair.SideB, out var b) || a == b ||
                    prior.Contains(BilateralDiplomacy.Key(pair.SideA, pair.SideB)) ||
                    restrictions.Count > 0 && restrictions.Contains(BilateralDiplomacy.Key(pair.SideA, pair.SideB))) continue;
                var source = _disputes[pair.Id];
                if (!source.Modeled || OverseasCalendar.IsMaritime(pair) || source.Fronts.IsEmpty || !Authorized(pair.SideA) || !Authorized(pair.SideB)) continue;
                var region = source.Fronts[0].RegionId;
                if (used.Contains(region) || planned.Contains(region) || war.Battles.Any(b => b.RegionId == region) || (state.BufferRegions ?? []).Contains(region)) continue;
                var tension = Math.Max(0, -Math.Min(pair.AttitudeA, pair.AttitudeB));
                var chance = Math.Clamp(.06 + tension / 250 + (pair.Politics?.Pressure ?? 0) / 300, .06, .6);
                if (RandomEventCalendar.Sample(scenario.EventSeed, date, "coalition-region", episode + "/" + pair.Id) >= chance) continue;
                // A political claim is not a landing. An expedition must secure
                // access of its own before it can establish an overseas front.
                var area = Rear();
                var host = area.Controllers.GetValueOrDefault(region, _administrators[region]);
                if (host != pair.SideA && host != pair.SideB || area.Contested.Contains(region)) continue;
                var actor = host == pair.SideA ? pair.SideB : pair.SideA;
                var policy = WarStrategyCalendar.Mandate(war.Chronicle.Strategy, actor, active: true) ??
                    WarStrategyCalendar.Mandate(war.Chronicle.Strategy, actor);
                if (!Offensive(actor, policy, false) || policy is { Left: not null } or { Exhaustion: >= 65 } ||
                    forces[actor].ApprovedMonthlyBudget is not > 0 || disputes.Any(d => d.Id != war.Id && d.Opposes(actor, host)))
                {
                    review.Add(new(actor + "/" + region, "Mandate or support"));
                    continue;
                }
                var pool = Reserve(actor);
                if (!pool.CanSustain(reservePerFront))
                {
                    review.Add(new(actor + "/" + region, "Sustainment limit"));
                    continue;
                }
                if (Slots(actor, Active(actor), pool.Ready(), 1, policy) <= 0)
                {
                    review.Add(new(actor + "/" + region, "Command capacity"));
                    continue;
                }
                if (_field.LandAccess(actor, region, area, []).Routes == 0 || !pool.TryAssign(region, reservePerFront))
                {
                    review.Add(new(actor + "/" + region, "No supplied crossing"));
                    continue;
                }
                var local = a == war.SideA ? new RegionalParties(pair.SideA, pair.SideB) : new(pair.SideB, pair.SideA);
                used.Add(region);
                var id = episode + "-region-" + region;
                additions.Add(new(id, region, host, date, 0, 0, 0, 0, [0],
                    MandatedIntensity: BattleIntensity.Low, LocalParties: local));
                events.Add(new(id + "/opening", "crisis_spreads", date, actor, region,
                    "Regional conflict joins the war", war.Name, null, PartnerCountryId: host));
            }
            // Every belligerent reviews its own crossings. A defensive mandate
            // can authorize a counterstroke but grants no territorial claim.
            var candidates = Crossings(war, state, date).Where(x => members.TryGetValue(x.Left, out var a) &&
                members.TryGetValue(x.Right, out var b) && a != b).GroupBy(x => x.Left);
            if (war.Initiator != null && (opening || effort >= .6 || war.Campaign?.Theatre != null))
                foreach (var direction in candidates)
                {
                    var actor = direction.Key;
                    var side = members[actor];
                    var counter = side != war.Initiator;
                    if (opening && effort < .6 && actor != war.Initiator &&
                        !war.Members().Any(p => p.CountryId == actor && p.JointDeclaration)) continue;
                    var policy = WarStrategyCalendar.Mandate(war.Chronicle.Strategy, actor, active: true) ??
                        WarStrategyCalendar.Mandate(war.Chronicle.Strategy, actor);
                    var active = Active(actor);
                    // Early reviews give each actor a first viable axis. Broadening
                    // an established theatre remains a regular command decision.
                    if (opening && date.Day != 1 && active.Length > 0) continue;
                    var defending = CoalitionSettlement.DefendingHome(war, actor, date);
                    var occupiedHome = state.Occupations?.Any(o => o.DisputeId == war.Id &&
                        o.Sovereign == actor && o.WithdrawalOn == null && o.CessionOn == null) == true;
                    var permitted = Offensive(actor, policy, defending);
                    var recovery = (defending || occupiedHome) && CanDefend(actor) &&
                        policy is { Support: >= 20, OpenToPeace: false } && countries[actor].GovernmentSupport >= 15;
                    if ((!permitted && !recovery) || policy is { Left: not null } or { Exhaustion: >= 65 } ||
                        forces[actor].ApprovedMonthlyBudget is not > 0)
                    {
                        review.Add(new(actor, "Mandate or support"));
                        continue;
                    }
                    var force = forces[actor];
                    var support = policy?.Support ?? 0;
                    var pool = Reserve(actor);
                    if (!pool.CanSustain(reservePerFront))
                    {
                        review.Add(new(actor, "Sustainment limit"));
                        continue;
                    }
                    var free = pool.Ready();
                    // Retain every origin, including alternatives when a route is cut.
                    var targets = direction.ToLookup(x => x.To, StringComparer.Ordinal);
                    var slots = Slots(actor, active, free, targets.Count, policy);
                    var redirect = Review(war) && !counter;
                    var established = active.Length == 0 || active.Any(b => b.ActiveDays >= 21 &&
                        b.Line is { LimitedTheatre: false } line &&
                        line.Side(side == war.SideA ? ConflictSide.A : ConflictSide.B) is { Delivery: >= .4, Isolation: 0 });
                    if (free < reservePerFront || slots <= 0)
                    {
                        review.Add(new(actor, free < reservePerFront ? "No ready reserve" : "Command capacity"));
                        continue;
                    }
                    var area = Rear();
                    var objective = WarStrategyCalendar.Target(war, actor);
                    var coverage = regional ? new Dictionary<string, int>(StringComparer.Ordinal) : null;
                    if (coverage != null)
                        foreach (var front in active)
                        {
                            var enemy = side == war.SideA ? front.LocalParties?.SideB ?? war.SideB :
                                front.LocalParties?.SideA ?? war.SideA;
                            coverage[enemy] = coverage.GetValueOrDefault(enemy) + 1;
                        }
                    bool Ready(string origin) => !area.Blocked(origin) && !area.Contested.Contains(origin) &&
                        !area.Severed(actor).Contains(origin) &&
                        area.Controllers.GetValueOrDefault(origin, _administrators[origin]) == actor;
                    var choices = new List<BorderTarget>(targets.Count);
                    foreach (var crossings in targets)
                    {
                        var region = crossings.Key;
                        var reclaim = _administrators[region] == actor;
                        if (used.Contains(region) || (state.BufferRegions ?? []).Contains(region)) continue;
                        var host = area.Controllers.GetValueOrDefault(region, _administrators[region]);
                        if (BorderRestriction(actor, host, reclaim, permitted) is { } constraint)
                        {
                            review.Add(new(actor + "/" + region, constraint));
                            continue;
                        }
                        if (!members.TryGetValue(host, out var opponent) || opponent == side ||
                            restrictions.Count > 0 && restrictions.Contains(BilateralDiplomacy.Key(actor, host)) ||
                            !CanDefend(host) || disputes.Any(d => d.Id != war.Id && d.Opposes(actor, host))) continue;
                        if (!crossings.Any(x => x.Right == host && Ready(x.From)))
                        {
                            review.Add(new(actor + "/" + region, "No supplied crossing"));
                            continue;
                        }
                        var staged = regional && crossings.Any(x => x.Right == host && Ready(x.From) &&
                            area.SupplyCapacity(x.From) >= .65 && pool.ReadyAt(x.From) >= reservePerFront);
                        choices.Add(new(region, host, reclaim, historyByRegion[region].Count(), staged));
                    }
                    var uncovered = PrioritizeBorders(choices, 0, objective, coverage);
                    for (var i = 0; i < choices.Count; i++)
                    {
                        var (region, host, reclaim, past, _) = choices[i];
                        var history = historyByRegion[region];
                        void Reject(string reason) => review.Add(new(actor + "/" + region, reason));
                        // A shortage on a distant line cannot strand an independently
                        // supplied reserve already at a different border.
                        var local = 0;
                        HashSet<string>? origins = null;
                        if (sustained && !established && !redirect && active.All(b => b.Administrator != host))
                        {
                            origins = targets[region].Where(x => x.Right == host && Ready(x.From) &&
                                area.SupplyCapacity(x.From) >= .65).Select(x => x.From).ToHashSet();
                            local = pool.Ready(origins);
                        }
                        if (!established && !redirect && local < 6000)
                        { Reject("Establish supply"); continue; }
                        var readiness = Math.Clamp((local > 0 ? local : free) / 45000d, 0, 1) * Math.Clamp(force.Readiness / 75d, 0, 1);
                        var reserves = sustained && established ? readiness * Math.Clamp((support - 25) / 25, 0, 1) *
                            (force.Stores?.Availability ?? 1) : 0;
                        if (!FieldOperations.Regrouped(history, date, policy?.Exhaustion ?? 0, reserves))
                        { Reject("Regrouping"); continue; }
                        var independent = actor != war.SideA && actor != war.SideB;
                        var establishedBorder = active.Any(b => b.Administrator == host && b.ActiveDays >= 21);
                        var localDefense = counter && active.Any(b => b.Administrator == actor && b.ActiveDays >= 14);
                        var initiative = regional
                            ? readiness * (localDefense ? .42 : establishedBorder ? .25 : !counter ? .18 : 0) : 0;
                        var alternatives = coverage?.GetValueOrDefault(host) == 0 ? uncovered : targets.Count;
                        var chance = Math.Clamp(.04 + countries[actor].GovernmentSupport / 500 +
                            war.Chronicle.Days / 600d + (redirect ? .23 : 0), .06, redirect ? .62 : .38) *
                            (counter ? .55 : 1) * (independent ? .8 : 1) / Math.Sqrt(alternatives);
                        // A second axis can relieve a supplied, contested front. Once
                        // repulsed, favour a fresh approach over another identical attack.
                        var pressure = active.Any(b => b.Administrator == actor && b.ActiveDays >= 14);
                        var relief = reclaim ? .6 : pressure || establishedBorder ? .28 :
                            active.Length == 0 && past > 0 ? .16 : 0;
                        var width = Math.Sqrt(alternatives / (double)Math.Min(slots, alternatives));
                        chance = Math.Min(.85, chance + (initiative + relief * reserves) / width);
                        if (RandomEventCalendar.Sample(scenario.EventSeed, date, "border-spillover", episode + "/" + actor + "/" + region) >= chance)
                        { Reject("Operation deferred"); continue; }
                        if (_field.LandAccess(actor, region, area, []).Routes == 0 || !pool.TryAssign(region, reservePerFront, origins))
                        { Reject("No supplied crossing"); continue; }
                        var id = $"{episode}-region-{region}/{date:yyyyMMdd}";
                        var parties = side == war.SideA ? new RegionalParties(actor, host) : new(host, actor);
                        additions.Add(new(id, region, host, date, 0, 0, 0, 0, [0],
                            MandatedIntensity: BattleIntensity.Low, Dynamic: true,
                            PreviousBattleId: history.MaxBy(b => b.OpenedOn)?.Id,
                            LocalParties: parties.SideA == war.SideA && parties.SideB == war.SideB ? null : parties));
                        events.Add(new(id + "/opening", "crisis_spreads", date, actor, region,
                            "Regional conflict joins the war", war.Name, null, PartnerCountryId: host));
                        used.Add(region);
                        slots--;
                        free -= reservePerFront;
                        if (i + 1 == choices.Count) break;
                        if (!pool.CanSustain(reservePerFront))
                        {
                            review.Add(new(actor, "Sustainment limit"));
                            break;
                        }
                        if (slots <= 0 || free < reservePerFront)
                        {
                            review.Add(new(actor, free < reservePerFront ? "No ready reserve" : "Command capacity"));
                            break;
                        }
                        // Establish a supply line before further expansion from rest.
                        if (active.Length == 0 || local > 0)
                        {
                            review.Add(new(actor, "Establish supply"));
                            break;
                        }
                        if (coverage != null)
                        {
                            coverage[host] = coverage.GetValueOrDefault(host) + 1;
                            uncovered = PrioritizeBorders(choices, i + 1, objective, coverage);
                        }
                    }
                }
            if (additions.Count != war.Battles.Length || review.Count > 0 || war.FrontReview != null)
                result[index] = war with { Battles = additions.ToImmutable(), FrontReview = review.Count > 0 ? review.ToImmutable() : null };
        }
        return result.ToImmutable();

        bool Review(DisputeState war) => war.Campaign?.Theatre != null && WarEffort.Level(war) >= .6 &&
            WarEffort.Unfinished(war) > 0 && war.Initiator is { } lead &&
            forces.GetValueOrDefault(lead)?.Deployment?.Theatres.Any(t =>
                t.War == ForcePlanning.Key(war) && t.WithoutFront >= 42) == true;
        bool Authorized(string id) => countries[id].GovernmentSupport >= 45 && CanFight(id);
        bool CanFight(string id) => CanDefend(id) && forces[id].Governance?.CanAuthorize != false;
        bool CanDefend(string id) => countries[id].Institutions?.HasState != false &&
            forces.GetValueOrDefault(id) is { ActivePersonnel: > 0 } force && force.Governance?.CanContinue != false;
    }
}
