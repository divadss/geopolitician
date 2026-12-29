namespace WorldSim.Core;

// Access and quality are independent scores out of 100, never track length or area shares.
public sealed record RegionalTransport(double MotorwayAccess, double MotorwayQuality, double RailAccess,
    double RailQuality, double CarsPerThousand, string? River, TransportActivity? Activity = null,
    TransportProject? Project = null, double WaterwayImprovement = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double PortImprovement { get; init; }
}

public sealed record TransportActivity(DateOnly Month, double CarKm, double RoadTonneKm, double RailTonneKm,
    double RiverTonneKm, double FuelLitres, double Navigability, string? Restriction, double RiverSaving,
    RiverTraffic? Waterway = null);

public sealed record RiverTraffic(double CapacityTonnes, double HandledTonnes, double Damage,
    string? Gateway, int Locks, double ChannelAvailability, double ThroughTonnes);

public sealed record TransportProject(string Kind, DateOnly StartedOn, int ConstructionMonths,
    double CostMillionsUsd, double SpentMillionsUsd = 0, double LastSpendMillionsUsd = 0,
    DateOnly? CompletedOn = null);
