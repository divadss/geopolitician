namespace WorldSim.Core;

public static class PartyDisplay
{
    public const string Nonpartisan = "Independent (nonpartisan)";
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

    public static bool Dated(ReadOnlySpan<char> place) =>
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
}
