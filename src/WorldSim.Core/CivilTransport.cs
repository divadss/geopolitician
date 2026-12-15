using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TerminalVolumes(double Passengers, double Energy, double Food);

public sealed record CivilTerminal(string Id, string Name, string Mode, string RegionId, double Longitude, double Latitude,
    TerminalVolumes MonthlyCapacity, bool Estimated = false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SmallLanding { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Caspian => Mode == "port" && RegionId is "AZ-BA" or "KZ-MAN" or "TM-B" or "IR-19" or "RU-DA";

    public double CapacityFor(PublicCapacityKind kind) => kind switch
    {
        PublicCapacityKind.Passengers => MonthlyCapacity.Passengers,
        PublicCapacityKind.Energy => MonthlyCapacity.Energy,
        PublicCapacityKind.Food => MonthlyCapacity.Food,
        _ => 0,
    };
}

public sealed record TerminalConnection(string Traffic, string FromTerminalId, string ToTerminalId);
public sealed record TerminalDisruption(string TerminalId, DateOnly Month, double LostShare);

public sealed record CivilTransportDefinition(ImmutableArray<CivilTerminal> Terminals,
    ImmutableArray<TerminalConnection> Connections, TerminalDisruption? Disruption)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? TransitPorts { get; init; }
}

public sealed record TerminalActivity(string TerminalId, TerminalVolumes Available, TerminalVolumes Handled, string? CauseId);
public sealed record TerminalMovement(string Traffic, string FromTerminalId, string ToTerminalId,
    double Requested, double Delivered, string? CauseId, double? WithoutRestriction = null,
    double EquivalentDelayDays = 0, double ForegoneReceiptsMillionsUsd = 0, double DeferredEnergy = 0,
    double RecoveredEnergy = 0, string? DeferredCauseId = null);
public sealed record CivilTransportState(ImmutableArray<TerminalActivity> Terminals, ImmutableArray<TerminalMovement> Movements,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] MaritimeMonth? Maritime = null);
