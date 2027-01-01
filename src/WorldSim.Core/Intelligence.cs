using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed partial record IntelligenceService(string CountryId, int Quality, DateOnly ReviewedOn,
    ImmutableArray<IntelligenceReport> Reports);

// Subject is the country described. Concerned is the state whose situation is under review.
public sealed record IntelligenceReport(string Subject, string Concerned, string Kind,
    DateOnly FirstOn, DateOnly On, int Confidence, string Source, string? Treaty,
    DateOnly? PreparedOn = null, DateOnly? ConfirmedOn = null, DateOnly? ActivityMonth = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BorderObservation? Observation { get; init; }
}
