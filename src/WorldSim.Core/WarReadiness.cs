using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarRelations? WarRelations { get; init; }
}

// National balances in tonnes. The forward depot ledger tracks local distribution.
public readonly record struct WarStocks(double Shells, double SmallArms, double Aviation, double Spares, double Fuel)
{
    public WarStocks Scale(double x) => new(Shells * x, SmallArms * x, Aviation * x, Spares * x, Fuel * x);
    public WarStocks Add(WarStocks other) => new(Shells + other.Shells, SmallArms + other.SmallArms,
        Aviation + other.Aviation, Spares + other.Spares, Fuel + other.Fuel);
    public WarStocks Limit(WarStocks available) => new(Math.Min(Shells, available.Shells),
        Math.Min(SmallArms, available.SmallArms), Math.Min(Aviation, available.Aviation),
        Math.Min(Spares, available.Spares), Math.Min(Fuel, available.Fuel));
}

public sealed record WarReadiness(DateOnly On, WarStocks Target, WarStocks Stock, WarStocks Production,
    WarStocks Used, double Conversion, double SkilledLabour, double Compatibility, double Officers,
    double Pilots, double PilotPipeline, double TransportLoad, double Lessons, int Alert,
    double TankOutput, double ArmourOutput, double GunOutput, int ReserveKits)
{
    public long RecordedDeaths { get; init; }
    public double Training { get; init; }
    public double ShellCoverage { get; init; } = 1;
    public double FuelCoverage { get; init; } = 1;
    public double PartsCoverage { get; init; } = 1;
    public double AirCoverage { get; init; } = 1;
    public double RifleCoverage { get; init; } = 1;
    public int RestrictedKits { get; init; }
    public int Volunteers { get; init; }
    public int PersonnelAbroad { get; init; }
    public int InTraining { get; init; }
    public long MerchantTonsLost { get; init; }
    public double LegacyReleased { get; init; }
    public ImmutableArray<FlightCourse> Courses { get; init; } = [];
}

public sealed record FlightCourse(DateOnly Graduates, double Share);
public sealed record SupportMission(string War, string Donor, string Recipient, DateOnly Departure, DateOnly Arrival,
    DateOnly Release, WarStocks Cargo, int Kits, int Volunteers, int Trainees, double Compatibility,
    bool DefenceOnly, bool Proxy, bool Delivered = false);
public sealed record PeaceAssurance(string Sponsor, string Protected, string Against, DateOnly From, DateOnly Until,
    double Credibility);
public sealed record BorderIncident(string Country, string Belligerent, DateOnly On, int Count);
public sealed record WarRelations(ImmutableArray<SupportMission> Missions, ImmutableArray<PeaceAssurance> Assurances,
    ImmutableArray<BorderIncident> Incidents);

public sealed record CommandCycle(DateOnly From, DateOnly Until, DateOnly Execute, string Axis, string? Diversion,
    string Doctrine, double Headquarters, double LocalCommand, double ExpectedLoss, double Reserve, bool Joint)
{
    public DateOnly? DoctrineSince { get; init; }
}
public sealed record TheatreWorks(double River, double BridgeDamage, double MinesA, double MinesB,
    double DepthA, double DepthB, double EngineersA, double EngineersB);
public sealed record AirDistrict(string Region, DateOnly On, double Control, double Suppressed, double Interference);
public sealed record PortHazard(string Terminal, string Region, double Mines, double Interdiction, double SeaControl,
    double Escort, double MerchantTons, long Lost);
