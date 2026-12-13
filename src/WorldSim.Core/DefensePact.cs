using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DefensePact(string Id, string Name, DateOnly Since, bool Expandable,
    ImmutableArray<string> Members, double Credibility, ImmutableArray<PactChange> Changes,
    DateOnly? DissolvedOn = null)
{
    public static bool Covers(SecurityAssurance treaty) =>
        treaty.Kind is "Collective defense" or "Bilateral defense treaty";

    public static IEnumerable<SecurityAssurance> Current(HistoricalWorld? history, SecurityState? security)
    {
        foreach (var t in history?.Assurances ?? [])
            if (security?.DefensePacts == null || !Covers(t)) yield return t;
        foreach (var pact in security?.DefensePacts ?? [])
        {
            if (pact.DissolvedOn != null) continue;
            var members = pact.Members.ToArray();
            yield return new(pact.Name, pact.Expandable ? "Collective defense" : "Bilateral defense treaty",
                pact.Since, members, members, pact.Id);
        }
    }
}
public sealed record PactChange(DateOnly On, string CountryId, bool Joined);
public sealed record DefenseCouncil(string Treaty, DateOnly On, string Defender, bool Activated,
    ImmutableArray<ForeignResponse> Decisions);
