using WorldSim.Core;

namespace WorldSim.Simulation;

// Index membership once for each coalition. Two countries
// become enemies when the later one joins the opposing side.
internal sealed class WarOpposition
{
    private readonly Dictionary<(string, string), DateOnly> bilateral = [];
    private readonly List<Dictionary<string, (string Side, DateOnly Joined)>> coalitions = [];
    private readonly HashSet<string> overlapping = new(StringComparer.Ordinal);

    private static (string, string) Pair(string a, string b) =>
        string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    internal WarOpposition(SecurityState state, DateOnly date)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in state.Disputes)
        {
            if (war.DomesticOpposition != null || war.PeaceOn != null || war.WarSince is not { } since ||
                since > date || war.SideA == war.SideB) continue;
            var key = Pair(war.SideA, war.SideB);
            if (!bilateral.TryGetValue(key, out var previous) || since < previous) bilateral[key] = since;
            if (!seen.Add(war.SideA)) overlapping.Add(war.SideA);
            if (!seen.Add(war.SideB)) overlapping.Add(war.SideB);
            if (war.Partners is not { Length: > 0 } && war.Councils is not { Length: > 0 }) continue;
            var members = new Dictionary<string, (string, DateOnly)>(2 + (war.Partners?.Length ?? 0), StringComparer.Ordinal)
            {
                [war.SideA] = (war.SideA, since),
                [war.SideB] = (war.SideB, since)
            };
            foreach (var p in war.Members())
                if (p.On <= date && (p.Ally == war.SideA || p.Ally == war.SideB))
                    if (members.TryAdd(p.CountryId, (p.Ally, p.On > since ? p.On : since)) &&
                        !seen.Add(p.CountryId)) overlapping.Add(p.CountryId);
            if (members.Count > 2) coalitions.Add(members);
        }
    }

    internal bool InMultipleWars(string country) => overlapping.Contains(country);

    internal DateOnly? Since(string a, string b)
    {
        if (a == b) return null;
        DateOnly? start = bilateral.TryGetValue(Pair(a, b), out var first) ? first : null;
        foreach (var members in coalitions)
        {
            if (!members.TryGetValue(a, out var left) || !members.TryGetValue(b, out var right) ||
                left.Side == right.Side) continue;
            var joined = left.Joined > right.Joined ? left.Joined : right.Joined;
            if (start == null || joined < start) start = joined;
        }
        return start;
    }
}
