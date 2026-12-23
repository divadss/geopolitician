using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SecuritySimulation
{
    private readonly RegionalOperations regionalOperations = new(scenario);
    private readonly (string Left, string Right, string From, string To)[] borders = LandBorders(scenario);
    private static (string, string, string, string)[] LandBorders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing && !l.FleetOnly &&
            owners.ContainsKey(l.From) && owners.ContainsKey(l.To) && owners[l.From] != owners[l.To])
            .SelectMany(l => new[] { (owners[l.From], owners[l.To], l.From, l.To), (owners[l.To], owners[l.From], l.To, l.From) })
            .OrderBy(x => x.Item3, StringComparer.Ordinal).ThenBy(x => x.Item4, StringComparer.Ordinal).ToArray();
    }

    // A linked local dispute shares the episode and ledger, never the principals' territorial claims.
    private ImmutableArray<DisputeState> RegionalConflicts(ImmutableArray<DisputeState> disputes,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, SecurityState state, CivilTransportState? civil)
    {
        if (date.Day != 1 || scenario.Id != "world-2000") return disputes;
        MovementDay? rear = null;
        var used = disputes.Where(d => d.WarSince != null && d.PeaceOn == null)
            .SelectMany(d => d.Battles).Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
        var result = disputes.ToBuilder();
        foreach (var (index, war) in disputes.Index())
        {
            if (war.PeaceOn != null || war.Surrender != null || WarStrategyCalendar.Secured(war) ||
                war.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil != null) || WarStrategyCalendar.Paused(war) || war.DomesticOpposition != null || war.WarSince == null ||
                war.Chronicle is not { Days: >= 3 } || war.Chronicle.QuietDays >= 30 && !Review(war) || !war.Members().Any() && WarEffort.Level(war) < .6 ||
                OverseasCalendar.IsMaritime(war) || ConflictEvolution.Approved(war.Chronicle)) continue;
            var members = war.Members().ToDictionary(p => p.CountryId, p => p.Ally);
            members[war.SideA] = war.SideA;
            members[war.SideB] = war.SideB;
            var planned = _disputes[war.Id].Fronts.Select(f => f.RegionId).ToHashSet(StringComparer.Ordinal);
            var effort = WarEffort.Pressure(war);
            var prior = war.Battles.Where(b => b.LocalParties != null)
                .Select(b => BilateralDiplomacy.Key(b.LocalParties!.SideA, b.LocalParties.SideB)).ToHashSet();
            var episode = war.ActiveWarId ?? war.Id;
            var additions = war.Battles.ToBuilder();
            foreach (var pair in disputes)
            {
                if (pair.Id == war.Id || pair.DomesticOpposition != null || pair.WarSince != null ||
                    !members.TryGetValue(pair.SideA, out var a) || !members.TryGetValue(pair.SideB, out var b) || a == b ||
                    prior.Contains(BilateralDiplomacy.Key(pair.SideA, pair.SideB))) continue;
                var source = _disputes[pair.Id];
                if (!source.Modeled || OverseasCalendar.IsMaritime(pair) || source.Fronts.IsEmpty || !Authorized(pair.SideA) || !Authorized(pair.SideB)) continue;
                var region = source.Fronts[0].RegionId;
                if (used.Contains(region) || planned.Contains(region) || war.Battles.Any(b => b.RegionId == region) || (state.BufferRegions ?? []).Contains(region)) continue;
                var tension = Math.Max(0, -Math.Min(pair.AttitudeA, pair.AttitudeB));
                var chance = Math.Clamp(.06 + tension / 250 + (pair.Politics?.Pressure ?? 0) / 300, .06, .6);
                if (RandomEventCalendar.Sample(scenario.EventSeed, date, "coalition-region", episode + "/" + pair.Id) >= chance) continue;
                var local = a == war.SideA ? new RegionalParties(pair.SideA, pair.SideB) : new(pair.SideB, pair.SideA);
                used.Add(region);
                var id = episode + "-region-" + region;
                additions.Add(new(id, region, _administrators[region], date, 0, 0, 0, 0, [0],
                    MandatedIntensity: BattleIntensity.Low, LocalParties: local));
                events.Add(new(id + "/opening", "crisis_spreads", date, local.SideA, region,
                    "Regional conflict joins the war", war.Name, null, PartnerCountryId: local.SideB));
            }
            // Every belligerent reviews its own crossings. A defensive mandate
            // can authorize a counterstroke but grants no territorial claim.
            var review = ImmutableArray.CreateBuilder<DeploymentBlock>();
            var candidates = borders.Where(x => members.TryGetValue(x.Left, out var a) &&
                members.TryGetValue(x.Right, out var b) && a != b).GroupBy(x => x.Left);
            if (_field != null && war.Initiator != null && (effort >= .6 || war.Campaign?.Theatre != null))
                foreach (var direction in candidates)
                {
                    var actor = direction.Key;
                    var side = members[actor];
                    var counter = side != war.Initiator;
                    var policy = war.Chronicle.Strategy?.Members.FirstOrDefault(m => m.Country == actor);
                    var targets = direction.DistinctBy(x => x.To).OrderByDescending(x =>
                        x.To == WarStrategyCalendar.Target(war, actor))
                        .ThenBy(x => x.To, StringComparer.Ordinal).ToArray();
                    var active = additions.Where(b => b.ClosedOn == null &&
                        (side == war.SideA ? b.LocalParties?.SideA ?? war.SideA : b.LocalParties?.SideB ?? war.SideB) == actor).ToArray();
                    if (!CanFight(actor) || policy is { Left: not null } or { Exhaustion: >= 65 } or { Support: < 25 } ||
                        counter && (effort < .6 || war.Chronicle.Days < 35 || !Authorized(actor) &&
                            !active.Any(b => b.Administrator == actor && b.ActiveDays >= 14 && countries[actor].GovernmentSupport >= 30)) ||
                        forces[actor].ApprovedMonthlyBudget is not > 0)
                    {
                        review.Add(new(actor, "Mandate or support"));
                        continue;
                    }
                    var force = forces[actor];
                    var free = (force.Composition?.Formations ?? []).Where(g => g.Branch == MilitaryBranch.Land &&
                        g.Mission == null && g.Movement == null && !(g.RestUntil > date)).Sum(g => g.Personnel);
                    var slots = CampaignModel.FrontLimit(Math.Min(force.ActivePersonnel ?? 0, free +
                        active.Sum(b => b.Line?.Side(side == war.SideA ? ConflictSide.A : ConflictSide.B).Committed ?? 0)),
                        effort, targets.Length + active.Length, policy?.OfficerShortage ?? 0) - active.Length;
                    var redirect = Review(war) && !counter;
                    var established = active.Length == 0 || active.Any(b => b.ActiveDays >= 21 &&
                        b.Line is { LimitedTheatre: false } line &&
                        line.Side(side == war.SideA ? ConflictSide.A : ConflictSide.B) is { Delivery: >= .4, Isolation: 0 });
                    if (free < 3000 || slots <= 0 || !established && !redirect)
                    {
                        review.Add(new(actor, free < 3000 ? "No ready reserve" : slots <= 0 ? "Command capacity" : "Establish supply"));
                        continue;
                    }
                    rear ??= new MovementDay(scenario, state with { Disputes = disputes }, countries,
                        date, civil, _transport?.RegionalLosses(state));
                    foreach (var (_, host, _, region) in targets)
                    {
                        if (slots <= 0 || free < 3000) break;
                        if (used.Contains(region) || (state.BufferRegions ?? []).Contains(region) ||
                            rear.Controllers.GetValueOrDefault(region, host) != host || !CanFight(host) ||
                            disputes.Any(d => d.Id != war.Id && d.Opposes(actor, host))) continue;
                        var history = war.Battles.Where(b => b.RegionId == region).ToArray();
                        void Reject(string reason) => review.Add(new(actor + "/" + region, reason));
                        if (!FieldOperations.Regrouped(history, date, policy?.Exhaustion ?? 0))
                        { Reject("Regrouping"); continue; }
                        var independent = actor != war.SideA && actor != war.SideB;
                        var establishedBorder = active.Any(b => b.Administrator == host && b.ActiveDays >= 21);
                        var localDefense = counter && active.Any(b => b.Administrator == actor && b.ActiveDays >= 14);
                        var readiness = Math.Clamp(free / 45000d, 0, 1) * Math.Clamp(force.Readiness / 75d, 0, 1);
                        var initiative = effort >= .6 && members.Count > 2
                            ? readiness * (localDefense ? .42 : establishedBorder ? .25 : !counter ? .18 : 0) : 0;
                        var chance = Math.Clamp(.04 + countries[actor].GovernmentSupport / 500 +
                            war.Chronicle.Days / 600d + (redirect ? .23 : 0), .06, redirect ? .62 : .38) *
                            (counter ? .55 : 1) * (independent ? .8 : 1) / Math.Sqrt(targets.Length);
                        chance = Math.Min(.85, chance + initiative / Math.Sqrt(targets.Length));
                        if (RandomEventCalendar.Sample(scenario.EventSeed, date, "border-spillover", episode + "/" + actor + "/" + region) >= chance)
                        { Reject("Operation deferred"); continue; }
                        if (_field.LandAccess(actor, region, rear, []).Routes == 0 || !_field.Reachable(force, region, rear))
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
                        free -= 3000;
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
        bool CanFight(string id) => countries[id].Institutions?.HasState != false &&
            forces.GetValueOrDefault(id) is { ActivePersonnel: > 0 } force && force.Governance?.CanAuthorize != false && force.Governance?.CanContinue != false;
    }
}
