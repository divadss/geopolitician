using System.Collections.Immutable;

namespace WorldSim.Core;

// Percentages on the command boundary, fractions in the settled accounts.
// Foreign ownership is included in private equity. A mixed firm is not a fifth owner.
public sealed record ProductionPolicy(string Strategy, string Sector, string Priority, int Planning,
    int PriceControl, int ForeignLimit, string Rescue, string Method, int Years, bool Antitrust);
public sealed record EquityPosition(string Sector, OwnershipShares Equity, double Foreign, double Restitutable,
    double Quota, double Output, double Reported, double LabourDividend, double RetainedJobs, double Rescue)
{
    public double Joint => Math.Min(Equity.Public, Equity.Private) * 2;
}
public sealed record OwnershipPoint(DateOnly Month, double Public, double Cooperative, double Planning);
public sealed record ProductionOrder(DateOnly Month, DateOnly Started, DateOnly Review, double Planning,
    double Prices, double Quality, double StrategicControl, double Fulfilment, double Scarcity, double Excess,
    double QueueHours, double Concealment, double HiddenUnemployment, double Rescue, double CapitalFlight,
    double Displacement, double PriceShock, double Capture, double Opposition, double LabourShare,
    double Wealth, double Inheritance, double Mobility, double Bargaining, double HousingAccess,
    double SchoolAccess, double HealthAccess, double Innovation, double Diversion, bool Reversed,
    SectorOwnership Aggregate, ImmutableArray<EquityPosition> Sectors, ImmutableArray<OwnershipPoint> History)
{
    public double EquityPurchases { get; init; }
}
public sealed record OpeningOwnership(int Industry, int Services, int Cooperative, string Reference);
