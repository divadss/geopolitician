using WorldSim.Core;

namespace WorldSim.Server;

internal static partial class PoliticalViews
{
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
        if (country.Politics is { } life)
        {
            foreach (var party in life.Parties)
                if (party.Id == id) return PartyLabel(party.Name);
            if (life.PartiesDetail?.Archive is { } history)
                for (var i = 0; i < history.Count; i++)
                    if (history[i].Id == id) return PartyLabel(history[i].Name);
        }
        return PartyLabel(definition?.Assembly?.Parties.GetValueOrDefault(id)?.Name ?? Nonpartisan);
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
}
