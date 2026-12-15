using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TourismDestination(string RegionId, int Beds, double OvernightSpendUsd, double DaySpendUsd,
    double VisitorServiceShare, ImmutableArray<double> SeasonWeights);

public sealed record PassengerTransfer(string Mode, double Km);

public sealed record PassengerLink(string FromRegionId, string ToRegionId, string Mode,
    int MonthlyCapacity, double AnnualOvernightDemand, double AnnualDayDemand, int NightsPerStay,
    double FareUsd = 0, string? OperatorRegionId = null, string? Purpose = null, string? GatewayRegionId = null,
    string? DepartureRegionId = null, PassengerTransfer? Access = null, PassengerTransfer? Transfer = null);

public sealed record PassengerRestriction(string FromRegionId, string ToRegionId, DateOnly Month, double LostShare);

public sealed record TourismDefinition(ImmutableArray<TourismDestination> Destinations,
    ImmutableArray<PassengerLink> Links, PassengerRestriction? Restriction);

public sealed record VisitorFlow(string FromRegionId, string ToRegionId, string Mode, bool CrossBorder,
    int PassengerCapacity, double RequestedTrips, long OvernightTrips, long DayTrips, long BedNights,
    double SpendingUsd, double DestinationTaxUsd, double FareRevenueUsd = 0, string? OperatorRegionId = null,
    bool FareCrossBorder = false, string? Purpose = null, string? GatewayRegionId = null,
    string? DepartureRegionId = null, PassengerTransfer? Access = null, PassengerTransfer? Transfer = null);

public sealed record TourismState(ImmutableArray<VisitorFlow> Flows);

public sealed record TourismAccounts(long OvernightTrips, long DayTrips, long BedNights, long AvailableBedNights,
    double VisitorValueAdded, double VisitorTaxes, double TravelSpending, double ForeignReceipts, double ForeignSpending,
    string? CauseId, double PassengerFaresPaid = 0, double PassengerFareRevenue = 0,
    double PassengerFareExports = 0, double PassengerFareImports = 0)
{
    public double? Occupancy => AvailableBedNights > 0 ? (double)BedNights / AvailableBedNights : null;
}
