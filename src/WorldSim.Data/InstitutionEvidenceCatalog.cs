using WorldSim.Core;

namespace WorldSim.Data;

internal sealed record InstitutionEvidenceCatalog(int Year, Dictionary<string, InstitutionEvidence> Countries)
{
    public Dictionary<string, InstitutionEvidence> Validate(DateOnly start, IReadOnlySet<string> governmentIds)
    {
        if (Year != start.Year - 1 || Countries is not { Count: > 0 })
            throw new InvalidDataException("An institutional evidence catalog requires observations from the last complete year before the scenario.");

        foreach (var (id, evidence) in Countries)
        {
            if (!governmentIds.Contains(id) || evidence is null)
                throw new InvalidDataException($"Institutional evidence references an unknown or empty government record: {id}.");
            HistoricalIndex?[] values =
            [
                evidence.Competition, evidence.JudicialChecks, evidence.LegislativeChecks, evidence.CivilLiberties, evidence.DirectParticipation,
            ];
            if (values.All(index => index is null) || values.Any(index => index is not null && !Valid(index)))
                throw new InvalidDataException($"Invalid institutional index or interval for {id}.");
        }

        return Countries;
    }

    private static bool Valid(HistoricalIndex index) => index.Estimate is >= 0 and <= 1 &&
        (index is { Lower: null, Upper: null } ||
            index is { Lower: >= 0, Upper: <= 1 } && index.Lower <= index.Estimate && index.Upper >= index.Estimate);
}
