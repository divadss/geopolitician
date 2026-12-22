using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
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
        if (fleet <= 0) return false;
        var sailing = 0;
        foreach (var g in assigned)
        {
            if (g.Mission?.Lift is not { Returning: false } lift || lift.Loaded < g.Personnel ||
                lift.Freight is { } freight && freight.Loaded < lift.Cargo) return false;
            if (!lift.Equipped) sailing++;
        }
        return sailing < Math.Clamp((int)Math.Ceiling(fleet), 1, 4);
    }

    internal static int BeachWave(int capacity, int ashore, int offshore, int column,
        int landingDays, double balance, double coverage)
    {
        var room = Math.Max(0, capacity - ashore);
        if (room == 0 || column <= 0 || offshore <= 0) return 0;
        if (ashore == 0) return Math.Min(room, (int)Math.Ceiling(column * .7));
        // A contested route can still move a small escorted convoy after the
        // initial consolidation. A blockade or shortage stops follow-up waves.
        var cadence = balance < -.25 ? 14 : landingDays >= 28 && coverage >= .85 && balance >= 0 ? 3 : 7;
        if (landingDays < 7 || landingDays % cadence != 0 || balance <= -.5 || coverage < .6) return 0;
        // Leave a floating reserve. Increase the supported perimeter gradually
        // while keeping the same aggregate cap across successive arrivals.
        var reserve = (int)Math.Ceiling(.2 * (ashore + offshore));
        var development = Math.Clamp((landingDays - 14) / 84d, 0, 1) * Math.Clamp(coverage, 0, 1);
        var access = Math.Clamp((balance + .5) / .5, 0, 1) * (1 + .5 * balance);
        var throughput = (int)Math.Floor(capacity * (.12 + .10 * development) * coverage * access);
        var count = Math.Min(Math.Min(column, room), Math.Min(offshore - reserve, throughput));
        return count >= Math.Min(25, column) ? count : 0;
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
            EquipmentRoster.CategoryOf(p.Type) == EquipmentCategory.SurfaceShips)
            .Sum(p => Math.Max(0, p.Quantity - (p.FieldLoss?.Destroyed ?? 0) - (p.FieldLoss?.InRepair ?? 0)));
        return Math.Sqrt(ships) * force.Readiness / 100 * (force.Stores?.Availability ?? 1);
    }

    internal string? Coast(string country, IEnumerable<string> origins, IReadOnlyDictionary<string, string> controllers, string? objective = null,
        IReadOnlySet<string>? excluded = null, SecurityState? state = null, DateOnly date = default)
    {
        var from = origins.Distinct().ToArray();
        if (from.Length == 0 || _routes == null) return null;
        double Cost(string region)
        {
            if (state == null) return Harbour(region) ? 0 : 400;
            ApproachSite(region, state, date, controllers, out var cost);
            return cost;
        }
        return _coast.Where(r => _owners.GetValueOrDefault(r) == country && controllers.GetValueOrDefault(r, country) == country &&
                excluded?.Contains(r) != true)
            .OrderBy(r => from.Min(o => _routes.Distance(o, r)) +
                (objective != null && _owners.GetValueOrDefault(objective) == country ?
                    .65 * _routes.Distance(r, objective) : 0) +
                1800 * Math.Clamp(1 - _beachCapacity.GetValueOrDefault(r) / 80000d, 0, 1) +
                (_links.Contains(r) ? 0 : 1250) + Cost(r)).ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
    }

    public ImmutableArray<DisputeState> Theatres(ImmutableArray<DisputeState> disputes, SecurityState state,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!disputes.Any(Eligible)) return disputes;
        var controllers = ArmyFormations.Controllers(state);
        var result = disputes.ToBuilder();
        // Separate declarations can share transport. Only the leading mandate directs
        // a beachhead, so the same contingent cannot be routed to two different fronts.
        var leaders = disputes.Where(d => d.PeaceOn == null && d.Campaign != null)
            .GroupBy(d => d.Campaign!.Id).ToDictionary(g => g.Key, g => g.First().Id);
        var used = disputes.Where(d => d.PeaceOn == null).SelectMany(d => d.Battles).Select(b => b.RegionId).ToHashSet();
        used.UnionWith(state.BufferRegions ?? []);
        foreach (var (index, d) in disputes.Index().Where(x => Eligible(x.Item)))
        {
            var c = d.Campaign!;
            var actor = d.Initiator!;
            if (d.Surrender != null || d.Chronicle?.Strategy is { Accepted: true } or { FrozenSince: not null }) continue;
            if (c.PortBattle != null) continue;
            if (c.LandingBattle != null)
            {
                if (d.Battles.Any(b => b.Id == c.LandingBattle && b.ClosedOn != null))
                    result[index] = d with { Campaign = c with { LandingBattle = null } };
                continue;
            }
            if (c.Theatre == null)
            {
                if (Fleet(forces[actor]) <= 0 || _capacity.Keys.Any(r => _owners[r] == c.Defender)) continue;
                var coast = Coast(c.Defender, _ports[actor].Where(t => t.Mode == "port").Select(t => t.RegionId), controllers, WarStrategyCalendar.Target(d, actor), used, state, date);
                if (coast == null) continue;
                c = c with { Theatre = new(coast), Site = ApproachSite(coast, state, date, controllers, out _) };
                result[index] = d with { Campaign = c };
            }
            // Plan a different coast after a failed landing. Preparation alone
            // never grants a new mandate or ends a negotiated truce.
            if (used.Contains(c.Theatre.Coast) && leaders[c.Id] == d.Id &&
                controllers.GetValueOrDefault(c.Theatre.Coast, c.Defender) == c.Defender &&
                d.Battles.Where(b => b.RegionId == c.Theatre.Coast).MaxBy(b => b.OpenedOn) is { ClosedOn: { } end } &&
                date.DayNumber - end.DayNumber >= 28 && d.Chronicle is { } prior && !ConflictEvolution.Approved(prior) &&
                !WarStrategyCalendar.Secured(d) && forces[actor].Governance?.CanAuthorize != false &&
                forces[actor].Governance?.CanContinue != false && Fleet(forces[actor]) > 0 &&
                prior.Strategy?.Members.Any(m => m.Country == actor && m.Left == null && !m.OpenToPeace &&
                    m.Exhaustion < 70 && m.Support >= 25) == true &&
                !d.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil != null) && _routes != null)
            {
                var alternative = Coast(c.Defender, [c.Theatre.Coast], controllers, WarStrategyCalendar.Target(d, actor), used, state, date);
                if (alternative != null)
                {
                    var reposition = 2 + (int)Math.Ceiling(_routes.SailingDistance(c.Theatre.Coast, alternative) / 550);
                    c = c with
                    {
                        Site = ApproachSite(alternative, state, date, controllers, out _),
                        Theatre = new(alternative, c.Theatre.SeaBalance * .5)
                        {
                            PriorLandingDays = c.LandingDays,
                            ReadyOn = date.AddDays(Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber, reposition))
                        }
                    };
                    result[index] = d with { Campaign = c };
                    continue;
                }
            }
            var region = c.Theatre.Coast;
            // An undefended approach has no naval encounters to count.
            var unopposed = date.DayNumber - d.WarSince!.Value.DayNumber >= 28 &&
                c.Allies.Append(c.Defender).All(id => Fleet(forces[id]) <= 0);
            // A contested transport route can support a limited landing, never an automatic occupation.
            if (leaders[c.Id] != d.Id || c.Theatre.ReadyOn > date || c.LandingDays > c.Theatre.PriorLandingDays || !unopposed && c.MaritimeDays < 4 || c.Theatre.SeaBalance < -.45 ||
                d.Chronicle is not { } history || ConflictEvolution.Approved(history) ||
                used.Contains(region) || controllers.GetValueOrDefault(region, c.Defender) != c.Defender ||
                (state.BufferRegions ?? []).Contains(region) || forces[actor].Governance?.CanContinue == false ||
                d.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil != null) ||
                forces[actor].Composition == null || Fleet(forces[actor]) <= 0) continue;
            double Ready(string member)
            {
                if (forces.GetValueOrDefault(member) is not { Composition: { } pool } force ||
                    Fleet(force) <= 0 || !DeploymentLogistics.CanDeploy(force, region, date)) return 0;
                return ArmyFormations.For(pool).Where(g => g.Mission?.BattleId == c.Id &&
                    g.Mission.Lift is { Equipped: true, Mode: "port", LandingBattle: null })
                    .Sum(g => DeploymentLogistics.EffectivePersonnel(g, force));
            }
            var conditions = Conditions(c.Site ?? Site(region, Harbour(region), controllers), date, c.Theatre.SeaBalance);
            if (conditions.People == 0 || conditions.Cargo == 0) continue;
            var lead = Ready(actor);
            if (lead < 250) continue;
            var strength = lead + .65 * c.Initiators.Where(i => i != actor && d.Involves(i)).Sum(Ready);
            // The authorisation concerns this coast and this commander only.
            // A later administration may maintain it, but a change of destination
            // creates a new theatre and therefore needs a fresh decision.
            if (strength < 500) continue;
            if (c.Theatre.AuthorizedBy != actor)
            {
                if (forces[actor].Governance?.CanAuthorize == false) continue;
                c = c with { Theatre = c.Theatre with { AuthorizedBy = actor } };
                result[index] = d with { Campaign = c };
            }
            var chance = Math.Clamp(strength / 90000, unopposed ? .18 : .05, unopposed ? .55 : .32) * (1 + c.Theatre.SeaBalance);
            // Repeated successful preparation matters even when no early
            // opportunity appears. A contested crossing still needs a window.
            var landingWindow = Math.Clamp(conditions.People / 3500d, .25, 1);
            chance *= landingWindow;
            var preparation = Math.Min(1, c.Theatre.Preparation + landingWindow * Math.Min(.4, strength / 60000) *
                Math.Clamp(1 + c.Theatre.SeaBalance, .5, 1));
            if ((preparation < 1 || c.Theatre.SeaBalance < 0) &&
                RandomEventCalendar.Sample(scenario.EventSeed, date, "landing", d.Id) >= chance)
            {
                result[index] = d with { Campaign = c with { Theatre = c.Theatre with { Preparation = preparation } } };
                continue;
            }
            var id = (d.ActiveWarId ?? d.Id) + "-coast-" + region;
            var beach = new BattleState(id, region, c.Defender, date, 0, 0, 0, 0, [0], Dynamic: true);
            used.Add(region);
            result[index] = d with { Battles = d.Battles.Add(beach), Campaign = c with { LandingBattle = id } };
            events.Add(new(id + "/opening", "expedition_contact", date, actor, region,
                "Expedition joined the front", d.Name, null, PartnerCountryId: c.Defender));
        }
        return result.ToImmutable();

        bool Eligible(DisputeState d) => d.WarSince != null && d.PeaceOn == null && !WarStrategyCalendar.Paused(d) && d.Initiator != null &&
            d.Campaign is { Destination: null, Operation: null } c && (c.Theatre == null ||
                c.LandingBattle != null || date.Day == 1 || date.Day is 8 or 15 or 22);
    }
}
