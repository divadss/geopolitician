using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;

namespace WorldSim.Cli;

internal static class InstitutionCoverage
{
    private static readonly JsonSerializerOptions Options = new(ScenarioLoader.JsonOptions) { WriteIndented = true };

    public static void Write(Scenario scenario, TextWriter output)
    {
        var governments = scenario.Countries.OrderBy(country => country.Id, StringComparer.Ordinal).Select(country =>
        {
            var practice = InstitutionProfiles.Opening(country).Practice.Axes;
            var evidence = country.InstitutionEvidence;
            return new
            {
                country.Id,
                country.Name,
                Competition = Score(practice.Competition, evidence?.Competition, "v2x_polyarchy"),
                ExecutiveChecks = new CoverageScore(Math.Round(practice.ExecutiveChecks, 4),
                    evidence?.ExecutiveChecks is not null ? "v2x_jucon + v2xlg_legcon" : "modeled"),
                JudicialChecks = Component(evidence?.JudicialChecks, "v2x_jucon"),
                LegislativeChecks = Component(evidence?.LegislativeChecks, "v2xlg_legcon"),
                CivilLiberties = Score(practice.CivilLiberties, evidence?.CivilLiberties, "v2x_civlib"),
                DirectParticipation = Score(practice.DirectParticipation, evidence?.DirectParticipation, "v2xdd_dd"),
            };
        });
        output.WriteLine(JsonSerializer.Serialize(new
        {
            ScenarioId = scenario.Id,
            Year = scenario.Start.Year - 1,
            Governments = governments,
        }, Options));
    }

    private static CoverageScore Score(double value, HistoricalIndex? evidence, string series) =>
        new(Math.Round(value, 4), evidence is null ? "modeled" : series, Bound(evidence?.Lower), Bound(evidence?.Upper));

    private static double? Bound(double? ratio) => ratio is { } bound ? Math.Round(bound * 100, 4) : null;

    private static CoverageScore? Component(HistoricalIndex? evidence, string series) =>
        evidence is null ? null : Score(evidence.Estimate * 100, evidence, series);

    private sealed record CoverageScore(double Value, string Basis, double? Lower = null, double? Upper = null);
}
