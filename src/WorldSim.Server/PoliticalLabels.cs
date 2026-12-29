using WorldSim.Core;

namespace WorldSim.Server;

internal static partial class PoliticalViews
{
    public const string Nonpartisan = PartyDisplay.Nonpartisan;
    private const string Unclassified = "Independent (unspecified ideology)";

    private const string Separator = " · ";
    private static bool Dated(ReadOnlySpan<char> place) => PartyDisplay.Dated(place);
    public static string PartyLabel(string party) => PartyDisplay.PartyLabel(party);

    public static string Affiliation(CountryDefinition? country, string? party, string? partyId = null, string? fallback = null)
    {
        if (party != null)
        {
            var label = PartyLabel(party);
            if (!IsIndependent(label)) return label;
        }
        if (partyId != null && country?.Affiliations?.IndependentCandidates?.GetValueOrDefault(partyId) is { } ideology)
            return $"Independent ({ideology})";
        return fallback == null ? Unclassified : PartyLabel(fallback);
    }

    private static bool IsIndependent(string party) => party.Equals("Independent", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Independents", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Others", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Others/Independents", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Non-Partisan", StringComparison.OrdinalIgnoreCase) ||
        party.StartsWith("Independents/Non-Partisans", StringComparison.OrdinalIgnoreCase);

    // The append-only journal and archived country reports share this path.
    internal static string Detail(string kind, string detail)
    {
        if (kind == "Party congress" && detail.EndsWith('%') &&
            detail.LastIndexOf(Separator, StringComparison.Ordinal) is var result && result > 0)
        {
            var prefix = detail.AsSpan(0, result);
            var person = prefix.LastIndexOf(Separator, StringComparison.Ordinal);
            var end = person < 0 || Dated(prefix[(person + Separator.Length)..]) ? result : person;
            var raw = detail[..end];
            var party = PartyLabel(raw);
            return end == result && ReferenceEquals(raw, party) ? detail : string.Concat(party, detail.AsSpan(result));
        }
        if (kind == "Succession" && detail.IndexOf(" confirmed ", StringComparison.Ordinal) is var at && at >= 0)
            return PartyLabel(detail[..at]);
        if (kind == "Congressional election" && detail.IndexOf(" received ", StringComparison.Ordinal) is var vote && vote >= 0)
            return Nonpartisan + detail[vote..];
        if (kind == "Cabinet" && detail.IndexOf(Separator, StringComparison.Ordinal) is var cut && cut >= 0)
            return PartyLabel(detail[(cut + Separator.Length)..]);
        if (detail.Contains(" → ", StringComparison.Ordinal) && kind != "Regime transition") return kind;
        return detail;
    }
}
