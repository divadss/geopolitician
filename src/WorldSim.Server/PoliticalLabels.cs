using WorldSim.Core;

namespace WorldSim.Server;

internal static partial class PoliticalViews
{
    public const string Nonpartisan = "Independent (nonpartisan)";
    private const string Unclassified = "Independent (unspecified ideology)";

    private const string Independents = "Independents";
    private const string Separator = " · ";

    // Personalist lists in older saves included a name in the party label.
    private static string? KnownAlias(string party) => party switch
    {
        "Freedom and Direct Democracy – Tomio Okamura" => "Freedom and Direct Democracy",
        "Party of Civic Rights – Zeman's people" => "Party of Civic Rights",
        "Denmark Democrats - Inger Støjberg" => "Denmark Democrats",
        "People's Party - Dan Diaconescu" => "People's Party",
        "Zoran Janković's List - Positive Slovenia" => "Positive Slovenia",
        "Independent list Ivan Grubišić" => Independents,
        "Independent list led by Željko Glasnović" => Independents,
        "People's Party - Reformists - HSS Brace Radic - Umirovl Jenici  - ŽELJKO LACKOVIĆ - NEZAVISNE LISTE" =>
            "People's Party - Reformists / Croatian Peasant Party / Pensioners / Independent Lists",
        _ => null
    };

    private static bool Dated(ReadOnlySpan<char> place) =>
        place.Length >= 4 && int.TryParse(place[^4..], out _);

    private static bool OfficeId(ReadOnlySpan<char> text) =>
        text.StartsWith("office/", StringComparison.Ordinal) || text.StartsWith("nominee/", StringComparison.Ordinal) ||
        text.StartsWith("acting/", StringComparison.Ordinal) || text.StartsWith("executive/", StringComparison.Ordinal);

    public static string PartyLabel(string party)
    {
        if (KnownAlias(party) is { } label) return label;
        if (OfficeId(party)) return Nonpartisan;
        // The common case needs no array or substring. Older generated
        // labels sometimes have a leader after the region and year.
        var first = party.IndexOf(Separator, StringComparison.Ordinal);
        if (first < 0) return party;
        var start = first + Separator.Length;
        if (OfficeId(party.AsSpan(start))) return party[..first];
        var end = party.IndexOf(Separator, start, StringComparison.Ordinal);
        return end >= 0 && Dated(party.AsSpan(start, end - start)) ? party[..end] : party;
    }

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
