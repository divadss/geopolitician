using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Sparse opening register for the two capabilities not identified by the
// platform census. Possession alone does not establish a domestic industry.
public sealed record OpeningMissiles(int Cruise = 0, int Ballistic = 0)
{
    public bool CruiseIndustry { get; init; }
    public bool BallisticIndustry { get; init; }
}

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileReserve? Conventional { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<MissileKind>))]
public enum MissileKind { AirDefense, AirToAir, AirToGround, AntiShip, Cruise, Ballistic, AntiTank }

// Annual production cohorts keep ageing bounded by service life. Opening
// stores have a spread of ages and are retired progressively instead.
public sealed record MissileBatch(int Year, int Count, int Grade);
public sealed record MissileContract(string Supplier, string Plant, string Mode, int Grade, int Remaining,
    double UnitPrice, double Credit = 0, int Held = 0);
public sealed record MissileShipment(string Supplier, int Quantity, int Grade, DateOnly Sent);

public sealed record MissileMagazine(MissileKind Kind, int Opening, int Original, int OriginalGrade,
    ImmutableArray<MissileBatch> Batches)
{
    public int NetTransfers { get; init; }
    public int Made { get; init; }
    public int Licensed { get; init; }
    public int Exported { get; init; }
    public int Imported { get; init; }
    public int Used { get; init; }
    public int Expired { get; init; }
    public int LostInTransit { get; init; }
    public int Shortfall { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileContract? Order { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileShipment? Incoming { get; init; }

    [JsonIgnore]
    public int Quantity
    {
        get
        {
            var n = Original;
            foreach (var b in Batches) n += b.Count;
            return n;
        }
    }

    [JsonIgnore]
    public int Grade => Original > 0 ? OriginalGrade : Batches.IsEmpty ? 0 : Batches[0].Grade;

    public bool Balances() => Original >= 0 && Original <= Opening && Made >= Licensed && Licensed >= 0 &&
        Exported >= 0 && Made >= Exported + Licensed && Imported >= 0 && Used >= 0 && Expired >= 0 &&
        LostInTransit >= 0 && Batches.All(b => b.Count > 0 && b.Grade is >= 1 and <= 100) &&
        (long)Opening + NetTransfers + Made - Exported + Imported == (long)Quantity + Used + Expired;
}

public sealed record MissileReserve(DateOnly Since, DateOnly On, ImmutableArray<MissileMagazine> Stocks)
{
    public MissileMagazine this[MissileKind kind] => Stocks[(int)kind];
}
