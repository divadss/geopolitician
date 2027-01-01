namespace WorldSim.Core;

// TWh per year at opening, TWh per settled month thereafter. Source order:
// coal, gas, oil/residual, nuclear, hydro, wind, solar, other renewables.
// Fuel order: crude, gas, coal, refined products. Electricity is carrier 4.
public sealed record EnergyOrigin(string Source, bool EstimatedFuels, double[] Generation, double Demand,
    double[] Extraction, double[] Use, string? FuelSource = null, double? OilReserves = null, double? GasReserves = null)
{
    public EnergyOrigin Portion(double share) => new("Estimated", true, Generation.Select(x => x * share).ToArray(),
        Demand * share, Extraction.Select(x => x * share).ToArray(), Use.Select(x => x * share).ToArray(),
        OilReserves: OilReserves * share, GasReserves: GasReserves * share);
}

public sealed record PowerSystem(DateOnly Month, Dictionary<string, PowerAccount> Countries, double[] Prices);
public sealed record FuelBook(double Opening, double Production, double Imports, double Exports, double Demand,
    double Used, double Closing, double ReserveDays, double Deposit, double Discovery, double Capacity,
    double TargetStock = 0, double Released = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double InTransit = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WellDevelopment? Wells { get; init; }
}

public sealed record WellDevelopment(double Capacity, double FundedMonths, int Duration);

public sealed record GasTerminalProject(string Region, bool Export, double Capacity, double FundedMonths)
{
    private static int Months(bool export) => export ? 48 : 30;
    public static double UnitPayment(bool export) => (export ? 900d : 240d) / Months(export);
    public int Duration => Months(Export);
    [System.Text.Json.Serialization.JsonIgnore]
    public double MonthlyCostUsd => Capacity * UnitPayment(Export);
}

public sealed record GasTerminalSite(string Region, double Receive, double Liquefy);

public sealed record PowerFlow(string Supplier, int Carrier, string Mode, double Volume, double Capacity,
    double Price, double Fee, string? Transit, int ContractMonths, string[]? Via = null,
    double InvoiceUsd = 0, double TransitUsd = 0, double Minimum = 0);
public sealed record EnergyLine(int Carrier, string A, string B, double Capacity, double Used,
    double Added = 0, double ConstructionMonths = 0, int CongestedMonths = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double PendingCapacity { get; init; }
}
public sealed record EnergyContract(int Carrier, string Supplier, string Mode, int Months, double Minimum, double Price);
public sealed record EnergyTradeBalance(double PurchasesUsd, double SalesUsd, double TransitUsd)
{
    public double NetUsd => SalesUsd + TransitUsd - PurchasesUsd;
}
public sealed record GeneratorFleet(string Region, double Capacity, double Output, double Age, double Offline,
    double Retired, double Building, double Progress, double Cost, double Jobs)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double MaintenanceBacklog { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double FuelRequirement { get; init; }
}

public sealed record PowerRestrictions(int Stage, double Industry, double Households, double Essential)
{
    // Weighted cuts of 40%, 50% and 10% of load. Protect clinics and pumps until
    // discretionary loads are exhausted. The weighted sum is the actual shortfall.
    public static PowerRestrictions? Allocate(double gap)
    {
        if (gap <= 0) return null;
        var industry = Math.Min(1, 1.5 * gap);
        var homes = Math.Min(1, (gap - .4 * industry) / .5);
        var essential = Math.Clamp((gap - .4 * industry - .5 * homes) / .1, 0, 1);
        return new(gap switch { < .025 => 1, < .06 => 2, < .12 => 3, < .2 => 4, < .35 => 5, _ => 6 },
            industry, homes, essential);
    }
}
public sealed record PowerGrid(string Region, double Generation, double Demand, double NetIn, double Lost,
    double Unserved, double Capacity, double Price)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DomesticTie? Tie { get; init; }
}

public sealed record DomesticTie(string Peer, double CapacityMw, int CongestedMonths = 0, double BuildingMw = 0,
    double FundedMonths = 0)
{
    public const int Duration = 30;
    public const double CostPerMw = 1.5;
}
public sealed record StorageBook(double Capacity, double Opening, double Charge, double Discharge, double Closing, double Efficiency);
public sealed record PowerPoint(DateOnly Month, double Price, double Demand, double Generation,
    double Fuel, double Weather, double Currency, double Grid, double Regulation);
public sealed record HydroBasin(string Name, double Opening, double Inflow, double Release, double Spill,
    double Stored, double Drought);

public sealed record PowerAccount(FuelBook[] Fuels, GeneratorFleet[] Plants, PowerGrid[] Regions, PowerFlow[] Purchases,
    StorageBook[] Storage, double[] Sectors, double Generation, double Demand, double Imports, double Exports,
    double Used, double Lost, double Spill, double Unserved, double Price, double Efficiency, double Poverty,
    double ReliefShare, double InvestmentUsd, double Jobs, double Independence, double Concentration,
    double LngCapacity, double LngSent, double AtSea, double TransitRevenue, double Quota, double Compliance,
    double TemperatureAnomaly, double Runoff, string? Accident, PowerPoint[] History, EnergyTradeBalance? Trade = null, EnergyLine[]? Lines = null,
    EnergyContract[]? Contracts = null, double GasPrice = 1, double WholesalePrice = 1,
    double LngImportCapacity = 0, double LngExportCapacity = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ReservoirTwh { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HydroBasin[]? Basins { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double GasBuildMonths { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int TerminalPressure { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GasTerminalProject? Terminal { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GasTerminalSite[]? TerminalSites { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? RetailGas { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double GasSupportUsd { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PowerRestrictions? Restrictions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CivilNuclear? Nuclear { get; init; }
}
