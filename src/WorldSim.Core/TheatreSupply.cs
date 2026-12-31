using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<ForwardDepot> Depots { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AirOperationsLog? FlightLog { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Practice { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int IntakeYear { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NewEntrants { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FleetWear { get; init; }

    public ForwardDepot? Depot(string region)
    {
        if (!Depots.IsDefault)
            foreach (var depot in Depots)
                if (depot.Region == region) return depot;
        return null;
    }
}

// Rounds are earmarks within the conventional ledger. Never add them to stock.
public sealed record ForwardDepot(string Region, ImmutableArray<int> Rounds, DateOnly NextDelivery,
    double Drivers, double Mechanics, double Wear, double Access, int Capacity, double CivilLoad);

public sealed record AirOperationsLog(DateOnly On, long Weather, long Budget, long Base, long Pilots,
    long Fuel, long Munitions, long Refuelling, long Night, long Day, double Adaptation);
