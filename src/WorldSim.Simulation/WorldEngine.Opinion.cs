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
            if (prior.AttitudeA > -100 && d.AttitudeA <= -100) after = Declare(after, d.SideA, d.SideB, null);
            else if (prior.AttitudeB > -100 && d.AttitudeB <= -100) after = Declare(after, d.SideB, d.SideA, null);
        }
        if (now.DiplomaticRelations != null && !ReferenceEquals(now.DiplomaticRelations, old.DiplomaticRelations))
            foreach (var (key, score) in now.DiplomaticRelations)
            {
                if (score.FromFirst > -100 && score.FromSecond > -100) continue;
                var pair = key.Split('+');
                if (pair.Length != 2 || Pair(_scenario, now, pair[0], pair[1]) != null) continue;
                var opening = _scenario.Security?.OpeningRelationships?.TryGetValue(pair[0], out var rows) == true
                    ? rows.FirstOrDefault(r => r.PartnerId == pair[1]) : null;
                var prior = BilateralDiplomacy.Score(pair[0], pair[1], opening, null, old.DiplomaticRelations);
                if (prior.FromFirst > -100 && score.FromFirst <= -100) after = Declare(after, pair[0], pair[1], null);
                else if (prior.FromSecond > -100 && score.FromSecond <= -100) after = Declare(after, pair[1], pair[0], null);
            }
        return after;
    }

    internal WorldState Declare(WorldState world, string a, string b, string? cause)
    {
        var state = world.Security!;
        if (a == b || world.Countries.Any(c => (c.Id == a || c.Id == b) && c.Institutions?.HasState == false) ||
            world.Constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true) return world;
        var dispute = Pair(_scenario, state, a, b);
        if (dispute is { WarSince: not null, PeaceOn: null }) return world;
        var key = BilateralDiplomacy.Key(a, b);
        if (dispute == null)
        {
            var score = BilateralDiplomacy.Score(a, b, null, null, state.DiplomaticRelations);
            // A declaration is possible without a shared frontier. Never invent
            // territorial contact when the scenario has no front for this pair.
            var input = new DisputeDefinition("opinion-" + key, "Diplomatic rupture", a, b,
                "Diplomatic pressure", "Sovereignty", score.FromFirst, score.FromSecond, null, [], Modeled: true);
            dispute = new(input.Id, input.Name, a, b, input.ObjectiveA, input.ObjectiveB,
                input.AttitudeA, input.AttitudeB, null, null, null, "", []);
            state = state with
            {
                Disputes = state.Disputes.Add(dispute),
                AdditionalDisputes = (state.AdditionalDisputes ?? []).Add(input)
            };
        }
        var previous = dispute.EarlierWars ?? [];
        if (dispute.WarSince is { } start && dispute.PeaceOn is { } end)
            previous = previous.Add(new(dispute.ActiveWarId ?? dispute.Id, start, dispute.WarStartKnown, end,
                dispute.Decision, dispute.Battles, dispute.Chronicle));
        var episode = FormattableString.Invariant($"opinion-{key}-{world.Date:yyyyMMdd}-{world.Revision}");
        var opened = _security!.Declaration(dispute.Id, world.Date, episode);
        var reason = $"{a} → {b} · −100";
        var war = dispute with
        {
            EarlierWars = previous, ActiveWarId = episode, WarSince = world.Date, WarStartKnown = true,
            PeaceOn = null, AllQuietSince = opened.IsEmpty ? world.Date : null, Chronicle = null,
            Battles = opened, Decision = reason, Escalation = null
        };
        return world with
        {
            Security = state with { Disputes = state.Disputes.Replace(dispute, war) },
            Events = world.Events.Add(new(episode, "war_opened", world.Date, a, null,
                "Vyhlášení války", reason, cause, PartnerCountryId: b))
        };
    }

    public InterventionPlan Intervene(WorldState world, InterventionOrder order, InterventionPolicy policy)
    {
        var engine = For(world);
        return new InterventionMarket(engine._scenario, world, order, policy).Calculate(engine);
    }
}
