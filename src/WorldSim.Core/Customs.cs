using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TariffAnchor(double Rate, int Year);
public sealed record OpeningTariffs(TariffAnchor? Manufactures, TariffAnchor? Primary);

// The fixed basket keeps the same composition when comparing alternative suppliers.
public readonly record struct IndustrialDuties(double Machinery, double Electronics, double Metals, double Vehicles)
{
    public double Average => .40 * Machinery + .32 * Electronics + .06 * Metals + .22 * Vehicles;
}

public sealed record TariffDispute(string Initiator, string Respondent, string Sector, string CounterSector,
    string Stage, int Round, double Surcharge, double CounterDuty, DateOnly Started, DateOnly Updated,
    string EventId, string Reason);

public sealed record CustomsReport(string Authority, double Manufactures, double Primary, int? ManufacturesYear,
    int? PrimaryYear, double PolicyAdjustment, ImmutableArray<TariffDispute> Disputes,
    double IndustrialDutyUsd = 0, double FoodDutyUsd = 0, double EnergyDutyUsd = 0, double RedirectedUsd = 0);
