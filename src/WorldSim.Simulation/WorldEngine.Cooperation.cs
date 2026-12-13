using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static ImmutableArray<CooperationForum> ReviewForums(WorldState world, ImmutableArray<WorldEvent>.Builder events)
    {
        if (world.Forums is { } current && world.Date.Month != 1) return current;
        var old = (world.Forums ?? []).ToDictionary(f => f.Focus);
        var groups = world.Countries.Where(c => c.Development?.Interest != null && c.Institutions?.HasState == true)
            .GroupBy(c => c.Development!.Interest!.Goal);
        var result = ImmutableArray.CreateBuilder<CooperationForum>();
        foreach (var group in groups)
        {
            var former = old.GetValueOrDefault(group.Key);
            var leaving = group.Where(c => c.Society?.Talks?.Stage == "Suspended" ||
                former != null && (c.Progress?.Reputation ?? 50) < 25 && former.Cohesion < 40)
                .Select(c => c.Id).ToHashSet();
            var members = group.SelectMany(c => new[] { c.Id, c.Development!.Interest!.Partner })
                .Where(id => !leaving.Contains(id)).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            if (members.Length < 3) continue;
            var active = group.Count(c => c.Society?.Talks?.Stage == "In force");
            var friction = leaving.Count / (double)group.Count();
            var cohesion = Ease(former?.Cohesion, Math.Max(0, 35 + 55d * active / group.Count() - 55 * friction), .4);
            var fractures = cohesion < 27 || friction > .4 ? (former?.FractureYears ?? 0) + 1 : 0;
            if (fractures >= 3) continue;
            var name = group.Key + " forum";
            result.Add(new(name, group.Key, members, former?.Founded ?? world.Date, cohesion, active, fractures));
            if (former == null || !former.Members.SequenceEqual(members))
                Publish(members[0], name, former == null ? "Cooperation forum founded" : "Forum membership changes", members.Length);
            old.Remove(group.Key);
        }
        foreach (var former in old.Values) Publish(former.Members[0], former.Name, "Cooperation forum dissolved", 0);
        return result.ToImmutable();

        void Publish(string id, string name, string title, int count) =>
            events.Add(new(FormattableString.Invariant($"{world.Date:yyyyMMdd}/forum/{name.Replace(' ', '-')}"),
                "cooperation_forum", world.Date, id, null, title, $"{name} · {count} participating countries.", null));
    }

    private (Negotiation?, ImmutableArray<DiplomaticMemory>) Negotiate(WorldState world, int index,
        ImmutableArray<CooperationForum> forums, HashSet<string> disputes,
        ref ImmutableDictionary<string, BilateralScore> relations, ImmutableArray<WorldEvent>.Builder events)
    {
        var c = world.Countries[index];
        var date = world.Date;
        var old = c.Society?.Talks;
        var memory = c.Society?.Relations ?? [];
        var union = world.Constitution?.Federations.FirstOrDefault(f => f.Members.Contains(c.Id));
        string Representative(string id) => world.Constitution?.Federations.FirstOrDefault(f => f.Members.Contains(id))?.Chair ?? id;
        if (union != null && union.Chair != c.Id && old?.Stage is not ("Proposal" or "Counteroffer" or "In force"))
            return (null, memory);
        // Existing commitments run to completion. The chair negotiates new agreements
        // on the most import-dependent member's external priority.
        var goal = union == null ? c.Development!.Interest : union.Members
            .Select(m => world.Countries[_countryIndex[m]].Development?.Interest)
            .Where(i => i != null && !union.Members.Contains(i.Partner))
            .OrderByDescending(i => i!.Dependence).FirstOrDefault();
        var ongoing = old is { Stage: "In force" or "Proposal" or "Counteroffer" };
        // Stagger the initial review and the cooling-off period. The draw stays
        // fixed across monthly evaluations, including a save and reload.
        var review = old?.Updated ?? _scenario.Start;
        var wait = (int)(RandomEventCalendar.Sample(_scenario.EventSeed, review, "diplomatic-review", c.Id) * 6);
        if (!ongoing && (goal == null || date < review.AddMonths((old == null ? 1 : 3) + wait)))
            return (old, memory);
        var partner = ongoing ? old!.Partner : Representative(goal!.Partner);
        if (partner == c.Id || union?.Members.Contains(partner) == true) return (null, memory);
        var topic = ongoing ? old!.Topic : goal!.Goal;
        var key = BilateralDiplomacy.Key(c.Id, partner);
        var other = world.Countries[_countryIndex[partner]];
        var blocked = disputes.Contains(key) || other.Institutions?.HasState == false;
        // Updated on an active agreement is its acceptance (or last renewal).
        if (old?.Stage == "In force" && !blocked)
        {
            var term = AgreementMonths(_scenario.EventSeed, old.Updated, key, topic);
            if (date < old.Updated.AddMonths(term)) return (old, memory);
        }
        if (!ongoing && blocked) return (old, memory);
        var before = memory.FirstOrDefault(m => m.Partner == partner);
        var opening = _scenario.Security?.OpeningRelationships?.TryGetValue(c.Id, out var rows) == true
            ? rows.FirstOrDefault(p => p.PartnerId == partner) : null;
        var score = BilateralDiplomacy.Score(c.Id, partner, opening, null, relations);
        var trust = before?.Trust ?? Score(50 + .28 * score.FromFirst);
        var forum = forums.FirstOrDefault(f => f.Focus == topic && f.Members.Contains(c.Id) && f.Members.Contains(partner));
        var round = ongoing ? old!.Round + 1 : 1;
        var offer = ongoing ? old!.Offer : .4 + .25 * (goal?.Dependence ?? 0);
        var influence = c.Progress?.Finance.Investors.FirstOrDefault(x => x.Partner == partner)?.Influence ?? 0;
        var reputation = .5 * ((c.Progress?.Reputation ?? 50) + (other.Progress?.Reputation ?? 50));
        var willingness = .18 * (reputation - 50) + .07 * influence + .37 * trust + .26 * (other.Society?.Administration ?? 50) +
            .22 * (50 + score.FromSecond / 2) + .15 * (forum?.Cohesion ?? 25) -
            18 * (other.EconomyReport?.Funding?.Stress ?? 0);
        var renew = old?.Stage == "In force" && !blocked && goal != null && goal.Goal == topic &&
            Representative(goal.Partner) == partner && willingness >= offer * 100 && trust >= 50;
        var stage = blocked ? "Suspended" : renew ? "In force" : old?.Stage == "In force" ? "Completed" :
            round == 1 ? "Proposal" : willingness >= offer * 100 ? "In force" : round >= 4 ? "Declined" : "Counteroffer";
        var reason = stage switch
        {
            "Suspended" => "Relations deteriorated during the agreement.",
            "Completed" => "Both governments honoured the cooperation period.",
            "Proposal" => $"A strategic interest in {topic.ToLowerInvariant()} led to talks with {partner}.",
            "In force" when renew => "The partners renewed their agreement after reviewing its terms.",
            "In force" => "The revised terms are within the partner’s capacity. Cooperation supports investment.",
            "Counteroffer" => "The partner requested a smaller commitment.",
            _ => "The governments could not agree on the level of commitment."
        };
        if (stage == "Counteroffer") offer = Math.Max(.2, offer - .065);
        var delta = stage switch { "Completed" => 5, "In force" => 2, "Suspended" => -10, "Declined" => -1, _ => 0 };
        var breach = stage == "Suspended" && old?.Stage == "In force";
        var updated = new DiplomaticMemory(partner, Score(trust + delta), (before?.Honoured ?? 0) +
            (stage == "Completed" || renew ? 1 : 0), (before?.Breaches ?? 0) + (breach ? 1 : 0), date);
        if (delta != 0 && !disputes.Contains(key))
        {
            var shifted = score.Shift(delta * .3);
            relations = relations.SetItem(key, string.CompareOrdinal(c.Id, partner) < 0 ?
                shifted : new(shifted.FromSecond, shifted.FromFirst));
        }
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/negotiation/{c.Id}");
        var talks = new Negotiation(forum?.Name ?? "Bilateral talks", topic, partner, stage, round, offer,
            ongoing ? old!.Opened : date, date, reason, id);
        events.Add(new(id, "negotiation", date, c.Id, null, $"{topic} · {stage}", reason,
            ongoing ? old!.EventId : null, PartnerCountryId: partner));
        return (talks, [updated, .. memory.Where(m => m.Partner != partner).Take(15)]);
    }

    internal static int AgreementMonths(int seed, DateOnly accepted, string pair, string topic)
    {
        var minimum = topic switch { "Food security" => 9, "Energy security" => 24, _ => 15 };
        return minimum + (int)(18 * RandomEventCalendar.Sample(seed, accepted, "agreement-term", pair + "/" + topic));
    }
}
