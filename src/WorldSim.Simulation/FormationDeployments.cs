using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FormationFront(string BattleId, string RegionId, string CountryId, double Commitment,
    bool Naval, bool MayEnter, FieldForce? Condition = null, bool Reinforce = false, bool Limited = false, bool Objective = false, int ActiveDays = 0, double Effort = 0,
    string? Opponent = null, int Contact = 0, ConflictSide Flank = ConflictSide.A, bool Principal = true,
    double Retreat = 0, double Urgency = 0, int AidRequested = 0);

internal sealed partial class FormationDeployments(Scenario scenario, FormationRoutes routes)
{
    public FormationDeployments(Scenario scenario, FormationNetwork network) : this(scenario, new FormationRoutes(scenario, network)) { }

    private readonly NavalGeography? _sea = scenario.Id == "world-2000" ? new(scenario.Security?.FormationNetwork) : null;
    private readonly HashSet<string> _microRegions = scenario.Countries.Where(Microstates.Includes)
        .SelectMany(c => c.Regions).Select(r => r.Id).ToHashSet();
    private readonly FormationTravel _travel = new(scenario, routes);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);

    public DefenseState Advance(DefenseState force, SecurityState security, IEnumerable<FormationFront> requests, bool hasGovernment,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, MovementDay traffic, DeploymentLogisticsPolicy? policy,
        StagingOrder? staging = null, IEnumerable<OverseasCampaign>? campaigns = null)
    {
        if (force.Composition is not { } composition) return force;
        // Reserve a share only for columns ready to load. After ground
        // dispatch, transport may also use any remaining daily allowance.
        int? groundLimit = null;
        int GroundLimit(DeploymentLogisticsPolicy? logistics)
        {
            // A legacy roster can outlive its transport policy. An explicit
            // allocation still limits departures, even when it is zero.
            if (logistics == null) return force.Deployment?.MovementCapacity ?? int.MaxValue;
            if (groundLimit is { } cached) return cached;
            var limit = DeploymentLogistics.MovementLimit(force, logistics, date);
            var loading = (composition.Formations ?? []).Where(g => g.Mission?.Lift is
            { Returning: false, Equipped: false, Approach: null })
                .Sum(g => Math.Max(0d, g.Personnel + g.Mission!.Lift!.Cargo - g.Mission.Lift.Loaded -
                    (g.Mission.Lift.Freight?.Loaded ?? 0)));
            groundLimit = limit - (int)Math.Min(limit * .25, loading);
            return groundLimit.Value;
        }
        var fronts = hasGovernment ? requests.Where(item => item.Commitment > 0).DistinctBy(item => item.BattleId).ToArray() : [];
        // Stagger routine voyages by country. Derive the rotation from the game
        // calendar so a saved game does not need a separate schedule.
        var elapsed = date.DayNumber - scenario.Start.DayNumber;
        const int cycleDays = 75;
        var voyage = _sea != null && fronts.Length == 0 && hasGovernment && force.ApprovedMonthlyBudget > 0 &&
            elapsed > 0 && force.Navy != null &&
            elapsed % cycleDays == force.CountryId.Aggregate(17u, (n, ch) => unchecked(31 * n + ch)) % cycleDays;
        var needsPort = _sea != null && force.Navy != null && composition.Presence.Any(p =>
            p.Personnel > 0 && p.Branch == MilitaryBranch.Navy && !_sea.Connected(p.RegionId)) &&
            ScenarioIndex.For(scenario).Countries[force.CountryId].Regions.Any(r => _sea.Connected(r.Id));
        if (force.Assembly == null && staging == null && !voyage && !needsPort && fronts.Length == 0 && composition.Formations?.Any(item => item.Mission is not null ||
            item.Movement is not null || item.Fatigue > 0 || item.RestUntil is not null || item.RegionId != item.Home || item.DetachmentOf is not null) != true) return force;

        if (staging != null || force.Assembly != null || force.OtherAssemblies != null)
            force = PrepareSites(force, staging, policy, hasGovernment, security, traffic, fronts);
        var orders = force.Operations?.Orders ?? [];
        var ordersByFront = new Dictionary<string, FrontOrder>(orders.Length);
        foreach (var order in orders) ordersByFront.TryAdd(order.Battle, order);
        FrontOrder? Order(FormationFront f) => ordersByFront.GetValueOrDefault(f.BattleId);
        var controllers = traffic.Controllers;
        string Controller(string region) => controllers.GetValueOrDefault(region, _owners[region]);
        var contested = traffic.Contested;
        var permanent = traffic.Stations(_owners, force.CountryId);
        permanent.ExceptWith(contested);
        // A right to billet troops is not a right to fly aircraft or base a
        // fleet. Share the domestic set unless an agreement adds a site.
        HashSet<string> WithAgreements(MilitaryBranch branch)
        {
            var sites = permanent;
            foreach (var permit in security.Stations?.Agreements ?? [])
                if (permit.Guest == force.CountryId && !sites.Contains(permit.Region) &&
                    permit.Usable(branch, date, security, controllers))
                {
                    if (ReferenceEquals(sites, permanent)) sites = new(permanent, StringComparer.Ordinal);
                    sites.Add(permit.Region);
                }
            return sites;
        }
        var accessible = WithAgreements(MilitaryBranch.Land);
        HashSet<string>? airfields = null, harbours = null;
        HashSet<string> Bases(MilitaryBranch branch) => branch switch
        {
            MilitaryBranch.Air => airfields ??= WithAgreements(branch),
            MilitaryBranch.Navy => harbours ??= WithAgreements(branch),
            _ => accessible
        };
        // A coalition mandate grants access to the defended front only, subject
        // to the host's transit decision. It does not open other bases or neutral land.
        for (int i = 0; i < fronts.Length; i++)
        {
            var f = fronts[i];
            if (!f.MayEnter && f.Effort >= .6 && !f.Limited && Controller(f.RegionId) is { } host &&
                host != force.CountryId && !traffic.Blocked(f.RegionId) && traffic.CanReinforce(force.CountryId, host, f.BattleId))
                fronts[i] = f with { MayEnter = true };
        }
        var timer = SettlementTimer.Detailed();
        var groups = ArmyFormations.For(composition).ToBuilder();
        TransitAccess? outbound = null, inbound = null;
        Dictionary<(bool, TransitPermit), TransitAccess>? singlePermit = null;
        List<(bool Returning, ImmutableArray<TransitPermit> Permits, TransitAccess Access)>? inherited = null;
        TransitAccess Access(bool returning, FormationMovement? current = null)
        {
            TransitAccess Make() => new(traffic, force.CountryId, accessible, _owners, controllers, contested, returning, current?.Transit);
            // The permit basis and expiry are part of the decision, even for
            // two columns passing through the same sovereign territory.
            if (current?.Transit is { Length: > 0 } previous)
            {
                if (previous.Length == 1)
                {
                    singlePermit ??= [];
                    var key = (returning, previous[0]);
                    if (!singlePermit.TryGetValue(key, out var item)) singlePermit[key] = item = Make();
                    return item;
                }
                inherited ??= [];
                foreach (var item in inherited)
                    if (item.Returning == returning && item.Permits.AsSpan().SequenceEqual(previous.AsSpan())) return item.Access;
                var access = Make();
                inherited.Add((returning, previous, access));
                return access;
            }
            return returning ? inbound ??= Make() : outbound ??= Make();
        }
        // Inbound rules, ownership, weather and contested regions are fixed for this roster only.
        Dictionary<(string, string, MilitaryBranch, GroundMobility?), FormationRoute?>? returns = null;
        FormationRoute? ReturnRoute(ArmyFormation g, string to)
        {
            returns ??= [];
            var key = (g.RegionId, to, g.Branch, g.Mobility);
            if (!returns.TryGetValue(key, out var path))
                returns[key] = path = routes.Find(g, to, Bases(g.Branch), date: date, transit: Access(true).Allowed);
            return path;
        }
        // A garrison must be physically present. Clear the old assignment on withdrawal or defeat.
        bool Garrison(ArmyFormation group, FormationMission mission, out bool firstDay)
        {
            firstDay = false;
            if (!hasGovernment || group.Branch != MilitaryBranch.Land || group.RegionId != mission.RegionId ||
                group.Movement != null || _owners[group.RegionId] == force.CountryId) return false;
            var occupation = security.Occupations?.FirstOrDefault(o => o.RegionId == group.RegionId);
            if (occupation != null)
            {
                firstDay = !_microRegions.Contains(group.RegionId) && !mission.Defending &&
                    !group.Id.EndsWith("/garrison", StringComparison.Ordinal);
                return occupation.Controller == force.CountryId && !(occupation.WithdrawalOn <= date || occupation.CessionOn <= date) &&
                    (occupation.BattleId == mission.BattleId || mission.Defending);
            }
            if (mission.Defending) return false;
            var yesterday = traffic.Yesterday(security, date);
            if (group.Id.EndsWith("/garrison", StringComparison.Ordinal))
                return yesterday.Closed.Contains(mission.BattleId);
            firstDay = yesterday.WonOnLine.Contains((mission.BattleId, force.CountryId));
            return firstDay;
        }
        var moving = groups.Where(item => item.Movement is not null).Sum(item => (double)item.Personnel);
        var operations = composition.Services.Sum(item => item.Plan.BudgetShare * (1 - item.Plan.PayrollShare - item.Plan.InvestmentShare));
        var budget = Math.Max(0, force.ApprovedMonthlyBudget.GetValueOrDefault() * operations * .1 / DateTime.DaysInMonth(date.Year, date.Month));
        var unitCost = (policy?.DailyCostMillionsPerThousand ?? .0004) / 1000;
        bool OpenLeg(string from, string to, string method) => _travel.OpenLeg(from, to, method, traffic);
        (string Region, FormationRoute? Route) Alternate(ArmyFormation group) => Bases(group.Branch)
            .Where(region => routes.CanStation(group.Branch, region))
            .OrderBy(region => routes.Distance(group.RegionId, region)).ThenBy(region => region, StringComparer.Ordinal)
            .Select(region => (Region: region, Route: ReturnRoute(group, region)))
            .FirstOrDefault(item => item.Route is not null);
        bool Exposed(string site) => staging?.All().Any(o => o.Alert >= .55 &&
            (o.Region == site || o.Additional.Contains(site))) == true;
        (string Region, FormationRoute? Path) BackupAirfield(ArmyFormation group)
        {
            var fields = Bases(MilitaryBranch.Air);
            return fields.Where(r => r != group.RegionId && !Exposed(r) && !fronts.Any(f => f.RegionId == r) &&
                    routes.CanStation(MilitaryBranch.Air, r) && StrikeOperations.Availability(force, r, date) >= .85)
                .OrderBy(r => routes.Distance(group.RegionId, r)).ThenBy(r => r, StringComparer.Ordinal)
                .Select(r => (Region: r, Path: routes.Find(group, r, fields, date: date, transit: Access(false).Allowed,
                    open: OpenLeg)))
                .FirstOrDefault(x => x.Path != null);
        }
        var changed = orders.Length > 0 && Consolidate(groups);
        if (force.Deployment != null && orders.Length > 0) changed |= Refill(groups);
        if (needsPort)
        {
            // Older snapshots can contain idle crews assigned to an inland region.
            var port = ScenarioIndex.For(scenario).Countries[force.CountryId].Regions
                .Where(r => accessible.Contains(r.Id) && _sea!.Connected(r.Id))
                .OrderByDescending(r => r.Population).ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
            if (port != null)
                for (int i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    if (g.Branch != MilitaryBranch.Navy || _sea!.Connected(g.Home) || g.RegionId != g.Home ||
                        g.Movement != null || g.Mission != null || g.DetachmentOf != null || g.EquipmentPurchaseId != null) continue;
                    groups[i] = g with { RegionId = port.Id, HomeRegionId = port.Id };
                    changed = true;
                }
        }
        if (policy != null && force.DeploymentSupply != null && orders.Length > 0)
        {
            foreach (var region in force.DeploymentSupply.Regions.Where(r => r.ConsecutiveShortfallDays > 0 || r.WithdrawUntil > date))
            {
                var front = fronts.FirstOrDefault(f => f.RegionId == region.RegionId && Order(f) is { Phase: not "Withdraw" });
                if (front.BattleId == null) continue;
                var count = Thin(groups, front, region, policy, date, g =>
                    ReturnRoute(g, g.Home) != null, GroundLimit(policy));
                if (region.WithdrawUntil > date && count > 0)
                    groundLimit = Math.Max(0, GroundLimit(policy) - (int)Math.Ceiling(1.5 * count));
                if (count == 0) continue;
                changed = true;
                events.Add(new($"{date:yyyyMMdd}/relief/{force.CountryId}/{front.BattleId}",
                    "deployment_reduced", date, force.CountryId, region.RegionId, "Deployment reduced",
                    FormattableString.Invariant($"{count:N0} personnel leave an undersupplied front."), null));
            }
        }
        timer.Next("deploy.prepare");
        // Withdraw exhausted columns only if a real route back exists.
        // Leave the rearguard in contact until the other columns have departed.
        var withdrawing = new HashSet<string>();
        // Release one column per review. Personnel must return before being
        // available to a different war. Do not abandon the sole covering unit.
        if (force.Deployment != null)
            foreach (var front in fronts.Where(f => !f.Limited && (f.ActiveDays >= 7 || f.Urgency > .42)))
            {
                var ready = groups.Where(g => g.Branch == MilitaryBranch.Land && g.Mission?.BattleId == front.BattleId &&
                    g.Mission.Lift == null && g.RegionId == front.RegionId && g.Movement == null).ToArray();
                var readyPersonnel = ready.Sum(g => g.Personnel);
                var surplus = readyPersonnel - front.Commitment * (force.ActivePersonnel ?? 0);
                if (ready.Length < 2) continue;
                if (front.Urgency < .16 && fronts.Any(f => f.Urgency >= .48))
                    surplus = Math.Max(surplus, readyPersonnel * .14);
                // Transfer a rested surplus column along a real route within
                // the same war. Keep a covering unit and debit today's dispatch.
                if (policy != null && surplus > 0 && force.Governance?.CanAuthorize != false &&
                    traffic.Theatre(force.Deployment, front.BattleId) is { } plan)
                {
                    var redirected = false;
                    var busy = DeploymentLogistics.Dispatched(groups, date);
                    foreach (var next in fronts.Where(f => f.BattleId != front.BattleId && f.MayEnter && f.Reinforce &&
                        !f.Limited && f.Urgency >= front.Urgency && traffic.Sector(plan, f.BattleId) != null && !traffic.Blocked(f.RegionId) &&
                        Order(f)?.Phase is not ("Withdraw" or "Resupply") && DeploymentLogistics.CanDeploy(force, f.RegionId, date))
                        .OrderByDescending(f => f.Urgency).ThenByDescending(f => Order(f)?.Priority ?? 0))
                    {
                        var gap = next.Commitment * (force.ActivePersonnel ?? 0) - groups.Where(g =>
                            (g.Mission?.Lift?.LandingBattle ?? g.Mission?.BattleId) == next.BattleId).Sum(g => g.Personnel);
                        var column = ready.Where(g => g.Personnel <= Math.Min(gap, surplus) && g.DetachmentOf != null &&
                            g.Fatigue < 45 && StrikeOperations.OnDuty(g, date) && g.Personnel * DeploymentLogistics.Load(g) +
                            busy <= GroundLimit(policy))
                            .OrderByDescending(g => g.Personnel).FirstOrDefault();
                        if (column == null || routes.Find(column, next.RegionId, accessible, Access(false).Allowed, true, date)
                            is not { Days: > 0 } path || path.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                        groups[groups.IndexOf(column)] = Schedule(column with
                        {
                            Mission = new(next.BattleId, next.RegionId, Controller(next.RegionId) == force.CountryId)
                        }, next.RegionId, path, MarchPurpose.Deployment);
                        changed = redirected = true;
                        break;
                    }
                    if (redirected) continue;
                }
                var rotate = ready.Where(g => g.Home != g.RegionId && g.DetachmentOf != null &&
                    (g.Personnel <= surplus || (g.Fatigue >= 65 || front.Condition?.Fatigue >= .70) &&
                        front.Urgency < .45 && readyPersonnel - g.Personnel >= Math.Max(1, front.Contact * .65)))
                    .OrderByDescending(g => g.Fatigue).ThenBy(g => g.Personnel)
                    .FirstOrDefault(g => ReturnRoute(g, g.Home) != null);
                if (rotate != null) withdrawing.Add(rotate.Id);
            }
        foreach (var order in orders.Where(o => o.Phase == "Withdraw"))
        {
            var exposed = groups.Where(g => g.Branch == MilitaryBranch.Land && g.Mission?.BattleId == order.Battle &&
                g.Mission.Lift == null && g.RegionId != g.Home).OrderByDescending(g => g.Fatigue)
                .ThenBy(g => g.Id, StringComparer.Ordinal).ToArray();
            var left = exposed.Sum(g => g.Personnel);
            var quota = left * .45;
            foreach (var g in exposed)
            {
                if (quota <= 0 || traffic.Blocked(g.RegionId)) continue;
                if (ReturnRoute(g, g.Home) == null) continue;
                var capacity = traffic.Marches?.Capacity(g.RegionId) ?? left;
                if (capacity <= 0) continue;
                withdrawing.Add(g.Id);
                quota = Math.Min(quota, capacity) - g.Personnel;
            }
        }
        // The set of fronts is fixed while troops advance. Roster entries
        // themselves can change or split, so read those in their original order.
        var byBattle = fronts.ToDictionary(f => f.BattleId, StringComparer.Ordinal);
        var suspended = force.DeploymentSupply?.Regions.Where(r => r.WithdrawUntil > date)
            .Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        // Account for every post once, even when an existing garrison is
        // listed after the arriving units. Troops on the way home do not count.
        Dictionary<string, int>? vacancies = null;
        int Vacancies(string region)
        {
            vacancies ??= new(StringComparer.Ordinal);
            if (vacancies.TryGetValue(region, out var remaining)) return remaining;
            var area = ScenarioIndex.For(scenario).Regions[region];
            remaining = OccupationSecurity.Required(area, security.Occupations?.FirstOrDefault(o =>
                o.RegionId == region)?.Resistance ?? 0);
            foreach (var unit in groups)
                if (unit.RegionId == region && unit.Mission is { Lift: null } mission &&
                    !byBattle.ContainsKey(mission.BattleId) && !withdrawing.Contains(unit.Id) &&
                    Garrison(unit, mission, out var arriving) && !arriving)
                    remaining -= unit.Personnel;
            return vacancies[region] = remaining;
        }
        FormationFront StagedFront(string opponent)
        {
            foreach (var front in fronts)
                if (front.Opponent == opponent && front.MayEnter && !front.Limited &&
                    Order(front)?.Phase != "Withdraw" && !traffic.Blocked(front.RegionId) &&
                    DeploymentLogistics.CanDeploy(force, front.RegionId, date)) return front;
            return default;
        }
        bool CampaignAgainst(string opponent)
        {
            if (campaigns == null) return false;
            foreach (var campaign in campaigns)
                if (campaign.Defender == opponent && campaign.Initiators.Contains(force.CountryId) ||
                    campaign.Defender == force.CountryId && campaign.Initiators.Contains(opponent)) return true;
            return false;
        }
        string? Counterattack(string region)
        {
            foreach (var front in fronts)
                if (front.RegionId == region && front.MayEnter) return front.BattleId;
            return null;
        }
        timer.Next("deploy.rotate");
        FormationTravel.CorridorIndex? corridors = null;
        MovementCosts? accrued = null;
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            if (group.Mission?.Lift != null || group.Movement is { Purpose: MarchPurpose.Deployment } dispatched &&
                dispatched.StartedOn == date) continue;
            var holding = false;
            if (hasGovernment && group.Mission is { } stage && StagingOpponent(group) is { } other &&
                accessible.Contains(stage.RegionId) && !traffic.Blocked(stage.RegionId) &&
                !traffic.Severed(force.CountryId).Contains(stage.RegionId))
            {
                var next = StagedFront(other);
                holding = staging?.All().Any(o => o.Key == stage.BattleId &&
                    (o.Region == stage.RegionId || o.Additional.Contains(stage.RegionId))) == true ||
                    next.BattleId != null && group.Movement != null || CampaignAgainst(other);
                if (group.Movement == null && next.BattleId != null &&
                    (!StrikeOperations.OnDuty(group, date) || group.RegionId != next.RegionId &&
                        (policy != null || scenario.GlobalCalibration && force.Deployment != null) &&
                        DeploymentLogistics.Dispatched(groups, date) + group.Personnel * DeploymentLogistics.Load(group) >
                        GroundLimit(policy)))
                {
                    holding = true;
                    next = default;
                }
                if (group.Movement == null && next.BattleId != null &&
                    routes.Find(group, next.RegionId, accessible, Access(false).Allowed, true, date) is { } path &&
                    path.Days <= DateOnly.MaxValue.DayNumber - date.DayNumber)
                {
                    groups[index] = Schedule(group with
                    {
                        Mission = new(next.BattleId, next.RegionId, Controller(next.RegionId) == force.CountryId)
                    }, next.RegionId, path, MarchPurpose.Deployment);
                    changed = true;
                    continue;
                }
            }
            if (!holding && group.Mission is { } prior && !byBattle.ContainsKey(prior.BattleId) && !withdrawing.Contains(group.Id) &&
                Garrison(group, prior, out var firstDay))
            {
                holding = true;
                if (Counterattack(group.RegionId) is { } relief)
                {
                    // Reuse the garrison on a counterattack instead of leaving it invisible on a closed front.
                    group = group with { Mission = new(relief, group.RegionId, true) };
                    changed = true;
                }
                else if (!_microRegions.Contains(group.RegionId) && firstDay)
                {
                    var remaining = Vacancies(group.RegionId);
                    var keep = OccupationDetail(group.Personnel, remaining);
                    vacancies![group.RegionId] = remaining - keep;
                    if (keep == 0) holding = false;
                    else if (keep == group.Personnel)
                    {
                        group = group with { Mission = prior with { Defending = true } };
                        changed = true;
                    }
                    else
                    {
                        var establishment = CampaignModel.Establishment(group, keep);
                        groups.Add(group with
                        {
                            Id = group.Id + "/garrison",
                            Personnel = keep,
                            Establishment = establishment,
                            DetachmentOf = group.DetachmentOf ?? group.Id
                        });
                        group = group with { Personnel = group.Personnel - keep, Establishment = group.Establishment - establishment, Mission = null };
                        changed = true;
                    }
                }
                else if (!firstDay && !_microRegions.Contains(group.RegionId) && group.Personnel < CampaignModel.SquadSize &&
                    group.Id.EndsWith("/garrison", StringComparison.Ordinal) && Vacancies(group.RegionId) <= -group.Personnel)
                {
                    // Retire surplus fragments in older campaigns without opening a gap.
                    vacancies![group.RegionId] += group.Personnel;
                    holding = false;
                }
                else if (firstDay && group.DetachmentOf != null && group.Personnel >= 5)
                {
                    var keep = (group.Personnel + 4) / 5;
                    var establishment = CampaignModel.Establishment(group, keep);
                    groups.Add(group with
                    {
                        Id = group.Id + "/return",
                        Personnel = group.Personnel - keep,
                        Establishment = group.Establishment - establishment,
                        Mission = null
                    });
                    group = group with { Personnel = keep, Establishment = establishment };
                    changed = true;
                }
            }
            if (group.Mission is { } mission && (withdrawing.Contains(group.Id) || !holding && !byBattle.ContainsKey(mission.BattleId) ||
                group.Branch is MilitaryBranch.Air or MilitaryBranch.Navy &&
                !routes.Accessible(group.Branch, group.Movement?.DestinationRegionId ?? group.RegionId, Bases(group.Branch)) ||
                DeploymentLogistics.IsAway(group) && suspended?.Contains(mission.RegionId) == true &&
                !(group.Branch == MilitaryBranch.Land && group.RegionId == mission.RegionId &&
                    byBattle.GetValueOrDefault(mission.BattleId).Condition != null)))
            {
                group = group with
                {
                    Mission = null,
                    RestUntil = scenario.GlobalCalibration ? ArmyFormationOperations.RecoveryUntil(group, date) : group.RestUntil
                };
                if (group.Movement is { } cancelled)
                    group = ArmyFormationOperations.Complete(force.CountryId, group, cancelled, false, date, events,
                        "The original assignment ended before arrival.");
                changed = true;
            }
            if (group.Movement is { Purpose: MarchPurpose.Return } returning && !routes.Accessible(group.Branch, returning.DestinationRegionId, Bases(group.Branch))
                && Alternate(group).Route is not null)
            {
                group = ArmyFormationOperations.Complete(force.CountryId, group, returning, false, date, events);
                changed = true;
            }
            if (group.Movement is { } movement)
            {
                var forward = group.Branch == MilitaryBranch.Land && group.Mission is { } active &&
                    byBattle.TryGetValue(active.BattleId, out var target) && target.MayEnter && target.RegionId == movement.DestinationRegionId;
                group = _travel.Advance(force.CountryId, group, movement, forward, Bases(group.Branch),
                    Access(movement.Purpose == MarchPurpose.Return, movement), traffic, date, budget * group.Personnel / moving,
                    unitCost, events, out var spent, corridors ??= _travel.Begin(force.CountryId, traffic, accessible));
                if (group.Movement is { Purpose: MarchPurpose.Return, WaitingDays: >= DeploymentLogistics.ReinforcementHorizon } stalled &&
                    !FormationTravel.HasPassage(stalled))
                    group = CutOffReturn(force.CountryId, group, stalled, traffic, accessible, byBattle, ordersByFront, events);
                // Keep the addition order, including all earlier accruals.
                // Nothing in the march loop reads the updated account.
                if (spent.Total > 0) accrued = (accrued ?? force.Travel?.Accrued ?? new MovementCosts()).Add(spent);
                changed = true;
            }
            else if (holding && StagingOpponent(group) is { } opponent && force.AssemblyFor(opponent) is { } camp &&
                date.DayNumber - camp.Since.DayNumber >= 14)
            {
                group = group with { Fatigue = Math.Max(group.Fatigue, Math.Min(50, group.Fatigue + .38)) };
                changed = true;
            }
            else if (group.Fatigue > 0 || group.RestUntil <= date)
            {
                group = group with { Fatigue = Math.Max(0, group.Fatigue - 10), RestUntil = group.RestUntil > date ? group.RestUntil : null };
                changed = true;
            }
            groups[index] = group;
        }

        if (accrued != null) force = force with { Travel = new(accrued, force.Travel?.LastMonth ?? new()) };
        _travel.Finish(force.CountryId, corridors);
        timer.Next("deploy.travel");
        Dictionary<string, int>? parents = null;
        HashSet<int>? merged = null;
        for (var index = groups.Count - 1; index >= 0; index--)
        {
            var detachment = groups[index];
            if (detachment.DetachmentOf is not { } parentId || detachment.Mission is not null ||
                detachment.Movement is not null || detachment.RegionId != detachment.Home) continue;
            if (parents == null)
            {
                parents = new(StringComparer.Ordinal);
                for (int i = 0; i < groups.Count; i++) parents.TryAdd(groups[i].Id, i);
            }
            var parent = parents.TryGetValue(parentId, out var parentIndex) ? groups[parentIndex] : null;
            // An old order can outlive a reorganisation of the parent. Release
            // these troops at home without changing their service or equipment.
            if (parent is null || parentIndex == index || !ArmyFormationOperations.Compatible(parent, detachment))
            {
                groups[index] = detachment with { DetachmentOf = null };
                changed = true;
                continue;
            }
            if (parent.RegionId != detachment.RegionId || parent.Movement is not null || parent.Mission is not null)
                continue;
            groups[parentIndex] = ArmyFormationOperations.Combine(parent, detachment);
            (merged ??= []).Add(index);
            parents.Remove(detachment.Id);
            var id = FormattableString.Invariant($"army-rejoined-{detachment.Id}-{date:yyyy-MM-dd}");
            events.Add(new(id, "army_formations_merged", date, force.CountryId, parent.RegionId, "Detachment rejoins its formation",
                "The formation roster combines personnel at their home base.", null));
            changed = true;
        }

        Compact(groups, merged);
        if (hasGovernment)
        {
            // Use an ordinary funded journey to a working fallback airfield.
            if (force.Bases is { Length: > 0 } && budget > 0)
                for (var i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    if (g.Branch != MilitaryBranch.Air || g.Movement != null || g.Mission?.Lift != null ||
                        StrikeOperations.Availability(force, g.RegionId, date) > .62 &&
                        (!Exposed(g.RegionId) || g.Mission != null || g.RegionId != g.Home)) continue;
                    var backup = BackupAirfield(g);
                    if (backup.Path == null) continue;
                    groups[i] = Schedule(g with { HomeRegionId = g.Home, Mission = null }, backup.Region, backup.Path, MarchPurpose.Transfer);
                    changed = true;
                }
            if (staging != null && policy != null && budget > 0)
            {
                // Rotate first use of unused transport between competing preparations.
                var batch = staging.All().ToArray();
                for (var i = 0; i < batch.Length; i++)
                {
                    var current = batch[(date.DayNumber + i) % batch.Length];
                    foreach (var site in current.Additional.Prepend(current.Region))
                        changed |= Assemble(force, current with { Region = site }, groups, accessible, traffic, policy,
                            GroundLimit(policy), Schedule);
                }
            }
            if (voyage && moving == 0 && budget > 0)
            {
                var ready = groups.Where(g => StrikeOperations.ReadySailors(g, date) && g.RegionId == g.Home &&
                    g.Mission == null && g.DetachmentOf == null && g.EquipmentPurchaseId == null &&
                    g.Fatigue == 0 && accessible.Contains(g.Home) && _sea!.Exits(g.Home).Count > 0 &&
                    g.Personnel * unitCost <= budget).OrderBy(g => g.Id, StringComparer.Ordinal).ToArray();
                if (ready.Length > 0)
                {
                    var rotation = (elapsed - 1) / cycleDays;
                    var group = ready[rotation % ready.Length];
                    var exits = _sea!.Exits(group.Home);
                    var destination = exits[rotation / ready.Length % exits.Count].Id;
                    var route = routes.Find(group, destination, accessible, date: date, transit: Access(false).Allowed);
                    if (route is { Days: > 0 })
                    {
                        groups[groups.IndexOf(group)] = Schedule(group with { HomeRegionId = group.Home },
                            destination, route, MarchPurpose.Cruise);
                        changed = true;
                    }
                }
            }
            timer.Next("deploy.merge");
            // Reserve capacity for current assignments before considering any additional travel.
            var foreignRoom = CampaignPolicy.AbroadRoom(security, force, groups, _owners);
            var pool = fronts.Length == 0 ? null : new DispatchRoster(groups, date);
            DeploymentLogistics.SupportRoom? remainingRoom = null;
            DeploymentLogistics.SupportRoom Room() => !scenario.GlobalCalibration || policy == null
                ? DeploymentLogistics.SupportRoom.Unlimited
                : remainingRoom ??= DeploymentLogistics.Remaining(force, policy, date, groups, fronts, policy.MinimumCoverage);
            // Share the remaining daily envelope across outstanding requests. A single large
            // roster must not prevent another service from continuing an existing commitment.
            int Remaining(FormationFront front)
            {
                var request = Math.Min(1, front.Commitment) * (force.ActivePersonnel ?? 0);
                var target = front.Limited || front.Reinforce && front.Condition == null
                    ? Math.Round(request) : Math.Ceiling(request);
                var assigned = pool!.Assigned(front.BattleId);
                return (int)Math.Max(0, target - assigned);
            }
            bool Reinforce(FormationFront front)
            {
                if (!front.Reinforce) return false;
                var target = front.Commitment * (force.ActivePersonnel ?? 0);
                if (front.Condition != null) return ReliefPlanning.Dispatch(front, Remaining(front), target);
                // Combat elsewhere in the theatre does not mean every sector is
                // already in contact. Count troops en route against this sector.
                return ReliefPlanning.Assemble(front, Remaining(front), target,
                    traffic.Theatre(force.Deployment, front.BattleId)?.Order);
            }
            bool Priority(FormationFront front) => front.Objective && !front.Limited &&
                front.Condition is not ({ Isolation: > 0 } or { Delivery: < .3 } or { Routes: 0 });
            var hasObjective = fronts.Any(Priority);
            var pending = new Dictionary<(string, MilitaryBranch), int>(fronts.Length);
            var pendingWeight = 0;
            HashSet<string>? shortages = null;
            foreach (var region in force.DeploymentSupply?.Regions ?? [])
                if (region.ConsecutiveShortfallDays > 0) (shortages ??= []).Add(region.RegionId);
            ReadOnlySpan<MilitaryBranch> branches = [MilitaryBranch.Land, MilitaryBranch.Air, MilitaryBranch.Navy];
            foreach (var front in fronts)
            {
                var order = Order(front);
                if (order != null && (order.Phase == "Withdraw" || shortages?.Contains(front.RegionId) == true)) continue;
                foreach (var branch in branches)
                {
                    if (front.Limited && branch != MilitaryBranch.Land || branch == MilitaryBranch.Navy && !front.Naval ||
                        pool!.Reserves(branch).Count == 0 || pool.HasMission(branch, front.BattleId) &&
                        (branch != MilitaryBranch.Land || !Reinforce(front))) continue;
                    var weight = order != null
                        ? (order.Main ? 3 : 1) + (branch == MilitaryBranch.Air && order.Air ||
                            branch == MilitaryBranch.Navy && order.Naval ? 1 : 0)
                        : hasObjective && (Priority(front) || Controller(front.RegionId) == force.CountryId) ? 2 : 1;
                    if ((force.Council?.Orders.Branch, branch) is ("land", MilitaryBranch.Land) or
                        ("air", MilitaryBranch.Air) or ("navy", MilitaryBranch.Navy)) weight *= 2;
                    pending.Add((front.BattleId, branch), weight);
                    pendingWeight = checked(pendingWeight + weight);
                }
            }
            var threatened = fronts.Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
            if (force.Operations != null && policy != null)
            {
                var joint = fronts.Where(f => Order(f) != null && pending.ContainsKey((f.BattleId, MilitaryBranch.Land)))
                    .OrderBy(f => f.BattleId, StringComparer.Ordinal).ToArray();
                if (joint.Length > 0)
                {
                    var ground = joint.Sum(f => pending[(f.BattleId, MilitaryBranch.Land)]);
                    var room = Room().Share(ground, pendingWeight);
                    var transport = Math.Max(0, GroundLimit(policy) - pool!.Dispatched);
                    int RegionalRoom(FormationFront front) => DeploymentLogistics.RegionalRoom(front, policy,
                        traffic.SupplyCapacity(front.RegionId), pool.Away(front.RegionId), force);
                    timer.Next("deploy.demand");
                    var movements = AllocateGround(force, groups, joint, threatened, traffic, Access(false).Allowed,
                        transport, date, Remaining, ordersByFront.Count == orders.Length ? ordersByFront : null, room, pool, RegionalRoom);
                    timer.Next("deploy.ground");
                    pendingWeight -= ground;
                    foreach (var f in joint) pending.Remove((f.BattleId, MilitaryBranch.Land));
                    foreach (var move in movements)
                        Deploy(move.Front, move.Index, move.People, move.Front.RegionId, move.Route);
                }
            }
            timer.Next("deploy.dispatch");
            foreach (var front in fronts.OrderByDescending(item => Order(item)?.Priority ?? 0)
                .ThenByDescending(item => Controller(item.RegionId) == force.CountryId)
                .ThenByDescending(item => item.Condition?.Isolation > 0)
                .ThenByDescending(Priority)
                .ThenByDescending(item => item.Commitment).ThenBy(item => item.BattleId, StringComparer.Ordinal))
            {
                Assign(front, MilitaryBranch.Land);
                Assign(front, MilitaryBranch.Air);
                if (front.Naval) Assign(front, MilitaryBranch.Navy);
            }
            timer.Next("deploy.assign");
            // Precompute independent return routes. No shared movement
            // capacity or deployment budget is consumed by these searches.
            if (groups.Count >= 32 && Environment.ProcessorCount > 1)
            {
                var jobs = groups.Where(g => g.Movement == null && g.Mission == null && g.RegionId != g.Home &&
                    g.Branch == MilitaryBranch.Land && accessible.Contains(g.Home))
                    .DistinctBy(g => (g.RegionId, g.Home, g.Mobility)).ToArray();
                if (jobs.Length >= 12)
                {
                    var allow = Access(true);
                    var permitted = routes.Network.Names.Where(allow.Allowed).ToHashSet(StringComparer.Ordinal);
                    var results = new FormationRoute?[jobs.Length];
                    Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) },
                        i => results[i] = routes.Find(jobs[i], jobs[i].Home, accessible, date: date, transit: permitted));
                    returns ??= [];
                    for (int j = 0; j < jobs.Length; j++)
                        returns[(jobs[j].RegionId, jobs[j].Home, jobs[j].Branch, jobs[j].Mobility)] = results[j];
                }
            }
            for (var index = 0; index < groups.Count; index++)
            {
                var group = groups[index];
                if (group.Movement is not null || group.Mission is not null || group.RegionId == group.Home) continue;
                if (group.Branch == MilitaryBranch.Air && (Exposed(group.Home) || StrikeOperations.Availability(force, group.Home, date) < .85)) continue;
                var home = ReturnRoute(group, group.Home);
                var destination = group.Home;
                if (home is null && !Bases(group.Branch).Contains(group.Home))
                {
                    var alternate = Alternate(group);
                    if (alternate.Route is not null) (destination, home) = alternate;
                }
                home ??= new(1, [group.RegionId]);
                if (home.Days == 0)
                {
                    groups[index] = group with { HomeRegionId = destination };
                    changed = true;
                    continue;
                }
                if (home.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) continue;
                groups[index] = Schedule(group with { HomeRegionId = destination }, destination, home, MarchPurpose.Return);
                changed = true;
            }

            void Assign(FormationFront front, MilitaryBranch branch)
            {
                if (!pending.Remove((front.BattleId, branch), out var weight)) return;
                var free = Room().Share(weight, pendingWeight);
                var support = free.People(free.Rate(front.RegionId));
                var transport = double.PositiveInfinity;
                pendingWeight -= weight;
                if (scenario.GlobalCalibration && (force.Deployment != null || policy != null && front.ActiveDays >= 14 && !front.Limited))
                {
                    // Established routes carry more daily supplies, but a reinforcement wave
                    // still shares the ordinary movement budget with the other columns.
                    var movingToday = pool!.Dispatched;
                    transport = Math.Max(0, GroundLimit(policy) - movingToday);
                }
                if (branch == MilitaryBranch.Land && (front.Reinforce || front.Limited))
                    support = Math.Min(support, Remaining(front));
                var reserves = pool!.Reserves(branch);
                bool? allowed = null;
                Dispatch? best = null;
                Func<string, bool>? transit = null;
                Func<ArmyFormation, FormationRoute?>? landRoutes = null;
                List<(string Region, double Distance)>? bases = null;
                for (int i = 0; i < reserves.Count; i++)
                {
                    var group = groups[reserves[i]];
                    if (group.Mission != null || group.Movement != null || group.Id.StartsWith("exchange-", StringComparison.Ordinal) ||
                        group.EquipmentPurchaseId != null || group.RegionId != group.Home || !StrikeOperations.OnDuty(group, date) ||
                        front.Reinforce && branch == MilitaryBranch.Land && pool.Sent(group.Id, front.BattleId)) continue;
                    if (group.RegionId != front.RegionId && (scenario.GlobalCalibration && !(force.ApprovedMonthlyBudget > 0) ||
                        threatened.Contains(group.RegionId) || !(allowed ??= DeploymentLogistics.CanDeploy(force, front.RegionId, date)))) continue;
                    var people = Deployable(group, front, transport, support, out var marchLimit);
                    if (people <= 0 || marchLimit == 0) continue;
                    // Defer both searches until a reserve can actually leave.
                    transit ??= Access(false).Allowed;
                    Dispatch? candidate = null;
                    if (branch == MilitaryBranch.Land)
                    {
                        landRoutes ??= routes.LandRoutesTo(front.RegionId, accessible, transit, front.MayEnter, date);
                        if (landRoutes(group) is { } path && path.Days <= marchLimit)
                            candidate = new(reserves[i], group.Id, people, front.RegionId, path, 0);
                    }
                    else
                    {
                        var sites = Bases(branch);
                        bases ??= SupportBases(front.RegionId, branch, sites, threatened, force, traffic, date);
                        // A crew already within range can serve this front today.
                        foreach (var (region, distance) in bases)
                        {
                            if (region != group.RegionId) continue;
                            candidate = new(reserves[i], group.Id, people, region, new(0, [region]), distance);
                            break;
                        }
                        if (candidate == null && best is not { Route.Days: 0 })
                            foreach (var (region, distance) in bases)
                            {
                                if (routes.Find(group, region, sites, date: date, transit: transit, open: OpenLeg) is not { } path) continue;
                                candidate = new(reserves[i], group.Id, people, region, path, distance);
                                break;
                            }
                    }
                    if (candidate is { } option && option.Route.Days <= DateOnly.MaxValue.DayNumber - date.DayNumber &&
                        (best == null || option.Precedes(best.Value))) best = option;
                }
                if (best is { } chosen) Deploy(front, chosen.Index, chosen.People, chosen.Region, chosen.Route);
            }

            void Deploy(FormationFront front, int index, int people, string region, FormationRoute route)
            {
                var source = groups[index];
                if (_owners[source.RegionId] == force.CountryId && _owners[front.RegionId] != force.CountryId)
                {
                    if (foreignRoom <= 0) return;
                    people = Math.Min(people, foreignRoom);
                    foreignRoom -= people;
                }
                var group = source with
                {
                    HomeRegionId = source.Home,
                    Mission = new(front.BattleId, front.RegionId, Controller(front.RegionId) == force.CountryId)
                };
                if (remainingRoom is { } room && DeploymentLogistics.IsAway(group))
                    remainingRoom = room.Spend(people, room.Rate(front.RegionId));
                if (people < group.Personnel)
                {
                    var establishment = CampaignModel.Establishment(source, people);
                    groups[index] = source with
                    {
                        Personnel = group.Personnel - people,
                        Establishment = source.Establishment - establishment
                    };
                    var id = FormattableString.Invariant($"{group.Id}-detachment-{date:yyyy-MM-dd}-{front.BattleId}");
                    group = group with
                    {
                        Id = id,
                        DetachmentOf = source.Id,
                        Personnel = people,
                        Establishment = establishment
                    };
                    groups.Add(Schedule(group, region, route, MarchPurpose.Deployment));
                    pool!.Add(groups[^1], appended: true);
                }
                else
                {
                    groups[index] = Schedule(group, region, route, MarchPurpose.Deployment);
                    pool!.Add(groups[index], appended: false);
                }
                changed = true;
            }

            int Deployable(ArmyFormation group, FormationFront front, double transport, double support, out int marchLimit)
            {
                marchLimit = int.MaxValue;
                // Local ground defenders stay put. Air and naval support may
                // still need to move to a different operating base.
                if (group.RegionId == front.RegionId && group.Branch == MilitaryBranch.Land) return front.Limited
                    ? Math.Min(group.Personnel, (int)Math.Round(front.Commitment * (force.ActivePersonnel ?? 0))) : group.Personnel;
                // Transport slots carry a mobility cost. The sector shortfall
                // is already expressed in people, so apply it after conversion.
                var load = force.Deployment == null ? 1 : DeploymentLogistics.Load(group);
                var available = Math.Min(Math.Floor(transport / load), support);
                if (group.DetachmentOf is not null) return group.Personnel <= available ? group.Personnel : 0;
                if (group.Branch != MilitaryBranch.Land)
                    return (int)Math.Max(0, Math.Min(group.Personnel, available));

                // A threatened sector can draw down the strategic reserve.
                var attached = pool!.Detached(group.Id);
                var held = force.Operations?.Reserve ?? .25;
                if (front.Reinforce && front.Condition is { Stress: > .55 } or { Isolation: >= 4 }) held *= .45;
                var absent = force.Sustainment is { } book ?
                    (book.InTraining + book.PersonnelAbroad) / Math.Max(1d, force.ActivePersonnel ?? 0) : 0;
                var reserve = (long)Math.Ceiling((group.Personnel + attached) * Math.Min(.85, held + absent));
                var commitment = Math.Min(1, front.Commitment);
                var committed = Math.Ceiling(commitment * (force.ActivePersonnel ?? group.Personnel));
                var people = (int)Math.Max(0, Math.Min(available, Math.Min(committed, group.Personnel - reserve)));
                if (AwaitingSquad(people, attached))
                    marchLimit = PartialMarchLimit(front, force, pool, traffic);
                return people;
            }
        }

        timer.Next("deploy.return");
        return changed ? force with { Composition = ArmyFormations.Apply(composition, groups, date) } : force;

        ArmyFormation Schedule(ArmyFormation group, string destination, FormationRoute route, MarchPurpose purpose)
        {
            if (route.Days == 0 || route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) return group;
            var id = FormattableString.Invariant($"army-{purpose}-{force.CountryId}-{group.Id}-{date:yyyy-MM-dd}");
            var (kind, title) = purpose switch
            {
                MarchPurpose.Cruise => ("naval_cruise", "Routine sea voyage"),
                MarchPurpose.Return => ("army_return_ordered", "Formation returning to base"),
                _ => ("army_deployment_ordered", "Formation deployed")
            };
            events.Add(new(id, kind, date, force.CountryId, group.RegionId, title,
                "The formation roster records the selected itinerary.", null));
            return group with
            {
                Movement = new(destination, date.AddDays(route.Days), id, purpose, route.Regions,
                date, route.LegArrivalDays, Mode: route.Regions.Length > 1 ? routes.Leg(group, group.RegionId, route.Regions[1], date)?.Mode : null,
                Transit: Access(purpose == MarchPurpose.Return).Used(route.Regions, first: 1, skipLast: 1))
            };
        }
    }

    private readonly record struct Dispatch(int Index, string Id, int People, string Region, FormationRoute Route, double Distance)
    {
        internal bool Precedes(Dispatch other)
        {
            if ((Route.Days == 0) != (other.Route.Days == 0)) return Route.Days == 0;
            var order = Distance.CompareTo(other.Distance);
            if (order != 0) return order < 0;
            if (Route.Days != other.Route.Days) return Route.Days < other.Route.Days;
            if (People != other.People) return People > other.People;
            return string.CompareOrdinal(Id, other.Id) < 0;
        }
    }

    private List<(string Region, double Distance)> SupportBases(string front, MilitaryBranch branch,
        HashSet<string> accessible, HashSet<string> threatened, DefenseState force, MovementDay traffic, DateOnly date)
    {
        var bases = new List<(string Region, double Distance)>();
        var air = branch == MilitaryBranch.Air;
        foreach (var region in accessible)
        {
            if (!routes.CanStation(branch, region) || threatened.Contains(region)) continue;
            var distance = routes.Distance(region, front);
            if (distance > (air ? 340 : 260) || !_travel.OpenStation(region, air ? "Air" : "Sea", traffic)) continue;
            if (air ? StrikeOperations.Availability(force, region, date) <= .62 :
                force.Disruptions != null && StrikeOperations.Damage(force, region, date).Port >= 1) continue;
            bases.Add((region, distance));
        }
        bases.Sort(static (a, b) =>
        {
            var order = a.Distance.CompareTo(b.Distance);
            return order != 0 ? order : string.CompareOrdinal(a.Region, b.Region);
        });
        return bases;
    }
}
