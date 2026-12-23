using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ForcePlanning
{
    internal static string Key(DisputeState war) => war.Campaign?.Id ?? war.ActiveWarId ?? war.Id;

    internal static (string Scale, double Low, double High) Band(WarStrategy? strategy, bool expedition, bool limited)
    {
        if (limited) return ("Incident", .001, .02);
        var flags = strategy?.Character ?? WarCharacter.None;
        if (strategy?.Scale == "Total war") return ("Total", .65, .90);
        if (flags.HasFlag(WarCharacter.Existential)) return ("Existential", .50, .85);
        if (flags.HasFlag(WarCharacter.Attrition)) return ("Attrition", .35, .70);
        if (strategy?.Scale == "Major war") return ("Major", .25, .55);
        if (strategy?.Scale == "Regional war") return ("Regional", .10, .30);
        return expedition ? ("Expedition", .02, .12) : ("Border", .01, .08);
    }

    // One national pool. All requests are evaluated against the same morning roster.
    internal static ForceBudget? Review(DefenseState force, DisputeState[] wars, FormationFront[] fronts,
        IReadOnlyDictionary<string, DefenseState> forces, DateOnly date, RegionalOperations? regions = null)
    {
        if (wars.Length == 0 || force.ActivePersonnel is not > 0 || force.Composition == null) return null;
        var active = force.ActivePersonnel.Value;
        var id = force.CountryId;
        var roster = ArmyFormations.For(force.Composition);
        // A country may be assigned to hundreds of simultaneous theatres.
        // Index the snapshot once, preserving the first occurrence of a battle.
        var battles = new Dictionary<string, BattleState>(StringComparer.Ordinal);
        foreach (var conflict in wars)
            foreach (var battle in conflict.Battles) battles.TryAdd(battle.Id, battle);
        var other = 0;
        var incoming = new List<ArmyFormation>();
        foreach (var unit in roster)
        {
            if (unit.Mission is not { } mission) continue;
            if (mission.Lift is { Returning: false, Remaining: > 0 and <= 7 } lift && lift.Loaded >= unit.Personnel ||
                unit.Movement is { WaitingDays: 0 } travel && travel.ArrivesOn.DayNumber <= date.DayNumber + 7)
                incoming.Add(unit);
            if (FormationDeployments.Staged(unit) || battles.ContainsKey(mission.Lift?.LandingBattle ?? mission.BattleId)) continue;
            bool owned = false;
            foreach (var conflict in wars)
                if (conflict.Campaign?.Owns(mission.BattleId) == true)
                {
                    owned = true;
                    break;
                }
            if (!owned) other = checked(other + unit.Personnel);
        }
        var activeIds = new HashSet<string>(StringComparer.Ordinal);
        var threat = 0d;
        var shortage = 0d;
        var intensity = 0d;
        var needs = new List<(TheatreBudget Budget, double Priority, FormationFront[] Areas)>();
        foreach (var group in wars.GroupBy(Key))
        {
            var war = group.FirstOrDefault(w => w.SideA == id || w.SideB == id) ?? group.First();
            var strategy = war.Chronicle?.Strategy;
            var member = strategy?.Members.FirstOrDefault(m => m.Country == id);
            activeIds.Clear();
            foreach (var conflict in group)
                foreach (var battle in conflict.Battles) activeIds.Add(battle.Id);
            var areas = fronts.Where(f => activeIds.Contains(f.BattleId)).ToArray();
            var micro = areas.Length > 0 && areas.All(f => f.Limited);
            // An expedition must fund transport before there is a beachhead.
            // A limited aim for one participant does not cap a joint sea campaign.
            var localAction = !micro && areas.Length == 1 && WarEffort.LocalLandAction(war);
            var limited = micro || localAction || war.Chronicle?.Strategy?.Scale == "Limited war" &&
                war.Campaign == null && areas.Length == 1 && areas[0].Commitment <= .02;
            var homeFront = areas.Any(f => !f.Limited && war.Battles.Any(b => b.Id == f.BattleId &&
                b.Administrator == id && b.ClosedOn == null));
            var expedition = !homeFront && (war.Campaign != null || member != null && member.Side != id);
            var band = Band(strategy, expedition, limited);
            // An ongoing interstate front without an initiating government can
            // outgrow the routine border guard as real contacts accumulate.
            if (!limited && WarEffort.InheritedFront(war))
                band = ("Regional", .08, .08 + .26 * WarEffort.Pressure(war));
            var enemy = group.SelectMany(WarProduction.Participants).Distinct()
                .Where(e => group.Any(w => w.Opposes(e, id))).Sum(e => (double)(forces.GetValueOrDefault(e)?.ActivePersonnel ?? 0));
            var danger = member?.Threat ?? 0;
            var exhaustion = member?.Exhaustion ?? 0;
            threat = Math.Max(threat, danger);
            shortage = Math.Max(shortage, member?.OfficerShortage ?? 0);
            intensity = Math.Max(intensity, WarEffort.Pressure(war));
            var urgency = Math.Clamp(.35 * Math.Min(1, enemy / active) + .25 * danger +
                .15 * Math.Min(1, areas.Length / 3d) + .15 * (member?.Primary.Priority ?? 50) / 100 +
                .1 * Math.Clamp((date.DayNumber - war.WarSince!.Value.DayNumber) / 90d, 0, 1), 0, 1);
            var share = (band.Low + (band.High - band.Low) * urgency) * (1 - .55 * exhaustion / 100);
            if (!homeFront && member != null && member.Side != id && war.Campaign?.Initiators.Contains(id) != true)
                share *= .35 + .35 * danger;
            if (limited) share = Math.Min(share, areas.Sum(f => f.Commitment));
            if (micro)
            {
                // In a city state the local guard has no distant garrisons to protect.
                share = Math.Min(1, areas.Sum(f => f.Commitment));
                if (share >= .5) intensity = 1;
            }
            else if (!expedition && !(homeFront && member != null && member.Side != id) && areas.Length == 1 && strategy?.Scale != "Total war")
            {
                // A single border axis takes time to absorb a national call-up.
                var ramp = Math.Clamp((date.DayNumber - war.WarSince!.Value.DayNumber) / 90d, 0, 1);
                share = Math.Min(share, Math.Max(.01, areas[0].Commitment) * (1 + ramp));
            }
            // Preserve the established participation mandate of a war already
            // under way at scenario opening, until it has its own strategy.
            if (war.Initiator == null && strategy == null && areas.Length > 0)
                share = Math.Min(1, areas.Sum(f => f.Commitment));
            if (!limited && areas.Length > 0)
                share = Math.Min(band.High, share * (1 + .14 * areas.Max(f => f.Urgency)) +
                    areas.Sum(f => (double)f.AidRequested) / active);
            // Release reserves only where a staffed corridor can absorb them.
            if (!limited && areas.Any(f => f.Condition is { Delivery: >= .5, Routes: > 0 } && f.Contact > 0))
            {
                var alarm = areas.Max(f => Math.Clamp(f.Urgency + (f.AidRequested > 0 ? .25 : 0), 0, 1));
                share = Math.Min(band.High, share + (band.High - share) * alarm * .4);
            }
            if (localAction)
            {
                var contact = areas.Sum(f => Math.Max(f.Contact, f.Condition?.Engaged ?? 0));
                share = Math.Min(areas.Sum(f => f.Commitment), Math.Clamp(2.5 * contact / active, .018, .04));
            }
            var previous = force.Deployment?.Theatres.FirstOrDefault(t => t.War == group.Key);
            var operation = id == war.Initiator ? war.Chronicle?.Operation : null;
            var defend = areas.Any(f => f.Contact > 0 && (f.Urgency > .6 || !f.MayEnter));
            if (!limited && !localAction && !defend && operation?.Stage is "Reorganize" or "Containment" or "Consolidation")
                share *= operation.Stage == "Reorganize" ? .75 : .9;
            if (previous != null && !limited && !localAction && !defend && share > 0 &&
                previous.Requested > 0 && !WarStrategyCalendar.Paused(war))
                share = Math.Min(band.High, .65 * share + .35 * previous.Requested / active);
            var wanted = (int)Math.Round(active * share);
            var interruption = areas.Any(f => f.Condition is { Engaged: > 0 } && f.Contact > 0) ? null :
                group.Any(w => w.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil != null)) ? "Ceasefire" :
                WarStrategyCalendar.Paused(war) ? "Operational pause" :
                areas.Length > 0 ? "Awaiting contact" : war.Campaign != null ? "No beachhead" : "No open front";
            var days = previous?.WithoutFront ?? 0;
            var last = previous?.Order;
            var stalled = previous is { } p && p.Assigned < wanted && p.Travelling == 0 &&
                p.Assigned <= (previous.Order == null ? 0 : p.Requested - previous.Order.Shortfall);
            var blocked = !stalled || interruption is "Ceasefire" or "Operational pause" ? 0 : (last?.BlockedDays ?? 0) + 1;
            var review = last == null || date.DayNumber - last.Reviewed.DayNumber >= 7 ||
                blocked == 14 || previous?.Interruption != interruption;
            var arrivals = 0;
            foreach (var unit in incoming)
            {
                var mission = unit.Mission!;
                bool assigned = mission.BattleId == group.Key || war.Campaign?.Owns(mission.BattleId) == true;
                if (!assigned)
                    foreach (var area in areas)
                        if (area.BattleId == (mission.Lift?.LandingBattle ?? mission.BattleId))
                        {
                            assigned = true;
                            break;
                        }
                if (assigned) arrivals = checked(arrivals + unit.Personnel);
            }
            var missing = Math.Max(0, wanted - (previous?.Assigned ?? 0));
            var phase = interruption is "Ceasefire" or "Operational pause" || exhaustion >= 75 ? "Reorganize" :
                areas.Length == 0 ? "Prepare" : interruption != null ? "Assemble" : "Combat";
            var alternative = days >= 42 && areas.Length == 0 ? "Review approaches" :
                blocked < 14 ? null : areas.Any(f => f.Condition is { Routes: > 0, Isolation: 0 })
                ? "Redirect" : "Seek access";
            var order = new CampaignOrder(last?.Approved ?? date, review ? date : last!.Reviewed, phase,
                missing, arrivals, (int)Math.Ceiling(wanted / 100d),
                CampaignModel.Consumption(wanted, .4, phase == "Combat" ? .75 : .2, 0).Tons, blocked, alternative);
            // Retain a staging allowance, but a persistently blocked route
            // should not tie up the reserve needed by another active theatre.
            var priority = (1 + urgency + .2 * missing / Math.Max(1, wanted)) *
                ReservePriority(previous, areas.Any(f => f.Contact > 0)) * (defend ? 1.3 :
                    operation?.Command?.Members.Any(m => m.Country == id && !m.Priority) == true ? .78 : 1);
            needs.Add((new TheatreBudget(group.Key, band.Scale, wanted, 0, exhaustion, [], days, interruption)
            { Order = order, LogisticsDays = LogisticsDays(previous, force) }, priority, areas));
        }
        var home = (int)(active * Math.Clamp(.26 + .1 * threat - .23 * intensity, .05, .36));
        var emergency = needs.Any(n => n.Budget.Scale == "Total" && n.Areas.Any(f => f.Contact > 0));
        var reserve = (int)(active * (emergency ? .025 : .12 - .07 * intensity));
        var command = (int)(active * (1 - .6 * shortage));
        var pool = force.Governance?.CanContinue == false ? 0 : Math.Max(0, Math.Min(command, active - home - reserve - other));
        var weight = needs.Sum(n => n.Priority * n.Budget.Requested);
        var budgets = ImmutableArray.CreateBuilder<TheatreBudget>();
        foreach (var (budget, priority, areas) in needs.OrderByDescending(n => n.Priority))
        {
            var allocation = Math.Min(pool, Math.Min(budget.Requested, (int)Math.Floor(
                pool * (priority * budget.Requested / Math.Max(1, weight)) + 1e-7)));
            pool -= allocation;
            weight -= priority * budget.Requested;
            double Need(FormationFront f)
            {
                if (regions == null || f.Limited) return 1;
                var line = battles.GetValueOrDefault(f.BattleId)?.Line;
                var island = regions.Island(f.RegionId) && f.Opponent != null && f.MayEnter;
                var pressure = f.Contact / (double)Math.Max(500, f.Condition?.Committed ?? 0);
                var partners = line?.Side(f.Flank).Contributions.Count(p => p.Country != id) ?? 0;
                var coordination = f.AidRequested > 0 ? 1 + .4 / (1 + partners) : 1;
                return coordination * regions.AccessWeight(f) * (1 + 1.35 * f.Urgency + (f.AidRequested > 0 ? .35 : 0)) * (1 + Math.Min(.6, (line?.WidthKm ?? 0) / 400)) *
                    (island && (pressure > 1 || f.ActiveDays < 14) ? 1.4 : 1) *
                    (f.ActiveDays >= 28 && f.Contact == 0 && !f.Objective ? .65 : 1);
            }
            double Score(FormationFront f) => Need(f) * Math.Max(.001, f.Commitment) * (f.Objective ? 1.5 : 1) *
                (1 + Math.Min(1, f.Contact / (active * .05))) * (f.Condition is { Isolation: > 0 } ? .5 : 1) *
                (budget.Order?.Alternative == "Redirect" && f.Condition is { Routes: 0 } ? .2 : 1) *
                (f.Condition is { Committed: > 0 } || budget.Order?.Phase != "Assemble" ? 1 : 1.3);
            var lastSectors = force.Deployment?.Theatres.FirstOrDefault(t => t.War == budget.War)?.Sectors ?? [];
            var weights = areas.Select(Score).ToArray();
            var total = weights.Sum();
            var prior = areas.Select(f => lastSectors.FirstOrDefault(s => s.Battle == f.BattleId)?.Personnel ?? 0).ToArray();
            var opening = prior.Sum();
            var inertia = opening == 0 || areas.Any(f => f.Urgency >= .8) ? 0 : .35;
            double Portion(int i) => (1 - inertia) * weights[i] / total + inertia * prior[i] / Math.Max(1, opening);
            var funded = budget with
            {
                Allocated = allocation,
                Sectors = [.. areas.Select((f, i) => new SectorBudget(f.BattleId, (int)Math.Floor(allocation * Portion(i) + 1e-7)))]
            };
            budgets.Add(regions?.Organize(funded, areas, wars, id, date, shortage) ?? funded);
        }
        return new(home, reserve, other, command, budgets.ToImmutable());
    }

    internal static double ReservePriority(TheatreBudget? prior, bool contact)
    {
        if (contact || prior == null || prior.Travelling > 0) return 1;
        if (prior.Interruption is "Ceasefire" or "Operational pause") return .25;
        return 1 - .65 * Math.Clamp((prior.WithoutFront - 21) / 63d, 0, 1);
    }

    // Depots and charter arrangements build up only under funded, sustained demand.
    // These are efficiencies, not extra vehicles. Readiness and budget still bind.
    internal static int LogisticsDays(TheatreBudget? prior, DefenseState force)
    {
        if (prior == null) return 0;
        var funded = force.ApprovedMonthlyBudget > 0 && force.Governance?.CanContinue != false &&
            force.Stores?.Availability is not < .6 && force.Readiness >= 35;
        var active = prior.Scale is "Major" or "Attrition" or "Total" or "Existential" &&
            prior.Interruption is not ("Ceasefire" or "Operational pause") && prior.Assigned > 0;
        return Math.Clamp(prior.LogisticsDays + (!funded || !active ? -3 :
            prior.Assigned < prior.Allocated || prior.Waiting > 0 ? 1 : 0), 0, 180);
    }

    internal static DefenseState Account(DefenseState force, SecurityState state, DateOnly date, DeploymentLogisticsPolicy? policy, MovementDay? traffic = null)
    {
        if (force.Deployment is not { } plan || force.Composition == null) return force;
        var roster = ArmyFormations.For(force.Composition);
        // Depot growth and shortfalls affect the next day only.
        var capacity = plan.MovementCapacity;
        var used = Math.Max(plan.MovementUsed, DeploymentLogistics.Dispatched(roster, date));
        var theatres = plan.Theatres.Select(t =>
        {
            var campaign = state.Disputes.FirstOrDefault(w => Key(w) == t.War)?.Campaign;
            var battles = state.Disputes.Where(w => Key(w) == t.War).SelectMany(w => w.Battles).Select(b => b.Id).ToHashSet();
            var assigned = roster.Where(g => g.Mission is { } m && m.Lift?.Returning != true &&
                (m.BattleId == t.War || campaign?.Owns(m.BattleId) == true || battles.Contains(m.Lift?.LandingBattle ?? m.BattleId))).ToArray();
            var total = assigned.Sum(g => g.Personnel);
            var waiting = 0;
            var travelling = 0;
            var ground = 0;
            foreach (var g in assigned)
            {
                if (g.Mission!.Lift is { Arrived: false } lift)
                {
                    var loaded = Math.Min(lift.Loaded, g.Personnel);
                    waiting += g.Personnel - loaded;
                    travelling += loaded;
                }
                else if (g.Movement?.WaitingDays > 0) waiting += g.Personnel;
                else if (g.Movement != null) travelling += g.Personnel;
                else if (g.Branch == MilitaryBranch.Land && battles.Contains(g.Mission.Lift?.LandingBattle ?? g.Mission.BattleId))
                    ground += g.Personnel;
            }
            var contact = false;
            var engaged = 0;
            var support = 0;
            foreach (var day in state.BattleUpdates.Where(b => battles.Contains(b.BattleId) && b.Line?.On == date))
            {
                var member = day.Participation?.FirstOrDefault(p => p.CountryId == force.CountryId);
                if (member == null || member.DeployedPersonnel is not > 0) continue;
                contact |= day.Line!.Sectors.Any(s => s.Hours > 0);
                var side = day.Line.Side(member.Side);
                var fraction = (member.DeployedPersonnel ?? 0) / (double)Math.Max(1, side.Committed);
                engaged += (int)(fraction * side.Engaged);
                support += (int)(fraction * side.SupportPersonnel);
            }
            engaged = Math.Min(ground, engaged);
            var local = Math.Max(0, ground - engaged - support);
            var second = Echelon(local, engaged);
            var rear = total - travelling - waiting - engaged - local;
            var interruption = contact ? null : t.Interruption ?? "Unopposed or silent";
            var order = force.Operations?.Orders.FirstOrDefault(o => t.Sectors.Any(s => s.Battle == o.Battle) && o.Main);
            var blocks = traffic?.Blocks(force.CountryId, t).ToList() ?? [];
            var operation = state.Disputes.FirstOrDefault(w => Key(w) == t.War &&
                w.Campaign?.Initiators.Contains(force.CountryId) == true)?.Campaign?.ForMember(force.CountryId).Theatre;
            foreach (var o in campaign?.Commands ?? [])
                if (o.Country == force.CountryId && o.Dispatch != null && o.Theatre.Constraint is { } block)
                    blocks.Add(new(o.Theatre.Coast, block));
            if (operation?.Constraint is { } cause) blocks.Add(new(operation.Coast, cause));
            var reason = force.Governance?.CanContinue == false ? "No authority" :
                waiting > 0 ? "Transport queue" : travelling > 0 ? "In transit" :
                t.Interruption is "Ceasefire" or "Operational pause" ? t.Interruption :
                total >= t.Requested ? null : total >= t.Allocated ? "National allocation" :
                force.ApprovedMonthlyBudget is not > 0 ? "No budget" :
                used >= capacity ? "Movement capacity" :
                assigned.Any(g => !DeploymentLogistics.CanDeploy(force, g.Mission!.RegionId, date)) ? "Withdrawal" :
                policy != null && DeploymentLogistics.FundedCapacity(force, policy, date, double.PositiveInfinity) <=
                    roster.Where(DeploymentLogistics.IsAway).Sum(g => g.Personnel) ? "Supply budget" :
                order?.Phase is "Withdraw" or "Resupply" ? order.Phase :
                assigned.Any(g => g.Mission?.Lift is { Equipped: false }) ? "Equipment convoy" :
                force.Governance?.CanAuthorize == false && total == 0 ? "New mandate required" :
                !roster.Any(g => g.Branch == MilitaryBranch.Land && g.RegionId == g.Home && g.Mission == null &&
                    g.Movement == null && g.DetachmentOf == null && !(g.RestUntil > date)) ? "No ready formation" :
                operation?.Constraint ?? blocks.FirstOrDefault()?.Reason ?? interruption ?? "Reinforcement review";
            return t with
            {
                Assigned = total,
                Waiting = waiting,
                Travelling = travelling,
                Front = engaged,
                Second = second,
                Reserve = local - second,
                Rear = rear,
                Constraint = reason,
                Interruption = interruption,
                Blocks = blocks.Count == 0 ? null : [.. blocks],
                WithoutFront = contact ? 0 : t.WithoutFront + 1
            };
        });
        return force with { Deployment = plan with { Theatres = [.. theatres], MovementUsed = used, MovementCapacity = capacity } };
    }

    // Only the ready echelon can relieve the line immediately.
    internal static int Echelon(int local, int engaged) => Math.Min(local * 2 / 3, engaged);

    internal static double Share(DefenseState force, string battle, double fallback)
    {
        if (force.Deployment == null || force.ActivePersonnel is not > 0) return fallback;
        foreach (var t in force.Deployment.Theatres)
            foreach (var sector in t.Sectors)
                if (sector.Battle == battle) return (double)sector.Personnel / force.ActivePersonnel.Value;
        return fallback;
    }
}
