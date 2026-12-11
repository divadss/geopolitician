using System.Collections.Immutable;

namespace WorldSim.Core;

// An issuer identifies a declared port blockade. An ordinary disruption follows fighting in the terminal's region.
public sealed record ConflictTransportRestriction(string Id, string DisputeId, string TerminalId, DateOnly From,
    DateOnly Until, double LostShare, string? IssuerCountryId = null, bool ScenarioTemplate = false);

public sealed record ConflictTransportAction(string Id, bool Active, DateOnly ChangedOn, string? CauseId);

public sealed record ConflictTerminalExposure(string TerminalId, int RestrictedDays, double LostCapacityDays, string? CauseId,
    double StrongestLoss);

public sealed record ConflictTransportState(ImmutableArray<ConflictTransportAction> Actions,
    ImmutableArray<ConflictTerminalExposure> Exposure);
