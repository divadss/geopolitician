using WorldSim.Core;

namespace WorldSim.Server;

internal static class PoliticalViews
{
    public const string Nonpartisan = "Independent (nonpartisan)";
    private const string Unclassified = "Independent (unspecified ideology)";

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

    public static EventView Event(WorldEvent item, CountryDefinition? country)
    {
        var explanation = item.Explanation;
        if (item.ElectionWinner is { } winner)
        {
            var affiliation = Candidate(country, winner).Affiliation;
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
