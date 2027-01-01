using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record IntelligenceService
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<CountryAssessment>? Assessments { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MilitaryQuality { get; init; }

    public CountryAssessment? Assessment(string subject, DateOnly date)
    {
        if (Quality <= 0 || ReviewedOn > date || Assessments is not { } reports) return null;
        foreach (var report in reports)
            if (report.Subject == subject && !(report.SharedOn > date) && report.ConfidenceAt(date) > 0) return report;
        return null;
    }
}

// These are observations, never a reference to the current foreign government.
// null means there was no usable observation (which is distinct from zero).
public sealed record CountryAssessment(string Subject, DateOnly On, int Confidence, int? Personnel,
    int? Readiness, int? Stability, string Signal, string? SharedBy = null,
    bool Conflicting = false, int? AlternateReadiness = null, DateOnly? SharedOn = null,
    int? AlternatePersonnel = null, int? AlternateStability = null)
{
    public int ConfidenceAt(DateOnly date)
    {
        var days = date.DayNumber - On.DayNumber;
        return days is < 0 or >= 180 ? 0 : Math.Max(0, Confidence - Math.Max(0, days - 14) / 2);
    }

    public double Margin(DateOnly date) => .08 + .58 * (1 - ConfidenceAt(date) / 100d);
}
