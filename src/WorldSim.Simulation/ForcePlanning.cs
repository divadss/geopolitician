using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ForcePlanning
{
    internal static string Key(DisputeState war) => war.Campaign?.Id ?? war.ActiveWarId ?? war.Id;

    // The equipment ledger is transient. Use the same saved head counts on a
    // fresh engine and a running one, even if several units belong to one ally.
    private static readonly ConditionalWeakTable<FieldReport, Dictionary<string, int>> Contingents = new();

    internal static (int Personnel, int Partners) OnLine(FieldForce? flank, string country)
    {
        if (flank?.Report is not { Units.Length: > 0 } report) return default;
        var people = Contingents.GetValue(report, static r =>
        {
            var totals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var unit in r.Units)
                if (unit.Present > 0)
                    totals[unit.Country] = totals.GetValueOrDefault(unit.Country) + unit.Present;
            return totals;
        });
        return people.TryGetValue(country, out var own) ? (own, people.Count - 1) : (0, people.Count);
    }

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

    // All national plans use the same morning strength and battle reports.
    // Build these tables before the parallel proposals, never across days.
    internal sealed class ReviewIndex
    {
        private readonly Dictionary<DisputeState, Roster> rosters = new(ReferenceEqualityComparer.Instance);

        private sealed class Roster
        {
            internal readonly Dictionary<string, BattleState> Battles;
            private readonly Dictionary<string, long> allies = new(StringComparer.Ordinal);
            private readonly long total;

            internal Roster(DisputeState war, IReadOnlyDictionary<string, DefenseState> forces)
            {
                Battles = IndexBattles([war]);
                foreach (var id in WarProduction.Participants(war))
                {
                    if (war.SideOf(id) is not { } side) continue;
                    var strength = forces.GetValueOrDefault(id)?.ActivePersonnel ?? 0;
                    allies[side] = allies.GetValueOrDefault(side) + strength;
                    total += strength;
                }
            }

            internal double Opponents(DisputeState war, string country) =>
                war.SideOf(country) is { } side ? total - allies.GetValueOrDefault(side) : 0;
        }

        internal ReviewIndex(ReadOnlySpan<DisputeState> wars, IReadOnlyDictionary<string, DefenseState> forces)
        {
            foreach (var war in wars)
                if (war.WarSince != null && war.PeaceOn == null && war.DomesticOpposition == null &&
                    (war.Partners is { Length: >= 8 } || war.Councils is { Length: > 0 }))
                    rosters[war] = new(war, forces);
        }

        internal Dictionary<string, BattleState>? Battles(DisputeState war) => rosters.GetValueOrDefault(war)?.Battles;
        internal double? Opponents(DisputeState war, string country) => rosters.GetValueOrDefault(war)?.Opponents(war, country);
    }

    private static Dictionary<string, BattleState> IndexBattles(ReadOnlySpan<DisputeState> wars)
    {
        var battles = new Dictionary<string, BattleState>(wars.Length == 1 ? wars[0].Battles.Length : 0, StringComparer.Ordinal);
        foreach (var conflict in wars)
            foreach (var battle in conflict.Battles) battles.TryAdd(battle.Id, battle);
        return battles;
    }

    // One national pool. All requests are evaluated against the same morning roster.
    internal static ForceBudget? Review(DefenseState force, DisputeState[] wars, FormationFront[] fronts,
        IReadOnlyDictionary<string, DefenseState> forces, DateOnly date, RegionalOperations? regions = null,
        RegionalOperations.Layouts? layouts = null, ReviewIndex? index = null)
    {
        if (wars.Length == 0 || force.ActivePersonnel is not > 0 || force.Composition == null) return null;
        var active = force.ActivePersonnel.Value;
        var id = force.CountryId;
        var roster = ArmyFormations.For(force.Composition);
        var battles = (wars.Length == 1 ? index?.Battles(wars[0]) : null) ?? IndexBattles(wars);
        var other = 0;
        var incoming = new List<ArmyFormation>();
        foreach (var unit in roster)
        {
            if (unit.Mission == null) continue;
            if (DeploymentLogistics.CommittedMission(unit) is not { } mission)
            {
                other = checked(other + unit.Personnel);
                continue;
            }
            if (DeploymentLogistics.IncomingDays(unit, date) is > 0 and <= DeploymentLogistics.ReinforcementHorizon)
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
            var member = WarStrategyCalendar.Mandate(strategy, id);
            // In a single war every country in the coalition can see the same
            // long list of battles. Reuse that index and keep the front order.
            FormationFront[] areas;
            if (wars.Length == 1)
                areas = fronts.All(f => battles.ContainsKey(f.BattleId)) ? fronts :
                    fronts.Where(f => battles.ContainsKey(f.BattleId)).ToArray();
            else
            {
                activeIds.Clear();
                foreach (var conflict in group)
                    foreach (var battle in conflict.Battles) activeIds.Add(battle.Id);
                areas = fronts.Where(f => activeIds.Contains(f.BattleId)).ToArray();
            }
            var micro = areas.Length > 0 && areas.All(f => f.Limited);
            // An expedition must fund transport before there is a beachhead.
            // A limited aim for one participant does not cap a joint sea campaign.
            var localAction = !micro && areas.Length == 1 && WarEffort.LocalLandAction(war);
            var limited = micro || localAction || war.Chronicle?.Strategy?.Scale == "Limited war" &&
                war.Campaign == null && areas.Length == 1 && areas[0].Commitment <= .02;
            var homeFront = false;
            foreach (var battle in war.Battles)
            {
                if (battle.Administrator != id || battle.ClosedOn != null) continue;
                foreach (var area in areas)
                    if (!area.Limited && area.BattleId == battle.Id)
                    {
                        homeFront = true;
                        break;
                    }
                if (homeFront) break;
            }
            var expedition = !homeFront && (war.Campaign != null || member != null && member.Side != id);
            var band = Band(strategy, expedition, limited);
            // An ongoing interstate front without an initiating government can
            // outgrow the routine border guard as real contacts accumulate.
            if (!limited && WarEffort.InheritedFront(war))
                band = ("Regional", .08, .08 + .26 * WarEffort.Pressure(war));
            var enemy = (group.Count() == 1 ? index?.Opponents(war, id) : null) ??
                group.SelectMany(WarProduction.Participants).Distinct().Where(e => group.Any(w => w.Opposes(e, id)))
                    .Sum(e => (double)(forces.GetValueOrDefault(e)?.ActivePersonnel ?? 0));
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
            var directive = member?.Limits?.Directive;
            if (!defend && directive != null)
            {
                share = Math.Min(share, Math.Min(100 - directive.Home, directive.Overseas) * .01);
                if (directive.Spending == "civil") share *= .8;
            }
            var wanted = (int)Math.Round(active * share);
            var interruption = areas.Any(f => f.Condition is { Engaged: > 0 } && f.Contact > 0) ? null :
                group.All(w => CeasefireNegotiations.CoversFronts(w, id)) ? "Ceasefire" :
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
            if (directive != null)
            {
                if (directive.Priority == "home") priority *= defend ? 1.4 : .65;
                if (directive.Spending == "transport") priority *= expedition ? 1.18 : .92;
                if (directive.Reinforce == "replace") priority *= previous?.Assigned > 0 ? 1.18 : .8;
                if (directive.Reinforce == "expand") priority *= previous?.Assigned > 0 ? .9 : 1.2;
            }
            if (force.Council is { } staff)
            {
                if (staff.Orders.Theatre != null && group.Any(w => w.Id == staff.Orders.Theatre &&
                    w.WarSince == staff.Orders.Episode)) priority *= 1.65;
                if (!defend && GeneralStaff.Holding(staff, date)) priority *= .55;
                if (defend && staff.Orders.Protection != "automatic") priority *= 1.2;
            }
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
                var coordination = 1d;
                if (f.AidRequested > 0)
                {
                    var partners = OnLine(line?.Side(f.Flank), id).Partners;
                    coordination += .4 / (1 + partners);
                }
                return coordination * regions.AccessWeight(f) * (1 + 1.35 * f.Urgency + (f.AidRequested > 0 ? .35 : 0)) * (1 + Math.Min(.6, (line?.WidthKm ?? 0) / 400)) *
                    (island && (pressure > 1 || f.ActiveDays < 14) ? 1.4 : 1) *
                    (f.ActiveDays >= 28 && f.Contact == 0 && !f.Objective ? .65 : 1);
            }
            double Score(FormationFront f) => Need(f) * Math.Max(.001, f.Commitment) * (f.Objective ? 1.5 : 1) *
                (1 + Math.Min(1, f.Contact / (active * .05))) * (f.Condition is { Isolation: > 0 } ? .5 : 1) *
                (budget.Order?.Alternative == "Redirect" && f.Condition is { Routes: 0 } ? .2 : 1) *
                (f.Condition is { Committed: > 0 } || budget.Order?.Phase != "Assemble" ? 1 : 1.3);
            var lastSectors = force.Deployment?.Theatres.FirstOrDefault(t => t.War == budget.War)?.Sectors ?? [];
            var personnel = new Dictionary<string, int>(lastSectors.Length);
            foreach (var sector in lastSectors) personnel.TryAdd(sector.Battle, sector.Personnel);
            var weights = areas.Select(Score).ToArray();
            var total = weights.Sum();
            var prior = areas.Select(f => personnel.GetValueOrDefault(f.BattleId)).ToArray();
            var opening = prior.Sum();
            var inertia = opening == 0 || areas.Any(f => f.Urgency >= .8) ? 0 : .35;
            double Portion(int i) => (1 - inertia) * weights[i] / total + inertia * prior[i] / Math.Max(1, opening);
            var funded = budget with
            {
                Allocated = allocation,
                Sectors = [.. areas.Select((f, i) => new SectorBudget(f.BattleId, (int)Math.Floor(allocation * Portion(i) + 1e-7)))]
            };
            budgets.Add(regions?.Organize(funded, areas, wars, id, date, shortage, layouts) ?? funded);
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

    // Theatres can span several declarations. Fold each battle report once,
    // from the same immutable end-of-day snapshot for every national account.
    internal sealed class Accounts(SecurityState state, DateOnly date, MovementDay? traffic = null)
    {
        private sealed class Report(OverseasCampaign? campaign)
        {
            internal readonly OverseasCampaign? Campaign = campaign;
            internal readonly HashSet<string> Battles = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, OverseasCampaign> Offensives = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, (int Engaged, int Support, bool Contact)> Contributions = new(StringComparer.Ordinal);
        }

        private ILookup<string, DisputeState>? conflicts;
        private readonly Dictionary<string, Report> reports = new(StringComparer.Ordinal);

        private Report For(string key)
        {
            if (reports.TryGetValue(key, out var report)) return report;
            conflicts ??= state.Disputes.ToLookup(Key, StringComparer.Ordinal);
            var wars = conflicts[key];
            report = new(wars.FirstOrDefault()?.Campaign);
            reports.Add(key, report);
            foreach (var war in wars)
            {
                foreach (var battle in war.Battles) report.Battles.Add(battle.Id);
                if (war.Campaign is { } campaign)
                    foreach (var actor in campaign.Initiators) report.Offensives.TryAdd(actor, campaign);
            }
            if (state.BattleUpdates.IsDefaultOrEmpty || report.Battles.Count == 0) return report;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var day in state.BattleUpdates)
            {
                if (day.Line is not { } line || line.On != date || !report.Battles.Contains(day.BattleId) ||
                    day.Participation is not { } members) continue;
                var contact = line.Sectors.Any(s => s.Hours > 0);
                seen.Clear();
                foreach (var member in members)
                {
                    // Preserve the first claim per country and round per battle.
                    if (!seen.Add(member.CountryId) || member.DeployedPersonnel is not > 0) continue;
                    var side = line.Side(member.Side);
                    var fraction = member.DeployedPersonnel.Value / (double)Math.Max(1, side.Committed);
                    var prior = report.Contributions.GetValueOrDefault(member.CountryId);
                    report.Contributions[member.CountryId] = (prior.Engaged + (int)(fraction * side.Engaged),
                        prior.Support + (int)(fraction * side.SupportPersonnel), prior.Contact || contact);
                }
            }
            return report;
        }

        internal DefenseState Close(DefenseState force, DeploymentLogisticsPolicy? policy,
            MilitaryCompositionState? departures = null)
        {
            if (force.Deployment is not { } plan || force.Composition == null) return force;
            var roster = ArmyFormations.For(force.Composition);
            // Depot growth and shortfalls affect the next day only.
            var capacity = plan.MovementCapacity;
            var dispatched = departures == null || ReferenceEquals(departures, force.Composition)
                ? roster : ArmyFormations.For(departures);
            var used = Math.Max(plan.MovementUsed, DeploymentLogistics.Dispatched(dispatched, date));
            var theatres = plan.Theatres.Select(t =>
            {
                var report = For(t.War);
                var campaign = report.Campaign;
                var battles = report.Battles;
                var assigned = roster.Where(g => DeploymentLogistics.CommittedMission(g) is { } m &&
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
                var (engaged, support, contact) = report.Contributions.GetValueOrDefault(force.CountryId);
                engaged = Math.Min(ground, engaged);
                var local = Math.Max(0, ground - engaged - support);
                var second = Echelon(local, engaged);
                var rear = total - travelling - waiting - engaged - local;
                var interruption = contact ? null : t.Interruption ?? "Unopposed or silent";
                var order = force.Operations?.Orders.FirstOrDefault(o => o.Main &&
                    (traffic != null ? traffic.Sector(t, o.Battle) != null : t.Sectors.Any(s => s.Battle == o.Battle)));
                var blocks = traffic?.Blocks(force.CountryId, t).ToList() ?? [];
                var operation = report.Offensives.GetValueOrDefault(force.CountryId)?.TheatreFor(force.CountryId);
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
                    !roster.Any(g => FieldOperations.AvailableReserve(g, date, minimum: 1)) ? "No ready formation" :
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
    }

    // Only the ready echelon can relieve the line immediately.
    internal static int Echelon(int local, int engaged) => Math.Min(local * 2 / 3, engaged);

    internal static double Share(DefenseState force, string battle, double fallback, MovementDay? traffic)
    {
        if (force.Deployment == null || force.ActivePersonnel is not > 0) return fallback;
        foreach (var t in force.Deployment.Theatres)
        {
            var sector = traffic != null ? traffic.Sector(t, battle) : t.Sectors.FirstOrDefault(s => s.Battle == battle);
            if (sector != null) return (double)sector.Personnel / force.ActivePersonnel.Value;
        }
        return fallback;
    }
}
