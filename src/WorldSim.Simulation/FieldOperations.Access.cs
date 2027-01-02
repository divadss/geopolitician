using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static bool EnRoute(DisputeState war, DefenseState? force, bool includePresent = false) =>
        force?.Composition?.Formations?.Any(g => g.Branch == MilitaryBranch.Land && g.Personnel > 0 &&
            g.Mission is { } m && (m.Lift is { } lift
                ? !lift.Returning && (!lift.Arrived && war.Campaign?.Owns(m.BattleId) == true ||
                    war.Battles.Any(b => b.ClosedOn == null && b.Id == lift.LandingBattle && b.RegionId == m.RegionId &&
                        (!lift.Arrived || includePresent)))
                : war.Battles.Any(b => b.ClosedOn == null && b.Id == m.BattleId && b.RegionId == m.RegionId &&
                    (DeploymentLogistics.Approaching(g.Movement, b.RegionId) ||
                        includePresent && DeploymentLogistics.PresentAt(g, b.Id, b.RegionId))))) == true;

    internal static bool AvailableReserve(ArmyFormation group, DateOnly date, int minimum = 2) => group is
    {
        Branch: MilitaryBranch.Land, Movement: null, Mission: null, DetachmentOf: null,
        EquipmentPurchaseId: null
    } && group.Personnel >= minimum && group.Home == group.RegionId && StrikeOperations.OnDuty(group, date) &&
        !group.Id.StartsWith("exchange-", StringComparison.Ordinal);

    // One review can propose several crossings. The same reachable battalion
    // cannot cover all of them while the rest of the army is cut off.
    internal sealed class BorderReserve
    {
        private readonly FieldOperations field;
        private readonly DefenseState force;
        private readonly MovementDay day;
        private readonly TransitAccess transit;
        private readonly IReadOnlySet<string>? threatened;
        private readonly List<(ArmyFormation Unit, int Free)> units = [];
        private double funded = double.PositiveInfinity;

        internal BorderReserve(FieldOperations field, DefenseState force, MovementDay day, IReadOnlySet<string>? threatened,
            DeploymentLogisticsPolicy? logistics = null)
        {
            this.field = field;
            this.force = force;
            this.day = day;
            this.threatened = threatened;
            var id = force.CountryId;
            var stations = day.Stations(field.owners, id);
            stations.ExceptWith(day.Contested);
            transit = new(day, id, stations, field.owners, day.Controllers, day.Contested, false);
            var groups = force.Composition?.Formations ?? [];
            var detached = groups.Where(g => g.DetachmentOf != null).ToLookup(g => g.DetachmentOf!);
            // Existing columns, including returning convoys, still draw supplies.
            // A proposed offensive must be affordable in addition to those orders.
            long committed = 0;
            foreach (var group in groups)
            {
                if (logistics != null && DeploymentLogistics.IsAway(group)) committed += group.Personnel;
                if (!AvailableReserve(group, day.Date) || !stations.Contains(group.Home) ||
                    day.Severed(id).Contains(group.Home) || day.Blocked(group.Home) ||
                    day.Controllers.GetValueOrDefault(group.Home, field.owners[group.Home]) != id) continue;
                var attached = detached[group.Id].Sum(g => (long)g.Personnel);
                var ready = FormationDeployments.Dispatchable(group, attached, force.Operations?.Reserve ?? .25,
                    MilitaryAccounting.Reservist(group));
                if (ready > 0 && !FormationDeployments.AwaitingSquad(ready, attached)) units.Add((group, ready));
            }
            if (logistics != null && force.Composition != null)
                funded = DeploymentLogistics.FundedStrength(force, logistics, day.Date) - committed;
        }

        private bool Available(string home, IReadOnlySet<string>? origins) =>
            threatened?.Contains(home) != true && (origins == null || origins.Contains(home));

        internal bool CanSustain(int people) => funded >= people;

        internal int Ready(IReadOnlySet<string>? origins = null)
        {
            var total = 0;
            foreach (var (unit, free) in units)
                if (Available(unit.Home, origins)) total = checked(total + free);
            return total;
        }

        internal int ReadyAt(string origin)
        {
            if (threatened?.Contains(origin) == true) return 0;
            var total = 0;
            foreach (var (unit, free) in units)
                if (unit.Home == origin) total = checked(total + free);
            return total;
        }

        // A depot path alone is insufficient. Check actual columns, with the
        // current transit rights. A failed proposal consumes no reserve.
        internal bool TryAssign(string goal, int minimum, IReadOnlySet<string>? origins = null)
        {
            if (minimum <= 0 || !CanSustain(minimum) || day.Blocked(goal) ||
                !DeploymentLogistics.CanDeploy(force, goal, day.Date)) return false;
            var requested = minimum;
            var router = new MarchRouter(field.routes, field.owners, day, goal, transit.Allowed, true);
            var selected = new List<int>();
            for (var i = 0; i < units.Count; i++)
            {
                var (unit, free) = units[i];
                if (free == 0 || !Available(unit.Home, origins) || router.Route(unit) is not { } path ||
                    path.Days > DateOnly.MaxValue.DayNumber - day.Date.DayNumber) continue;
                if (free >= minimum)
                {
                    funded -= requested;
                    units[i] = (unit, free - minimum);
                    foreach (var prior in selected) units[prior] = (units[prior].Unit, 0);
                    return true;
                }
                selected.Add(i);
                minimum -= free;
            }
            return false;
        }
    }

    internal bool Reachable(DefenseState force, string goal, MovementDay day) =>
        new BorderReserve(this, force, day, null).TryAssign(goal, 1);

    internal DisputeState Redirect(DisputeState war, SecurityState state, MovementDay day,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var date = day.Date;
        if (date.Day != 1 || war.Initiator is not { } attacker || war.WarSince == null ||
            war.PeaceOn != null || war.DomesticOpposition != null || war.Campaign is not (null or { Operation: "Air and naval", LandingBattle: null }) ||
            war.Surrender != null || WarStrategyCalendar.Paused(war) || WarStrategyCalendar.Secured(war) ||
            war.Chronicle is not { FirstContact: not null } history || ConflictEvolution.Approved(history) ||
            CeasefireNegotiations.Between(war, war.SideA, war.SideB) ||
            history.Strategy?.Members.Any(m => m.Country == attacker && m.Left == null &&
                m.Exhaustion < 70 && m.Support >= 25) != true) return war;
        var defender = attacker == war.SideA ? war.SideB : war.SideA;
        var force = state.Defense.FirstOrDefault(d => d.CountryId == attacker);
        if (force?.Composition == null || force.Governance?.CanAuthorize == false ||
            force.Governance?.CanContinue == false || force.ApprovedMonthlyBudget is not > 0) return war;
        var stalled = war.Battles.FirstOrDefault(b => b.Administrator == defender && b.LocalParties == null &&
            WarEffort.Regrouping(b) && b.Line is { LimitedTheatre: false } line &&
            date.DayNumber - line.On.DayNumber >= 21 && DeploymentLogistics.CanDeploy(force, b.RegionId, date) &&
            !(force.Composition.Formations ?? []).Any(g => g.Branch == MilitaryBranch.Land &&
                (g.Mission?.Lift?.LandingBattle ?? g.Mission?.BattleId) == b.Id &&
                (DeploymentLogistics.PresentAt(g, b.Id, b.RegionId) || DeploymentLogistics.Approaching(g.Movement, b.RegionId) ||
                    g.Mission?.Lift is { Returning: false, Arrived: false })) &&
            !Reachable(force, b.RegionId, day));
        if (stalled == null) return war;

        var goal = WarStrategyCalendar.Target(war, attacker);
        var target = ScenarioIndex.For(scenario).Countries[defender].Regions.Select(r => r.Id)
            .Where(r => !day.Blocked(r) && !day.Contested.Contains(r) &&
                day.Controllers.GetValueOrDefault(r, defender) == defender &&
                land[r].Any(n => owners[n] == attacker && !day.Blocked(n) && !day.Contested.Contains(n) &&
                    !day.Severed(attacker).Contains(n) && day.Controllers.GetValueOrDefault(n, attacker) == attacker) &&
                !war.Battles.Any(b => b.RegionId == r) && !state.Disputes.Any(d => d.PeaceOn == null &&
                    d.Battles.Any(b => b.RegionId == r && b.ClosedOn == null)))
            .OrderByDescending(r => r == goal)
            .ThenBy(r => routes.Distance(r, goal != null && owners.ContainsKey(goal) ? goal : stalled.RegionId))
            .ThenBy(r => r, StringComparer.Ordinal)
            .FirstOrDefault(r => Reachable(force, r, day) && LandAccess(attacker, r, day, []).Routes > 0);
        if (target == null || !CampaignPolicy.Allowed(war, attacker, target, date, force, replacing: true)) return war;
        var key = $"{war.ActiveWarId ?? war.Id}-redirect-{target}";
        var old = stalled with { ClosedOn = date, Suspended = false, PauseReason = null, Outcome = "Deployment redirected" };
        var next = new BattleState(key, target, defender, date, 0, 0, 0, 0, [0], Dynamic: true);
        events.Add(new(key + "/opening", "front_redirected", date, attacker, target,
            "Deployment redirected", "A supply route and a marching route are available.", null, PartnerCountryId: defender));
        return war with { Battles = war.Battles.Replace(stalled, old).Add(next), Campaign = null, AllQuietSince = null };
    }

    internal DisputeState IslandRelief(DisputeState war, SecurityState state, MovementDay day,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (war.Initiator == null || war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null ||
            war.Surrender != null || WarStrategyCalendar.Paused(war) ||
            war.Chronicle is not { Strategy.Accepted: false } history || ConflictEvolution.Approved(history)) return war;
        foreach (var o in state.Occupations ?? [])
        {
            if (o.DisputeId != war.Id || o.WarId != (war.ActiveWarId ?? war.Id) || !war.Opposes(o.Controller, o.Sovereign) ||
                o.WithdrawalOn != null || o.CessionOn != null || day.Date.DayNumber - o.Since.DayNumber < 7 ||
                !PopulationScope.Separate(o.Sovereign, o.RegionId) || land.Contains(o.RegionId) ||
                CeasefireNegotiations.Between(war, o.Sovereign, o.Controller) ||
                day.Contested.Contains(o.RegionId) || day.Blocked(o.RegionId) ||
                !Regrouped(war.Battles.Where(b => b.PreviousBattleId == o.BattleId),
                    day.Date, history.Strategy.Members.FirstOrDefault(m => m.Country == o.Sovereign)?.Exhaustion ?? 0) ||
                state.Disputes.Any(d => d.PeaceOn == null && d.Battles.Any(b => b.RegionId == o.RegionId && b.ClosedOn == null)))
                continue;
            var country = o.Sovereign;
            if (!history.Strategy.Members.Any(m => m.Country == country && m.Left == null &&
                m.Support >= 45 && m.Exhaustion < 55 && (o.ControlLoss > .1 || m.Primary.Progress < 80 || o.Resistance >= .2)) ||
                state.Defense.FirstOrDefault(d => d.CountryId == country) is not { ApprovedMonthlyBudget: > 0 } force ||
                force.Governance?.CanAuthorize == false || OverseasCalendar.Fleet(force, day.Date) <= 0 ||
                !DeploymentLogistics.CanDeploy(force, o.RegionId, day.Date) ||
                !(scenario.CivilTransport?.Terminals ?? []).Any(t => t.Mode == "port" && owners.GetValueOrDefault(t.RegionId) == country &&
                    t.RegionId != o.RegionId && !PopulationScope.Separate(country, t.RegionId) &&
                    day.Controllers.GetValueOrDefault(t.RegionId, country) == country && !day.Contested.Contains(t.RegionId) &&
                    !day.Severed(country).Contains(t.RegionId) && !day.Blocked(t.RegionId) && day.Available(t) > 0)) continue;

            var key = o.BattleId + "/relief";
            if (war.Battles.Any(b => b.Id == key)) key += $"/{day.Date:yyyyMMdd}";
            var local = war.Battles.First(b => b.Id == o.BattleId).LocalParties;
            var counter = new BattleState(key, o.RegionId, o.Controller, day.Date, 0, 0, 0, 0,
                [0], PreviousBattleId: o.BattleId, Dynamic: true, LocalParties: local);
            events.Add(new(key + "/opening", "expedition", day.Date, country, o.RegionId,
                "Island relief authorized", war.Name, null, PartnerCountryId: o.Controller));
            return war with { Battles = war.Battles.Add(counter), AllQuietSince = null };
        }
        return war;
    }

    internal static bool NeedsApproach(DisputeState war, DateOnly date) =>
        war is
        {
            Initiator: not null, WarSince: not null, PeaceOn: null, DomesticOpposition: null,
            Campaign: null, Chronicle.FrontDays: 0, Battles: [
                {
                    Suspended: true, ActiveDays: 0,
                    ClosedOn: null, CeasefireUntil: null, LocalParties: null
                }]
        } &&
        (war.WarSince == date.AddDays(-2) || date.Day == 1 || date.DayNumber - war.WarSince.Value.DayNumber == 7) &&
        !WarStrategyCalendar.Paused(war);

    // Search backwards from the political objective, never through neutral land.
    // Only the entry region becomes a front. Every later step requires occupation.
    internal DisputeState Approach(DisputeState war, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, MovementDay day)
    {
        var attacker = war.Initiator!;
        var defender = attacker == war.SideA ? war.SideB : war.SideA;
        var original = war.Battles[0];
        var goal = original.RegionId;
        if (original.Administrator != defender || WarStrategyCalendar.Target(war, attacker) != goal ||
            day.Contested.Contains(goal) || day.Blocked(goal) || day.Controllers.GetValueOrDefault(goal, owners[goal]) != defender ||
            EnRoute(war, state.Defense.FirstOrDefault(f => f.CountryId == attacker)) ||
            LandAccess(attacker, goal, day, []).Routes > 0) return war;

        var seen = new HashSet<string> { goal };
        var queue = new Queue<string>();
        queue.Enqueue(goal);
        while (queue.TryDequeue(out var here))
        {
            foreach (var next in land[here].Order(StringComparer.Ordinal))
            {
                if (!seen.Add(next) || owners.GetValueOrDefault(next) != defender || day.Blocked(next) ||
                    day.Contested.Contains(next) || day.Controllers.GetValueOrDefault(next, defender) != defender ||
                    state.Disputes.Any(d => d.PeaceOn == null && d.Battles.Any(b => b.RegionId == next && b.ClosedOn == null))) continue;
                queue.Enqueue(next);
                if (!land[next].Any(n => day.Controllers.GetValueOrDefault(n, owners[n]) == attacker &&
                    !day.Blocked(n) && !day.Contested.Contains(n) && !day.Severed(attacker).Contains(n)) ||
                    LandAccess(attacker, next, day, []).Routes == 0) continue;
                var id = $"{war.ActiveWarId ?? war.Id}-approach-{next}";
                var front = new BattleState(id, next, defender, date, 0, 0, 0, 0, [0], Dynamic: true);
                events.Add(new(id + "/opening", "front_redirected", date, attacker, next,
                    "Advance through the border region", war.Name, null, PartnerCountryId: defender));
                return war with { Battles = [front], AllQuietSince = null };
            }
        }
        return war;
    }
}
