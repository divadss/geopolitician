using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static bool Regrouped(IEnumerable<BattleState> history, DateOnly date, double exhaustion, double readiness = 0)
    {
        var prior = history.ToArray();
        // Only a rested, supported reserve can shorten the initial regrouping.
        // Repeated failures and exhaustion still accumulate.
        var delay = 60 - (int)(30 * Math.Clamp(readiness, 0, 1)) + Math.Min(90, 12 * Math.Max(0, prior.Length - 1)) + (int)(exhaustion * .5);
        return prior.All(b => b.ClosedOn is { } end && date.DayNumber - end.DayNumber >= delay);
    }

    internal static bool ReviewAfterBattle(DisputeState war, DateOnly date) =>
        war is
        {
            Initiator: not null, WarSince: not null, PeaceOn: null, Surrender: null, DomesticOpposition: null,
            Chronicle: { FirstContact: not null, Strategy: { Accepted: false, FrozenSince: null } } history
        } &&
        !ConflictEvolution.Approved(history) && !WarStrategyCalendar.Secured(war) &&
        war.Battles.Any(b => b.LocalParties == null && b.ClosedOn is { } end && date.DayNumber - end.DayNumber >= CampaignPolicy.Consolidation(b, war.Initiator == war.SideA) &&
            b.ActiveDays > 0 && Math.Abs(b.Score) == 100 && b.Line is { LimitedTheatre: false });

    // An occupied region can supply a subsequent advance. A local coalition
    // victory grants no territorial rights, so it only permits a new border review.
    internal DisputeState FollowUp(DisputeState war, SecurityState state, MovementDay day,
        ImmutableArray<WorldEvent>.Builder events, HashSet<string> busy)
    {
        var date = day.Date;
        if (!ReviewAfterBattle(war, date) || WarEffort.Unfinished(war) <= 0) return war;
        var actor = war.Initiator!;
        var enemy = actor == war.SideA ? war.SideB : war.SideA;
        var policy = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, actor, true);
        if (policy == null) return war;
        if (policy.Consent is { Permitted: false } || policy.Support < 35 || policy.Exhaustion >= 60 || policy.Primary.Goal is "Defend territory" or "Protect ally" ||
            state.Defense.FirstOrDefault(d => d.CountryId == actor) is not
            { ActivePersonnel: > 0, ApprovedMonthlyBudget: > 0, Readiness: >= 35 } force ||
            force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false ||
            day.Country(actor)?.Institutions?.HasState == false || force.Stores?.Availability < .4) return war;
        var goal = WarStrategyCalendar.Target(war, actor);
        var open = war.Battles.Count(b => b.ClosedOn == null && WarEffort.Commands(war, b, actor));
        if (war.Battles.Any(b => b.ClosedOn == null && WarEffort.Commands(war, b, actor) &&
            date.DayNumber - b.OpenedOn.DayNumber < CampaignPolicy.ParallelDelay(force, open))) return war;
        var used = war.Battles.Where(b => b.OriginBattle != null).Select(b => b.OriginBattle!).ToHashSet();
        foreach (var source in war.Battles.Where(b => b.LocalParties == null && b.ClosedOn != null && b.ActiveDays > 0 &&
                     Math.Abs(b.Score) == 100 && !used.Contains(b.Id))
            .OrderByDescending(b => (b.Score > 0) == (actor == war.SideA)).ThenByDescending(b => b.ClosedOn)
            .ThenBy(b => b.Id, StringComparer.Ordinal))
        {
            var next = From(source);
            if (!ReferenceEquals(next, war)) return next;
        }
        return war;

        DisputeState From(BattleState latest)
        {
            var elapsed = date.DayNumber - latest.ClosedOn!.Value.DayNumber;
            if (elapsed < CampaignPolicy.Consolidation(latest, actor == war.SideA) || Math.Abs(latest.Score) != 100 || latest.Line is not { LimitedTheatre: false } ||
                open >= CampaignModel.FrontLimit(force.ActivePersonnel.Value, WarEffort.Level(war),
                    1 + land[latest.RegionId].Count(), policy.OfficerShortage)) return war;
            var won = (latest.Score > 0) == (actor == war.SideA);
            var rear = (state.Occupations ?? []).FirstOrDefault(o => o.BattleId == latest.Id && o.DisputeId == war.Id &&
                o.WarId == (war.ActiveWarId ?? war.Id) && o.Controller == actor && o.Sovereign == enemy &&
                o.WithdrawalOn == null && o.CessionOn == null && !o.Disrupted);
            bool Clear(string r) => !busy.Contains(r) && !day.Contested.Contains(r) && !day.Blocked(r);
            bool Held(string r) => Clear(r) && day.Controllers.GetValueOrDefault(r, owners[r]) == actor &&
                !day.Severed(actor).Contains(r) && LandAccess(actor, r, day, []).Routes > 0;
            var pursue = won && rear != null && Held(rear.RegionId) &&
                (goal != null || policy.Primary.Goal is "Regime change" or "Weaken opponent" or "Unification") &&
                latest.Line.Side(actor == war.SideA ? ConflictSide.A : ConflictSide.B) is
                { Isolation: 0, Delivery: >= .4, Ammunition: >= .25 };
            // One advance per victory. A defeated force must regroup before
            // trying another crossing. A repeated assault takes at least two months.
            if (war.Battles.Any(b => b.OriginBattle == null && b.OpenedOn > latest.ClosedOn && WarEffort.Commands(war, b, actor) && b.RegionId == latest.RegionId) ||
                !pursue && (open != 0 || elapsed < (won ? 21 : 42) ||
                    WarEffort.Level(war) < .6 && goal == null || OverseasCalendar.IsMaritime(war))) return war;

            var targets = pursue ? land[rear!.RegionId] :
                scenario.Countries.First(c => c.Id == actor).Regions.SelectMany(r => land[r.Id]).Distinct();
            if (pursue && policy.Primary.Targets != null)
            {
                // A salient can end at a coast. Continue from another supplied foothold.
                targets = targets.Concat((state.Occupations ?? []).Where(o => o.Controller == actor &&
                    o.WarId == (war.ActiveWarId ?? war.Id) && !o.Disrupted && o.WithdrawalOn == null && Held(o.RegionId))
                    .SelectMany(o => land[o.RegionId])).Distinct();
            }
            var focus = goal != null && owners.ContainsKey(goal) ? goal : latest.RegionId;
            foreach (var target in targets.Where(r => owners.ContainsKey(r) && owners[r] != actor && Clear(r))
                .OrderByDescending(r => r == goal).ThenByDescending(r => policy.Primary.Targets?.Contains(r) == true)
                .ThenBy(r => war.Battles.Count(b => b.RegionId == r))
                .ThenBy(r => routes.Distance(r, focus)).ThenBy(r => r, StringComparer.Ordinal))
            {
                var host = owners[target];
                if (day.Controllers.GetValueOrDefault(target, host) != host || !war.Opposes(actor, host) ||
                    CeasefireNegotiations.Between(war, actor, host) ||
                    (pursue || goal != null) && host != enemy || day.Country(host)?.Institutions?.HasState == false ||
                    state.Defense.FirstOrDefault(f => f.CountryId == host) is not { ActivePersonnel: > 0 } defender ||
                    defender.Governance?.CanContinue == false || state.Disputes.Any(d => d.Id != war.Id && d.Opposes(actor, host))) continue;
                var prior = war.Battles.Where(b => b.RegionId == target).ToArray();
                if (!CampaignPolicy.Allowed(war, actor, target, date, force) || !Regrouped(prior, date, policy.Exhaustion, force.Readiness / 100)) continue;
                if (!pursue && !land[target].Any(n => owners.GetValueOrDefault(n) == actor && Held(n))) continue;
                if (!Reachable(force, target, day) || LandAccess(actor, target, day, []).Routes == 0) continue;
                var id = $"{war.ActiveWarId ?? war.Id}/follow/{target}/{date:yyyyMMdd}";
                RegionalParties? local = host == enemy ? null :
                    actor == war.SideA ? new(actor, host) : new(host, actor);
                var battle = new BattleState(id, target, host, date, 0, 0, 0, 0, [0],
                    PreviousBattleId: prior.LastOrDefault()?.Id, Dynamic: true, LocalParties: local) { OriginBattle = latest.Id };
                busy.Add(target);
                events.Add(new(id + "/opening", "crisis_spreads", date, actor, target,
                    pursue ? "Advance from a secured region" : "Front reopened after regrouping",
                    war.Name, null, PartnerCountryId: host));
                return war with { Battles = war.Battles.Add(battle), AllQuietSince = null };
            }
            return war;
        }
    }
}
