using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record DefensePact(string Id, string Name, DateOnly Since, bool Expandable,
    ImmutableArray<string> Members, double Credibility, ImmutableArray<PactChange> Changes,
    DateOnly? DissolvedOn = null)
{
    // Members is the operational roster used by military planners. An
    // internal belligerent can remain a party while cooperation is frozen.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PactReview? Review { get; init; }
    public bool Party(string id) => Members.Contains(id) || Review?.Suspensions.Any(s => s.Country == id) == true;
    public bool Withdrawing(string id) => Review?.Notices.Any(n => n.Country == id) == true;

    // Null means reciprocal coverage. Explicit lists remain limited to current signatories.
    public ImmutableArray<string>? Providers { get; init; }
    public ImmutableArray<string>? Recipients { get; init; }
    public ImmutableArray<string>? Regions { get; init; }
    public ImmutableArray<string>? ExcludedRegions { get; init; }
    internal bool CoversRegion(string id) => Regions?.Contains(id) != false && ExcludedRegions?.Contains(id) != true;
    public bool AppliesTo(DisputeState war)
    {
        if (Regions == null && ExcludedRegions == null) return true;
        var active = war.Battles.Where(b => b.ClosedOn == null).ToArray();
        if (active.Length > 0) return active.Any(b => CoversRegion(b.RegionId));
        var target = war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == war.Initiator)?.Primary.Region ??
            war.Campaign?.Theatre?.Coast;
        return target == null ? Regions == null : CoversRegion(target);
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
            if (pact.DissolvedOn != null || pact.Members.Length < 2) continue;
            var members = pact.Members.ToArray();
            yield return new(pact.Name, pact.Expandable ? "Collective defense" : "Bilateral defense treaty",
                pact.Since, members.Where(m => pact.Providers?.Contains(m) != false).ToArray(),
                members.Where(pact.Protects).ToArray(), pact.Id, pact.ExcludedRegions?.ToArray());
        }
    }
}
public sealed record PactReview(ImmutableArray<PactApplication> Applications, ImmutableArray<PactNotice> Notices,
    ImmutableArray<PactSuspension> Suspensions)
{
    public static readonly PactReview Empty = new([], [], []);

    [JsonIgnore]
    public PactApplication? Pending => Applications.LastOrDefault() is { Stage: "Invited" } item ? item : null;
}

public sealed record PactApplication(string Applicant, DateOnly Opened, DateOnly Reviewed, string Stage,
    ImmutableArray<TreatyDecision> Decisions, string? Reason = null);
public sealed record PactNotice(string Country, DateOnly On, int Months, bool SettleCommitments);
public sealed record PactSuspension(string Country, string Defender, DateOnly Since, DateOnly? QuietSince);
public sealed record PactChange(DateOnly On, string CountryId, bool Joined);
public sealed record DefenseCouncil(string Treaty, DateOnly On, string Defender, bool Activated,
    ImmutableArray<ForeignResponse> Decisions, bool Consulting = false);

