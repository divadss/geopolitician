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
    public CampaignCapacity? Capacity { get; init; }
    // Destroyed freight is recorded separately from expenditure on operations.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AmmunitionLoad LostToday { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AmmunitionLoad TotalLost { get; init; }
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
    bool DefenceOnly, bool Proxy, bool Delivered = false)
{
    public double? PartsCompatibility { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HeavyRounds Shells { get; init; }
}
public sealed record PeaceAssurance(string Sponsor, string Protected, string Against, DateOnly From, DateOnly Until,
    double Credibility);
public sealed record BorderIncident(string Country, string Belligerent, DateOnly On, int Count)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarEpisode? War { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Region { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Across { get; init; }

    public bool Applies(DisputeState war, DateOnly date) =>
        On <= date && date.DayNumber - On.DayNumber <= 180 && On >= war.WarSince && War?.Matches(war) != false;
}
public sealed record WarRelations(ImmutableArray<SupportMission> Missions, ImmutableArray<PeaceAssurance> Assurances,
    ImmutableArray<BorderIncident> Incidents);

public sealed record CommandCycle(DateOnly From, DateOnly Until, DateOnly Execute, string Axis, string? Diversion,
    string Doctrine, double Headquarters, double LocalCommand, double ExpectedLoss, double Reserve, bool Joint)
{
    public DateOnly? DoctrineSince { get; init; }
}
public sealed record TheatreWorks(double River, double BridgeDamage, double MinesA, double MinesB,
    double DepthA, double DepthB, double EngineersA, double EngineersB);
public sealed record AirDistrict(string Region, DateOnly On, double Control, double Suppressed, double Interference)
{
    public double DayControl { get; init; }
    public double NightControl { get; init; }
    public double Saturation { get; init; }
    public double RunwayDamage { get; init; }
    public double At(bool night) => .45 * Control + .55 * (night ? NightControl : DayControl);
}
public sealed record PortHazard(string Terminal, string Region, double Mines, double Interdiction, double SeaControl,
    double Escort, double MerchantTons, long Lost);

// National balances are in tonnes. Field magazines use days of fire.
public readonly record struct HeavyRounds(double Tank, double Tube, double Rocket)
{
    public double Total => Tank + Tube + Rocket;
    public HeavyRounds Scale(double x) => new(Tank * x, Tube * x, Rocket * x);
    public HeavyRounds Add(HeavyRounds b) => new(Tank + b.Tank, Tube + b.Tube, Rocket + b.Rocket);
    public HeavyRounds Limit(HeavyRounds b) => new(Math.Min(Tank, b.Tank), Math.Min(Tube, b.Tube), Math.Min(Rocket, b.Rocket));
}

public sealed record ReplacementBatch(EquipmentCategory Category, DateOnly Due, double Units);
public sealed record CampaignCapacity
{
    public HeavyRounds Magazine { get; init; }
    public HeavyRounds Expended { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HeavyRounds Produced { get; init; }
    public HeavyRounds Coverage { get; init; } = new(1, 1, 1);
    public ImmutableArray<ReplacementBatch> Orders { get; init; } = [];
    public double Specialists { get; init; } = 1;
    public double GroundTraining { get; init; } = 1;
    public double AirTraining { get; init; } = 1;
    public double FleetTraining { get; init; } = 1;
    public double MerchantShare { get; init; }
    public double LabourScar { get; init; }
    public double Friction { get; init; }
    public double AidShare { get; init; }
    public int Deployed { get; init; }
    public int Engaged { get; init; }
}
