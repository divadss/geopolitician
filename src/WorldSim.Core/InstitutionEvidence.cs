using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record HistoricalIndex([property: JsonRequired] double Estimate, double? Lower = null, double? Upper = null);

public sealed record InstitutionEvidence(HistoricalIndex? Competition = null, HistoricalIndex? JudicialChecks = null,
    HistoricalIndex? LegislativeChecks = null, HistoricalIndex? CivilLiberties = null, HistoricalIndex? DirectParticipation = null)
{
    [JsonIgnore]
    public double? ExecutiveChecks => JudicialChecks is { } judicial && LegislativeChecks is { } legislative
        ? (judicial.Estimate + legislative.Estimate) * 50 : null;

    public PoliticalAxes Apply(PoliticalAxes axes) => axes with
    {
        Competition = Competition?.Estimate * 100 ?? axes.Competition,
        ExecutiveChecks = ExecutiveChecks ?? axes.ExecutiveChecks,
        CivilLiberties = CivilLiberties?.Estimate * 100 ?? axes.CivilLiberties,
        DirectParticipation = DirectParticipation?.Estimate * 100 ?? axes.DirectParticipation,
    };
}
