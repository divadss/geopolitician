namespace WorldSim.Core;

// Capacity and available output are monthly TWh. A station can contain several units.
// Evacuated is the shelter requirement. Actual displacement is in the regional ledger.
public sealed record NuclearStation(string Name, string Region, double Capacity, double Age, int Life,
    double Output = 0, int RecoveryMonths = 0, long Evacuated = 0, bool Refuelling = false)
{
    public PlantSafety? Safety { get; init; }
}

// Normalized game indices. A destroyed site remains in the register for remediation.
public sealed record PlantSafety(int Generation, double Standards, double Staffing,
    double WarDamage, string Condition, string? Controller, bool ProtectedZone, bool Shutdown,
    DateOnly? Inspected, double Release, PlantIncident[] History);

public sealed record PlantIncident(DateOnly On, string Kind, string Condition, double Damage,
    double Release, long Shelter, string? Controller);

// Fuel is measured in equivalent TWh. An overseas fabricator returns the customer's
// fuel. Only the service fee crosses the payments ledger (millions of USD).
public sealed record FuelContract(string Supplier, int Remaining, double Volume, double Delivered, double Price);
public sealed record NuclearFuel(double Opening, double Feed, double Processed, double Imports, double Exports,
    double Used, double Closing, double Pending, double SalesUsd, FuelContract? Contract);

public sealed record CivilNuclear(double Expertise, double Staffing, NuclearStation[] Stations,
    NuclearFuel Fuel, double ExtensionUsd, double DecommissionUsd, double EmergencyUsd)
{
    // Legacy commercial reserves are raw tonnes, outside both the current
    // mineral inventory and the electricity-equivalent finished fuel ledger.
    public double LegacyTonnes { get; init; }
    public double ReleasedTonnes { get; init; }
}