// Ally is the principal on this side. Sponsor can itself be a later signatory.
public sealed record WarPartner(string CountryId, string Ally, string Sponsor, DateOnly On, string Basis, bool JointDeclaration,
    DateOnly? LeftOn = null, string? ExitReason = null, double Consent = 25, bool JointPeace = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ConstrainedExit { get; init; }
}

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

    // Markets settling the same month all need the same embargo pairs. Index
    // the immutable dispute list, including membership and peace decisions,
    // and keep the public mutable result independent of that shared view.
    private static readonly ConditionalWeakTable<DisputeState[], IReadOnlySet<string>> Embargoes = new();

    internal static IReadOnlySet<string> HostilePairs(SecurityState? security) =>
        Embargoes.GetValue(ImmutableCollectionsMarshal.AsArray(security?.Disputes ?? []) ?? [],
            static disputes => BuildHostilities(disputes).AsReadOnly());

    public static HashSet<string> Hostilities(SecurityState? security) =>
        BuildHostilities((security?.Disputes ?? []).AsSpan());

    private static HashSet<string> BuildHostilities(ReadOnlySpan<DisputeState> disputes)
    {
        var pairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in disputes)
        {
            if (war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null || war.SideA == war.SideB) continue;
            if (war.Partners is not { Length: > 0 } && war.Councils is not { Length: > 0 })
            {
                pairs.Add(BilateralDiplomacy.Key(war.SideA, war.SideB));
                continue;
            }
            var left = new List<string> { war.SideA };
            var right = new List<string> { war.SideB };
            foreach (var member in war.Members())
            {
                if (member.Ally == war.SideA) left.Add(member.CountryId);
                else if (member.Ally == war.SideB) right.Add(member.CountryId);
            }
            pairs.EnsureCapacity(left.Count * right.Count);
            foreach (var a in left)
                foreach (var b in right)
                    pairs.Add(BilateralDiplomacy.Key(a, b));
        }
        return pairs;
    }

    // Large coalitions ask about every pair of actors repeatedly. Key the
    // index by the immutable snapshot so an exit or a new vote cannot leak
    // into another day, branch or replay. An explicit exit masks older votes.
    private readonly record struct Affiliation(string? Ally, DateOnly Joined);
    private static readonly ConditionalWeakTable<DisputeState, Dictionary<string, Affiliation>> Sides = new();

    private static Dictionary<string, Affiliation> IndexSides(DisputeState war)
    {
        var sides = new Dictionary<string, Affiliation>(war.Partners?.Length ?? 0, StringComparer.Ordinal);
        foreach (var partner in war.Partners ?? [])
            sides.TryAdd(partner.CountryId, new(partner.LeftOn == null ? partner.Ally : null, partner.On));
        foreach (var council in war.Councils ?? [])
            if (council.Activated)
                foreach (var vote in council.Decisions)
                    if (vote.Decision == Military) sides.TryAdd(vote.CountryId, new(council.Defender, council.On));
        return sides;
    }

    private static Affiliation Membership(DisputeState war, string id)
    {
        if (id == war.SideA || id == war.SideB) return new(id, default);
        if (war.Partners is { Length: >= 16 }) return Sides.GetValue(war, IndexSides).GetValueOrDefault(id);
        foreach (var partner in war.Partners ?? [])
            if (partner.CountryId == id) return new(partner.LeftOn == null ? partner.Ally : null, partner.On);
        foreach (var council in war.Councils ?? [])
            if (council.Activated)
                foreach (var vote in council.Decisions)
                    if (vote.CountryId == id && vote.Decision == Military) return new(council.Defender, council.On);
        return default;
    }

    internal static string? SideOf(this DisputeState war, string id) => Membership(war, id).Ally;

    public static bool Involves(this DisputeState war, string country) =>
        war.WarSince != null && war.PeaceOn == null && war.SideOf(country) != null;

    public static bool Involves(this DisputeState war, string country, DateOnly on) =>
        war.WarSince <= on && war.PeaceOn == null &&
        Membership(war, country) is { Ally: not null } member && member.Joined <= on;

    public static bool Opposes(this DisputeState war, string first, string second) =>
        war.WarSince != null && war.PeaceOn == null && war.DomesticOpposition == null &&
        war.SideOf(first) is { } a && war.SideOf(second) is { } b && a != b;

    // A host can lose a foreign base agreement as soon as the parties
    // become enemies, including through a later coalition accession.
    internal static bool Opposes(this DisputeState war, string first, string second, DateOnly on) =>
        war.WarSince <= on && war.PeaceOn == null && war.DomesticOpposition == null &&
        Membership(war, first) is { Ally: { } a } left && left.Joined <= on &&
        Membership(war, second) is { Ally: { } b } right && right.Joined <= on && a != b;

    internal static bool AtWar(this SecurityState state, string first, string second, DateOnly on)
    {
        foreach (var war in state.Disputes)
            if (war.Opposes(first, second, on)) return true;
        return false;
    }
}
