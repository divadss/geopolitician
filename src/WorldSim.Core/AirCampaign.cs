using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<StrikeTarget>))]
public enum StrikeTarget
{
    Airfield, Port, TransportLink, Depot, Column, Assembly, FieldArmy, Landing, Pier, Fleet, Transport, Convoy
}

[JsonConverter(typeof(JsonStringEnumConverter<StrikePlatform>))]
public enum StrikePlatform { Bomber, Fighter, Multirole, Carrier, AntiShip, ArmedDrone, Loitering, Cruise }

public sealed record AirContact(string War, string Enemy, StrikeTarget Target, string Region,
    string? Formation, DateOnly Seen, double Quality, string Source, bool FalseReport = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SeaPosition? Position { get; init; }
    // Ships use their destination as a display region throughout the voyage.
    // They enter its airspace only when the current leg actually reaches it.
    [JsonIgnore] public bool Underway => Position is { Progress: < 1 };
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FreightLeg? Shipment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Warehouse { get; init; }
}

public sealed record SeaPosition(string From, string To, double Progress);
public sealed record FreightLeg(string Terminal, string? ReceivingTerminal, DateOnly Departure, int SailingDays,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OffshoreCampaign = null);

public sealed record MissionReport(AirContact Contact, StrikePlatform Platform, string Origin,
    int Escort, bool Night, bool Refuelled, double Confidence, int Hits)
{
    public int Generation { get; init; }
    public bool LowObservable { get; init; }
    public bool EarlyWarning { get; init; }
    public bool ElectronicEscort { get; init; }
    public int Guided { get; init; }
    public int Personnel { get; init; }
    public int Killed { get; init; }
    public int Aircraft { get; init; }
    public int InterceptorsLost { get; init; }
    public int Ships { get; init; }
    public int DisabledShips { get; init; }
    public int Vehicles { get; init; }
    public EquipmentCategory? Equipment { get; init; }
    public FieldCargo Supplies { get; init; }
    public double Disruption { get; init; }
    public bool Assessed { get; init; }
}

public sealed record AirCampaignState(DateOnly On, double CrewFatigue, double Maintenance,
    double LossPressure, double Stores, double AntiShip, ImmutableArray<AirContact> Contacts)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Precision { get; init; }
}
public sealed record MilitaryDisruption(string Region, DateOnly On, double Port, double Transit);
