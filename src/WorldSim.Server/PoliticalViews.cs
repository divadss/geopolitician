using WorldSim.Core;

namespace WorldSim.Server;

internal static class PoliticalViews
{
    public const string Nonpartisan = "Independent (nonpartisan)";
    private const string Unclassified = "Independent (unspecified ideology)";

    internal static ConstitutionalRules? Rules(CountryState country, CountryDefinition? definition)
    {
        var g = country.Institutions?.Government;
        if (country.Institutions?.HasState == false) return null;
        return g?.Charter ?? (g?.NewConstitution == true ? null : definition?.Charter);
    }

    // Treat ids as opaque keys. In particular older candidate lists can use
    // individual names as ids, so an unmatched key cannot be a display name.
    internal static string Party(CountryState country, CountryDefinition? definition, string id)
    {
        if (AssemblyState.Vacant(id)) return "Vacant seats";
        if (id == "delegates" && country.Assembly?.Constituent == true) return "Regional delegates";
        return PartyLabel(country.Politics?.Parties.FirstOrDefault(p => p.Id == id)?.Name ??
            country.Politics?.PartiesDetail?.Archive.FirstOrDefault(p => p.Id == id)?.Name ??
            definition?.Assembly?.Parties.GetValueOrDefault(id)?.Name ?? Nonpartisan);
    }

    public static string PartyLabel(string party) => party switch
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
        // Old personalist parties appended a leader after the generated region/year.
        _ when party.Split(" · ") is [var title, var place, _] && place.Length >= 4 &&
            int.TryParse(place.AsSpan(place.Length - 4), out _) => title + " · " + place,
        _ => party,
    };

    private const string Independents = "Independents";

    public static string Affiliation(CountryDefinition? country, string? party, string? partyId = null, string? fallback = null)
    {
        if (party is not null && !IsIndependent(PartyLabel(party))) return PartyLabel(party);
        if (partyId is not null && country?.Affiliations?.IndependentCandidates?.GetValueOrDefault(partyId) is { } ideology)
        {
            return $"Independent ({ideology})";
        }
        return fallback ?? Unclassified;
    }

    public static CandidateView Candidate(CountryDefinition? country, ElectionCandidate candidate) =>
        new(Affiliation(country, candidate.Party, candidate.PartyId));

    internal static string OfficeParty(CountryState state, CountryDefinition? definition)
    {
        if (state.Assembly?.IndependentCaretaker == true || state.Institutions?.Government?.Suspended == true)
            return Nonpartisan;
        if (state.Institutions?.Government is { NewConstitution: true } regime)
            return state.Politics?.Parties.FirstOrDefault(p => p.Id == regime.GoverningParty) is { } party
                ? PartyLabel(party.Name) : Nonpartisan;
        if (Rules(state, definition)?.Representation?.Presidency is { } linked)
        {
            var mandate = state.Institutions?.Government?.Indirect;
            var linkedId = mandate == null ? linked.OpeningParty : mandate.Acting ? null : mandate.Party;
            return linkedId == null ? Nonpartisan : Party(state, definition, linkedId);
        }
        if (state.NationalOffice?.Affiliation is { } office && (Rules(state, definition)?.Executive == ExecutiveModel.Directory ||
            state.Politics?.Parties.Any(p => p.Name == office) == true)) return PartyLabel(office);
        if (state.ExecutiveCycle?.Officeholder is { } executive)
            return Affiliation(definition, executive.Party, executive.PartyId,
                executive.TermStarted == definition?.ExecutiveElectionLaw?.OpeningOfficeholder.TermStarted
                    ? definition.Affiliations?.Executive : Nonpartisan);
        if (state.Assembly?.Cabinet is [var id, ..] &&
            state.Politics?.Parties.FirstOrDefault(p => p.Id == id) is { } leader) return PartyLabel(leader.Name);
        return state.NationalOffice == null && definition?.Affiliations?.Leader is { } opening
            ? PartyLabel(opening) : Nonpartisan;
    }

    // Older snapshots and the append-only journal can contain pre-migration descriptions.
    internal static string Detail(string kind, string detail)
    {
        if (kind == "Party congress" && detail.Split(" · ") is [.., var person, var result] parts &&
            parts.Length >= 3 && result.EndsWith('%') && !person.Any(char.IsDigit))
            return string.Join(" · ", parts[..^2]) + " · " + result;
        if (kind == "Succession" && detail.IndexOf(" confirmed ", StringComparison.Ordinal) is var at && at >= 0)
            return detail[..at];
        if (kind == "Congressional election" && detail.IndexOf(" received ", StringComparison.Ordinal) is var vote && vote >= 0)
            return Nonpartisan + detail[vote..];
        if (kind == "Cabinet" && detail.IndexOf(" · ", StringComparison.Ordinal) is var cut && cut >= 0)
            return detail[(cut + 3)..];
        if (detail.Contains(" → ", StringComparison.Ordinal) && kind != "Regime transition") return kind;
        return detail;
    }

    public static EventView Event(WorldEvent item, CountryDefinition? country)
    {
        var explanation = item.Type == "political_change" ? Detail(item.Title, item.Explanation) : item.Explanation;
        if (item.Type == "acting_president")
            explanation = "Prezidentské pravomoci dočasně vykonává zastupující úřad.";
        if (item.Type == "random_presidential_assassination")
            explanation = "Zemřel prezident. Prezidentský úřad přebírá dočasný nástupce do řádného předání mandátu.";
        if (item.ElectionWinner is { } winner)
        {
            var affiliation = Candidate(country, winner).Affiliation;
            if (item.Type == "premier_election" && explanation.LastIndexOf(" · ", StringComparison.Ordinal) is var split && split > 0)
                explanation = affiliation + explanation[split..];
            var prefix = winner.Party;
            if (winner.Name is { } name && explanation.StartsWith($"{name} ({winner.Party}) ", StringComparison.Ordinal))
            {
                prefix = $"{name} ({winner.Party})";
            }
            if (explanation.StartsWith(prefix + " ", StringComparison.Ordinal))
            {
                explanation = affiliation + explanation[prefix.Length..];
            }
        }
        return new(item.Id, item.Type, item.Date, item.CountryId, item.RegionId, item.Title, explanation, item.CauseId, item.PartnerCountryId, JournalViews.Priority(item));
    }

    private static bool IsIndependent(string party) => party.Equals("Independent", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Independents", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Others", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Others/Independents", StringComparison.OrdinalIgnoreCase) ||
        party.Equals("Non-Partisan", StringComparison.OrdinalIgnoreCase) ||
        party.StartsWith("Independents/Non-Partisans", StringComparison.OrdinalIgnoreCase);
}
