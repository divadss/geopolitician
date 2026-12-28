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
            var leaving = group.Where(c => c.Society?.Office?.Agenda.Any(n => !n.Confidential && n.Topic == group.Key && n.Stage == "Suspended") == true ||
                former != null && (c.Progress?.Reputation ?? 50) < 25 && former.Cohesion < 40)
                .Select(c => c.Id).ToHashSet();
            var members = group.SelectMany(c => new[] { c.Id, c.Development!.Interest!.Partner })
                .Where(id => !leaving.Contains(id)).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            if (members.Length < 3) continue;
            var active = group.Count(c => c.Society?.Office?.Agenda.Any(n =>
                !n.Confidential && n.Topic == group.Key && n.Stage == "In force") == true);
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

    internal static int AgreementMonths(int seed, DateOnly accepted, string pair, string topic)
    {
        var minimum = topic switch { "Food security" => 9, "Energy security" => 24, _ => 15 };
        return minimum + (int)(18 * RandomEventCalendar.Sample(seed, accepted, "agreement-term", pair + "/" + topic));
    }
}
