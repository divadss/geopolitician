using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record StaffMinute(DateOnly On, string Decision, string Basis, string? Theatre = null);

public sealed record StrategicDirection(string Posture = "automatic", string Risk = "automatic",
    string Protection = "automatic", string Branch = "automatic", string Bombing = "automatic",
    string Tempo = "automatic", string Delegation = "automatic", int? Reserve = null,
    string? Theatre = null, DateOnly? Episode = null, DateOnly? PauseUntil = null, int? LossLimit = null);

public sealed record StaffAdvice(string Defence, string Foreign, string Treasury, string Intelligence);

public sealed record WarCouncil(int Term, DateOnly Since, StrategicDirection Orders, string Appointment,
    double Planning, double Professionalism, double Loyalty, double Tension, DateOnly? Met = null,
    string? Response = null, StaffAdvice? Advice = null, ImmutableArray<StaffMinute>? Minutes = null,
    long ReportedLosses = 0, bool LimitReached = false, DateOnly? Changed = null, double Distortion = 0,
    ImmutableDictionary<string, long>? LastReports = null, DeploymentConsent? Emergency = null,
    DeploymentConsent? Callup = null)
{
    public WarCouncil Record(DateOnly on, string decision, string basis, string? theatre = null) =>
        this with { Minutes = [.. (Minutes ?? []).TakeLast(23), new(on, decision, basis, theatre)] };
}

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarCouncil? Council { get; init; }
}
