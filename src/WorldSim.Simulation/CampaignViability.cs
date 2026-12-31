using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Evidence available to the cabinets before today's orders. Only a physical
// advance, contact or a secured objective can interrupt the inactivity clock.
internal sealed class CampaignViability(Scenario scenario)
{
    private readonly Dictionary<string, string> owners = scenario.Countries.SelectMany(c =>
        c.Regions.Select(r => (r.Id, Owner: c.Id))).ToDictionary(x => x.Id, x => x.Owner);
    private readonly HashSet<string> coast = (scenario.Security?.FormationNetwork?.LandingRegions() ?? []).ToHashSet();
    private readonly ILookup<string, CivilTerminal> terminals = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode is "airport" or "port").ToLookup(t => t.RegionId);

    internal static bool GroundClosed(DisputeState w, string id) =>
        DeploymentAuthorization.Restricted(w, id) || DeploymentAuthorization.DefenceOnly(w, id) || w.Initiator == id &&
        w.Chronicle?.Operation?.Posture is "Air" or "Naval" or "Support" or "Embargo" or "Defence" or "Withdraw";

    internal static bool Advances(ArmyFormation g, DateOnly on) =>
        g.Mission?.Lift is { Returning: false } lift ? lift.AdvancedOn == on :
        g.Mission?.Lift == null && g.Movement is { WaitingDays: 0, Purpose: MarchPurpose.Deployment } move &&
        (move.LegIndex > 0 || move.LegProgress > 0 || move.DistanceKm > 0) && move.StartedOn < on;

    internal static bool Stuck(OverseasLift lift, DateOnly date) =>
        !lift.Arrived && !lift.Returning && (lift.AdvancedOn ?? lift.OrderedOn) is { } last &&
        date.DayNumber - last.DayNumber >= (lift.Loaded == 0 ? 14 : 28);

    internal static bool Expired(CampaignReview op, DateOnly date) =>
        op.StandDown is { } since && date.DayNumber - since.DayNumber >= 7 && op.LastProgress < since;

    internal static int Patience(int baseline, double backing, double competition, double zeal,
        double readiness, double cost, double draw) =>
        (int)Math.Clamp(Math.Round(baseline * (.65 + backing / 160 + zeal / 250 - competition / 400 +
            readiness / 500 - cost / 250 + (draw - .5) * .75)), 14, 180);

    private static string Enemy(DisputeState war) => war.Initiator == war.SideA ? war.SideB : war.SideA;

    internal ImmutableArray<DisputeState> Advance(ImmutableArray<DisputeState> disputes, SecurityState state,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var active = disputes.Where(w => w.Initiator != null && w.WarSince < date && w.PeaceOn == null &&
            w.Surrender == null && w.DomesticOpposition == null && w.SideA != w.SideB && w.Chronicle != null &&
            forces.ContainsKey(w.Initiator) && forces.ContainsKey(Enemy(w))).ToArray();
        if (active.Length == 0) return disputes;
        var controllers = ArmyFormations.Controllers(state);
        var peers = Compacts(active, state, forces, countries, date, controllers);
        var cases = active.ToDictionary(w => w.Id);
        var yesterday = date.AddDays(-1);
        var result = disputes.ToBuilder();
        foreach (var (index, war) in disputes.Index())
        {
            if (!cases.ContainsKey(war.Id)) continue;
            var actor = war.Initiator!;
            var enemy = Enemy(war);
            var force = forces[actor];
            var history = war.Chronicle!;
            var old = history.Operation;
            if (old?.On == date) continue;
            var council = history.Strategy;
            var member = council?.Members.FirstOrDefault(m => m.Country == actor);
            var target = member?.Primary.Region;
            var cabinet = countries[actor];
            var command = peers.GetValueOrDefault(war.Id);
            var duty = command?.Members.FirstOrDefault(m => m.Country == actor);
            var counterpart = command?.Members.Where(m => m.Country != actor)
                .OrderByDescending(m => m.Hub != null).ThenByDescending(m => m.Country == command.Leader)
                .ThenBy(m => m.Hub != null && target != null && owners.ContainsKey(target) ?
                    distances!.Distance(m.Hub, target) : double.MaxValue).FirstOrDefault();
            var peer = counterpart?.Country;
            var rival = target != null && command?.Members.Any(m => m.Country != actor && m.Claim == target) == true;
            var role = duty?.Role;
            var hub = counterpart?.Hub;
            var ground = force.Deployment?.Theatres.FirstOrDefault(t => t.War == ForcePlanning.Key(war));
            var since = war.WarSince!.Value;
            var contact = history.LastContact == yesterday;
            var invaded = war.Battles.Any(b => b.ClosedOn == null && b.Administrator == actor && b.ActiveDays > 0) ||
                state.Occupations?.Any(o => o.Sovereign == actor && o.Controller == enemy) == true;
            var protectedWar = invaded || member?.Primary.Goal == "National survival" ||
                council?.Character.HasFlag(WarCharacter.Existential) == true || WarEffort.InheritedFront(war);
            bool Here(ArmyFormation g) => g.Personnel > 0 && g.Branch == MilitaryBranch.Land &&
                g.Mission is { } m && m.Lift?.Returning != true && (war.Campaign?.Owns(m.BattleId) == true ||
                war.Battles.Any(b => b.ClosedOn == null && b.Id == (m.Lift?.LandingBattle ?? m.BattleId)));
            bool Moving(string id) => forces.GetValueOrDefault(id)?.Composition?.Formations?.Any(g =>
                Here(g) && Advances(g, yesterday)) == true;
            var moving = Moving(actor) || war.Members().Any(m => m.Ally == actor && Moving(m.CountryId));
            var held = target != null && controllers.GetValueOrDefault(target, owners.GetValueOrDefault(target, "")) == actor;
            var posted = (force.Composition?.Formations ?? []).Any(g => Here(g) && g.Movement == null &&
                (g.Mission?.Lift == null || g.Mission.Lift.Arrived) &&
                owners.GetValueOrDefault(OverseasCalendar.DefendedRegion(g) ?? "") == enemy);
            var progress = contact || moving || held || posted;
            var last = progress ? yesterday : old?.LastProgress ?? history.LastContact ?? since;
            if (history.LastContact > last) last = history.LastContact.Value;
            var idle = Math.Max(0, yesterday.DayNumber - last.DayNumber);
            var order = ground?.Order;
            var waiting = ground?.Waiting > 0 || order?.BlockedDays > 0;
            var route = ground?.Travelling > 0 || ground?.Front > 0 || war.Campaign is { Operation: "Transit" or "Amphibious" } ||
                war.Battles.Any(b => b.ClosedOn == null && b.Line != null && b.ActiveDays > 0);
            var obstacle = progress || idle < 7 ? null : ground?.Constraint ?? ground?.Interruption ??
                (waiting ? "Transport queue" : route ? "No movement" : "No accessible receiving hub");
            var cost = Math.Clamp((force.MobilizedPersonnel * 100d / Math.Max(1, force.ActivePersonnel ?? 0)) +
                50 * (1 - (force.Stores?.Availability ?? 1)) + (member?.Exhaustion ?? 0), 0, 100);
            double Draw(string key) => RandomEventCalendar.Sample(scenario.EventSeed, since, war.ActiveWarId ?? war.Id, key);
            var baseline = route ? 85 : waiting ? 55 : 29;
            var patience = Patience(baseline, member?.Support ?? cabinet.GovernmentSupport,
                cabinet.Politics?.Power?.Competition ?? 50, (member?.Radicalization ?? 0) +
                (council?.Character.HasFlag(WarCharacter.Ideological) == true ? 30 : 0), force.Readiness, cost, Draw("patience"));
            var posture = old?.Posture ?? "Mobilize";
            var talks = old?.Talks;
            var stop = old?.StandDown;
            var replans = old?.Replans ?? 0;
            var reconsider = !protectedWar && history.FirstContact == null && !progress && !WarStrategyCalendar.Paused(war);
            if (!reconsider)
            {
                talks = council?.Accepted == true && history.FirstContact == null && !progress
                    ? old?.Talks ?? council.AcceptedOn : null;
                stop = null;
                // A counterattack changes domestic priorities in ForcePlanning.
                // Do not cancel every deployed force on the foreign front overnight.
                posture = talks != null ? "Withdraw" : invaded && history.FirstContact == null && !progress ? "Defence" : "Mobilize";
            }
            else
            {
                if (idle >= 14 && idle % 14 == 0 && stop == null) replans++;
                if (idle >= patience && talks == null)
                {
                    talks = date;
                    posture = Alternative(force, role, war, enemy, date);
                }
                if (talks != null && stop == null)
                {
                    var days = date.DayNumber - talks.Value.DayNumber;
                    var grace = 18 + (int)(Draw("withdrawal") * 48) + (peer == null ? 0 : 20 - (command?.Friction ?? 0) / 6);
                    if (days >= grace || days >= 14 && (member?.Support < 20 || force.Governance?.CanContinue == false))
                    {
                        stop = date;
                        posture = "Withdraw";
                    }
                }
            }
            var phase = contact ? "Combat" : council?.FrozenSince != null ? "Frozen" : stop != null ? "Withdrawal" :
                talks != null || council?.Accepted == true ? "Talks" : moving ? "Transit" :
                history.FirstContact != null && history.QuietDays >= 30 ? "Stalemate" :
                obstacle != null ? "Blocked" : posted ? "Deployed" : "Mobilization";
            var aid = state.WarRelations?.Missions.Any(m => m.Donor == actor && m.Recipient == peer && m.Delivered) == true;
            var embargo = state.Measures?.Any(m => m.Restriction.Issuer == actor && m.Restriction.Target == enemy &&
                m.Restriction.EndsOn > date) == true;
            var op = new CampaignReview(date, last, idle, phase, posture, obstacle, talks, stop, peer, role, hub, rival, replans,
                (old?.CoordinationDays ?? 0) + (peer != null ? 1 : 0), (old?.SupportDays ?? 0) + (aid ? 1 : 0),
                (old?.AirDays ?? 0) + (posture == "Air" ? 1 : 0), (old?.NavalDays ?? 0) + (posture == "Naval" ? 1 : 0),
                (old?.EconomicDays ?? 0) + (embargo ? 1 : 0), (old?.TransitDays ?? 0) + (moving ? 1 : 0))
            { Command = command };
            op = op with
            {
                Stage = CampaignCommand.Stage(op, member, invaded),
                Activity = old?.Activity ?? [],
                Milestones = old?.Milestones ?? [],
                DeliveredKits = old?.DeliveredKits ?? 0,
                Volunteers = old?.Volunteers ?? 0,
                AidUsd = old?.AidUsd ?? 0
            };
            if (peer != old?.Partner || posture != (old?.Posture ?? "Mobilize"))
                events.Add(new($"{date:yyyyMMdd}/operation/{war.Id}", "operation_review", date, actor, target,
                    "Campaign review", posture, null, PartnerCountryId: peer ?? enemy));
            result[index] = war with { Chronicle = history with { Operation = op } };
        }
        return result.ToImmutable();
    }

    private string Alternative(DefenseState force, string? role, DisputeState war, string enemy, DateOnly date)
    {
        if (force.Governance?.CanContinue == false) return "Defence";
        if (role is "Supply" or "Intelligence" or "Transit" or "Finance") return "Support";
        if (OverseasCalendar.Fleet(force, date) > 0 && (war.Campaign?.MaritimeDays > 0 ||
            scenario.Countries.First(c => c.Id == enemy).Regions.Any(r => coast.Contains(r.Id)))) return "Naval";
        if (force.Composition?.Services.Any(s => s.Plan.Aircraft > 0) == true &&
            StrikeOperations.Stock(force, date).Sorties > 0) return "Air";
        return force.ActivePersonnel > 0 ? "Embargo" : "Defence";
    }

    private readonly FormationRoutes? distances = scenario.Security?.FormationNetwork is { } grid ? new(scenario, grid) : null;

    private string? Hub(string host, string? target, Dictionary<string, string> controllers, SecurityState state)
    {
        if (target == null || !owners.ContainsKey(target) || distances == null) return null;
        return scenario.Countries.First(c => c.Id == host).Regions.Where(r => controllers.GetValueOrDefault(r.Id, host) == host &&
            terminals[r.Id].Any(t => !t.Caspian && t.MonthlyCapacity.Passengers > 0) &&
            state.BufferRegions?.Contains(r.Id) != true)
            .MinBy(r => distances.Distance(r.Id, target))?.Id;
    }

    internal static IEnumerable<string> Partners(DisputeState w, string actor)
    {
        if (w.Initiator != actor || w.PeaceOn != null || w.Chronicle?.Operation is not { StandDown: null } op) yield break;
        if (op.Command != null)
        {
            foreach (var m in op.Command.Members)
                if (m.Country != actor) yield return m.Country;
        }
        else if (op.Partner != null) yield return op.Partner;
    }

    // Independent wars never turn into a single treaty war. Each delegation
    // must accept every other member, including those joining later.
    private Dictionary<string, JointCommand> Compacts(DisputeState[] wars, SecurityState state,
        Dictionary<string, DefenseState> forces, Dictionary<string, CountryState> countries, DateOnly date,
        Dictionary<string, string> controllers)
    {
        var result = new Dictionary<string, JointCommand>();
        if (wars.Length < 2) return result;
        var review = date.Day is 1 or 15;
        var relations = review ? BilateralDiplomacy.IndexDisputes(state.Disputes, new HashSet<string>()) : null;
        IReadOnlySet<string>? opposed = null;
        var pacts = review ? (state.DefensePacts ?? []).Where(p => p.DissolvedOn == null && p.Since <= date)
            .SelectMany(p => p.Members.Select(id => (id, p))).ToLookup(x => x.id, x => x.p) : null;
        double Staff(DisputeState w)
        {
            var f = forces[w.Initiator!];
            return Math.Sqrt(f.ActivePersonnel ?? 0) * (.25 + f.Readiness / 100) *
                (.6 + (f.Sustainment?.Officers ?? .5) * .25 + countries[f.CountryId].GovernmentSupport / 500);
        }
        foreach (var group in wars.Where(w => w.WarSince <= date.AddDays(-14) && w.Chronicle?.Operation?.StandDown == null &&
            !WarStrategyCalendar.Paused(w) && !DeploymentAuthorization.Restricted(w, w.Initiator!) &&
            forces[w.Initiator!].Governance?.CanAuthorize != false &&
            countries[w.Initiator!].GovernmentSupport >= 30).GroupBy(Enemy))
        {
            if (group.Count() < 2) continue;
            // Between reviews only a mutual, existing command can be renewed.
            // Keep each war's own delegation even if the same state leads several.
            var remaining = group.Where(w => review || w.Chronicle?.Operation is { Command: not null } or { Partner: not null })
                .OrderByDescending(Staff).ThenBy(w => w.Initiator, StringComparer.Ordinal).ToList();
            if (remaining.Count < 2) continue;
            var delegates = remaining.ToDictionary(w => w.Id, w => Partners(w, w.Initiator!).ToHashSet());
            double Score(DisputeState left, DisputeState right)
            {
                var a = left.Initiator!;
                var b = right.Initiator!;
                var prev = delegates[left.Id].Contains(b) && delegates[right.Id].Contains(a);
                if (a == b || !review && !prev) return -1;
                var key = BilateralDiplomacy.Key(a, b);
                if ((opposed ??= WarCoalition.HostilePairs(state)).Contains(key)) return -1;
                if (!review) return 50;
                var opening = BilateralDiplomacy.Opening(scenario.Security, a, b);
                var ties = BilateralDiplomacy.Score(a, b, opening, relations!.GetValueOrDefault(key), state.DiplomaticRelations, key);
                var trust = Math.Min(ties.FromFirst, ties.FromSecond);
                if (trust < 0) return -1;
                var pact = pacts![a].Any(p => p.Members.Contains(b));
                var conflict = WarStrategyCalendar.Target(left, a) is { } goal && goal == WarStrategyCalendar.Target(right, b);
                return trust + (pact ? 35 : 0) + (prev ? 8 : 0) - (conflict ? 24 : 0) -
                    .15 * Math.Max(left.Chronicle?.Operation?.IdleDays ?? 0, right.Chronicle?.Operation?.IdleDays ?? 0);
            }
            while (remaining.Count > 1)
            {
                var leader = remaining[0];
                remaining.RemoveAt(0);
                var bloc = new List<DisputeState> { leader };
                var tension = 0d;
                foreach (var candidate in remaining.OrderByDescending(w => Score(leader, w)).ToArray())
                {
                    var minimum = bloc.Min(w => Score(w, candidate));
                    if (minimum < 22) continue;
                    tension = Math.Max(tension, Math.Max(0, 60 - minimum));
                    bloc.Add(candidate);
                    remaining.Remove(candidate);
                }
                if (bloc.Count < 2) continue;
                var aim = WarStrategyCalendar.Target(leader, leader.Initiator!) ?? leader.Campaign?.Destination;
                var claims = new HashSet<string>();
                var members = ImmutableArray.CreateBuilder<JointMember>();
                foreach (var w in bloc)
                {
                    var id = w.Initiator!;
                    var f = forces[id];
                    var claim = WarStrategyCalendar.Target(w, id);
                    var priority = claim == null || claims.Add(claim);
                    if (!priority) tension += 8;
                    var role = w == leader ? "Lead" : !priority ? "Supply" :
                        OverseasCalendar.Fleet(f, date) > 0 && OverseasCalendar.CanLift(scenario, id) ? "Transit" :
                        f.Sustainment?.ReserveKits > 100 ? "Supply" :
                        countries[id].BudgetBalance > 0 ? "Finance" : "Intelligence";
                    members.Add(new(id, role, Hub(id, aim ?? claim, controllers, state), claim, priority));
                }
                var command = new JointCommand(leader.Initiator!, members.ToImmutable(), (int)Math.Min(100, tension));
                foreach (var w in bloc) result[w.Id] = command;
            }
        }
        return result;
    }
}
