namespace WorldSim.Core;

// Capacity and available output are monthly TWh. A station can contain several units.
// Evacuees are temporarily sheltered locally and stay in the resident population.
public sealed record NuclearStation(string Name, string Region, double Capacity, double Age, int Life,
    double Output = 0, int RecoveryMonths = 0, long Evacuated = 0, bool Refuelling = false);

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
