using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal static DisputeState? Pair(Scenario scenario, SecurityState security, string a, string b)
    {
        var key = BilateralDiplomacy.Key(a, b);
        var matches = security.Disputes.Where(d => d.DomesticOpposition == null &&
            (d.SideA == a && d.SideB == b || d.SideB == a && d.SideA == b));
        var modeled = scenario.Security!.Disputes.Where(d => d.Modeled).Select(d => d.Id).ToHashSet();
        return BilateralDiplomacy.IndexDisputes(matches, modeled).GetValueOrDefault(key);
    }

    private WorldState OpinionThresholds(WorldState before, WorldState after)
    {
        if (!_scenario.GlobalCalibration || before.Security is not { } old || after.Security is not { } now)
            return after;
        for (var i = 0; i < now.Disputes.Length; i++)
        {
            var d = now.Disputes[i];
            if (d.DomesticOpposition != null || d.SideA == d.SideB || d.WarSince != null && d.PeaceOn == null ||
                d.AttitudeA > -100 && d.AttitudeB > -100) continue;
            var prior = i < old.Disputes.Length && old.Disputes[i].Id == d.Id ? old.Disputes[i] :
                old.Disputes.FirstOrDefault(x => x.Id == d.Id);
            if (prior == null) continue;
            if (prior.AttitudeA > -100 && d.AttitudeA <= -100) after = BeginCrisis(after, d.SideA, d.SideB, null);
            if (prior.AttitudeB > -100 && d.AttitudeB <= -100) after = BeginCrisis(after, d.SideB, d.SideA, null);
        }
        if (now.DiplomaticRelations != null && !ReferenceEquals(now.DiplomaticRelations, old.DiplomaticRelations))
            foreach (var (key, score) in now.DiplomaticRelations)
            {
                if (score.FromFirst > -100 && score.FromSecond > -100) continue;
                var pair = key.Split('+');
                if (pair.Length != 2 || Pair(_scenario, now, pair[0], pair[1]) != null) continue;
                var opening = BilateralDiplomacy.Opening(_scenario.Security, pair[0], pair[1]);
                var prior = BilateralDiplomacy.Score(pair[0], pair[1], opening, null, old.DiplomaticRelations);
                if (prior.FromFirst > -100 && score.FromFirst <= -100) after = BeginCrisis(after, pair[0], pair[1], null);
                if (prior.FromSecond > -100 && score.FromSecond <= -100) after = BeginCrisis(after, pair[1], pair[0], null);
            }
        return ReviewCrises(after);
    }

    internal static WorldState BeginCrisis(WorldState world, string a, string b, string? cause)
    {
        var security = world.Security!;
        if (world.Constitution?.Order is { } order && (order.Status(a)?.Lost == true || order.Status(b)?.Lost == true)) return world;
        var pending = security.OpinionCrises ?? [];
        if (pending.Any(c => c.Country == a && c.Partner == b)) return world;
        var id = FormattableString.Invariant($"opinion-crisis-{a}-{b}-{world.Date:yyyyMMdd}-{world.Revision}");
        return world with
        {
            Security = security with { OpinionCrises = pending.Add(new(a, b, world.Date, id)) },
            Events = world.Events.Add(new(id, "opinion_crisis", world.Date, a, null,
                "Diplomatická krize", $"{a} → {b} · −100", cause, PartnerCountryId: b))
        };
    }

    internal WorldState ReviewCrises(WorldState world)
    {
        if (world.Security?.OpinionCrises is not { Length: > 0 } pending) return world;
        var remaining = ImmutableArray.CreateBuilder<OpinionCrisis>();
        foreach (var crisis in pending.OrderBy(c => c.Since).ThenBy(c => c.EventId, StringComparer.Ordinal))
        {
            var (a, b, since, id) = crisis;
            var state = world.Security!;
            if (state.Preparations?.Any(p => p.Country == a && p.Opponent == b) == true) continue;
            var dispute = Pair(_scenario, state, a, b);
            if (state.Disputes.Any(d => d.Opposes(a, b))) continue;
            var relations = BilateralDiplomacy.Score(a, b, null, dispute, state.DiplomaticRelations);
            if (relations.FromFirst > -100 || world.Constitution?.Order is { } order && (order.Status(a)?.Lost == true || order.Status(b)?.Lost == true) || world.Countries.Count(c => (c.Id == a || c.Id == b) && c.Institutions?.HasState != false) != 2 ||
                world.Constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true)
            {
                world = world with
                {
                    Events = world.Events.Add(new(id + "-closed", "opinion_crisis_closed", world.Date,
                    a, null, "Diplomatická krize skončila", $"{a} → {b}", id, PartnerCountryId: b))
                };
                continue;
            }
            var days = world.Date.DayNumber - since.DayNumber;
            // An older checkpoint may already be past the consultation window.
            if (days >= 5 || days >= 2 && RandomEventCalendar.Sample(_scenario.EventSeed, world.Date,
                "opinion-crisis", a + "/" + b) < 1d / (6 - days))
            {
                var country = world.Countries[_countryIndex[a]];
                var consent = DeploymentAuthorization.Decide(country, _scenario.Countries[_countryIndex[a]].Charter,
                    world.Date, DeploymentMission.Expedition, crisis: true);
                if (consent is { Permitted: false } || CommandLaw.DefensiveOnly(country))
                {
                    world = world with
                    {
                        Events = world.Events.Add(new(id + "-denied", "war_consent_denied", world.Date,
                            a, null, "Deployment authorization denied", consent?.Permitted == false ? consent.Basis.ToString() : "Constitutional defence mandate", id, PartnerCountryId: b))
                    };
                    continue;
                }
                var reason = PreparatoryReadiness.Deterred(state, a, b, world.Date, 1.65) ? "Attack deterred" :
                    SecurityModel?.EscalationObstacle(country, b, relations.FromSecond, dispute, state, world.Date);
                if (reason != null)
                {
                    world = world with
                    {
                        Events = world.Events.Add(new(id + "-closed", "opinion_crisis_closed", world.Date,
                            a, null, "Diplomatic crisis ended without war", reason, id, PartnerCountryId: b))
                    };
                    continue;
                }
                world = Declare(world, a, b, id, consent);
            }
            else if (crisis.Invited == null && _scenario.Id == "world-2000")
            {
                var events = world.Events.ToBuilder();
                var invited = new CoalitionDiplomacy(_scenario, state, world.Constitution, world.Countries.ToDictionary(c => c.Id),
                    state.Defense.ToDictionary(f => f.CountryId), world.Date, events).Invite(a, b);
                if (!invited.IsEmpty)
                {
                    events.Add(new(id + "/invitations", "coalition_consultation", world.Date, a, null,
                        "Joint declaration talks opened", string.Join(", ", invited), id, PartnerCountryId: b));
                    world = world with { Events = events.ToImmutable() };
                }
                remaining.Add(crisis with { Invited = invited });
            }
            else remaining.Add(crisis);
        }
        // Both directions may be pending. A single declaration closes both.
        var open = remaining.Where(c => !world.Security!.Disputes.Any(d => d.Opposes(c.Country, c.Partner))).ToImmutableArray();
        return world with { Security = world.Security! with { OpinionCrises = open.IsEmpty ? null : open } };
    }

    internal WorldState Declare(WorldState world, string a, string b, string? cause, DeploymentConsent? consent = null,
        string? mandate = null, WarObjective? objective = null)
    {
        if (For(world) is { } current && current != this)
            return current.Declare(world, a, b, cause, consent, mandate, objective);
        var state = world.Security!;
        if (world.Countries.Any(c => c.Id == a && CampaignAims.Restricted(c, b))) return world;
        if (a == b || world.Countries.Any(c => (c.Id == a || c.Id == b) && c.Institutions?.HasState == false) ||
            world.Constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true) return world;
        var dispute = Pair(_scenario, state, a, b);
        if (state.Disputes.Any(d => d.Opposes(a, b))) return world;
        var key = BilateralDiplomacy.Key(a, b);
        if (dispute == null)
        {
            var score = BilateralDiplomacy.Score(a, b, null, null, state.DiplomaticRelations);
            // A declaration is possible without a shared frontier. Never invent
            // territorial contact when the scenario has no front for this pair.
            var input = new DisputeDefinition("opinion-" + key, "Diplomatic rupture", a, b,
                "Diplomatic pressure", "Sovereignty", score.FromFirst, score.FromSecond, null, BorderFronts(world, a, b, objective?.Region), Modeled: true);
            dispute = new(input.Id, input.Name, a, b, input.ObjectiveA, input.ObjectiveB,
                input.AttitudeA, input.AttitudeB, null, null, null, "", []);
            state = state with
            {
                Disputes = state.Disputes.Add(dispute),
                AdditionalDisputes = (state.AdditionalDisputes ?? []).Add(input)
            };
            // Declaration needs the refreshed index for the new pair immediately.
            world = world with { Security = state };
            return For(world).Declare(world, a, b, cause, consent, mandate, objective);
        }
        var previous = dispute.EarlierWars ?? [];
        if (dispute.WarSince is { } start && dispute.PeaceOn is { } end)
            previous = previous.Add(new(dispute.ActiveWarId ?? dispute.Id, start, dispute.WarStartKnown, end,
                dispute.Decision, dispute.Battles, dispute.Chronicle, dispute.Initiator, dispute.Councils, dispute.Campaign,
                dispute.Partners, dispute.Terms, dispute.Refusals));
        var episode = FormattableString.Invariant($"opinion-{key}-{world.Date:yyyyMMdd}-{world.Revision}");
        // An inland strategic destination does not grant immediate military access.
        // Use an open crossing, or wait for the expeditionary planners to obtain one.
        var opening = objective?.Region;
        if (objective?.Targets is { } targets)
        {
            var crossings = StateFrontier.Read(_scenario, world, a).With(b)?.TerritorialTargets ?? [];
            opening = targets.FirstOrDefault(crossings.Contains) ?? crossings.FirstOrDefault();
        }
        var opened = objective?.Targets != null && opening == null ? [] :
            _securityMap!.Declaration(dispute.Id, world.Date, episode, a, b, opening);
        var reason = $"{a} → {b} · {mandate ?? "−100"}";
        var war = dispute with
        {
            Initiator = a,
            Responsibility = null,
            OpeningConsent = consent ?? DeploymentAuthorization.Decide(world.Countries[_countryIndex[a]],
                _scenario.Countries[_countryIndex[a]].Charter, world.Date, DeploymentMission.Expedition, imposed: true),
            Councils = null,
            Partners = null,
            Refusals = null,
            Campaign = null,
            Politics = dispute.Politics is { } politics ? politics with { Responses = [] } : null,
            EarlierWars = previous,
            ActiveWarId = episode,
            WarSince = world.Date,
            WarStartKnown = true,
            PeaceOn = null,
            AllQuietSince = opened.IsEmpty ? world.Date : null,
            Chronicle = null,
            Terms = null,
            Surrender = null,
            MediationOfferedOn = null,
            Battles = opened,
            Decision = reason,
            Escalation = null
        };
        var events = world.Events.ToBuilder();
        if (_scenario.Id == "world-2000")
            war = new CoalitionDiplomacy(_scenario, state, world.Constitution, world.Countries.ToDictionary(c => c.Id),
                state.Defense.ToDictionary(f => f.CountryId), world.Date, events).Negotiate(war, opening: true,
                    cause == null ? null : state.OpinionCrises?.FirstOrDefault(c => c.EventId == cause));
        if (_scenario.Id == "world-2000")
            war = new WarStrategyCalendar(_scenario).Review(war, state, world.Countries.ToDictionary(c => c.Id),
                state.Defense.ToDictionary(f => f.CountryId), world.Date, events, objective);
        if (objective != null)
            events.Add(new(episode + "/aim", "war_objective", world.Date, a, objective.Region,
                "War aims adopted", objective.Goal, episode, PartnerCountryId: b));
        var signatories = (war.Partners ?? []).Select(m => m.CountryId).Prepend(a);
        events.Add(new(episode, "war_declared", world.Date, a, null,
            war.Partners == null ? "Vyhlášení války" : "Joint declaration of war",
            war.Partners == null ? reason : $"{string.Join(" + ", signatories)} → {b}", cause, PartnerCountryId: b));
        return world with
        {
            Security = _securityMap!.RefreshConnections(IntelligenceCalendar.OnDeclaration(
                state with { Disputes = state.Disputes.Replace(dispute, war) }, world.Date), world.Date, events),
            Events = events.ToImmutable()
        };
    }

    private ImmutableArray<FrontDefinition> BorderFronts(WorldState world, string a, string b, string? target = null)
    {
        if (_scenario.Security?.FormationNetwork is not { } network) return [];
        var changed = world.Security?.Administration?.ToDictionary(t => t.RegionId, t => t.Administrator);
        string? Owner(string region) => changed?.GetValueOrDefault(region) ??
            (_regionIndex.TryGetValue(region, out var i) ? _scenario.Countries[_regionCountries[i]].Id : null);
        var candidates = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var link in network.Links)
        {
            if (link.SeaCrossing || link.FleetOnly || link.BorderKm is not > 0) continue;
            var from = Owner(link.From);
            if (from != a && from != b) continue;
            var to = Owner(link.To);
            if (to != (from == a ? b : a)) continue;
            foreach (var region in new[] { link.From, link.To })
                candidates[region] = Math.Max(candidates.GetValueOrDefault(region), link.BorderKm.Value);
        }
        // Keep both directions for a later counteroffensive. Islands can
        // only open a ground battle through the existing landing mechanics.
        return [.. candidates.OrderByDescending(c => c.Key == target).ThenByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal)
            .GroupBy(c => Owner(c.Key)).SelectMany(g => g.Take(3)).Select(c =>
                new FrontDefinition(c.Key, .14, .14, OpeningIntensity: BattleIntensity.Low,
                    IncludesNavalEquipment: network.Ports?.Contains(c.Key) == true))];
    }

    public InterventionPlan Intervene(WorldState world, InterventionOrder order, InterventionPolicy policy)
    {
        var engine = For(world);
        return new InterventionMarket(engine._scenario, world, order, policy).Calculate(engine);
    }
}
