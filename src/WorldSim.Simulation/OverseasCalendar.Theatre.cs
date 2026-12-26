using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    private readonly ILookup<string, string> strategicIslands = IslandDefence.Hubs(scenario).ToLookup(r => r.Country, r => r.Region);

    internal static string? DefendedRegion(ArmyFormation group) =>
        group.Movement != null ? null : group.Mission?.Lift == null ? group.RegionId :
            group.Mission.Lift is { Arrived: true, LandingBattle: not null } ? group.Mission.RegionId : null;

    private const int MinimumLandingStrength = 500;
    private readonly HashSet<string> _outposts = scenario.Countries.Where(c => c.Regions.Length > 1)
        .SelectMany(c => c.Regions).Where(r => r.Population < 1000).Select(r => r.Id).ToHashSet();

    private readonly Dictionary<string, int> _beachCapacity = scenario.Countries.SelectMany(c => c.Regions)
        .ToDictionary(r => r.Id, Microstates.Capacity);

    // Daily resupply and the initial lift compete for funding. Only equipped,
    // continuously supplied columns build a working route, and losses erode it.
    internal static int SupplyDays(OverseasLift lift, double coverage, bool open) =>
        !lift.Equipped ? 0 : !open || coverage < .6 ? Math.Max(0, lift.SupplyDays - 7) :
        coverage < .85 ? Math.Max(0, lift.SupplyDays - 1) : Math.Min(120, lift.SupplyDays + 1);

    internal static double RouteFactor(int days, bool air, double access) =>
        1 + (air ? .6 : 1.5) * Math.Clamp((days - 14) / 90d, 0, 1) * Math.Clamp(access, 0, 1);

    internal static bool CanSail(ArmyFormation[] assigned, double fleet)
    {
        var berth = new Berth();
        foreach (var group in assigned)
        {
            if (group.Mission?.Lift is not { Returning: false }) return false;
            berth.Change(group, 1);
        }
        return berth.CanSail(fleet);
    }

    internal static int BeachWave(int capacity, int ashore, int offshore, int column,
        int landingDays, double balance, double coverage)
    {
        var room = Math.Max(0, capacity - ashore);
        if (room == 0 || column <= 0 || offshore <= 0) return 0;
        if (ashore == 0) return Math.Min(room, (int)Math.Ceiling(column * .7));
        // A contested route can still move a small escorted convoy after the
        // initial consolidation. A blockade or shortage stops follow-up waves.
        if (landingDays < 7 || balance <= -.5 || coverage < .6) return 0;
        // Leave a floating reserve. Increase the supported perimeter gradually
        // while keeping the same aggregate cap across successive arrivals.
        var reserve = (int)Math.Ceiling(.2 * Math.Min(capacity, ashore + offshore));
        var development = Math.Clamp((landingDays - 14) / 84d, 0, 1) * Math.Clamp(coverage, 0, 1);
        var access = Math.Clamp((balance + .5) / .5, 0, 1) * (1 + .5 * balance);
        var throughput = (int)Math.Floor(capacity * (.12 + .10 * development) * coverage * access);
        var count = Math.Min(Math.Min(column, room), Math.Min(offshore - reserve, throughput));
        return count >= Math.Min(25, column) ? count : 0;
    }

    // Until a port is secured, a large hinterland does not expand the unloading area.
    internal static int ShoreCapacity(int capacity, int days, double delivery, double balance, bool port, int supported = int.MaxValue)
    {
        if (port) return capacity;
        // A surveyed beach has its own sustainable throughput. Plan follow-on
        // convoys against that capacity, leaving room for the first depot.
        // Weather and cargo queues are still charged on the actual landing day.
        if (supported != int.MaxValue)
        {
            if (balance <= -.5) return 0;
            var established = Math.Clamp(days / 14d, 0, 1);
            var reliability = Math.Clamp(delivery / .75, 0, 1);
            var utilization = .6 * (1 - established) + established * (.25 + .75 * reliability);
            return Math.Min(capacity, (int)(supported * utilization));
        }
        var buildup = Math.Clamp(days / 90d, 0, 1) * Math.Clamp(delivery, 0, 1);
        var access = Math.Clamp(.65 + .5 * balance, .15, 1);
        return Math.Min(capacity, (int)((4500 + 22500 * buildup) * access));
    }

    internal static int Perimeter(int opening, int days, double coverage, double balance, bool limited)
    {
        if (limited || opening <= 0) return opening;
        var development = Math.Clamp((days - 14) / 84d, 0, 1) * Math.Clamp((coverage - .6) / .4, 0, 1);
        var support = Math.Clamp(.7 + balance, 0, 1);
        return opening + (int)(Math.Min(50000, opening * 1.5) * development * support);
    }

    internal static double Fleet(DefenseState force)
    {
        if (force.Governance?.CanContinue == false || force.Composition is not { } pool ||
            !ArmyFormations.For(pool).Any(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0 && g.Movement == null)) return 0;
        var ships = pool.Services.Where(s => s.Plan.Branch == MilitaryBranch.Navy).Sum(s => s.Plan.SurfaceFleet ?? 0);
        var damage = force.FieldInventory?.FirstOrDefault(r => r.Category == EquipmentCategory.SurfaceShips);
        if (damage != null) ships = Math.Max(0, ships - damage.Destroyed - damage.Abandoned + damage.Replaced - damage.InRepair);
        ships += (force.EquipmentPurchases ?? []).Where(p => p.Status == ProcurementStatus.Delivered &&
            EquipmentRoster.CategoryOf(p.Type) is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers)
            .Sum(p => Math.Max(0, p.Quantity - (p.FieldLoss?.Destroyed ?? 0) - (p.FieldLoss?.InRepair ?? 0)));
        var decks = force.FieldInventory?.FirstOrDefault(r => r.Category == EquipmentCategory.AircraftCarriers);
        if (decks != null) ships = Math.Max(0, ships - decks.Destroyed + decks.Replaced - decks.InRepair);
        return Math.Sqrt(ships) * (1 - .5 * (force.Approaches is { Ports: null } legacy ? legacy.Mines : 0)) * force.Readiness / 100 * (force.Stores?.Availability ?? 1);
    }

    internal string? Coast(string country, IEnumerable<string> origins, IReadOnlyDictionary<string, string> controllers, string? objective = null,
        IReadOnlySet<string>? excluded = null, LandingSurvey? survey = null, Func<string, double, double>? approach = null)
    {
        var from = origins as string[] ?? origins.Distinct().ToArray();
        if (from.Length == 0 || _routes == null ||
            !ScenarioIndex.For(scenario).Countries.TryGetValue(country, out var host)) return null;
        var state = survey?.State;
        double Cost(string region) => survey?.At(region).Cost ?? (Harbour(region) ? 0 : 400);
        // A remote outpost without a usable base is a poor substitute for
        // access to the opponent's forces. Keep explicit territorial objectives.
        var bases = state?.Stations?.Sites.Where(s => s.Host == country && s.Permanent + s.Temporary > 0)
            .Select(s => s.Region).ToHashSet();
        double Isolation(string r) => r == objective || _links.Contains(r) || bases?.Contains(r) == true ? 0 :
            _beachCapacity[r] < 5000 && !Harbour(r) ? 14000 :
            Math.Max(0, 1 - _beachCapacity[r] / 40000d) * (Harbour(r) ? 1600 : 3600);
        // An isolated outpost with no base, usable terminal or claim does
        // not support a separate invasion just because it is the nearest land.
        bool Relevant(string r) => !_outposts.Contains(r) || _links.Contains(r) || r == objective ||
            bases?.Contains(r) == true ||
            _byRegion[r].Any(t => t.Mode is "airport" or "port" && !t.Caspian && !t.SmallLanding &&
                t.MonthlyCapacity.Passengers >= MinimumLandingStrength) ||
            state?.Defense.FirstOrDefault(f => f.CountryId == country)?.Composition?.Formations?.Any(g =>
                g.RegionId == r && g.Personnel > 0 && g.Movement == null && g.Mission?.Lift == null) == true;
        var focus = objective != null && _owners.GetValueOrDefault(objective) == country ? objective : null;
        string? selected = null;
        var best = double.PositiveInfinity;
        foreach (var region in host.Regions)
        {
            var r = region.Id;
            if (!_coast.Contains(r) || controllers.GetValueOrDefault(r, country) != country ||
                excluded?.Contains(r) == true || !Relevant(r)) continue;
            var nearest = double.PositiveInfinity;
            foreach (var origin in from) nearest = Math.Min(nearest, _routes.Distance(origin, r));
            var penalty = approach?.Invoke(r, nearest) ?? 0;
            if (double.IsInfinity(penalty)) continue;
            var cost = nearest + (focus != null ? .65 * _routes.Distance(r, focus) : 0) +
                1800 * Math.Clamp(1 - _beachCapacity.GetValueOrDefault(r) / 80000d, 0, 1) +
                (_links.Contains(r) ? 0 : 1250) + Isolation(r) + Cost(r) + penalty;
            if (selected == null || cost < best || cost == best && string.CompareOrdinal(r, selected) < 0)
            {
                best = cost;
                selected = r;
            }
        }
        return selected;
    }

    private static string ShoreKey(DisputeState war, string region) => (war.ActiveWarId ?? war.Id) + "-coast-" + region;

    // A sighting can bring a small guard to an exposed island before an
    // assault. Only the transport order exists until a real landing opens.
    internal IEnumerable<FormationFront> IslandAlerts(DefenseState force, IEnumerable<DisputeState> wars, MovementDay day)
    {
        if (force.ActivePersonnel is not > 0 || force.Governance?.CanAuthorize == false) yield break;
        var id = force.CountryId;
        var warned = new HashSet<string>();
        foreach (var war in wars.Where(w => w.Campaign?.Defender == id && w.PeaceOn == null && w.Surrender == null &&
            !WarStrategyCalendar.Paused(w) && !day.GeneralCeasefire(w)))
        {
            foreach (var report in (force.AirCampaign?.Contacts ?? []).Where(c => c.War == war.Id &&
                c.Target is StrikeTarget.Fleet or StrikeTarget.Transport or StrikeTarget.Convoy &&
                c.Quality >= .35 && day.Date.DayNumber - c.Seen.DayNumber is >= 0 and <= 7 && war.Opposes(id, c.Enemy)))
            {
                var region = report.Region;
                if (!_coast.Contains(region) || _owners.GetValueOrDefault(region) != id || _links.Contains(region) ||
                    war.Battles.Any(b => b.RegionId == region) || !OpenRear(region, id, day) ||
                    CeasefireNegotiations.Between(war, id, report.Enemy) || !warned.Add(region)) continue;
                var target = Math.Min(.004, _beachCapacity[region] * .25 / force.ActivePersonnel.Value);
                if (target > 0) yield return new(ShoreKey(war, region), region, id, target, true, true, Opponent: report.Enemy);
            }

            // Guard exposed hubs while the naval threat persists. A patrol
            // report expiring is not an order to recall the entire garrison.
            if (war.Chronicle is not { SeaContactDays: >= 3, LastSeaContact: { } last } ||
                day.Date.DayNumber - last.DayNumber > 45 || war.Initiator is not { } attacker ||
                CeasefireNegotiations.Between(war, id, attacker)) continue;
            var pool = force.ActivePersonnel.Value * .008;
            foreach (var region in strategicIslands[id].OrderByDescending(r => _beachCapacity[r]).ThenBy(r => r, StringComparer.Ordinal))
            {
                if (pool < 100 || !_coast.Contains(region) || war.Battles.Any(b => b.RegionId == region) ||
                    !OpenRear(region, id, day) || !warned.Add(region)) continue;
                var stationed = (force.Composition?.Formations ?? []).Where(g => g.Branch == MilitaryBranch.Land &&
                    g.RegionId == region && g.Movement == null && g.Mission == null).Sum(g => g.Personnel);
                var guard = Math.Min(pool, Math.Min(_beachCapacity[region] * .16, force.ActivePersonnel.Value * .002)) - stationed;
                if (guard < 100) continue;
                pool -= guard;
                yield return new(ShoreKey(war, region), region, id, guard / force.ActivePersonnel.Value,
                    true, true, Opponent: attacker);
            }
        }
    }

    // A shared campaign can precede its naval command in the dispute list.
    // Once a theatre exists the dispatch keys and any convoys must stay with it.
    internal static DisputeState Command(IEnumerable<DisputeState> wars) =>
        wars.FirstOrDefault(w => w.Campaign?.Theatre != null) ?? wars.First();

    internal DisputeState SelectLead(IGrouping<string, DisputeState> group, Dictionary<string, DefenseState> forces)
    {
        var current = Command(group);
        if (current.Campaign?.Theatre != null || !group.Skip(1).Any()) return current;
        double Capacity(DisputeState war)
        {
            if (war.Initiator is not { } id || WarStrategyCalendar.Paused(war) || DeploymentAuthorization.Restricted(war, id) ||
                !forces.TryGetValue(id, out var f) || f.Governance?.CanAuthorize == false ||
                !_ports[id].Any(t => t.Mode == "port" && !t.Caspian)) return 0;
            return Fleet(f);
        }
        return group.OrderByDescending(Capacity).ThenBy(w => w.WarSince)
            .ThenBy(w => w.Id, StringComparer.Ordinal).First();
    }

    public ImmutableArray<DisputeState> Theatres(ImmutableArray<DisputeState> disputes, SecurityState state,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!disputes.Any(Eligible)) return disputes;
        var controllers = ArmyFormations.Controllers(state);
        var survey = new LandingSurvey(this, state, date, controllers);
        var result = disputes.ToBuilder();
        // One dispatcher per country assigns each battalion to a single
        // transport order, even when several coasts are being prepared.
        var leaders = disputes.Where(d => d.PeaceOn == null && d.Campaign != null)
            .GroupBy(d => d.Campaign!.Id).ToDictionary(g => g.Key, g => SelectLead(g, forces).Id);
        var used = disputes.Where(d => d.PeaceOn == null).SelectMany(d => d.Battles)
            .Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet();
        used.UnionWith(state.BufferRegions ?? []);
        foreach (var (index, d) in disputes.Index().Where(x => Eligible(x.Item)))
        {
            var c = d.Campaign!;
            var actor = d.Initiator!;
            if (d.Surrender != null || d.Chronicle?.Strategy is { Accepted: true } or { FrozenSince: not null } ||
                leaders[c.Id] != d.Id || _capacity.Keys.Any(r => _owners[r] == c.Defender)) continue;
            var battles = d.Battles.ToBuilder();
            var reserved = new HashSet<string>();
            Dictionary<string, int>? guards = null;
            int Guard(string region)
            {
                if (guards == null)
                {
                    guards = new(StringComparer.Ordinal);
                    foreach (var group in forces[c.Defender].Composition?.Formations ?? [])
                        if (DefendedRegion(group) is { } location)
                            guards[location] = checked(guards.GetValueOrDefault(location) + group.Personnel);
                }
                return guards.GetValueOrDefault(region);
            }
            HashSet<string>? truce = null;
            foreach (var front in d.Battles)
            {
                if (front.ClosedOn != null || front.CeasefireUntil == null) continue;
                var a = front.LocalParties?.SideA ?? d.SideA;
                var b = front.LocalParties?.SideB ?? d.SideB;
                if (a == c.Defender || b == c.Defender) (truce ??= []).Add(a == c.Defender ? b : a);
            }
            var leadUnavailable = Fleet(forces[actor]) <= 0 || DeploymentAuthorization.Restricted(d, actor) ||
                truce?.Contains(actor) == true;
            var orders = ImmutableArray.CreateBuilder<ExpeditionCommand>();
            var partners = d.Members().Where(m => m.Ally == actor && c.Initiators.Contains(m.CountryId))
                .OrderByDescending(m => m.JointDeclaration).ThenBy(m => m.CountryId, StringComparer.Ordinal).ToArray();
            foreach (var old in c.Commands ?? [])
                if (old.Country == actor || partners.Any(m => m.CountryId == old.Country)) reserved.Add(old.Theatre.Coast);
            if (c.Theatre == null)
            {
                var coast = leadUnavailable ? null : Select(actor, null);
                if (coast == null)
                {
                    leadUnavailable = true;
                    coast = partners.Where(m => m.JointDeclaration && forces.TryGetValue(m.CountryId, out var partner) &&
                        Fleet(partner) > 0 && partner.Governance?.CanAuthorize != false && !DeploymentAuthorization.Restricted(d, m.CountryId))
                        .Select(m => Select(m.CountryId, null)).FirstOrDefault(candidate => candidate != null);
                }
                if (coast == null) continue;
                c = c with { Theatre = new(coast), Site = survey.At(coast).Site };
            }
            reserved.Add(c.Theatre!.Coast);
            foreach (var partner in partners)
            {
                var country = partner.CountryId;
                if (!forces.TryGetValue(country, out var force)) continue;
                var old = c.Commands?.FirstOrDefault(o => o.Country == country && o.Dispatch == null);
                if (old == null)
                {
                    // A support contingent stays with the main landing unless it has
                    // its own mandate, embarkation facilities and an independent fleet.
                    if (truce?.Contains(country) == true || DeploymentAuthorization.Restricted(d, country) ||
                        !partner.JointDeclaration && WarEffort.Level(d) < .6 ||
                        force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false ||
                        force.ActivePersonnel is not >= 15000 || Fleet(force) < 1 ||
                        force.ApprovedMonthlyBudget is not > 0 || force.Composition?.Formations?.Any(g =>
                            g.Mission?.BattleId == c.Id && g.Mission.Lift != null) == true ||
                        d.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == country) is
                    { Left: not null } or { Exhaustion: >= 70 } or { Support: < 25 } ||
                        (leadUnavailable && orders.Count == 0 ? c.Theatre.Coast : Select(country, null)) is not { } coast) continue;
                    reserved.Add(coast);
                    old = new(country, new(coast), survey.At(coast).Site, null, 0);
                }
                orders.Add(old);
            }
            var priorOrders = c.Commands ?? [];
            c = c with { Commands = orders.Count == 0 ? null : orders.ToImmutable() };
            var main = Review(actor, c.ForMember(actor));
            for (int i = 0; i < orders.Count; i++)
            {
                var order = orders[i];
                var next = Review(order.Country, c.ForMember(order.Country));
                orders[i] = order with { Theatre = next.Theatre!, Site = next.Site!, Battle = next.LandingBattle };
            }
            // A second operation needs its own convoy. Keep the transport
            // key stable across regrouping and changes in the assigned coast.
            foreach (var country in orders.Select(o => o.Country).Prepend(actor).ToArray())
            {
                var other = priorOrders.Where(o => o.Country == country && o.Dispatch != null).ToArray();
                foreach (var old in other)
                {
                    var next = Review(country, c.Flank(old));
                    orders.Add(old with { Theatre = next.Theatre!, Site = next.Site!, Battle = next.LandingBattle });
                }
                if (date.Day != 1 || WarEffort.Pressure(d) < .6 || WarStrategyCalendar.Secured(d) ||
                    d.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == country) is not
                    { Left: null, Support: >= 30, Exhaustion: < 60, Consent: not { Permitted: false } } policy ||
                    forces[country] is not { ApprovedMonthlyBudget: > 0, ActivePersonnel: > 0 } army ||
                    army.Governance?.CanAuthorize == false || army.Governance?.CanContinue == false) continue;
                var primary = country == actor ? main.LandingBattle : orders.First(o => o.Country == country).Battle;
                if (!d.Battles.Any(b => b.Id == primary && b.ClosedOn == null && b.ActiveDays >= 14 &&
                    b.Line?.Side(actor == d.SideA ? ConflictSide.A : ConflictSide.B).Delivery >= .4) ||
                    other.Any(o => o.Battle == null || o.Days < 21)) continue;
                var capacity = CampaignModel.FrontLimit(army.ActivePersonnel.Value, WarEffort.Pressure(d),
                    (int)Math.Floor(Fleet(army) / 2), policy.OfficerShortage);
                if (other.Length + 1 >= capacity || (army.Composition?.Formations ?? []).Where(g =>
                    g.Branch == MilitaryBranch.Land && g.Mission == null && g.Movement == null &&
                    !(g.RestUntil > date)).Sum(g => g.Personnel) < 5000 ||
                    Select(country, null) is not { } target) continue;
                reserved.Add(target);
                orders.Add(new(country, new(target) { Constraint = "Awaiting equipped convoy" },
                    survey.At(target).Site, null, 0)
                { Dispatch = $"{c.Id}/flank/{country}/{date:yyyyMMdd}" });
            }
            result[index] = d with
            {
                Battles = battles.ToImmutable(),
                Campaign = c with
                {
                    Theatre = main.Theatre,
                    Site = main.Site,
                    LandingBattle = main.LandingBattle,
                    Commands = orders.Count == 0 ? null : orders.ToImmutable()
                }
            };

            string? Select(string country, string? current)
            {
                if (truce?.Contains(country) == true) return null;
                var excluded = new HashSet<string>(used);
                excluded.UnionWith(reserved);
                foreach (var b in d.Battles) excluded.Add(b.RegionId);
                var navy = NavalCapabilities.Read(scenario.Security!, forces[country], date);
                var deck = Projection.For(navy, forces[country].Sustainment, 1 + orders.Count(o => o.Country == country));
                var ports = _ports[country].Where(t => t.Mode == "port" && !t.Caspian &&
                    controllers.GetValueOrDefault(t.RegionId, country) == country).Select(t => t.RegionId).Distinct().ToArray();
                double Approach(string region, double nearest)
                {
                    var km = current == null ? nearest : double.MaxValue;
                    if (current != null)
                        foreach (var port in ports) km = Math.Min(km, _routes!.Distance(port, region));
                    if (km > 800 && deck.Capacity(km, 0) < MinimumLandingStrength &&
                        state.Stations?.Sites.Any(s => s.Country == country && s.Host != country && s.Branch == MilitaryBranch.Navy) != true)
                        return double.PositiveInfinity;
                    return Math.Min(3500, Math.Sqrt(Guard(region)) * 12) +
                        800 * km / Math.Max(1, deck.RangeKm);
                }
                return Coast(c.Defender, current == null ? ports : [current], controllers,
                    WarStrategyCalendar.Target(d, country), excluded, survey, Approach);
            }

            OverseasCampaign Review(string country, OverseasCampaign plan)
            {
                var theatre = plan.Theatre!;
                var region = theatre.Coast;
                OverseasCampaign Wait(string? cause) => plan with
                {
                    Theatre = theatre with { Constraint = cause, Reviewed = date }
                };
                OverseasCampaign Reposition(string target, double balance)
                {
                    var days = target == region ? 7 : 2 + (int)Math.Ceiling(_routes!.SailingDistance(region, target) / 550);
                    reserved.Add(target);
                    return plan with
                    {
                        Site = survey.At(target).Site,
                        Theatre = new(target, balance)
                        {
                            PriorLandingDays = plan.LandingDays,
                            Reviewed = date,
                            Constraint = "Repositioning",
                            AuthorizedBy = target == region ? theatre.AuthorizedBy : null,
                            ReadyOn = date.AddDays(Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber, days))
                        }
                    };
                }
                if (plan.PortBattle != null) return Wait("Supporting port");
                if (plan.LandingBattle != null)
                {
                    if (d.Battles.Any(b => b.Id == plan.LandingBattle && b.ClosedOn == null)) return Wait(null);
                    return Wait("Regrouping") with { LandingBattle = null };
                }
                if (theatre.Reviewed != null && date.Day is not (1 or 8 or 15 or 22)) return plan;
                if (d.Chronicle is not { } history || ConflictEvolution.Approved(history) ||
                    truce?.Contains(country) == true) return Wait("Ceasefire");
                var force = forces[country];
                if (force.Governance?.CanContinue == false) return Wait("No authority");
                if (force.Composition == null || Fleet(force) <= 0) return Wait("Fleet unavailable");
                var mandate = history.Strategy?.Members.FirstOrDefault(m => m.Country == country && m.Left == null);
                if (mandate is { Consent.Permitted: false } or { LowSupportMonths: >= 2, OpenToPeace: true })
                    return Wait("No offensive mandate");
                var prior = d.Battles.Where(b => b.RegionId == region).ToArray();
                var last = prior.MaxBy(b => b.OpenedOn);
                var retry = last?.ClosedOn is { } end && (theatre.ReadyOn == null || theatre.ReadyOn <= end);
                if (retry)
                {
                    if (controllers.GetValueOrDefault(region, c.Defender) != c.Defender ||
                        WarStrategyCalendar.Secured(d)) return Wait("Objective secured");
                    if (mandate is not { Exhaustion: < 70, Support: >= 25 })
                        return Wait("Insufficient support for renewed offensive");
                    var renew = theatre.AuthorizedBy == country && force.Governance?.CanContinue != false;
                    if (!renew && force.Governance?.CanAuthorize == false) return Wait("New mandate required");
                    var elapsed = date.DayNumber - last!.ClosedOn!.Value.DayNumber;
                    if (elapsed < 28) return Wait("Regrouping");
                    var alternative = force.Governance?.CanAuthorize == false ? null : Select(country, region);
                    var regrouped = FieldOperations.Regrouped(prior, date, mandate.Exhaustion);
                    if (alternative == null && !regrouped) return Wait("Rebuilding landing force");
                    var target = regrouped && (WarStrategyCalendar.Target(d, country) == region || alternative == null)
                        ? region : alternative!;
                    return Reposition(target, theatre.SeaBalance * .5);
                }
                if (theatre.ReadyOn > date) return Wait("Repositioning");
                // Recheck a blocked approach even if no battle ever opened.
                // A new coast cannot cure a fleet shortage or erase sea losses.
                var since = theatre.ReadyOn ?? d.WarSince!.Value;
                if (date.Day == 1 && date.DayNumber - since.DayNumber >= 56 &&
                    theatre.Constraint is "Coast unavailable" or "Shore closed" or "Awaiting equipped convoy" &&
                    force.Governance?.CanAuthorize != false && mandate is { Support: >= 25, Exhaustion: < 70 } &&
                    !WarStrategyCalendar.Secured(d) && Select(country, region) is { } alternate)
                    return Reposition(alternate, theatre.SeaBalance);
                if (used.Contains(region) || plan.Id != c.Id && region == c.TheatreFor(country)?.Coast || controllers.GetValueOrDefault(region, c.Defender) != c.Defender ||
                    orders.Any(o => o.Country != country && o.Theatre.Coast == region))
                    return Wait("Coast unavailable");
                if (theatre.AuthorizedBy != country && force.Governance?.CanAuthorize == false)
                    return Wait("New mandate required");
                var unopposed = date.DayNumber - d.WarSince!.Value.DayNumber >= 28 &&
                    c.Allies.Append(c.Defender).All(id => Fleet(forces[id]) <= 0);
                if (!unopposed && c.MaritimeDays < 4) return Wait("Awaiting sea contact");
                var coastGuard = Guard(region);
                if (theatre.SeaBalance < -.45 + Math.Min(.28, coastGuard / 60000d)) return Wait("Sea control");
                double Ready(string member)
                {
                    if (truce?.Contains(member) == true || forces.GetValueOrDefault(member) is not { Composition: { } pool } army ||
                        Fleet(army) <= 0 || !DeploymentLogistics.CanDeploy(army, region, date)) return 0;
                    return ArmyFormations.For(pool).Where(g => g.Mission?.BattleId == plan.Id &&
                        g.Mission.Lift is { Equipped: true, Mode: "port", LandingBattle: null })
                        .Sum(g => DeploymentLogistics.EffectivePersonnel(g, army));
                }
                var conditions = Conditions(plan.Site ?? Site(region, Harbour(region), controllers), date, theatre.SeaBalance);
                if (conditions.People == 0 || conditions.Cargo == 0) return Wait("Shore closed");
                var lead = Ready(country);
                var strength = lead + .65 * plan.Initiators.Where(i => i != country && d.Involves(i)).Sum(Ready);
                if (lead < 250 || strength < MinimumLandingStrength + Math.Min(8000, coastGuard * .12)) return Wait("Awaiting equipped convoy");
                var window = Math.Clamp(conditions.People / 3500d, .25, 1);
                var chance = Math.Clamp(strength / 90000, unopposed ? .18 : .05, unopposed ? .55 : .32) *
                    (1 + theatre.SeaBalance) * window;
                theatre = theatre with
                {
                    AuthorizedBy = country,
                    Preparation = Math.Min(1, theatre.Preparation +
                    window * Math.Min(.4, strength / 60000) * Math.Clamp(1 + theatre.SeaBalance, .5, 1))
                };
                if ((theatre.Preparation < 1 || theatre.SeaBalance < 0) &&
                    RandomEventCalendar.Sample(scenario.EventSeed, date, "landing", plan.Id != c.Id ? plan.Id : country == actor ? d.Id : d.Id + "/" + country) >= chance)
                    return Wait("Preparing landing");
                var id = ShoreKey(d, region) + (last == null ? "" : $"/{date:yyyyMMdd}");
                RegionalParties? local = country == actor ? null :
                    actor == d.SideA ? new(country, c.Defender) : new(c.Defender, country);
                battles.Add(new(id, region, c.Defender, date, 0, 0, 0, 0, [0],
                    PreviousBattleId: last?.Id, Dynamic: true, LocalParties: local));
                used.Add(region);
                events.Add(new(id + "/opening", "expedition_contact", date, country, region,
                    "Expedition joined the front", d.Name, null, PartnerCountryId: c.Defender));
                return Wait(null) with { LandingBattle = id };
            }
        }
        return result.ToImmutable();

        bool Eligible(DisputeState d) => d.WarSince != null && d.PeaceOn == null &&
            !WarStrategyCalendar.Paused(d) && d.Initiator != null &&
            d.Campaign is { Destination: null, Operation: null } && !CeasefireNegotiations.General(d, state.CeasefireOffers, date);
    }
}
