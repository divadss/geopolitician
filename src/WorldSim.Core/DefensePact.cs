using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record DefensePact(string Id, string Name, DateOnly Since, bool Expandable,
    ImmutableArray<string> Members, double Credibility, ImmutableArray<PactChange> Changes,
    DateOnly? DissolvedOn = null)
{
    // Null means reciprocal coverage. Explicit lists remain limited to current signatories.
    public ImmutableArray<string>? Providers { get; init; }
    public ImmutableArray<string>? Recipients { get; init; }
    public ImmutableArray<string>? Regions { get; init; }
    public ImmutableArray<string>? ExcludedRegions { get; init; }
    public bool AppliesTo(DisputeState war)
    {
        if (Regions == null && ExcludedRegions == null) return true;
        bool Covered(string id) => Regions?.Contains(id) != false && ExcludedRegions?.Contains(id) != true;
        var active = war.Battles.Where(b => b.ClosedOn == null).ToArray();
        if (active.Length > 0) return active.Any(b => Covered(b.RegionId));
        var target = war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == war.Initiator)?.Primary.Region ??
            war.Campaign?.Theatre?.Coast;
        return target == null ? Regions == null : Covered(target);
    }
    public bool Protects(string member) => DissolvedOn == null && Members.Contains(member) &&
        (Recipients == null || Recipients.Value.Contains(member));
    public bool Owes(string provider, string member) => provider != member && Protects(member) &&
        Members.Contains(provider) && (Providers == null || Providers.Value.Contains(provider));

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
                pact.Since, members.Where(m => pact.Providers?.Contains(m) != false).ToArray(),
                members.Where(pact.Protects).ToArray(), pact.Id, pact.ExcludedRegions?.ToArray());
        }
    }
}
public sealed record PactChange(DateOnly On, string CountryId, bool Joined);
public sealed record DefenseCouncil(string Treaty, DateOnly On, string Defender, bool Activated,
    ImmutableArray<ForeignResponse> Decisions, bool Consulting = false);

// Ally is the principal on this side. Sponsor can itself be a later signatory.
public sealed record WarPartner(string CountryId, string Ally, string Sponsor, DateOnly On, string Basis, bool JointDeclaration,
    DateOnly? LeftOn = null, string? ExitReason = null, double Consent = 25, bool JointPeace = false);

public sealed record CoalitionRefusal(string CountryId, string Ally, double Score, DateOnly On, string Reason);
public sealed record RegionalParties(string SideA, string SideB);

public static class WarCoalition
{
    public const string Military = "Joined defensive coalition";

    // Older saves contain council votes only. Later decisions supersede that initial membership.
    public static IEnumerable<WarPartner> Members(ImmutableArray<WarPartner>? partners, ImmutableArray<DefenseCouncil>? councils)
    {
        foreach (var partner in partners ?? []) yield return partner;
        foreach (var council in councils ?? [])
            if (council.Activated)
                foreach (var vote in council.Decisions)
                    if (vote.Decision == Military && partners?.Any(p => p.CountryId == vote.CountryId) != true)
                        yield return new(vote.CountryId, council.Defender, council.Defender, council.On, council.Treaty, false);
    }

    public static IEnumerable<WarPartner> Members(this DisputeState war) =>
        Members(war.Partners, war.Councils).Where(p => p.LeftOn == null);

    public static HashSet<string> Hostilities(SecurityState? security)
    {
        var pairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in security?.Disputes ?? [])
        {
            if (war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null || war.SideA == war.SideB) continue;
            var members = war.Members().ToLookup(p => p.Ally, p => p.CountryId);
            foreach (var a in members[war.SideA].Prepend(war.SideA))
                foreach (var b in members[war.SideB].Prepend(war.SideB))
                    pairs.Add(BilateralDiplomacy.Key(a, b));
        }
        return pairs;
    }

    private static string? SideOf(this DisputeState war, string id)
    {
        if (id == war.SideA || id == war.SideB) return id;
        foreach (var partner in war.Partners ?? [])
            if (partner.CountryId == id) return partner.LeftOn == null ? partner.Ally : null;
        foreach (var council in war.Councils ?? [])
            if (council.Activated)
                foreach (var vote in council.Decisions)
                    if (vote.CountryId == id && vote.Decision == Military) return council.Defender;
        return null;
    }

    public static bool Involves(this DisputeState war, string country) =>
        war.WarSince != null && war.PeaceOn == null && war.SideOf(country) != null;

    public static bool Opposes(this DisputeState war, string first, string second) =>
        war.WarSince != null && war.PeaceOn == null && war.DomesticOpposition == null &&
        war.SideOf(first) is { } a && war.SideOf(second) is { } b && a != b;
}
